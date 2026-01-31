// <summary>
// Risk Neutral volatility term structure calibration of 1 factor Hull White Model via Linear Gauss Markov(LGM) parameter calibrations.
// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Specifies an interpolation/extrapolation combination.
    /// </summary>
    public enum InterpolationExtrapolationType
    {
        /// <summary>
        /// Linear interpolation with flat extrapolation.
        /// </summary>
        LinearInterFlatExtrap,

        /// <summary>
        /// Flat left interpolation with flat extrapolation.
        /// </summary>
        FlatLeftInterFlatExtrap,

        /// <summary>
        /// Flat right interpolation with flat extrapolation.
        /// </summary>
        FlatRightInterFlatExtrap
    }

    /// <summary>
    /// Static utility methods relating to interpolation/extrapolation types.
    /// </summary>
    public static class InterpolationExtrapolationTypeUtils
    {
        /// <summary>
        /// Return the interpolation/extrapolation type corresponding to the supplied curve GetValue method.
        /// </summary>
        /// <remarks>
        /// The GetValue method could be something other than linear, flat left or flat right, in which case we default to linear.
        /// </remarks>
        public static InterpolationExtrapolationType GetInterpolationExtrapolationType(ICurveGetValue getValueMethod)
        {
            if (getValueMethod != null)
            {
                var getValueType = getValueMethod.GetType();

                if (getValueType == typeof(LinearInterFlatExtrapCurveGetValue))
                    return InterpolationExtrapolationType.LinearInterFlatExtrap;

                if (getValueType == typeof(FlatLeftInterFlatExtrapCurveGetValue))
                    return InterpolationExtrapolationType.FlatLeftInterFlatExtrap;

                if (getValueType == typeof(FlatRightInterFlatExtrapCurveGetValue))
                    return InterpolationExtrapolationType.FlatRightInterFlatExtrap;
            }

            return InterpolationExtrapolationType.FlatLeftInterFlatExtrap;
        }
    }

    /// <summary>
    /// Calculation of HullWhite1FactorInterestRateModel from market implied volatilities.
    /// </summary>
    [Serializable]
    [DisplayName("Hull-White 1-Factor Interest Rate TermStructure Implied Volatility Bootstrapper")]
    public class HullWhiteImpliedVolatilityTSBootstrapper
        : HullWhiteImpliedVolatilityTSBootstrapperBase<LinearGaussMarkovModelPrices, CalibrationInstrumentDefinition2>, IRebootstrapper
    {
        /// <summary>
        /// Rebootstrap alpha and sigma model parameters at time t.
        /// </summary>
        public bool Calculate(MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, double t,
            Dictionary<string, object> results, ErrorList errors)
        {
            LinearGaussMarkovModelPrices lgmPrices;
            InterestRate interestRate;
            if (!TryPrepareCalibration(priceFactors, marketPrice, errors, null, out lgmPrices, out interestRate))
            {
                return false;
            }

            var numScenarios = priceFactors.NumScenarios;
            var sigma = new VectorCurveFE(numScenarios, VectorType.Double);
            var alpha = Vector.Create(numScenarios);

            if (!CalculateHullWhite1FactorModelAlphaSigma(alpha, sigma, lgmPrices, priceFactors, null, errors, numScenarios, t))
            {
                return false;
            }

            // Store vectorised model parameters.
            results.Add("Alpha", alpha);
            results.Add("Sigma", sigma);

            return true;
        }

        /// <inheritdoc />
        protected override LGMImpliedVolatilityCalibratorBase<CalibrationInstrumentDefinition2> CreateCalibrator(LinearGaussMarkovModelPricesBase<CalibrationInstrumentDefinition2> lgmPrices)
        {
            Debug.Assert((lgmPrices as LinearGaussMarkovModelPrices) != null);

            return new LGMImpliedVolatilityCalibrator((LinearGaussMarkovModelPrices)lgmPrices, Condition_On_Alpha == YesNo.Yes || lgmPrices.Instruments.Count == 1, Alpha_Calibration_Method);
        }
    }

    /// <summary>
    /// Calibration of a price factor model that implements IHullWhiteModelParameters to term structure of market implied volatilities.
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedVolatilityTSCalibrationBase<TCalibrationInstrumentDefinition>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinition2, new()
    {
        [NonSerialized] protected LGMImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition> fCalibrator;
        [NonSerialized] protected RateCurve fZetaCurve0;

        protected InterpolationExtrapolationType fSigmaInterpolation = InterpolationExtrapolationType.FlatLeftInterFlatExtrap;

        private const string UnableToConvertZeta = "{0}: unable to exactly convert LGM parameter Zeta to Sigma at expiry {1}; consider recalibration at higher Alpha than current value {2}.";
        private DoubleNull fZetaInitialUpperBracket;
        private double fZetaTolerance;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        protected HullWhiteImpliedVolatilityTSCalibrationBase()
        {
            // Initialize default values.
            Condition_On_Alpha = YesNo.Yes;
            Alpha_Calibration_Method = ConstantHullWhiteParametersCalibrationType.Optimize_Choices;
            Zeta_Root_Finding_Tolerance = CalcUtils.TINY;
        }

        /// <summary>
        /// <see cref="YesNo.Yes"/> for holding Alpha constant while calibrating other model parameters; <see cref="YesNo.No"/> for expliciting calibrating Alpha.
        /// </summary>
        /// <remarks>
        /// If Condition_On_Alpha is <see cref="YesNo.Yes"/>, Alpha is the calibrated mean reversion rate.
        /// If Condition_On_Alpha is <see cref="YesNo.No"/>, Alpha is the initial guess of mean reversion rate.
        /// </remarks>
        public YesNo Condition_On_Alpha
        {
            get;
            set;
        }

        /// <summary>
        /// Hold either sigma or xi constant when calibrating mean reversion speed.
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
        public ConstantHullWhiteParametersCalibrationType Alpha_Calibration_Method
        {
            get;
            set;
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

        /// <summary>
        /// Convert the LGM parameter zeta to Hull White parameter sigma assuming sigma(t) is a linearly interpolated curve (with flat extrapolation).
        /// </summary>
        /// <remarks>
        /// We try to satisfy
        /// Zeta(t) = \int_0^t{xi(t)^2} dt, xi(t) = Exp(\int_0^t alpha(t)dt) * sigma(t).
        /// For piecewise linear sigma, the above integral is analytically solvable
        /// and comes down to practically solving for a quadratic equation
        /// for each grid point.
        /// </remarks>
        internal static void GetSigmaFromZetaLinear(DoubleCurve sigma, double alpha, DoubleCurve zeta, string calibrationTarget, ErrorList errorList)
        {
            Ensure.ArgumentNotNull(sigma, "sigma");
            Ensure.ArgumentNotNull(zeta, "zeta");
            Ensure.ArgumentNotNull(errorList, "errorList");
            
            var t0 = 0.0;
            var z0 = 0.0;
            var sigma0 = 0.0;
            var isFirstGridPoint = true;

            for (int i = 0; i < zeta.Count; i++)
            {
                var t1 = zeta.X[i];

                if (t1 <= CalcUtils.MinTime)
                    continue;

                var z1 = zeta.Y[i];
                double sigma1;

                // The first grid point is special - due to flat extrapolation for 
                // time between zero and first grid point, Sigma(t) is flat.
                if (isFirstGridPoint)
                {
                    sigma1 = Math.Abs(alpha) >= CalcUtils.MinReversionRate ? 2.0 * alpha * z1 / (Math.Exp(2.0 * alpha * t1) - 1.0) : z1 / t1;

                    // At this point, what's calculated is (sigma0)^2, square of the first grid point of sigma.
                    sigma1 = Math.Sqrt(Math.Max(sigma1, 0.0));
                    sigma[t1] = sigma1;

                    isFirstGridPoint = false;
                }
                else
                {
                    double dt = t1 - t0;
                    double coeffA, coeffB, coeffC;

                    if (Math.Abs(alpha) >= CalcUtils.MinReversionRate)
                    {
                        double timeRatio = 1.0 / dt / alpha; // Ratio of (mean reversion time scale) / (time interval between 2 calibration instrument expiries).
                        double expTwoAlphaT = Math.Exp(2.0 * alpha * t1);
                        double expMinusTwoAlphaDeltaT = Math.Exp(-2.0 * alpha * dt);
                        double factor = (expTwoAlphaT / 4.0 / alpha); // Simply a common factor in front of all coefficients.

                        // Coefficients of a quadratic function A * x^2 + B * x + C = 0.
                        // Given that sigma0 >= 0, then A > 0, B >= 0 and minimum lies at -B / (2 * A).
                        // If C <= 0 then there is a unique non-negative root.
                        // Otherwise, x = 0 is the best (non-negative) approximate root.
                        coeffA = factor * (2.0 - 2.0 * timeRatio + timeRatio * timeRatio * (1 - expMinusTwoAlphaDeltaT));
                        coeffB = factor * sigma0 * (2.0 * timeRatio * (1.0 + expMinusTwoAlphaDeltaT) - 2.0 * timeRatio * timeRatio * (1.0 - expMinusTwoAlphaDeltaT));
                        coeffC = factor * sigma0 * sigma0 * (-expMinusTwoAlphaDeltaT * (2.0 + 2.0 * timeRatio) + timeRatio * timeRatio * (1.0 - expMinusTwoAlphaDeltaT)) - (z1 - z0);
                    }
                    else
                    {
                        // Coefficients multiplied by 3 / dt.
                        coeffA = 1.0;
                        coeffB = sigma0;
                        coeffC = sigma0 * sigma0 - 3.0 * (z1 - z0) / dt;
                    }

                    if (coeffC <= 0.0)
                    {
                        double discriminant = coeffB * coeffB - 4.0 * coeffA * coeffC;
                        sigma1 = (-coeffB + Math.Sqrt(Math.Max(discriminant, 0.0))) / (2.0 * coeffA);
                    }
                    else
                    {
                        sigma1 = 0.0;
                        errorList.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, UnableToConvertZeta, calibrationTarget, new Period(t1), alpha));
                    }

                    sigma[t1] = sigma1;
                }

                sigma0 = sigma1;
                t0 = t1;
                z0 = z1;
            }
        }

        /// <summary>
        /// Convert the LGM parameter zeta to Hull White parameter sigma assuming sigma(t) is a flat-left interpolated curve (with flat extrapolation).
        /// </summary>
        internal static void GetSigmaFromZetaFlatLeft(DoubleCurve sigma, double alpha, DoubleCurve zeta, string calibrationTarget, ErrorList errorList)
        {
            Ensure.ArgumentNotNull(sigma, "sigma");
            Ensure.ArgumentNotNull(zeta, "zeta");
            Ensure.ArgumentNotNull(errorList, "errorList");

            GetSigmaFromZetaFlat(sigma, alpha, zeta, calibrationTarget, true, errorList);
        }

        /// <summary>
        /// Convert the LGM parameter zeta to Hull White parameter sigma assuming sigma(t) is a flat-right interpolated curve (with flat extrapolation).
        /// </summary>
        internal static void GetSigmaFromZetaFlatRight(DoubleCurve sigma, double alpha, DoubleCurve zeta, string calibrationTarget, ErrorList errorList)
        {
            Ensure.ArgumentNotNull(sigma, "sigma");
            Ensure.ArgumentNotNull(zeta, "zeta");
            Ensure.ArgumentNotNull(errorList, "errorList");

            GetSigmaFromZetaFlat(sigma, alpha, zeta, calibrationTarget, false, errorList);
        }

        /// <summary>
        /// Calculate the scalar parameters of the Hull-White 1-Factor Model at time t = 0.
        /// </summary>
        protected bool CalculateHullWhite1FactorModelAlphaSigma(LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> lgmPrices, PriceFactorList priceFactors,
            string calibrationTarget, ErrorList errors, out double alpha, out RateCurve sigmaCurve)
        {
            const int NumScenarios = 1;

            using (var cache = Vector.Cache(NumScenarios))
            {
                var sigmaVec = new VectorCurveGeneral(NumScenarios, VectorType.Double, VectorAllocation.AllocateFromCache(cache));
                var alphaVec = cache.GetClear();

                if (!CalculateHullWhite1FactorModelAlphaSigma(alphaVec, sigmaVec, lgmPrices, priceFactors, calibrationTarget, errors, NumScenarios, 0.0))
                {
                    errors.Add(ErrorLevel.Error, (string.Format("Calibration of {0} failed.", calibrationTarget)));
                    alpha = 0.0;
                    sigmaCurve = null;
                    return false;
                }

                Debug.Assert(alphaVec.Count == 1);
                Debug.Assert(sigmaVec.VectorSize == 1);

                alpha = alphaVec[0];

                sigmaCurve = new RateCurve();
                sigmaCurve.Add(sigmaVec.DoubleSlice(0));
            }

            return true;
        }

        /// <summary>
        /// Calculate the vectorised parameters of the Hull-White 1-Factor Model at time t.
        /// </summary>
        protected bool CalculateHullWhite1FactorModelAlphaSigma(Vector alpha, VectorCurve sigma, LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> lgmPrices,
            PriceFactorList priceFactors, string calibrationTarget, ErrorList errors, int numScenarios, double t)
        {
            Debug.Assert(lgmPrices != null);

            fCalibrator = CreateCalibrator(lgmPrices);

            using (var cache = Vector.Cache(numScenarios))
            {
                fCalibrator.Initialize(priceFactors, errors, cache);

                var zeta = new VectorCurveGeneral(numScenarios, VectorType.Double, VectorAllocation.AllocateFromCache(cache));
                if (!fCalibrator.Calculate(alpha, zeta, t, errors, Zeta_Initial_Upper_Bracket, Zeta_Root_Finding_Tolerance))
                {
                    alpha.Assign(0.0);
                    return false;
                }

                alpha.AssignConditional(alpha > CalcUtils.MinReversionRate, alpha, 0.0);

                // Convert linear gauss markov model's zeta to hull-white 1-factor model's sigma.
                sigma.Clear();
                for (int scenarioIndex = 0; scenarioIndex < numScenarios; ++scenarioIndex)
                {
                    var zetaCurve = new RateCurve();
                    zetaCurve.Add(zeta.DoubleSlice(scenarioIndex));

                    var alphaAtScenario = alpha[scenarioIndex];
                    var sigmaCurve = GetSigmaFromZeta(alphaAtScenario, zetaCurve, calibrationTarget, errors);

                    sigma.InsertCurve(sigmaCurve, scenarioIndex);

                    if (scenarioIndex == 0)
                    {
                        fZetaCurve0 = zetaCurve;
                        if (CalcUtils.IsTiny(t))
                        {
                            // Output calibrated zeta only at t = 0.
                            errors.Add(ErrorLevel.Info,
                                string.Format(CultureInfo.InvariantCulture, "{0}: Calibrated Linear Gauss Markov parameter Zeta(total variance curve)={1}", calibrationTarget, zetaCurve));
                        }
                    }
                }

                var goodnessOfFit = cache.Get();
                GetGoodnessOfFitMeasure(goodnessOfFit, fCalibrator.Instruments, alpha, zeta, cache);

                for (int xIndex = 0; xIndex < sigma.Count; ++xIndex)
                    sigma.Y[xIndex].PostLoop();

                errors.Add(ErrorLevel.Info,
                    string.Format(CultureInfo.InvariantCulture,
                        "{0}: Calibration successful; sum of squared errors for calibrated parameters is {1}.", calibrationTarget, goodnessOfFit.Sum()));
            }

            return true;
        }

        /// <summary>
        /// Create an LGMImpliedVolatilityCalibratorBase.
        /// </summary>
        protected abstract LGMImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition> CreateCalibrator(LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> lgmPrices);

        /// <summary>
        /// Validate the market prices.
        /// </summary>
        protected bool Validate(LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition> lgmPrices, ErrorList errorList, string calibrationTarget)
        {
            // Given only one instrument (i.e., one constraint), calibrating either constant {alpha, sigma} or {alpha xi} (i.e., two unknowns) is inherently unstable.
            if (lgmPrices.Instruments.Count == 1 && Condition_On_Alpha == YesNo.No)
                errorList.Add(ErrorLevel.Warning, string.Format("{0}: With only one calibration instrument, calibrating alpha will be unstable; calibration will proceed conditional on Alpha = {1}.",
                                                             calibrationTarget, lgmPrices.Alpha));

            var preErrorCount = errorList.ErrorCount;
            foreach (TCalibrationInstrumentDefinition instrument in lgmPrices.Instruments)
            {
                instrument.Validate(errorList);
            }

            if (lgmPrices.Instruments.Count <= 0)
            {
                errorList.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "{0}: The instruments list for calibration of {1} cannot be empty.", GetType().Name, calibrationTarget));
            }

            if (!lgmPrices.Instruments.Exists(instrumentDefinition => instrumentDefinition.Weight > 0.0))
            {
                errorList.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "{0}: At least one instrument must have a non-zero weight for calibration of {1}.", GetType().Name, calibrationTarget));
            }

            return errorList.ErrorCount <= preErrorCount;
        }

        /// <summary>
        /// Convert the LGM parameter zeta to Hull White parameter sigma assuming sigma(t) is a flat-left
        /// or flat-right interpolated curve (with flat extrapolation), chosen using the isLeft flag.
        /// </summary>
        private static void GetSigmaFromZetaFlat(DoubleCurve sigma, double alpha, DoubleCurve zeta, string calibrationTarget, bool isLeft, ErrorList errorList)
        {
            Debug.Assert(sigma != null);
            Debug.Assert(zeta != null);
            Debug.Assert(errorList != null);

            var t0 = 0.0;
            var z0 = 0.0;

            for (int i = 0; i < zeta.Count; i++)
            {
                var t1 = zeta.X[i];

                if (t1 <= CalcUtils.MinTime)
                    continue;

                var z1 = zeta.Y[i];

                var sigmaSquared = Math.Abs(alpha) >= CalcUtils.MinReversionRate
                                       ? 2.0 * alpha * (z1 - z0) / (Math.Exp(2.0 * alpha * t1) - Math.Exp(2.0 * alpha * t0))
                                       : (z1 - z0) / (t1 - t0);

                if (sigmaSquared < 0.0)
                {
                    sigmaSquared = 0.0;
                    errorList.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, UnableToConvertZeta, calibrationTarget, new Period(t1), alpha));
                }

                // The flat-right result is the same as the flat-left result shifted over one timestep to the left.
                var tInsert = isLeft ? t1 : t0;

                sigma[tInsert] = Math.Sqrt(sigmaSquared);

                t0 = t1;
                z0 = z1;
            }
        }

        /// <summary>
        /// Calculate the sum of squared errors, given the calibrated model parameters.
        /// </summary>
        /// <param name="distance">Goodness of fit returned as a vector.</param>
        /// <param name="instruments">Instruments that model is calibrated to.</param>
        /// <param name="alpha">The calibrated mean reversion speed.</param>
        /// <param name="zetaCurve">The calibrated total variance curve.</param>
        /// <param name="cache">Cache for vectors.</param>
        private void GetGoodnessOfFitMeasure(Vector distance, List<CalibrationInstrumentBase> instruments, Vector alpha, VectorCurve zetaCurve, VectorScopedCache.Scope cache)
        {
            distance.Clear();
            var zeta = cache.GetClear();
            var error = cache.Get();
            foreach (CalibrationInstrumentBase instrument in instruments)
            {
                zetaCurve.GetValue(zeta, instrument.Expiry);
                instrument.LGMCalculateModelValue(zeta, alpha);

                error.Assign(instrument.Market_Value - instrument.Model_Value);
                error.AssignQuotient(error, instrument.Market_Value);
                distance.Add(instrument.Weight * error * error);
            }
        }

        /// <summary>
        /// Convert the LGM parameter zeta to Hull White parameter sigma.
        /// </summary>
        /// <remarks>
        /// Zeta(0) is assumed (and should be) zero.
        /// </remarks>
        private RateCurve GetSigmaFromZeta(double alpha, DoubleCurve zeta, string calibrationTarget, ErrorList errorList)
        {
            var sigma = new RateCurve();

            if (zeta.Count <= 0)
                return sigma;

            switch (fSigmaInterpolation)
            {
                case InterpolationExtrapolationType.FlatLeftInterFlatExtrap:
                    GetSigmaFromZetaFlatLeft(sigma, alpha, zeta, calibrationTarget, errorList);
                    break;

                case InterpolationExtrapolationType.FlatRightInterFlatExtrap:
                    GetSigmaFromZetaFlatRight(sigma, alpha, zeta, calibrationTarget, errorList);
                    break;

                case InterpolationExtrapolationType.LinearInterFlatExtrap:
                    GetSigmaFromZetaLinear(sigma, alpha, zeta, calibrationTarget, errorList);
                    break;

                default:
                    throw new AnalyticsException(string.Format("Unrecognised interpolation/extrapolation type: '{0}'", fSigmaInterpolation));
            }

            return sigma;
        }
    }

    /// <summary>
    /// Base class for bootstrappers used in the calculation of HullWhite1FactorInterestRateModel from market implied volatilities.
    /// </summary>
    /// <typeparam name="TMarketData">The type of MarketPrice the bootstrapper uses.</typeparam>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedVolatilityTSBootstrapperBase<TMarketData, TCalibrationInstrumentDefinition>
        : HullWhiteImpliedVolatilityTSCalibrationBase<TCalibrationInstrumentDefinition>, IBootstrapper
        where TMarketData : LinearGaussMarkovModelPricesBase<TCalibrationInstrumentDefinition>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinition2, new()
    {
        /// <inheritdoc />
        [Browsable(false)]
        public Type MarketDataType
        {
            get
            {
                return typeof(TMarketData);
            }
        }

        /// <inheritdoc />
        [Browsable(false)]
        public Type PriceFactorType
        {
            get
            {
                return typeof(HullWhite1FactorModelParameters);
            }
        }

        /// <inheritdoc />
        public void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            var md = (TMarketData)marketPrice;
            LGMImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition>.RegisterDependent(priceFactorList, md);
            HullWhiteImpliedVolatilityQuantoAdjuster.RegisterQuantoDependenciesIfNecessary(priceFactorList, priceFactorList.GetInterface<IInterestRate>(md.GetForecastRate()));
        }

        /// <inheritdoc />
        public void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            // Do nothing.
        }

        /// <inheritdoc />
        public bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var hullWhiteParameters = (HullWhite1FactorModelParameters)targetPriceFactor;
            var calibrationTarget   = hullWhiteParameters.Description();

            TMarketData lgmPrices;
            InterestRate interestRate;
            if (!TryPrepareCalibration(priceFactors, marketPrice, errors, hullWhiteParameters, out lgmPrices, out interestRate))
            {
                return false;
            }

            double alpha;
            RateCurve sigma;
            if (!CalculateHullWhite1FactorModelAlphaSigma(lgmPrices, priceFactors, calibrationTarget, errors, out alpha, out sigma))
            {
                return false;
            }

            // Set the parameters on the price factor.
            hullWhiteParameters.Alpha = alpha;
            hullWhiteParameters.Sigma.CopyPointsFromCurve(sigma);

            Debug.Assert(interestRate != null);

            // Perform additional adjustments (e.g. quanto correction).
            HullWhiteImpliedVolatilityQuantoAdjuster.PerformQuantoCorrectionIfNecessary(priceFactors, interestRate, hullWhiteParameters);

            return true;
        }

        /// <inheritdoc />
        public IBootstrapper Clone()
        {
            return (IBootstrapper)MemberwiseClone();
        }

        /// <summary>
        /// Prepare for calibration of Hull-White 1-Factor model parameters.
        /// </summary>
        protected bool TryPrepareCalibration(PriceFactorList priceFactors, MarketPrice marketPrice, ErrorList errors,
            HullWhite1FactorModelParameters hullWhiteParameters, out TMarketData lgmPrices, out InterestRate interestRate)
        {
            lgmPrices = marketPrice as TMarketData;
            if (lgmPrices == null)
            {
                errors.Add(ErrorLevel.Error, "Market price to bootstrap to must be of type LinearGaussMarkovModelPrices");
                interestRate = null;
                return false;
            }

            string calibrationTarget;
            if (hullWhiteParameters == null)
            {
                calibrationTarget   = null;
                interestRate        = null;
            }
            else
            {
                // Make sure the pricefactor being evolved is a valid interest rate.
                calibrationTarget   = hullWhiteParameters.Description();
                var interestRateId  = lgmPrices.GetDiscountRate();
                var proxyParameters = hullWhiteParameters;
                if (!string.IsNullOrWhiteSpace(interestRateId))
                {
                    // Proxy HW model parameters to be used for interest rate validation.
                    proxyParameters = (HullWhite1FactorModelParameters)hullWhiteParameters.Clone();
                    proxyParameters.fID.FromCode(interestRateId);
                }

                if (!HullWhiteImpliedVolatilityCalibrationHelper.IsPriceFactorValidInterestRate(GetType().Name,
                    calibrationTarget, proxyParameters.GetPriceFactorToEvolve(priceFactors), errors, out interestRate))
                {
                    return false;
                }

                DoubleCurve sigmaCurve = priceFactors.Get<HullWhite1FactorModelParameters>(hullWhiteParameters.GetID()).Sigma;
                Debug.Assert(sigmaCurve != null);

                if (sigmaCurve.GetValueMethod != null)
                    hullWhiteParameters.SetGetValueMethod(sigmaCurve.GetValueMethod.GetType().Name, errors);

                fSigmaInterpolation = InterpolationExtrapolationTypeUtils.GetInterpolationExtrapolationType(hullWhiteParameters.Sigma.GetValueMethod);
            }

            // Ensure the market prices are valid.
            return Validate(lgmPrices, errors, calibrationTarget);
        }
    }
}