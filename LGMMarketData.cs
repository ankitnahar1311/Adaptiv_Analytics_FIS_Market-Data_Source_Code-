using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Xml;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Declares whether holding {alpha, sigma} or {alpha, xi} constant.
    /// </summary>
    /// <remarks>
    /// Hull White (HW) and Linear Gauss Markov (LGM) are essentially the same model but
    /// parametrized differently. HW is parametrized by {alpha(t), sigma(t)} and LGM {B(t), Zeta(t)},
    /// where Zeta(t) = \int_0^t{xi(t)^2} dt, xi(t) = Exp(\int_0^t alpha(t)dt) * sigma(t), B(t) is a function of alpha(t).
    /// To optimize for constant alpha, one can either hold xi or sigma constant.
    /// This effectively either assumes the rate of growth of Zeta(t), the total variance, is
    /// constant through time (constant Xi) or exponentially decaying through time (constant sigma).
    /// If Alpha_Calibration_Method == Optimize_Choices, then the most optimal between constant xi or constant sigma
    /// will be used.
    /// </remarks>
    public enum ConstantHullWhiteParametersCalibrationType
    {
        Constant_Sigma, Constant_Xi, Optimize_Choices
    }

    /// <summary>
    /// Data for Linear Gauss Markov bootstrapping.
    /// </summary>
    [DisplayName("Linear Gauss Markov Model Prices")]
    [Serializable]
    public class LinearGaussMarkovModelPrices : LinearGaussMarkovModelPricesBase<CalibrationInstrumentDefinition2>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="LinearGaussMarkovModelPrices" /> class.   
        /// Parameterless constructor, this is required to support creation from within the MDM.
        /// </summary>
        public LinearGaussMarkovModelPrices()
        {
            Instruments = new DisplayableList<CalibrationInstrumentDefinition2>();

            // A default set of instruments: co-terminal swaptions with maturity at 10y (for a 10y Bermudan swaption)
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 1.0, 9.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 2.0, 8.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 3.0, 7.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 4.0, 6.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 5.0, 5.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 6.0, 4.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 7.0, 3.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 8.0, 2.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
            Instruments.Add(new CalibrationInstrumentDefinition2(CalibrationInstrumentType2.Swaption, 9.0, 1.0, 0.5, 0.5, 1.0, 0.0, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty));
        }

        /// <summary>
        /// Produce a new copy of self.
        /// </summary>
        public override MarketPrice Clone()
        {
            var rv = new LinearGaussMarkovModelPrices();
            CopyTo(rv);
            return rv;
        }
    }

    /// <summary>
    /// Base class for Linear Gauss Markov bootstrapping market data.
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> : MarketPrice
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinition2, new()
    {
        private double fAlpha = LGMImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition>.DefaultAlpha;

        /// <summary>
        /// Parameterless constructor
        /// </summary>
        protected LinearGaussMarkovModelPricesBase()
        {
            // default overrides for cap and swaption volatilities
            Cap_Volatility      = string.Empty; // override specification for the volatility
            Swaption_Volatility = string.Empty; // override specification for the volatility
        }

        /// <summary>
        /// The discount rate ID. Defaults to the market price ID if not specified.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate { get; set; }

        /// <summary>
        /// The forecast rate ID. Defaults to the market price ID if not specified.
        /// </summary>
        [NonMandatory]
        public string Forecast_Rate { get; set; }

        /// <summary>The instruments whose values the LGM parameters will be calculated to match.</summary>
        public DisplayableList<TCalibrationInstrumentDefinition> Instruments
        {
            get;
            set;
        }

        /// <summary>Time independent mean-reversion rate.</summary>
        public double Alpha
        {
            get
            {
                return fAlpha;
            }

            set
            {
                if (value >= 0.0)
                    fAlpha = value;
                else
                    throw new AnalyticsException(string.Format("Mean Reversion Speed Alpha {0} cannot be negative.", value));
            }
        }

        /// <summary>Get and set Cap Volatility override.</summary>
        [NonMandatory]
        public string Cap_Volatility
        {
            get;
            set;
        }

        /// <summary>Get and set Swaption Volatility override.</summary>
        [NonMandatory]
        public string Swaption_Volatility
        {
            get;
            set;
        }

        /// <summary>
        /// Copy self to the given MarketPrices instance, which is expected to be of type <see cref="LinearGaussMarkovModelPricesBase"/>.
        /// </summary>
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var otherMarketDataObject = other as LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition>;

            if (otherMarketDataObject == null)
                return;

            // Shallow copy the pricePairs - a deep copy is not required and uses too much memory in large cases since
            // the list of N elements gets copied N times per thread (a feature of the bootstrapping framework as it stands).
            // If the price pairs need to be edited then a deep copy may be required and the framework may need to be changed.
            otherMarketDataObject.Instruments = Instruments;

            otherMarketDataObject.Discount_Rate = Discount_Rate;
            otherMarketDataObject.Forecast_Rate = Forecast_Rate;
            otherMarketDataObject.Alpha = Alpha;
            otherMarketDataObject.Cap_Volatility = Cap_Volatility;
            otherMarketDataObject.Swaption_Volatility = Swaption_Volatility;
        }

        /// <summary>
        /// Return the discount rate ID. Defaults to the market price ID if no Discount_Rate specified.
        /// </summary>
        public string GetDiscountRate()
        {
            return string.IsNullOrEmpty(Discount_Rate) ? ID.ID : Discount_Rate;
        }

        /// <summary>
        /// Return the forecast rate ID. Defaults to the market price ID if no Forecast_Rate specified.
        /// </summary>
        public string GetForecastRate()
        {
            return string.IsNullOrEmpty(Forecast_Rate) ? ID.ID : Forecast_Rate;
        }
    }

    /// <summary>
    /// Calibrate the LGM model to a set of swaptions or caplets using a specified mean reversion speed (Alpha).
    /// Builds a variance (Zeta) curve.
    /// </summary>
    [Serializable]
    public class LinearGaussMarkovKnownAlphaBootstrapper : Bootstrapper, IRebootstrapper
    {
        [NonSerialized]
        protected LGMImpliedVolatilityCalibrator fCalibrator = null;

        private DoubleNull fZetaInitialUpperBracket;
        private double fZetaTolerance;

        /// <summary>
        /// Initializes a new instance of the <see cref="LinearGaussMarkovKnownAlphaBootstrapper" /> class.
        /// </summary>
        public LinearGaussMarkovKnownAlphaBootstrapper()
        {
            Zeta_Root_Finding_Tolerance = CalcUtils.TINY;
        }

        /// <summary>
        /// Indicates the type of input MarketPrices-derived class that this bootstrapper can support.
        /// </summary>
        public override Type MarketDataType
        {
            get
            {
                return typeof(LinearGaussMarkovModelPrices);
            }
        }

        /// <summary>
        /// Indicate the type of PriceFactor class that this Bootstrapper is capable of calculating.
        /// </summary>
        public override Type PriceFactorType
        {
            get
            {
                return typeof(LinearGaussMarkovFactor);
            }
        }

        /// <summary>
        /// Gets or sets the initial upper bracket on root searches for zeta.
        /// </summary>
        public DoubleNull Zeta_Initial_Upper_Bracket
        {
            get
            {
                return fZetaInitialUpperBracket;
            }
            set
            {
                if (value.Exists && value.Value <= 0.0)
                    throw new AnalyticsException("The initial upper bracket for zeta must be positive.");

                fZetaInitialUpperBracket = value;
            }
        }

        /// <summary>
        /// Gets or sets the tolerance for root searches for zeta.
        /// </summary>
        public double Zeta_Root_Finding_Tolerance
        {
            get
            {
                return fZetaTolerance;
            }
            set
            {
                if (value < 0.0)
                    throw new AnalyticsException("The root finding tolerance for zeta must not be negative.");

                fZetaTolerance = value;
            }
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // We register the price factors needed by the LGMImpliedVolatilityCalibrator.
            var md = (LinearGaussMarkovModelPrices)marketPrice;
            LGMImpliedVolatilityCalibrator.RegisterDependent(priceFactorList, md);
        }

        /// <summary>
        /// Scalar calculation at t=0.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var lgmf           = (LinearGaussMarkovFactor)targetPriceFactor;
            var  results       = new Dictionary<string, object>();
            bool rv            = Calculate(marketPrice, priceFactors, bootstrappingData, 0.0, results, errors);
            if (rv && results.Count == 1)
            {
                var md    = (LinearGaussMarkovModelPrices)marketPrice;
                var zetas = (VectorCurveGeneral)results["Zeta"];
                lgmf.Zeta.Assign(zetas.DoubleSlice(0));
                lgmf.B.Clear();
                lgmf.Alpha = md.Alpha;
            }

            return rv;
        }

        /// <summary>
        /// Vector calculation at t greater than or equal to 0.
        /// </summary>
        public bool Calculate(MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, double t, Dictionary<string, object> results, ErrorList errors)
        {
            LinearGaussMarkovModelPrices md = marketPrice as LinearGaussMarkovModelPrices;

            if (md == null)
                return false;

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                fCalibrator = new LGMImpliedVolatilityCalibrator(md);
                fCalibrator.Initialize(priceFactors, errors, cache);

                var zetas = new VectorCurveGeneral(priceFactors.NumScenarios, VectorType.Double);
                var alpha = cache.Get(Math.Max(CalcUtils.MinReversionRate, md.Alpha));

                if (!fCalibrator.Calculate(alpha, zetas, t, errors, Zeta_Initial_Upper_Bracket, Zeta_Root_Finding_Tolerance))
                    throw new CalibrationException(string.Format(CultureInfo.InvariantCulture, "Bootstrapping of LinearGaussMarkovFactor.{0} failed.", md.ID.ID));

                // Currently LGMImpliedVolatilityCalibrator can calibrate (per scenario) alpha along with Zeta,
                // but this rebootstrapper assumes constant, user-defined alpha, and therefore we only
                // records Zeta as the result.
                results.Add("Zeta", zetas);
                fCalibrator = null;
            }

            return true;
        }
    }

    /// <summary>
    /// Core calibrator for LGM model parameter.
    /// </summary>
    /// <remarks>
    /// Linear Gauss Markov (LGM) and Hull White (HW) are essentially the same model but
    /// parametrized differently. HW is parametrized by {alpha(t), sigma(t)} and LGM {B(t), Zeta(t)},
    /// where Zeta(t) = \int_0^t{xi(t)^2} dt, xi(t) = Exp(\int_0^t alpha(t)dt) * sigma(t), B(t) is a function of alpha(t).
    /// </remarks>
    [Serializable]
    public class LGMImpliedVolatilityCalibrator : LGMImpliedVolatilityCalibratorBase<CalibrationInstrumentDefinition2>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="LGMImpliedVolatilityCalibrator" /> class.
        /// </summary>
        /// <remarks>
        /// This constructor is suitable for assuming value of mean reversion (alpha) rate is user-defined, and term structure of Zeta
        /// is calibrated conditional on alpha.
        /// </remarks>
        public LGMImpliedVolatilityCalibrator(LinearGaussMarkovModelPrices marketData) : base(marketData)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="LGMImpliedVolatilityCalibrator" /> class.
        /// </summary>
        /// <param name="marketData">A LGM MarketPrices.</param>
        /// <param name="conditionOnAlpha">True for calibrating condition on user defined reversion speed; false for calibrating alpha explicitly.</param>
        /// <param name="alphaCalibrationMethod">Alpha calibration method; only useful if conditionOnAlpha is false.</param>
        public LGMImpliedVolatilityCalibrator(LinearGaussMarkovModelPrices marketData, bool conditionOnAlpha, 
            ConstantHullWhiteParametersCalibrationType alphaCalibrationMethod)
            : base(marketData, conditionOnAlpha, alphaCalibrationMethod)
        {
        }
    }

    /// <summary>
    /// Base class for the calibrator for LGM model parameter.
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class LGMImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinition2, new()
    {
        public const double DefaultAlpha = 0.01;

        /// <summary>
        /// Maximum number of iterations that the root finder for zeta can use. Client examples need about 25 bisections, so 100 is expected to
        /// give more than enough: for bisection it means reducing the initial bracket width by a factor of 10^30 to find the solution.
        /// </summary>
        private const int MaxIterations = 100;

        // Use as a default value either for "sigma" or "xi". They are of the same order of magnitude.
        private const double                               DefaultVolParameter     = 0.01;

        [NonSerialized] private readonly bool fConditionOnAlpha;
        [NonSerialized] private readonly LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> fMarketData;
        [NonSerialized] private readonly List<TCalibrationInstrumentDefinition> fInstrumentDefinitions;
        [NonSerialized] private readonly ConstantHullWhiteParametersCalibrationType fAlphaCalibrationMethod;
        [NonSerialized] private readonly List<CalibrationInstrumentBase> fInstruments;

        [NonSerialized] private PriceFactorList fPriceFactors;
        [NonSerialized] private IInterestRate fForecastRate;
        [NonSerialized] private IInterestRate fDiscountRate;
        [NonSerialized] private IInterestRateVol fInterestRateVol;
        [NonSerialized] private IInterestYieldVol fInterestYieldVol;

        /// <summary>
        /// Initializes a new instance of the <see cref="LGMImpliedVolatilityCalibratorBase" /> class. 
        /// </summary>
        protected LGMImpliedVolatilityCalibratorBase(LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> marketData)
            : this(marketData, true, ConstantHullWhiteParametersCalibrationType.Constant_Sigma)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="LGMImpliedVolatilityCalibratorBase" /> class.
        /// </summary>
        protected LGMImpliedVolatilityCalibratorBase(LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> marketData, bool conditionOnAlpha, 
            ConstantHullWhiteParametersCalibrationType alphaCalibrationMethod)
        {
            fMarketData             = marketData;
            fInstruments            = new List<CalibrationInstrumentBase>(fMarketData.Instruments.Count);
            fInstrumentDefinitions  = new List<TCalibrationInstrumentDefinition>(fMarketData.Instruments.Count);
            fConditionOnAlpha       = conditionOnAlpha;
            fAlphaCalibrationMethod = alphaCalibrationMethod;
        }

        /// <summary>
        /// The list of instruments used for calibrations.
        /// </summary>
        public List<CalibrationInstrumentBase> Instruments
        {
            get
            {
                return fInstruments;
            }
        }

        /// <summary>
        /// Register the <see cref="PriceFactor"/>'s needed for this calibrator.
        /// </summary>
        public static void RegisterDependent(PriceFactorList priceFactorList, LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> marketPrice)
        {
            // Register the discount rate
            priceFactorList.Register<DiscountRate>(marketPrice.GetDiscountRate());

            // Register the forecast rate
            IInterestRate forecastRate = priceFactorList.RegisterInterface<IInterestRate>(marketPrice.GetForecastRate());
            
            string forecastCurrency = forecastRate.GetCurrency();

            // Register the FX Rate of the interest rates.
            priceFactorList.RegisterInterface<IFxRate>(forecastCurrency);

            foreach (TCalibrationInstrumentDefinition instrumentDefinition in marketPrice.Instruments)
            {
                if (instrumentDefinition.Weight <= 0.0 || instrumentDefinition.Market_Volatility > 0.0)
                    continue;

                if (instrumentDefinition.Instrument_Type == CalibrationInstrumentType2.Caplet)
                    InterestVol.Register<IInterestRateVol>(priceFactorList, marketPrice.Cap_Volatility, forecastCurrency);
                else
                    InterestVol.Register<IInterestYieldVol>(priceFactorList, marketPrice.Swaption_Volatility, forecastCurrency);
            }
        }

        /// <summary>
        /// Build the calibrator instruments and update the price factors for the instruments.
        /// </summary>
        public void Initialize(PriceFactorList priceFactors, ErrorList errors, VectorScopedCache.Scope cache)
        {
            DoInitialize(priceFactors, errors, cache);
        }

        /// <summary>
        /// Vector calculation at t greater than or equal 0.
        /// </summary>
        /// <param name="numScenarios">The number of scenarios.</param>
        /// <param name="alpha">The calibrated alpha; can be null.</param>
        /// <param name="zetas">The calibrated zeta.</param>
        /// <param name="t">The simulation time t.</param>
        /// <param name="errorList">Given error list recording errors and diagnostic info.</param>
        /// <returns>Boolean indicating success.</returns>
        /// <remarks>
        /// Alpha and errorlist can be null; in that case calculation results won't be affected; just respective info not recorded.
        /// </remarks>
        public bool Calculate(Vector alpha, VectorCurveGeneral zetas, double t, ErrorList errorList, DoubleNull initialUpperBracket, double zetaTolerance)
        {
            if (zetas == null)
                return false;

            zetas.Clear();
            zetas.AppendZeroVector(0.0);

            if (Instruments.Count == 0)
            {
                RecordDiagnostics(ErrorLevel.Error, errorList, string.Format(CultureInfo.InvariantCulture, "Number of calibration instruments for {0} cannot be zero.", fMarketData.ID.ID));
                return false;
            }

            CalculateAlphaZetaParameters(alpha, zetas, t, errorList, initialUpperBracket, zetaTolerance);
            return true;
        }

        /// <summary>
        /// Update required price factors for calibration instruments.
        /// </summary>
        public void UpdatePriceFactors(PriceFactorList priceFactors)
        {
            fPriceFactors = priceFactors;

            // Get price factors
            fForecastRate     = fPriceFactors.GetInterface<IInterestRate>(fMarketData.GetForecastRate());
            fInterestRateVol  = null;
            fInterestYieldVol = null;

            fDiscountRate = string.IsNullOrEmpty(fMarketData.Discount_Rate) ? fForecastRate : fPriceFactors.GetInterface<IInterestRate>(new FactorID(fMarketData.Discount_Rate));
            
            for (int i = 0; i < fInstrumentDefinitions.Count; ++i)
            {
                TCalibrationInstrumentDefinition definition = fInstrumentDefinitions[i];
                CalibrationInstrumentBase instrument = fInstruments[i];

                if (definition.Market_Volatility <= 0.0)
                {
                    instrument.Market_Value.Assign(definition.Market_Volatility);
                    if (instrument is CalibrationCaplet)
                    {
                        if (fInterestRateVol == null)
                            fInterestRateVol = InterestVolBase.Get<IInterestRateVol>(fPriceFactors, fMarketData.Cap_Volatility, fForecastRate.GetCurrency());
                    }
                    else
                    {
                        if (fInterestYieldVol == null)
                            fInterestYieldVol = InterestVolBase.Get<IInterestYieldVol>(fPriceFactors, fMarketData.Swaption_Volatility, fForecastRate.GetCurrency());
                    }
                }
            }
        }

        /// <summary>
        /// Try and create a calibration instrument.
        /// </summary>
        protected virtual bool TryCreateInstrument(TCalibrationInstrumentDefinition instrumentDefinition, ErrorList errors, VectorScopedCache.Scope cache, 
            out CalibrationInstrumentBase instrument)
        {
            if (instrumentDefinition.Instrument_Type == CalibrationInstrumentType2.Swaption)
            {
                var volatility = cache.GetClear();
                instrument = new CalibrationSwaption(instrumentDefinition.Start, instrumentDefinition.Tenor,
                    instrumentDefinition.Fixed_Frequency, instrumentDefinition.Floating_Frequency, volatility,
                    instrumentDefinition.Market_Volatility_Type, instrumentDefinition.Day_Count,
                    instrumentDefinition.Index_Offset, instrumentDefinition.Holiday_Calendar, cache);
                return true;
            }

            if (instrumentDefinition.Instrument_Type == CalibrationInstrumentType2.Caplet)
            {
                var volatility = cache.GetClear();
                instrument = new CalibrationCaplet(instrumentDefinition.Start, instrumentDefinition.Tenor, 0.0,
                    instrumentDefinition.Floating_Frequency, volatility, instrumentDefinition.Market_Volatility_Type, 1.0,
                    instrumentDefinition.Day_Count, instrumentDefinition.Index_Offset, instrumentDefinition.Holiday_Calendar, cache);
                return true;
            }

            instrument = null;
            errors.Add(ErrorLevel.Error, "Unrecognized instrument type " + instrumentDefinition.Instrument_Type);
            return false;
        }

        /// <summary>
        /// Build the calibrator instruments and update the price factors for the instruments.
        /// </summary>
        protected virtual void DoInitialize(PriceFactorList priceFactors, ErrorList errors, VectorScopedCache.Scope cache)
        {
            BuildInstruments(errors, cache);
            UpdatePriceFactors(priceFactors);
        }

        /// <summary>
        /// Records diagnostic message in error list. If error list is null and if error level is error, then throw an error. 
        /// </summary>
        private static void RecordDiagnostics(ErrorLevel errorLevel, ErrorList errorList, string msg)
        {
            if (errorList == null)
            {
                if (errorLevel == ErrorLevel.Error)
                    throw new AnalyticsException(msg);
            }
            else
            {
                errorList.Add(errorLevel, msg);
            }
        }

        /// <summary>
        /// Calculate weighted distance between ModelValues and MarketValues of all calibration instruments, assuming constant model parameter Xi.
        /// </summary>
        /// <param name="xi">The assumed constant xi.</param>
        /// <param name="distance">The distance measure between market implied and model implied values.</param>
        /// <param name="alpha">Short rate mean reversion speed.</param>
        /// <param name="parameters">Instrument list cast to type object.</param>
        /// <param name="curveDistance">The calculated distance between ModelValues and MarketValues.</param>
        /// <returns>Bool indicating success.</returns>
        private bool DistanceConstantXi(double[] modelParameters, List<CalibrationInstrumentBase> instruments, out double distance)
        {
            double xi    = modelParameters[0];
            double alpha = modelParameters[1];
            distance     = 0.0;

            if (xi < 0.0 || alpha < 0.0)
                return false;

            if (instruments == null)
                return false;

            foreach (CalibrationInstrumentBase instrument in instruments)
            {
                Debug.Assert(instrument.ScenarioIndex.HasValue);

                var marketValue = instrument.GetMarketValueAtScenario();
                if (CalcUtils.IsTiny(marketValue))
                    continue;

                // Variance zeta = xi * xi * expiry, since we assumed that xi is constant.
                double zeta = xi * xi * instrument.Expiry;
                using (var cache = Vector.Cache(fDiscountRate.GetParent().NumScenarios))
                {
                    var zetaVec = cache.Get(zeta);
                    var alphaVec = cache.Get(alpha);
                    instrument.LGMCalculateModelValue(zetaVec, alphaVec);
                }

                double error = marketValue - instrument.GetModelValueAtScenario();
                distance += instrument.Weight * error * error;
            }

            return true;
        }

        /// <summary>
        /// Calculate distance between ModelValues and MarketValues, assuming constant parameter sigma.
        /// </summary>
        /// <param name="sigma">The assumed constant modified volatility.</param>
        /// <param name="distance">The distance measure between market implied and model implied values.</param>
        /// <param name="alpha">Short rate mean reversion speed.</param>
        /// <param name="parameters">Instrument list cast to type object.</param>
        /// <param name="curveDistance">Distance between ModelValues and MarketValues.</param>
        /// <returns>Bool indicating success.</returns>
        private bool DistanceConstantSigma(double[] modelParameters, List<CalibrationInstrumentBase> instruments, out double distance)
        {
            double sigma = modelParameters[0];
            double alpha = modelParameters[1];
            distance     = 0.0;

            if (sigma < 0.0 || alpha < 0.0)
                return false;

            if (instruments == null)
                return false;

            foreach (CalibrationInstrumentBase instrument in instruments)
            {
                Debug.Assert(instrument.ScenarioIndex.HasValue);

                var marketValue = instrument.GetMarketValueAtScenario();
                if (CalcUtils.IsTiny(marketValue))
                    continue;

                // For constant {Alpha, Sigma}, LGM parameter Zeta = Sigma^2 * (Exp(2 * Alpha * t) - 1) / (2 * Alpha) for a given horizon time t.
                using (var cache = Vector.Cache(fDiscountRate.GetParent().NumScenarios))
                {
                    var sigmaVec = cache.Get(sigma);
                    var alphaVec = cache.Get(alpha);
                    instrument.CalculateModelValue(sigmaVec, alphaVec);
                }

                double error = marketValue - instrument.GetModelValueAtScenario();
                distance += instrument.Weight * error * error;
            }

            return true;
        }

        /// <summary>
        /// Build list of instruments from instrument definitions.
        /// </summary>
        private void BuildInstruments(ErrorList errors, VectorScopedCache.Scope cache)
        {
            var errorList = new ErrorList();
            foreach (TCalibrationInstrumentDefinition instrument in fMarketData.Instruments)
            {
                instrument.Validate(errorList);

                if (errorList.Count != 0)
                    throw new CalibrationException(errorList.ToString());
            }

            // Sort instruments by expiry
            List<TCalibrationInstrumentDefinition> instrumentDefinitions = fMarketData.Instruments.OrderBy(x => (double)(x.Start)).ToList();

            foreach (TCalibrationInstrumentDefinition instrumentDefinition in instrumentDefinitions)
            {
                // By definition of "Weight" zero weights indicate ignored calibration instruments.
                if (instrumentDefinition.Weight <= 0.0)
                {
                    errors.Add(ErrorLevel.Warning, instrumentDefinition.Instrument_Type + " calibration instrument has weight of zero. It will be ignored.");
                    continue;
                }

                // Create instrument and prepare it for calibration
                CalibrationInstrumentBase instrument;
                if (!TryCreateInstrument(instrumentDefinition, errors, cache, out instrument))
                {
                    errors.Add(ErrorLevel.Warning, "Failed to create a " + instrumentDefinition.Instrument_Type + " calibration instrument. It will be ignored.");
                    continue;
                }

                // Keep track of the definition so that CalculateMarketValues can tell whether instrument.Market_Value 
                // should come from definition.Market_Volatility or from a price factor.
                fInstrumentDefinitions.Add(instrumentDefinition);
                Instruments.Add(instrument);
                instrument.Weight = instrumentDefinition.Weight;
            }
        }

        /// <summary>
        /// Optimize mean reversion speed alpha and volatility parameter that minimize the distance between model/market values based on desired alpha calibration method.
        /// </summary>
        /// <param name="calibratedAlpha">The calibrated alpha.</param>
        /// <param name="calibratedVolParameter">Either the calibrated constant sigma or constant xi, depending on fAlphaCalibrationMethod.</param>
        /// <param name="errorList">The given errorList for recording diagnostics; can be null.</param>
        /// <returns>A boolean indicating success.</returns>
        private bool FitConstantModelParameters(out double calibratedAlpha, out double calibratedVolParameter, int scenarioIndex, ErrorList errorList)
        {
            // Step (1): Create initial guesses for alpha and vol.
            double guessVol    = 0.0; // "vol" is a generic placeholder for either "xi" or "sigma", depending on fAlphaCalibrationMethod
            double totalWeight = 0.0;

            foreach (CalibrationInstrumentBase instrument in Instruments)
            {
                Debug.Assert(scenarioIndex < instrument.Market_Implied_Volatility.Count);

                var marketImpliedVol = instrument.Market_Implied_Volatility[scenarioIndex];

                // We want an initial guess of vol. Note that, say, for one caplet matching market/model values:
                // [2*N(0.5 * market_stdev) - 1] * (DF(0, t_0) - DF(t_1)) = [2* N(0.5 * model_stdev)] * (DF(0, t_0)), where t_0 /t_1 are Libor rate start/end times.
                // Approximate DF(0, t) = Exp(-r * t) where r = ATM_Strike, linearize Exp(x) ~= 1 + x, and N(x) ~= x,
                // Then we find market_vol ~= model_vol * ATM_Strike, where market_vol here is instrument.Market_Value.
                // Another way to look at it is that "Market_Value" has units of 1 / Sqrt(Time), but model vols have units of 1 / (Time)^(3/4),
                // with the only intrinsic time scale being ATM_Strike, which has unit of 1 / Time.
                totalWeight += instrument.Weight;
                guessVol += instrument.Market_Implied_Volatility_Type == ProbabilityDistribution.Lognormal
                    ? marketImpliedVol * instrument.Atm_Strike[scenarioIndex] * instrument.Weight
                    : marketImpliedVol * instrument.Weight;
            }

            guessVol /= totalWeight; 

            double guessAlpha;
            if (fConditionOnAlpha)
                guessAlpha = fMarketData.Alpha; // In this case, alpha will be fixed at this value. It is the actual value of "xi" or "sigma" that we are optimizing for.
            else
                guessAlpha = fMarketData.Alpha >= CalcUtils.MinReversionRate ? fMarketData.Alpha : DefaultAlpha;

            // Step (2): Create Simplex for {vol, alpha} space. The Simplex is a triangle in {vol, alpha} space that is roughly centered around (guessVol, guessAlpha)
            double[,] simplex    = new double[3, 2];

            simplex[0, 0] = 2.0 * guessVol;                                                                                          // First vertex 
            simplex[0, 1] = fConditionOnAlpha ? guessAlpha : Math.Max(guessAlpha + guessVol, CalcUtils.MinReversionRate);
            simplex[1, 0] = 0.5 * guessVol;                                                                                          // Second vertex 
            simplex[1, 1] = fConditionOnAlpha ? guessAlpha : Math.Max(0.5 * guessAlpha - 0.25 * guessVol, CalcUtils.MinReversionRate);
            simplex[2, 0] = 0.5 * guessVol;                                                                                          // Third vertex
            simplex[2, 1] = fConditionOnAlpha ? guessAlpha : Math.Max(0.5 * guessAlpha + 0.25 * guessVol, CalcUtils.MinReversionRate);

            // Step (3): Optimize {vol, alpha} with respect to given distance measure.
            const int    MaxIterations  = 5000;
            const double Tolerance      = 1.0E-6;
            int          valuationCount;
            double       minDistance;
            bool         successful;
            bool         isConstantSigmaOptimal = false;
            double[]     calibratedParameters;

            if (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Constant_Sigma)
            {
                successful = Minimizer<List<CalibrationInstrumentBase>>.MinimizeDownhillSimplex(DistanceConstantSigma, Instruments, simplex, MaxIterations, Tolerance, out calibratedParameters, out minDistance, out valuationCount);
            }
            else if (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Constant_Xi)
            {
                successful = Minimizer<List<CalibrationInstrumentBase>>.MinimizeDownhillSimplex(DistanceConstantXi, Instruments, simplex, MaxIterations, Tolerance, out calibratedParameters, out minDistance, out valuationCount);
            }
            else if (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Optimize_Choices)
            {
                int       constantSigmaValuationCount;
                int       constantXiValuationCount;
                double    minDistanceSigma;
                double    minDistanceXi;
                double[]  calibratedParametersSigma;
                double[]  calibratedParametersXi;
                double[,] simplexSigma           = (double[,])simplex.Clone();
                double[,] simplexXi              = (double[,])simplex.Clone();

                var successfulSigma = Minimizer<List<CalibrationInstrumentBase>>.MinimizeDownhillSimplex(DistanceConstantSigma, Instruments, simplexSigma, MaxIterations, Tolerance, out calibratedParametersSigma, out minDistanceSigma, out constantSigmaValuationCount);
                var successfulXi    = Minimizer<List<CalibrationInstrumentBase>>.MinimizeDownhillSimplex(DistanceConstantXi, Instruments, simplexXi, MaxIterations, Tolerance, out calibratedParametersXi, out minDistanceXi, out constantXiValuationCount);

                successful             = successfulSigma && successfulXi;
                isConstantSigmaOptimal = minDistanceSigma <= minDistanceXi;
                minDistance            = isConstantSigmaOptimal ? minDistanceSigma : minDistanceXi;
                calibratedParameters   = isConstantSigmaOptimal ? calibratedParametersSigma : calibratedParametersXi;
                valuationCount         = constantSigmaValuationCount + constantXiValuationCount;
            }
            else
            {
                throw new AnalyticsException("Unrecognized Alpha Calibration Method.");
            }

            calibratedVolParameter = successful ? calibratedParameters[0] : DefaultVolParameter;
            calibratedAlpha        = successful ? calibratedParameters[1] : DefaultAlpha;

            // Step (4): Record diagnostics.
            if (successful)
            {
                if (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Constant_Sigma || (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Optimize_Choices && isConstantSigmaOptimal == true))
                {
                    RecordDiagnostics(ErrorLevel.Info, errorList, string.Format(CultureInfo.InvariantCulture, "{0}: Calibrated mean reversion speed alpha: {1}, with associated constant sigma: {2}, sum of squared errors {3:0.00e00}, and iterations count {4}.", fMarketData.ID.ID, calibratedAlpha, calibratedVolParameter, minDistance, valuationCount));
                }
                else if (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Constant_Xi || (fAlphaCalibrationMethod == ConstantHullWhiteParametersCalibrationType.Optimize_Choices && isConstantSigmaOptimal == false))
                {
                    RecordDiagnostics(ErrorLevel.Info, errorList, string.Format(CultureInfo.InvariantCulture, "{0}: Calibrated mean reversion speed alpha: {1}, with associated constant xi: {2}, sum of squared errors {3:0.00e00}, and iterations count {4}.", fMarketData.ID.ID, calibratedAlpha, calibratedVolParameter, minDistance, valuationCount));
                }
            }
            else
            {
                if (valuationCount >= MaxIterations)
                    RecordDiagnostics(ErrorLevel.Warning, errorList, string.Format(CultureInfo.InvariantCulture, "{0}: Mean reversion speed calibration failed; maximum iterations reached: {1}. A default value of Alpha {2} will be used. Consider choosing a different initial value for Alpha.", fMarketData.ID.ID, MaxIterations, DefaultAlpha));
                else
                    RecordDiagnostics(ErrorLevel.Warning, errorList, string.Format(CultureInfo.InvariantCulture, "Calibration of mean reversion speed Alpha for {0} failed. A default value of Alpha {1} will be used.", fMarketData.ID.ID, DefaultAlpha));
            }

            return successful;
        }

        /// <summary>
        /// Bootstrap the total variance curve Zeta for all scenarios with a given mean reversion rate alpha.
        /// </summary>
        /// <param name="zetas">The bootstrapped LGM parameter Zeta.</param>
        /// <param name="alpha">The vector of given mean reversion rates.</param>
        /// <param name="errorList">A given error list.</param>
        private void BootstrapLGMZetaCurve(VectorCurveGeneral zetas, Vector alpha, ErrorList errorList, DoubleNull initialUpperBracket, double tolerance)
        {
            using (var cache = Vector.CacheLike(zetas))
            {
                var sumZetaWeight = cache.GetClear();
                var sumWeight = cache.GetClear();
                var lastAverageZeta = cache.GetClear();
                var lastAverageZetaSet = cache.GetClear();
                var weight = cache.Get();
                var averageZeta = cache.Get();

                for (int i = fInstruments.Count - 1; i >= 0; --i)
                {
                    var instrument = fInstruments[i];

                    var upperBracket = cache.Get();
                    var upperBracketSet = cache.Get();

                    if (initialUpperBracket.Exists)
                    {
                        upperBracket.Assign(initialUpperBracket.Value);
                        upperBracketSet.Assign(1.0);
                    }
                    else
                    {
                        upperBracketSet.Assign(lastAverageZetaSet);
                        upperBracketSet.AssignConditional(lastAverageZeta, upperBracketSet, 0.0);
                        upperBracket.AssignConditional(upperBracketSet, lastAverageZeta, double.NaN);
                    }

                    // Calculate value of zeta that gives the market volatility
                    var zeta = cache.GetClear();
                    var successScenarios = cache.Get();
                    var errorCount = errorList.Count;

                    instrument.SolveForZeta(zeta, null, alpha, upperBracket, upperBracketSet, tolerance, MaxIterations, successScenarios, errorList);

                    // Update sums for this expiry
                    weight.Assign(successScenarios * instrument.Weight);
                    sumZetaWeight.Add(weight * zeta);
                    sumWeight.Add(weight);

                    if (errorCount < errorList.Count)
                    {
                        // Log a general error summary.
                        RecordDiagnostics(ErrorLevel.Warning, errorList, string.Format(CultureInfo.InvariantCulture, "Bootstrapping of LinearGaussMarkovFactor.{0} failed to calculate variance for Expiry={1} Tenor={2} on some scenarios. The point will be ignored on those scenarios.", fMarketData.ID.ID, instrument.Expiry, instrument.Tenor));
                    }

                    if (i == 0 || fInstruments[i - 1].Expiry < instrument.Expiry)
                    {
                        // At least one point with the current expiry succeeded, so we should append a zeta value to the curve
                        if (sumWeight.Sum() > 0)
                            zetas.SetZeroVector(instrument.Expiry);

                        averageZeta.AssignConditional(sumWeight > 0, sumZetaWeight / sumWeight, 0.0);
                        lastAverageZeta.AssignConditional(sumWeight > 0, averageZeta, lastAverageZeta);
                        lastAverageZetaSet.AssignConditional(sumWeight > 0, 1.0, lastAverageZetaSet);
                        sumZetaWeight.Clear();
                        sumWeight.Clear();

                        var curveIndex = zetas.X.Locate(instrument.Expiry);
                        zetas.Y[curveIndex].Assign(averageZeta);
                    }
                }
            }
        }

        /// <summary>
        /// Calculate alpha and zeta at time t.
        /// </summary>
        private void CalculateAlphaZetaParameters(Vector alpha, VectorCurveGeneral zeta, double t, ErrorList errorList, DoubleNull initialUpperBracket, double zetaTolerance)
        {
            Debug.Assert(alpha != null);
            Debug.Assert(zeta.VectorSize == alpha.Count);

            PriceFactorList priceFactorsCopy;
            HullWhite1FactorModelParameters hullWhiteParameters;
            Dictionary<CalibrationInstrumentBase, InstrumentInformation> instrumentInfoCache;
            PrepareBootstrapping(t, out priceFactorsCopy, out hullWhiteParameters, out instrumentInfoCache);

            int numScenarios = alpha.Count;

            using (var cache = Vector.CacheLike(alpha))
            {
                // Step (1): Calculate market implied volatilities for current scenario, for all calibration instruments.
                PrepareForMarketValuation(priceFactorsCopy, cache, instrumentInfoCache, t);
                for (int i = 0; i < fInstrumentDefinitions.Count; i++)
                {
                    var instrument = fInstruments[i];
                    var instrumentInfo = instrumentInfoCache[instrument];

                    // Calculate market value.
                    var vout = cache.GetClear();
                    instrument.CalculateMarketValue(vout, fForecastRate, fDiscountRate, instrumentInfo.MarketImpliedVolatilityID, priceFactorsCopy, t);
                    instrument.Market_Value.Assign(vout);
                    instrument.MarketValueForDiagnostics = vout[0];

                    // Prepare instrument for model valuation.
                    instrument.PrepareForModelValuation(hullWhiteParameters, priceFactorsCopy);
                }

                // Step (2): Obtain mean reversion speed alpha.
                for (int scenarioIndex = 0; scenarioIndex < numScenarios; scenarioIndex++)
                {
                    for (int i = 0; i < fInstrumentDefinitions.Count; i++)
                        fInstruments[i].ScenarioIndex = scenarioIndex;

                    alpha[scenarioIndex] = CalculateAlphaParameter(scenarioIndex, errorList);
                }

                alpha.PostLoop();

                // Step (3): Condition on alpha obtained from step (2), bootstrap to calculate variance (zeta) for each instrument.
                BootstrapLGMZetaCurve(zeta, alpha, errorList, initialUpperBracket, zetaTolerance);
            }
        }

        /// <summary>
        /// Prepare before bootstrapping of model paramters.
        /// </summary>
        private void PrepareBootstrapping(double t, out PriceFactorList priceFactorsCopy, out HullWhite1FactorModelParameters hullWhiteParameters, 
            out Dictionary<CalibrationInstrumentBase, InstrumentInformation> instrumentInfoCache)
        {
            // Clone price factor list for valuation.
            priceFactorsCopy = new PriceFactorList(fPriceFactors, RiskFactorCopyOptions.CopyCorrelatedNormalsAndRiskFactors)
            {
                new DiscountRate { fID = fDiscountRate.GetID() },
                new DiscountRate { fID = fForecastRate.GetID() }
            };

            // Detach model from hull white 1-factor model parameters - preparing model would call PrepareBootstrapping and cause an infinite loop here.
            HullWhite1FactorModelParameters hullWhiteParametersToBootstrap;
            priceFactorsCopy.TryGet(fMarketData.ID.ID, out hullWhiteParametersToBootstrap);
            if (hullWhiteParametersToBootstrap != null)
                hullWhiteParametersToBootstrap.SetPriceModel(null);

            // When bootstrapping an LGM factor, there might not be a HullWhite1FactorModelParameters registered.
            priceFactorsCopy.TryGet(fForecastRate.GetID(), out hullWhiteParameters);
            if (hullWhiteParameters == null)
            {
                hullWhiteParameters = new HullWhite1FactorModelParameters { fID = fForecastRate.GetID() };
                hullWhiteParameters.fParent = priceFactorsCopy;
                priceFactorsCopy.Add(hullWhiteParameters);
            }

            var scenarioModel = new CalibrationHullWhite1FactorModelParameters { fID = fForecastRate.GetID() };
            scenarioModel.Prepare(priceFactorsCopy);
            scenarioModel.SetPriceFactor(hullWhiteParameters);
            hullWhiteParameters.SetPriceModel(scenarioModel);

            if (t > 0.0)
            {
                // Reattach all the new price models to the existing risk factors.
                priceFactorsCopy.AttachProcesses();

                // Prepare for calculation.
                priceFactorsCopy.Prepare();
            }

            // Create a cache for volatilities.
            instrumentInfoCache = new Dictionary<CalibrationInstrumentBase, InstrumentInformation>();
            for (int i = 0; i < fInstrumentDefinitions.Count; ++i)
            {
                var instrument = fInstruments[i];
                var definition = fInstrumentDefinitions[i];

                // Set to the correct volatility price factor.
                IInterestVol interestVol;
                if (instrument is CalibrationCaplet)
                    interestVol = fInterestRateVol;
                else if (instrument is CalibrationSwaptionBase)
                    interestVol = fInterestYieldVol;
                else
                    throw new AnalyticsException("Unrecognized Calibration Instrument Type.");
              
                var volID                   = interestVol == null ? string.Empty : interestVol.GetID().ToCode();
                var useInstrumentDefinition = definition.Market_Volatility > 0.0 && t <= CalcUtils.MinTime;
                var distributionType        = useInstrumentDefinition ? definition.Market_Volatility_Type : interestVol.GetDistributionType();

                // Cache market implied volatility for each instrument. For rebootstrapping time > 0.0, we no longer use user-defined Market_Volatility.
                instrumentInfoCache[instrument] = new InstrumentInformation(volID, distributionType, interestVol, useInstrumentDefinition);
            }
        }

        /// <summary>
        /// Calculate market values of each instrument.
        /// </summary>
        private void PrepareForMarketValuation(PriceFactorList priceFactors, VectorScopedCache.Scope cache, Dictionary<CalibrationInstrumentBase, InstrumentInformation> instrumentInfoCache, double t)
        {
            Debug.Assert(instrumentInfoCache.Count == fInstrumentDefinitions.Count);

            for (int i = 0; i < fInstrumentDefinitions.Count; ++i)
            {
                var instrument      = fInstruments[i];
                var definition      = fInstrumentDefinitions[i];
                var instrumentInfo  = instrumentInfoCache[instrument];

                // Prepare instrument for model valuation.
                instrument.PrepareForMarketValuation(fForecastRate, fDiscountRate, t, priceFactors, instrumentInfo.MarketImpliedVolatilityID, cache);

                // Populate market implied volatility given instrument AtmStrike which is scenario dependent.
                if (instrumentInfo.MarketImpliedVolatilityPopulated)
                {
                    instrument.Market_Implied_Volatility.Assign(definition.Market_Volatility);
                }
                else
                {
                    var strike = cache.Get();
                    instrument.GetStrike(strike);
                    var volatility = cache.Get();
                    CalibrationInstrumentBase.GetVolatility(volatility, instrumentInfo.InterestVol, instrument.Atm_Strike, strike, instrument.Expiry, instrument.Tenor, t);
                    instrument.Market_Implied_Volatility.Assign(volatility);
                }

                instrument.Market_Implied_Volatility_Type = instrumentInfo.MarketImpliedVolatilityType;
            }
        }

        /// <summary>
        /// Calculate alpha. If not condition on alpha, calibrate it assuming constant alpha and vol parameters. Otherwise, simply use the input alpha.
        /// </summary>
        private double CalculateAlphaParameter(int scenarioIndex, ErrorList errorList)
        {
            double calibratedAlpha;
            double calibratedVolParameter;
            if (!fConditionOnAlpha)
                FitConstantModelParameters(out calibratedAlpha, out calibratedVolParameter, scenarioIndex, errorList);
            else
                calibratedAlpha = fMarketData.Alpha;

            return calibratedAlpha;
        }

        /// <summary>
        /// Cache for instrument information.
        /// </summary>
        private struct InstrumentInformation
        {
            private readonly string fMarketImpliedVolatilityID;
            private readonly ProbabilityDistribution fMarketImpliedVolatilityType;
            private readonly bool fMarketImpliedVolatilityPopulated;
            private readonly IInterestVol fInterestVol;

            /// <summary>
            /// Initialise a new instance of the class.
            /// </summary>
            public InstrumentInformation(string volId, ProbabilityDistribution volType, IInterestVol interestVol, bool volPopulated)
            {
                fMarketImpliedVolatilityID          = volId;
                fMarketImpliedVolatilityType        = volType;
                fMarketImpliedVolatilityPopulated   = volPopulated;
                fInterestVol                        = interestVol;
            }

            /// <summary>
            /// Interest volatility ID.
            /// </summary>
            public string MarketImpliedVolatilityID
            {
                get { return fMarketImpliedVolatilityID; }
            }

            /// <summary>
            /// Volatility type.
            /// </summary>
            public ProbabilityDistribution MarketImpliedVolatilityType
            {
                get { return fMarketImpliedVolatilityType; }
            }

            /// <summary>
            /// Volatility price factor.
            /// </summary>
            public IInterestVol InterestVol
            {
                get { return fInterestVol; }
            }

            /// <summary>
            /// Return true if volatility populated.
            /// </summary>
            public bool MarketImpliedVolatilityPopulated
            {
                get { return fMarketImpliedVolatilityPopulated; }
            }
        }
    }
}