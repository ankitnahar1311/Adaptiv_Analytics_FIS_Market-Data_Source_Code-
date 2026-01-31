using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Container of data required for optimisation.
    /// </summary>
    public interface IGlobalOptimisationData
    {
        /// <summary>
        /// Optimisation parameters - used for lower and upper bounds.
        /// </summary>
        IGlobalOptimisationParameters OptimisationParameters { get; set; }
    }

    /// <summary>
    /// Interface for Global Optimisation parameters.
    /// </summary>
    public interface IGlobalOptimisationParameters
    {
        /// <summary>
        /// Specified whether to use Simulated Annealing Global Optimiser or not.
        /// </summary>
        /// <remarks>
        /// We provide the option to turn this off as this can be quite time-consuming and possibly not required given
        /// a good starting point.
        /// </remarks>
        YesNo Use_Simulated_Annealing { get; set; }

        /// <summary>
        /// Parameters for the Simulated Annealing optimisation.
        /// </summary>
        SimulatedAnnealingParameters Simulated_Annealing_Parameters { get; set; }

        /// <summary>
        /// Nestable parameters for Downhill Simplex optimiser.
        /// </summary>
        DownhillSimplexParameters Downhill_Simplex_Parameters { get; set; }

        /// <summary>
        /// Detailed diagnostics of each run.
        /// </summary>
        YesNo Output_Single_Run_Diagnostics { get; set; }

        /// <summary>
        /// Dimension of global optimisation.
        /// </summary>
        int GetDimension();

        /// <summary>
        /// Returns a set of starting points.
        /// </summary>
        IEnumerable<double[]> GetInitialStartingPoints();

        /// <summary>
        /// Return the lower and upper bounds.
        /// </summary>
        IEnumerable<OptimisationBound> GetBounds();
    }

    /// <summary>
    /// Helper methods for global optimisation.
    /// </summary>
    [Serializable]
    public static class GlobalOptimisationHelper
    {
        public const char Separator = ',';

        /// <summary>
        /// Parses a string to an array of double.
        /// </summary>
        /// <remarks>
        /// Values are separated by a comma. When no value is provided, a default small value is set.
        /// </remarks>
        public static double[] ParseStringToDoubleArray(string strInput)
        {
            if (string.IsNullOrWhiteSpace(strInput))
            {
                return null;
            }

            try
            {
                return strInput.Split(Separator).Select(toParse => double.Parse(toParse, CultureInfo.InvariantCulture)).ToArray();
            }
            catch (FormatException)
            {
                throw new AnalyticsException("Invalid format - expected valid numbers separated by comma.");
            }
        }

        /// <summary>
        /// Parses a string to an array of bounds of known size.
        /// </summary>
        /// <remarks>
        /// Bounds are separated by Separator, e.g., [min1,max1],[min2,max2]. When input empty or partially missing, 
        /// default bounds are set.
        /// </remarks>
        public static OptimisationBound[] ParseStringToOptimisationBoundArray(string strInput, int dimension)
        {
            if (dimension <= 0) 
                throw new ArgumentException("Dimension of array of bounds must be > 0.");
     
            if (string.IsNullOrWhiteSpace(strInput))
            {
                return Enumerable.Repeat(new OptimisationBound(), dimension).ToArray();
            }

            string[] boundsStr = strInput.SplitQuoted(Separator, OptimisationBound.OpeningBracket, OptimisationBound.ClosingBracket);
            var bounds = boundsStr.Select(OptimisationBound.Parse).ToList();
            
            ValidateBounds(bounds);

            // Fill missing input with default bounds.
            if (bounds.Count < dimension)
            {
                bounds.AddRange(Enumerable.Repeat(new OptimisationBound(), dimension - bounds.Count));
            }

            return bounds.ToArray();
        }

        /// <summary>
        /// Convert an array to a string.
        /// </summary>
        /// <remarks>
        /// Values are separated Separator.
        /// </remarks>
        /// <typeparam name="T">Any type of object.</typeparam>
        public static string ArrayToString<T>(IEnumerable<T> values)
        {
            if (values == null)
                return string.Empty;

            return values.Aggregate(new StringBuilder(), (sb, value) =>
            {
                if (sb.Length != 0)
                    sb.Append(Separator);

                sb.Append(value);
                return sb;
            }).ToString();
        }

        /// <summary>
        /// Check arrays are of the same size and upperbounds are greater than lower bounds.
        /// </summary>
        private static void ValidateBounds(IEnumerable<OptimisationBound> bounds)
        {
            Debug.Assert(bounds != null);

            foreach (var bound in bounds)
            {
                bound.Validate();
            }
        }
    }

    /// <summary>
    /// Global Optimiser based on multiple runs each with a different initial estimate
    /// and each run is based on an initial Simulated Annealing Local Optimisation (over a wide area) 
    /// and a further Downhill SImple local Optimisation (over a small area).
    /// </summary>
    [Serializable]
    public abstract class GlobalOptimisationBase
    {
        /// <summary>
        /// Dimension of global optimisation.
        /// </summary>
        public abstract int GetDimension();

        /// <summary>
        /// Find the global minimum of this optimisation problem.
        /// Return true if successful.
        /// </summary>
        public bool TryFindMinimum(IGlobalOptimisationParameters optimisationParameters, IGlobalOptimisationData optimisationData, ErrorList errorList,
                                   out OptimisationRun optimalRun)
        {
            var optimisationRuns = GenerateRuns(optimisationParameters, errorList);

            foreach (OptimisationRun run in optimisationRuns)
            {
                run.FindLocalMinimum(TryCalculateErrorWithBounds, optimisationParameters, optimisationData);
            }

            optimisationRuns.Sort();

            optimalRun = optimisationRuns[0];

            // Because of sorting, runs with no local minimum are sent at the end of the list.
            // If the first run does not have a local minimum, no run has a local minimum. 
            if (!optimalRun.IsLocalMinimum)
            {
                errorList.Add(ErrorLevel.Error, "A global minimum could not be found.");
                return false;
            }

            // Intermediate diagnostics.
            if (optimisationParameters.Output_Single_Run_Diagnostics == YesNo.Yes)
            {
                foreach (var optimisationRun in optimisationRuns)
                    errorList.AddRange(optimisationRun.GetErrors());

                errorList.Add(ErrorLevel.Info, "Multiple run optimisation complete.");
            }

            // Final diagnostics.
            OutputFinalDiagnostics(optimalRun, optimisationData, errorList);

            return true;
        }

        /// <summary>
        /// Calculate error to be minimised. Return true if successful.
        /// </summary>
        protected abstract bool TryCalculateError(double[] estimate, IGlobalOptimisationData data, out double distance);

        /// <summary>
        /// Calculate error to be minimised with lower and upper bound. Return true if successful.
        /// </summary>
        protected virtual bool TryCalculateErrorWithBounds(double[] estimate, IGlobalOptimisationData data, out double distance)
        {
            // Default upper and lower bound.
            var optimisationParameters = data.OptimisationParameters;

            Debug.Assert(optimisationParameters != null);

            OptimisationBound[] bounds = optimisationParameters.GetBounds().ToArray();

            Debug.Assert(bounds.Length == GetDimension());

            for (int i = 0; i < GetDimension(); ++i)
            {
                if (estimate[i] < bounds[i].LowerBound || estimate[i] > bounds[i].UpperBound)
                {
                    distance = Double.MaxValue;
                    return false;
                }
            }

            return TryCalculateError(estimate, data, out distance);
        }

        /// <summary>
        /// Final Diagnostics output.
        /// </summary>
        protected abstract void OutputFinalDiagnostics(OptimisationRun optimalRun, IGlobalOptimisationData optimisationData, ErrorList errorList);

        /// <summary>
        /// Create runs each with a different starting point of dimension GetDimension().
        /// </summary>
        private List<OptimisationRun> GenerateRuns(IGlobalOptimisationParameters optimisationParameters, ErrorList errorList)
        {
            var startingPoints = optimisationParameters.GetInitialStartingPoints().ToList();

            int dimension = GetDimension();

            // Add a default starting point at 0.0 if none is provided.
            if (startingPoints.Count == 0)
            {
                errorList.Add(ErrorLevel.Warning, "No starting point provided - using a default one.");
                startingPoints.Add(new double[dimension]);
            }

            var optimisationRuns = new List<OptimisationRun>(startingPoints.Count);

            // Create an instance of a run for each starting point.
            foreach (double[] startingPoint in startingPoints)
            {
                if (startingPoint == null)
                    throw new AnalyticsException("An initial starting point is null. This is not a valid starting point.");
                
                if (startingPoint.Length != dimension)
                    throw new AnalyticsException(string.Format("Starting point for optimisation is of wrong size, {0}.", dimension));

                optimisationRuns.Add(new OptimisationRun(startingPoint));
            }

            return optimisationRuns;
        }
    }

    /// <summary>
    /// Optimisation paramters for the Inflation Model Calibration.
    /// </summary>
    [Serializable]
    public abstract class GlobalOptimisationParametersBase : NestedPresentableObject, IGlobalOptimisationParameters
    {
        /// <summary>
        /// Initialise optimisation parameters.
        /// </summary>
        protected GlobalOptimisationParametersBase()
        {
            Use_Simulated_Annealing = YesNo.Yes;
            Output_Single_Run_Diagnostics = YesNo.No;

            Downhill_Simplex_Parameters = new DownhillSimplexParameters();
            Simulated_Annealing_Parameters = new SimulatedAnnealingParameters();
        }

        /// <summary>
        /// Initialise optimisation parameters.
        /// </summary>
        protected GlobalOptimisationParametersBase(GlobalOptimisationParametersBase other)
        {
            Use_Simulated_Annealing         = other.Use_Simulated_Annealing;
            Output_Single_Run_Diagnostics   = other.Output_Single_Run_Diagnostics;
            Downhill_Simplex_Parameters     = new DownhillSimplexParameters(other.Downhill_Simplex_Parameters);
            Simulated_Annealing_Parameters  = new SimulatedAnnealingParameters(other.Simulated_Annealing_Parameters);
        }

        /// <summary>
        /// Specified whether to use Simulated Annealing Global Optimiser or not.
        /// </summary>
        /// <remarks>
        /// We provide the option to turn this off as this can be quite time-consuming and possibly not required given
        /// a good starting point.
        /// </remarks>
        public YesNo Use_Simulated_Annealing { get; set; }

        /// <summary>
        /// Parameters for the Simulated Annealing optimisation.
        /// </summary>
        public SimulatedAnnealingParameters Simulated_Annealing_Parameters { get; set; }

        /// <summary>
        /// Nestable parameters for Downhill Simplex optimiser.
        /// </summary>
        public DownhillSimplexParameters Downhill_Simplex_Parameters { get; set; }

        /// <summary>
        /// Detailed diagnostics of each run.
        /// </summary>
        public YesNo Output_Single_Run_Diagnostics { get; set; }

        /// <inheritdoc />
        public abstract int GetDimension();

        /// <summary>
        /// Return list of initial starting points.
        /// </summary>
        public abstract IEnumerable<double[]> GetInitialStartingPoints();

        /// <inheritdoc />
        public abstract IEnumerable<OptimisationBound> GetBounds();
    }

    /// <summary>
    /// Lower and upper bounds class.
    /// </summary>
    [Serializable]
    public sealed class OptimisationBound
    {
        public const char Separator         = ',';
        public const char OpeningBracket    = '[';
        public const char ClosingBracket    = ']';

        /// <summary>
        /// Initialises an instance of the class.
        /// </summary>
        public OptimisationBound(double lBound, double uBound)
        {
            LowerBound = lBound;
            UpperBound = uBound;
        }
        
        /// <summary>
        /// Initialises an instance of the class with default values.
        /// </summary>
        public OptimisationBound()
        {
            LowerBound = -CalcUtils.LARGE;
            UpperBound = CalcUtils.LARGE;
        }

        /// <summary>
        /// Lower bound used in optimisation.
        /// </summary>
        public double LowerBound { get; private set; }

        /// <summary>
        /// Upper bound used in optimisation.
        /// </summary>
        public double UpperBound { get; private set; }

        /// <summary>
        /// Parses a string to an optimisation bound from a format [fLowerBound,fUpperBound].
        /// </summary>
        public static OptimisationBound Parse(string str)
        {
            if (str == null)
                throw new ArgumentException("Input cannot be null.");

            try
            {
                string trimmedStr = str.Trim(new[] { ' ', OpeningBracket, ClosingBracket });
                double[] values =
                    trimmedStr.Split(Separator).Select(toParse => double.Parse(toParse, CultureInfo.InvariantCulture)).ToArray();

                if (values.Length != 2)
                {
                    throw new AnalyticsException("Bound contains wrong number of double values - a lower and an upper bound expected.");
                }

                return new OptimisationBound(values[0], values[1]);
            }
            catch (FormatException)
            {
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture,
                                                           "Invalid format '{0}': '[LowerBound,UpperBound]' expected.", str));
            }
        }

        /// <summary>
        /// Output bounds in the format [LowerBound,UpperBound].
        /// </summary>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}{2}{3}{4}", OpeningBracket, LowerBound, Separator, UpperBound, ClosingBracket);
        }

        /// <summary>
        /// Validate an optimisation bound.
        /// </summary>
        public void Validate()
        {
            if (LowerBound >= UpperBound)
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture,
                                                           "Upper bound {0} must be greater than lower bound {1}.",
                                                           UpperBound, LowerBound));
        }
    }

    /// <summary>
    /// Optimisation run with an initial estimate and the optimal local solution.
    /// </summary>
    [Serializable]
    public class OptimisationRun : IComparable<OptimisationRun>
    {
        private readonly ErrorList fErrors;

        /// <summary>
        /// Initialises an instance of the class.
        /// </summary>
        public OptimisationRun(double[] initialEstimate)
        {
            InitialEstimate = initialEstimate;
            ErrorAtLocalMinimum    = double.MaxValue;
            IsLocalMinimum   = false;
            fErrors      = new ErrorList();
        }

        /// <summary>
        /// Initial estimate of this run.
        /// </summary>
        public double[] InitialEstimate     { get; set; }

        /// <summary>
        /// Local minimum of run.
        /// </summary>
        public double[] LocalMinimum        { get; set; }

        /// <summary>
        /// Minimum error given initial estimate.
        /// </summary>
        public double ErrorAtLocalMinimum   { get; set; }

        /// <summary>
        /// Specified whether the local minimum is found.
        /// </summary>
        public bool IsLocalMinimum          { get; set; }

        /// <summary>
        /// Optimisation for each specified initial estimate.
        /// </summary>
        public void FindLocalMinimum(FunctionDoubleArrayToDouble<IGlobalOptimisationData> calculateError, IGlobalOptimisationParameters optimisationParameters, 
                                    IGlobalOptimisationData optimisationData)
        {
            // Initial diagnostics.
            double error = GetMinimisationError(calculateError, InitialEstimate, optimisationData);
            OutputDiagnostics(InitialEstimate, error, "Single run initial estimate", fErrors);

            IsLocalMinimum = true;

            int dimension = InitialEstimate.Length;
            var initialDownhillSimplexEstimate = new double[dimension];

            // Step 1: Run Simulation Annealing if selected to find a rough initial estimate.
            if (optimisationParameters.Use_Simulated_Annealing == YesNo.Yes)
            {
                if (!TryRunSimulatedAnnealing(calculateError, optimisationParameters, optimisationData, InitialEstimate, out initialDownhillSimplexEstimate))
                {
                    fErrors.Add(ErrorLevel.Error, "Error in Simulated Annealing Global Optimisation.");
                    IsLocalMinimum = false;
                }
                else
                {
                    // Intermediate diagnostics.
                    error = GetMinimisationError(calculateError, initialDownhillSimplexEstimate, optimisationData);
                    OutputDiagnostics(initialDownhillSimplexEstimate, error, "Simulated Annealing Global Optimisation", fErrors);
                }
            }
            else
            {
                Array.Copy(InitialEstimate, initialDownhillSimplexEstimate, dimension);
            }

            // Step 2: Run Downhill-Simplex.
            double[] bestEstimate;
            if (!TryRunDownhillSimplex(calculateError, optimisationParameters.Downhill_Simplex_Parameters, optimisationData, initialDownhillSimplexEstimate, out bestEstimate))
            {
                fErrors.Add(ErrorLevel.Error, "Error in Downhill Simplex Local Optimisation.");
                IsLocalMinimum = false;
            }
            else
            {
                // Final diagnostics for single run.
                ErrorAtLocalMinimum = GetMinimisationError(calculateError, bestEstimate, optimisationData);
                OutputDiagnostics(bestEstimate, ErrorAtLocalMinimum, "Downhill Simplex Local Optimisation", fErrors);
            }
            
            LocalMinimum = new double[dimension];
            Array.Copy(bestEstimate, LocalMinimum, dimension);

            fErrors.Add(ErrorLevel.Info,
                           string.Format(CultureInfo.InvariantCulture,
                                         "Single run optimisation complete. Local Minima {0}found.",
                                         IsLocalMinimum ? string.Empty : "not "));
        }

        /// <summary>
        /// Method to sort out runs.
        /// </summary>
        /// <remarks>
        /// Any run with no local optimal or NaN error is sent at the end of the list.
        /// </remarks>
        public int CompareTo(OptimisationRun other)
        {
            Debug.Assert(other != null);

            if (IsLocalMinimum == other.IsLocalMinimum && Math.Abs(ErrorAtLocalMinimum - other.ErrorAtLocalMinimum) < CalcUtils.SQRT_DOUBLE_PREC)
                return 0;

            if (!other.IsLocalMinimum || double.IsNaN(other.ErrorAtLocalMinimum))
                return -1;

            if (!IsLocalMinimum || double.IsNaN(ErrorAtLocalMinimum))
                return 1;
            
            return ErrorAtLocalMinimum.CompareTo(other.ErrorAtLocalMinimum);
        }

        /// <summary>
        /// Return error infos for this run.
        /// </summary>
        public IEnumerable<LogEntryDetails> GetErrors()
        {
            return fErrors;
        }

        /// <summary>
        /// Intermediate diagnostics output at different stages of the global optimisation.
        /// </summary>
        private void OutputDiagnostics(double[] estimate, double error, string description, ErrorList errorList)
        {
            var stringBuilder = new StringBuilder();

            stringBuilder.Append(string.Format(CultureInfo.InvariantCulture, "{0}: ", description));

            int lastIndex = estimate.Length - 1;
            for (int i = 0; i < lastIndex; ++i)
            {
                stringBuilder.Append(string.Format(CultureInfo.InvariantCulture, "Estimate[{0}] = {1:0.0000}, ", i, estimate[i]));
            }

            stringBuilder.Append(string.Format(CultureInfo.InvariantCulture,
                                               "Estimate[{0}] = {1:0.0000}. Error = {2}.", lastIndex,
                                               estimate[lastIndex], error));

            errorList.Add(ErrorLevel.Info, stringBuilder.ToString());
        }

        /// <summary>
        /// Returns the error to be minimised given an estimate.
        /// </summary>
        private double GetMinimisationError(FunctionDoubleArrayToDouble<IGlobalOptimisationData> calculateError, double[] estimate, IGlobalOptimisationData optimisationData)
        {
            double error;
            calculateError(estimate, optimisationData, out error);

            return error;
        }

        /// <summary>
        /// We run the Simulated Annealing Global Optimiser to get a good initial estimate for the Downhill Simplex local optimiser.
        /// </summary>
        private bool TryRunSimulatedAnnealing(FunctionDoubleArrayToDouble<IGlobalOptimisationData> calculateError, IGlobalOptimisationParameters optimisationParameters, 
                                              IGlobalOptimisationData optimisationData, double[] initialEstimate, out double[] optimisedEstimate)
        {
            var simulatedAnnealing =
                new GenericSimulatedAnnealingOptimiser<IGlobalOptimisationData>(optimisationParameters.Simulated_Annealing_Parameters, optimisationParameters.GetBounds());

            return simulatedAnnealing.TryOptimise(calculateError, optimisationData, initialEstimate, out optimisedEstimate);
        }

        /// <summary>
        /// We run the Downhill Simplex local optimiser.
        /// </summary>
        private bool TryRunDownhillSimplex(FunctionDoubleArrayToDouble<IGlobalOptimisationData> calculateError, DownhillSimplexParameters optimisationParameters,
                                           IGlobalOptimisationData optimisationData, double[] initialEstimate, out double[] optimisedEstimate)
        {
            var downhillSimplex = new GenericDownhillSimplexOptimiser<IGlobalOptimisationData>(optimisationParameters);

            return downhillSimplex.TryOptimise(calculateError, optimisationData, initialEstimate, out optimisedEstimate);
        }
    }

    /// <summary>
    /// Optimisation parameters for Simulated Annealing.
    /// </summary>
    [Serializable]
    public class SimulatedAnnealingParameters : NestedPresentableObject
    {
        private int fSimulatedAnnealingIterations = 10000;
        private double fSimulatedAnnealingCoolingRate = 0.995;

        /// <summary>
        /// Initialise an instance of the class.
        /// </summary>
        public SimulatedAnnealingParameters()
        {
            Delta                   = 0.01;
            Random_Seed             = 12345;
            Min_Acceptable_Energy   = 1e-8;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public SimulatedAnnealingParameters(SimulatedAnnealingParameters other)
        {
            Delta                   = other.Delta;
            Random_Seed             = other.Random_Seed;
            Min_Acceptable_Energy   = other.Min_Acceptable_Energy;
        }

        /// <summary>
        /// Parameter for simulated annealing.
        /// </summary>
        public double Delta { get; set; }

        /// <summary>
        /// Parameter for simulated annealing.
        /// </summary>
        public double Min_Acceptable_Energy { get; set; }

        /// <summary>
        /// Number of iterations in simulated annealing.
        /// </summary>
        public int Iterations
        {
            get
            {
                return fSimulatedAnnealingIterations;
            }
            set
            {
                if (0 < value)
                    fSimulatedAnnealingIterations = value;
                else
                    throw new AnalyticsException("Simulated_Annealing_Iterations must be strictly positive.");
            }
        }

        /// <summary>
        /// SA Cooling Rate.
        /// </summary>
        public double Simulated_Annealing_Cooling_Rate
        {
            get
            {
                return fSimulatedAnnealingCoolingRate;
            }
            set
            {
                if (0.0 < value && value < 1.0)
                    fSimulatedAnnealingCoolingRate = value;
                else
                    throw new AnalyticsException("Simulated_Annealing_Cooling_Rate must be in (0, 1).");
            }
        }

        /// <summary>
        /// Seed for random number generator.
        /// </summary>
        public int Random_Seed { get; set; }
    }

    /// <summary>
    /// Simulated Annealing (SA) optimisation.
    /// </summary>
    /// <typeparam name="T"> Type parameter corresponding to the class of the optimisation data.</typeparam>
    [Serializable]
    public class GenericSimulatedAnnealingOptimiser<T>
    {
        private readonly OptimisationBound[] fBounds;

        private readonly SimulatedAnnealingParameters fOptimisationParameters;

        private Random fRandom;

        /// <summary>
        /// Constructor for the SA optimiser.
        /// </summary>
        public GenericSimulatedAnnealingOptimiser(SimulatedAnnealingParameters optimisationParameters, IEnumerable<OptimisationBound> bounds)
        {
            fOptimisationParameters = optimisationParameters;
            fBounds                 = bounds.ToArray();
        }

        /// <summary>
        /// Optimise using SA.
        /// </summary>
        public bool TryOptimise(FunctionDoubleArrayToDouble<T> function, T optimisationData, double[] initialEstimate, out double[] bestEstimate)
        {
            return TryRunSimulateAnnealing(function, optimisationData, fOptimisationParameters.Iterations,
                                           fOptimisationParameters.Delta, fOptimisationParameters.Min_Acceptable_Energy, initialEstimate, out bestEstimate);
        }

        /// <summary>
        /// Run an instance of the method.
        /// </summary>
        private bool TryRunSimulateAnnealing(FunctionDoubleArrayToDouble<T> function, T parameters, int maxIterations, double delta, double minAcceptableEnergy,
                                             double[] initialState, out double[] bestState)
        {
            // Create random number generator seed.
            fRandom = fOptimisationParameters.Random_Seed == 0 ? new Random() : new Random(fOptimisationParameters.Random_Seed);

            int dimension = initialState.Length;
            var state = new double[dimension];
            bestState = new double[dimension];

            Array.Copy(initialState, bestState, dimension);
            Array.Copy(initialState, state, dimension);

            // Set up SA variables for temperature and cooling rate.
            double energy = Energy(state, function, parameters);
            double bestEnergy = energy;

            // Check if an already good initial estimate is available - roughly based on a 1% error for each instrument.
            if (bestEnergy < minAcceptableEnergy)
                return true;

            int iteration = 0;
            double currTemp = 10000000.0;
            while (iteration < maxIterations && currTemp > CalcUtils.SQRT_DOUBLE_PREC)
            {
                // Create adjacent state.
                double[] adjState = GetAdjacentState(state, delta);

                // Compute energy of adjacent state.
                double adjEnergy = Energy(adjState, function, parameters);

                // Check if adjacent state is new best.
                if (adjEnergy < bestEnergy)
                {
                    // New best state found.
                    bestState = adjState;
                    bestEnergy = adjEnergy;

                    // Check if a good initial estimate has been found - roughly based on a 2% error for each instrument.
                    if (bestEnergy < minAcceptableEnergy)
                        return true;
                }

                // If adjacent state better, accept state with varying probability.
                double p = fRandom.NextDouble(); // [0, 1.0)
                if (AcceptanceProb(energy, adjEnergy, currTemp) > p)
                {
                    state = adjState;
                    energy = adjEnergy;
                }

                // Decrease temperature and increase iteration counter.
                currTemp = currTemp * fOptimisationParameters.Simulated_Annealing_Cooling_Rate;
                ++iteration;
            }

            return true;
        }

        /// <summary>
        /// Compute an adjacent state based on a random relative and a small absolute change.
        /// </summary>
        private double[] GetAdjacentState(double[] currState, double delta)
        {
            int length = currState.Length;
            var adjacentState = new double[length];
            for (int i = 0; i < length; i++)
            {
                adjacentState[i] = (1.0 + (2.0 * fRandom.NextDouble() - 1.0) * delta) * currState[i] + (2.0 * fRandom.NextDouble() - 1.0) * 0.001;

                adjacentState[i] = Math.Max(fBounds[i].LowerBound, adjacentState[i]);
                adjacentState[i] = Math.Min(fBounds[i].UpperBound, adjacentState[i]);
            }

            return adjacentState;
        }

        /// <summary>
        /// Compute Energy based on error to minimise.
        /// </summary>
        private double Energy(double[] state, FunctionDoubleArrayToDouble<T> function, T parameters)
        {
            double energy;
            function(state, parameters, out energy);
            return energy;
        }

        /// <summary>
        /// Get the acceptance probability.
        /// </summary>
        /// <remarks>
        /// If the energy of the adjacent state is less than the energy of the current state, 
        /// the method returns 1.0, so the current state will always transition to the new, better adjacent state. 
        /// 
        /// But if the energy of the adjacent state is the same as or worse than the current state, the method 
        /// returns a value less than 1.0, which depends on the current temperature.
        /// </remarks>
        private double AcceptanceProb(double energy, double adjEnergy, double currTemp)
        {
            if (adjEnergy < energy)
                return 1.0;

            return Math.Exp((energy - adjEnergy) / currTemp);
        }
    }

    /// <summary>
    /// Generic class for a Downhill Simplex optimisation.
    /// </summary>
    /// <typeparam name="T"> Type parameter corresponding to the class of the optimisation data.</typeparam>
    [Serializable]
    public class GenericDownhillSimplexOptimiser<T>
    {
        private readonly DownhillSimplexParameters fOptimisationParameters;

        /// <summary>
        /// Constructor for the Downhill Simplex optimiser.
        /// </summary>
        public GenericDownhillSimplexOptimiser(DownhillSimplexParameters optimisationParameters)
        {
            fOptimisationParameters = optimisationParameters;
        }

        /// <summary>
        /// Optimise using Downhill Simplex.
        /// </summary>
        public bool TryOptimise(FunctionDoubleArrayToDouble<T> function, T optimisationData, double[] initialEstimate, out double[] bestEstimate)
        {
            // Create initial simplex
            double[,] simplex = CreateSimplex(initialEstimate, fOptimisationParameters.Downhill_Simplex_Scale);

            // Optimise function.
            int valuationCount;
            double minDistance;
            Minimizer<T>.MinimizeDownhillSimplex(function, optimisationData, simplex,
                                                 fOptimisationParameters.Downhill_Simplex_Max_Iterations,
                                                 fOptimisationParameters.Downhill_Simplex_Tolerance,
                                                 out bestEstimate, out minDistance, out valuationCount);

            return true;
        }

        /// <summary>
        /// Creates a simplex for the Downhill Simplex Optimisation algorithm given a starting point.
        /// </summary>
        private static double[,] CreateSimplex(double[] initialPoint, double scale)
        {
            int dimension = initialPoint.Length;
            int vertexLength = dimension + 1;
            var simplex = new double[dimension + 1, dimension];

            // Populate each vertex
            for (int vertexIndex = 0; vertexIndex < vertexLength; ++vertexIndex)
            {
                // Populate each dimension of the current vertex
                for (int dimensionIndex = 0; dimensionIndex < dimension; ++dimensionIndex)
                {
                    simplex[vertexIndex, dimensionIndex] = initialPoint[dimensionIndex];
                }

                // All vertices except one are offset from x by scale in one dimension
                if (vertexIndex < dimension)
                    simplex[vertexIndex, vertexIndex] += scale;
            }

            return simplex;
        }
    }
}
