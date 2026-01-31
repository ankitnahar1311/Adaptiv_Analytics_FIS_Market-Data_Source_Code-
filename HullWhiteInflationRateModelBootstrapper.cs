using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Method to bootstrap correlation.
    /// </summary>
    public enum CorrelationBootstrapperMethod
    {
        Optimize,
        Known,
        Historical
    }

    /// <summary>
    /// Static class used for registering HullWhite model parameter price factor and other dependents.
    /// </summary>
    public static class HullWhiteInflationModelRegisterDependent
    {
        /// <summary>
        /// Registers the relevant price factors required for the calibration.
        /// </summary>
        public static void RegisterDependent(HullWhite1FactorInflationModelPrices inflationIndexedInstrumentMarketPrice, PriceFactorList priceFactorList)
        {
            var factorId = new FactorID(inflationIndexedInstrumentMarketPrice.ID.ID);

            priceFactorList.RegisterInterface<IInterestRate>(inflationIndexedInstrumentMarketPrice.Interest_Rate);
            var inflationRate = priceFactorList.RegisterInterface<IInflationRate>(factorId);

            priceFactorList.RegisterInterface<IPriceIndex>(inflationRate.GetPriceIndexID());

            // Registering HW 2F Interest Rate Model Parameters to get alpha and sigma of that model.
            priceFactorList.Register<HullWhite2FactorModelParameters>(inflationIndexedInstrumentMarketPrice.Interest_Rate);

            // Register Price Index Volatility if required when a Market Price is not user-defined.
            bool marketPriceUndefined = CalibrationHelper.IsPriceIndexVolatilityRequired(inflationIndexedInstrumentMarketPrice.Instrument_Definitions);

            if (marketPriceUndefined)
                priceFactorList.RegisterInterface<IPriceIndexVolatility>(inflationIndexedInstrumentMarketPrice.Price_Index_Volatility);
        }
    }

    /// <summary>
    /// Implied calibration of the Hull-White 1 Factor Inflation Rate Model.
    /// </summary>
    [Serializable, DisplayName("Hull-White Inflation Rate Model Implied Bootstrapper")]
    public class HullWhiteInflationRateModelBootstrapper : Bootstrapper
    {
        private HullWhiteInflationModelCalibrator<HullWhite2FactorModelParameters> fCalibrator;

        /// <summary>
        /// Initialises a new instance of the class.
        /// </summary>
        public HullWhiteInflationRateModelBootstrapper()
        {
            Force_Interest_Rate_Model_Recalibration = YesNo.Yes;
            Optimization_Parameters                 = new InflationModelCalibrationOptimisationParameters();
            Instrument_Selection_Parameters         = new InstrumentSelectionParameters();
            Historical_Correlation_Parameters       = new HistoricalCorrelationParameters();
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        private HullWhiteInflationRateModelBootstrapper(HullWhiteInflationRateModelBootstrapper other)
        {
            Force_Interest_Rate_Model_Recalibration = other.Force_Interest_Rate_Model_Recalibration;
            Optimization_Parameters                 = new InflationModelCalibrationOptimisationParameters(other.Optimization_Parameters);
            Instrument_Selection_Parameters         = new InstrumentSelectionParameters(other.Instrument_Selection_Parameters);
            Historical_Correlation_Parameters       = new HistoricalCorrelationParameters(other.Historical_Correlation_Parameters);
        }

        /// <summary>
        /// Forces the recalibration of the Interest Rate Implied Model.
        /// </summary>
        public YesNo Force_Interest_Rate_Model_Recalibration { get; set; }

        /// <summary>
        /// Parameters to select from the list of all instruments.
        /// </summary>
        public InstrumentSelectionParameters Instrument_Selection_Parameters { get; set; }

        /// <summary>
        /// Optimisation parameters.
        /// </summary>
        public InflationModelCalibrationOptimisationParameters Optimization_Parameters { get; set; }

        /// <summary>
        /// Historical correlation extraction parameters.
        /// </summary>
        public HistoricalCorrelationParameters Historical_Correlation_Parameters { get; set; }

        /// <summary>
        /// This specifies the market data where we get the market instruments to calibrate to. 
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(HullWhite1FactorInflationModelPrices); }
        }

        /// <summary>
        /// This is the Model Parameters we need to update once the model is calibrated.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(HullWhite1FactorInflationModelParameters); }
        }

        /// <summary>
        /// Validate market prices.
        /// </summary>
        public static bool ValidateMarketPrices(PriceFactorList priceFactors, string key, string interestRateID, string priceIndexVolId, IEnumerable<CalibrationInflationInstrumentDefinition> instrumentDefinitions, ErrorList errors)
        {
            bool areMarketPriceParametersValid = true;
            if (string.IsNullOrWhiteSpace(interestRateID))
            {
                errors.Add(ErrorLevel.Error, string.Format("Implied Calibration of {0} failed - Interest_Rate cannot be empty.", key));

                areMarketPriceParametersValid = false;
            }

            if (priceFactors.IndexOfInterface(typeof(IInterestRate), new FactorID(interestRateID)) < 0)
            {
                errors.Add(ErrorLevel.Error,
                    string.Format("Implied Calibration of {0} failed - InterestRate.{1} is not available.", key, priceIndexVolId));

                areMarketPriceParametersValid = false;
            }

            if (CalibrationHelper.IsPriceIndexVolatilityRequired(instrumentDefinitions))
            {
                string priceIndexVolID = priceIndexVolId;
                if (string.IsNullOrWhiteSpace(priceIndexVolID))
                {
                    errors.Add(ErrorLevel.Error, string.Format("Implied Calibration of {0} failed - Price_Index_Volatility cannot be empty.", key));

                    areMarketPriceParametersValid = false;
                }

                if (priceFactors.IndexOfInterface(typeof(IPriceIndexVolatility), new FactorID(priceIndexVolId)) < 0)
                {
                    errors.Add(ErrorLevel.Error,
                        string.Format("Implied Calibration of {0} failed - PriceIndexVolatility.{1} is not available.", key, priceIndexVolId));

                    areMarketPriceParametersValid = false;
                }
            }

            // Fail calibration if market price parameters are not valid.
            if (!areMarketPriceParametersValid)
            {
                return false;
            }

            return true;
        }
 
        /// <summary>
        /// Calculate the historical correlation. Return false if it cannot be calculated.
        /// </summary>
        public static bool TryGetHistoricalCorrelation(IHistoricalDataRetrieval historicalDataRetrieval, string factorID1, string factorID2,
            BootstapperDataRetrievalParameters dataRetrievalParameters, ReturnMethod returnMethod, ErrorList errors, out double historicalCorrelation)
        {
            historicalCorrelation = 0.0;
            
            TimeSeriesStructure<string> timeSeries1;
            if (!TryGetTimeSeries(historicalDataRetrieval, new ArchiveItemID(factorID1), dataRetrievalParameters, errors, out timeSeries1))
            {
                AddToErrors("Historical_Correlation_Factor1", factorID1, errors);
                return false;
            }

            TimeSeriesStructure<string> timeSeries2;
            if (!TryGetTimeSeries(historicalDataRetrieval, new ArchiveItemID(factorID2), dataRetrievalParameters, errors, out timeSeries2))
            {
                AddToErrors("Historical_Correlation_Factor2", factorID2, errors);
                return false;
            }

            Debug.Assert(timeSeries1.NumTimeSeries == 1);
            Debug.Assert(timeSeries2.NumTimeSeries == 1);

            SymmetricMatrix matrix;
            if (!CorrelationCalculationHelper.GetCrossCorrelationMatrix(timeSeries1, timeSeries2, returnMethod, out matrix))
            {
                errors.Add(ErrorLevel.Error,
                    string.Format(
                        "Error bootstrapping historical correlation: unable to calculate correlation between '{0}' and '{1}' - check historical time series.",
                        factorID1, factorID2));
                return false;
            }
            
            Debug.Assert(matrix.Dim == 2);
            historicalCorrelation = matrix[1, 0];
            return true;
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetID, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            var marketPriceInflation = (HullWhite1FactorInflationModelPrices)marketPrice;

            HullWhiteInflationModelRegisterDependent.RegisterDependent(marketPriceInflation, priceFactorList);

            // Register any price factors required to bootstrap the HW 2 Factor Interest Rate Mode.
            if (Force_Interest_Rate_Model_Recalibration == YesNo.Yes)
            {
                var marketPriceID = new MarketPriceID(typeof(HullWhite2FactorInterestRateModelPrices).Name, marketPriceInflation.Interest_Rate);
                var marketPriceInterestRate = (HullWhite2FactorInterestRateModelPrices)bootstrappingData.MarketData.MarketPrices[marketPriceID];

                if (marketPriceInterestRate == null)
                    return;

                HullWhite2FactorImpliedVolatilityCalibrator.RegisterDependent(marketPriceInterestRate, priceFactorList);
            }
        }
       
        /// <inheritdoc />
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var inflationInstrumentMarketPrice  = (HullWhite1FactorInflationModelPrices)marketPrice;
            var inflationRateModelParameters    = (HullWhite1FactorInflationModelParameters)targetPriceFactor;
            var interestRateID                  = inflationInstrumentMarketPrice.Interest_Rate;

            errors.Add(ErrorLevel.Info, string.Format(CultureInfo.InvariantCulture, "Implied Calibration of {0}.", targetPriceFactor.GetKey()));

            if (!ValidateMarketPrices(priceFactors, targetPriceFactor.GetKey(), interestRateID, inflationInstrumentMarketPrice.Price_Index_Volatility, inflationInstrumentMarketPrice.Instrument_Definitions, errors)) 
                return false;

            // Step 1 - Get and validate Interest Rate Model Parameters - recalibrate if required.
            HullWhite2FactorModelParameters interestRateModelParameters;
            if (!TryGetInterestModelParameters(priceFactors, interestRateID, errors, out interestRateModelParameters))
            {
                return false;
            }

            if (Force_Interest_Rate_Model_Recalibration == YesNo.Yes)
            {
                if (!TryForceInterestRateImpliedModelRecalibration(interestRateModelParameters, priceFactors, targetPriceFactor, interestRateID, bootstrappingData, log, errors))
                {
                    return false;
                }
            }

            // Validate Interest Rate Model parameters before proceeding.
            if (!ValidateBootstrappedParameters(interestRateModelParameters, errors))
            {
                return false;
            }

            // Step 2 - Get the current inflation rate model parameters in case we want to use them as initial estimate.
            if (Optimization_Parameters.Use_Last_Model_Parameters == YesNo.Yes)
            {
                Optimization_Parameters.SetCurrentInflationRateModelParameters(inflationRateModelParameters.Inflation_Alpha,
                                                                               inflationRateModelParameters.Inflation_Sigma,
                                                                               inflationRateModelParameters.Correlation);
            }

            // Step 3 - Generate instruments from instrument definitions and prepare instruments for calibration.
            fCalibrator = new HullWhiteInflationModelCalibrator<HullWhite2FactorModelParameters>(inflationInstrumentMarketPrice.ID.ToString(), 
                inflationRateModelParameters.GetKey(), Optimization_Parameters.UseKnownCorrelation());

            // Step 4 - Run global optimization given instruments and interest rate model parameters.
            InflationModelCalibrationOptimisationData<HullWhite2FactorModelParameters> optimisationData;
            OptimisationRun optimalRun;
            if (!TryRunGlobalOptimizer(priceFactors, bootstrappingData, errors, inflationInstrumentMarketPrice, interestRateModelParameters, inflationRateModelParameters, out optimisationData, out optimalRun)) 
                return false;

            // Step 5: Set the parameters of the model given the optimal variables of the optimisation and the retrieved parameters of the Interest Rate Model.
            inflationRateModelParameters.Inflation_Alpha = optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.AlphaIndex];
            inflationRateModelParameters.Inflation_Sigma = optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.SigmaIndex];

            switch (Optimization_Parameters.Correlation_Method)
            {
                case CorrelationBootstrapperMethod.Optimize:
                    Debug.Assert(optimalRun.LocalMinimum.Length == InflationModelCalibrationOptimisationParameters.DimensionWithUnknownCorrelation);
                    inflationRateModelParameters.Correlation = optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.CorrelationIndex];
                    break;
                case CorrelationBootstrapperMethod.Known:
                case CorrelationBootstrapperMethod.Historical:
                    if (optimisationData.FixedCorrelation == null)
                        throw new AnalyticsException("Invalid fixed correlation.");
                    inflationRateModelParameters.Correlation = optimisationData.FixedCorrelation.Value;
                    break;
                default:
                    throw new AnalyticsException("Unsupported correlation bootstrapper method.");
            }

            inflationRateModelParameters.Interest_Rate_Alpha = optimisationData.InterestRateModelParameters.Alpha_1;
            inflationRateModelParameters.Interest_Rate_Sigma = optimisationData.InterestRateModelParameters.Sigma_1[0.0];

            // Step 6: Set ID of Interest Rate. This will be used to overwrite the implied correlation in the risk factor correlation matrix
            // when running a CMC calculation.
            inflationRateModelParameters.Interest_Rate = inflationInstrumentMarketPrice.Interest_Rate;

            return true;
        }

        /// <summary>
        /// Try to run the global optimizer to calibrate inflation rate.
        /// </summary>
        public bool TryRunGlobalOptimizer(PriceFactorList priceFactors, IBootstrappingData bootstrappingData, ErrorList errors,
            HullWhite1FactorInflationModelPrices inflationInstrumentMarketPrice, HullWhite2FactorModelParameters interestRateModelParameters,
            HullWhite1FactorInflationModelParameters inflationRateModelParameters,
            out InflationModelCalibrationOptimisationData<HullWhite2FactorModelParameters> optimisationData, out OptimisationRun optimalRun)
        {
            optimisationData = null;
            optimalRun       = null;

            fCalibrator.CreateInstruments(inflationInstrumentMarketPrice.Instrument_Definitions, Instrument_Selection_Parameters, errors);
            if (!fCalibrator.TryPrepareInstrumentsForValuation(priceFactors, bootstrappingData.MarketData.ValuationConfig,
                inflationInstrumentMarketPrice.ID.ID, inflationInstrumentMarketPrice.Interest_Rate,
                inflationInstrumentMarketPrice.Price_Index_Volatility, errors))
            {
                return false;
            }

            double? bootstrappedCorrelation;
            switch (Optimization_Parameters.Correlation_Method)
            {
                case CorrelationBootstrapperMethod.Optimize:
                    bootstrappedCorrelation = null;
                    break;
                case CorrelationBootstrapperMethod.Known:
                    bootstrappedCorrelation = inflationInstrumentMarketPrice.GetKnownCorrelation();
                    errors.Add(ErrorLevel.Info, string.Format(CultureInfo.InvariantCulture, "Known Correlation = {0:0.000000}.", bootstrappedCorrelation));
                    break;
                case CorrelationBootstrapperMethod.Historical:
                    double historicalCorrelation;
                    if (!TryGetHistoricalCorrelation(bootstrappingData, inflationInstrumentMarketPrice.Historical_Correlation_Factor_1, 
                        inflationInstrumentMarketPrice.Historical_Correlation_Factor_2, Historical_Correlation_Parameters.Data_Retrieval_Parameters, 
                        Historical_Correlation_Parameters.Return_Method, errors, out historicalCorrelation))
                    {
                        return false;
                    }

                    bootstrappedCorrelation = historicalCorrelation;
                    errors.Add(ErrorLevel.Info, string.Format(CultureInfo.InvariantCulture, "Historical Correlation = {0:0.000000}.", bootstrappedCorrelation));
                    break;
                default:
                    throw new AnalyticsException("Unsupported correlation bootstrapper method.");
            }

            optimisationData = new InflationModelCalibrationOptimisationData<HullWhite2FactorModelParameters>
            {
                FixedCorrelation            = bootstrappedCorrelation,
                Instruments                 = fCalibrator.Instruments,
                OptimisationParameters      = Optimization_Parameters,
                InterestRateModelParameters = interestRateModelParameters
            };

            if (!fCalibrator.TryFindMinimum(Optimization_Parameters, optimisationData, errors, out optimalRun))
            {
                errors.Add(ErrorLevel.Error, string.Format("Implied Calibration of {0} failed - a global minimum cannot be found.", inflationRateModelParameters.fID));
                return false;
            }

            return true;
        }

        /// <summary>
        /// Clone bootstrapper.
        /// </summary>
        public override IBootstrapper Clone()
        {
            return new HullWhiteInflationRateModelBootstrapper(this);
        }

        private static void AddToErrors(string factorName, string factorID, ErrorList errors)
        {
            errors.Add(ErrorLevel.Error,
                string.Format(
                    "Error bootstrapping historical correlation: historical time series for '{0}' not found - check historical archive and check '{1}' is in the correct format 'TYPE.ID,POINT', e.g., 'InterestRate.USD,1m'.",
                    factorID, factorName));
        }

        /// <summary>
        /// Get a time series for a given archive item ID.
        /// </summary>
        private static bool TryGetTimeSeries(IHistoricalDataRetrieval historicalDataRetrieval, ArchiveItemID archiveItemID,
            BootstapperDataRetrievalParameters dataRetrievalParameters, ErrorList errors, out TimeSeriesStructure<string> timeSeries)
        {
            var factorTypeAndID                             = new FactorTypeAndID(archiveItemID.fPriceFactorSubType, archiveItemID.fPriceFactorID);
            Predicate<ExtendedArchiveItemID> pointSelector  = s => StatisticsData.ComparePoints(archiveItemID.fPointID, s.ItemID.fPointID) == 0;
            Func<string, string> idConverter                = s => s;
            
            if (!GenericDataRetrieval.TryGetHistoricalTimeSeriesStructure(historicalDataRetrieval, factorTypeAndID,
                    dataRetrievalParameters, pointSelector, idConverter, errors, out timeSeries))
            {
                timeSeries = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Force Interest Rate Implied Model recalibration.
        /// </summary>
        private bool TryForceInterestRateImpliedModelRecalibration(HullWhite2FactorModelParameters interestRateModelParameters, PriceFactorList priceFactors, IPriceFactor targetPriceFactor,
                                                                   string interestRateID, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errorList)
        {
            string interestRateModelParametersID = interestRateModelParameters.GetKey();

            errorList.Add(ErrorLevel.Info,
                          string.Format(CultureInfo.InvariantCulture,
                                        "Implied Calibration of {0} - forcing recalibration of {1}.", targetPriceFactor.GetKey(), interestRateModelParametersID));

            var marketPriceID = new MarketPriceID(typeof(HullWhite2FactorInterestRateModelPrices).Name, interestRateID);
            MarketPrice marketPrice = bootstrappingData.MarketData.MarketPrices[marketPriceID];

            if (marketPrice == null)
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            string.Format("{0}.{1} not available to calibrate {2}.", marketPriceID.Type, marketPriceID.ID, interestRateModelParametersID)));
                return false;
            }

            BootstrapperSelection bootstrapperSelection;
            if (!bootstrappingData.MarketData.BootstrapperConfig.TryGetValue(typeof(HullWhite2FactorModelParameters), out bootstrapperSelection))
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Unable to recalibrate {0} - no bootstrapper config available.", interestRateModelParametersID));
                return false;
            }

            IBootstrapper bootstrapper;
            bootstrapperSelection.GetMarketPriceIDAndBootstrapper(interestRateModelParameters, out bootstrapper, errorList);

            if (bootstrapper == null)
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Unable to recalibrate {0} - no bootstrapper method available.", interestRateModelParametersID));
                return false;
            }

            if (!bootstrapper.Calculate(interestRateModelParameters, marketPrice, priceFactors, bootstrappingData, log, errorList))
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Unable to recalibrate {0} - using last calibrated model parameters.", interestRateModelParametersID));
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets the interest model parameters.
        /// </summary>
        private bool TryGetInterestModelParameters(PriceFactorList priceFactors, string interestRateID, ErrorList errorList, out HullWhite2FactorModelParameters interestRateModelParameters)
        {
            // Get Alpha and Sigma of the HW 2F Interest Rate Model first factor.
            interestRateModelParameters = priceFactors.Get<HullWhite2FactorModelParameters>(interestRateID);

            if (interestRateModelParameters == null)
            {
                errorList.Add(ErrorLevel.Error,
                              string.Format(CultureInfo.InvariantCulture, "Unable to get HullWhite2FactorModelParameters.{0}.", interestRateID));
                return false;
            }

            return true;
        }

        /// <summary>
        /// Validate only the first factor of the Hull White 2-Factor Interest Rate Model.
        /// </summary>
        private bool ValidateBootstrappedParameters(HullWhite2FactorModelParameters interestRateModelParameters, ErrorList errorList)
        {
            RateCurve sigmaCurve = interestRateModelParameters.Sigma_1;

            string interestRateModelParametersID = interestRateModelParameters.GetKey();
            HullWhiteParameterValidation.ValidateVolatility(interestRateModelParameters.Sigma_1, "Sigma_1", errorList, interestRateModelParametersID);
            interestRateModelParameters.Alpha_1 = HullWhiteParameterValidation.GetValidMeanReversion(interestRateModelParameters.Alpha_1, "Alpha_1", errorList, interestRateModelParametersID);

            double sigma = sigmaCurve[0.0];
            if (sigma < 0.0)
            {
                errorList.Add(ErrorLevel.Error,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Sigma_1 = {0:0.0000} must be positive for {1}.", sigma, interestRateModelParametersID));
            }

            if (errorList.Any(error => error.Level() >= ErrorLevel.Error))
                return false;

            if (sigmaCurve.Count > 1)
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "The calibration assumes a scalar sigma for {0}. Using Sigma_1 = {1:0.0000} at t = 0.",
                                            interestRateModelParametersID, sigmaCurve[0.0]));
            }

            errorList.Add(ErrorLevel.Info, string.Format(CultureInfo.InvariantCulture,
                                                         "Calibrated {0} (Factor 1): Alpha_1 = {1:0.0000}, Sigma_1 = {2:0.0000}.",
                                                         interestRateModelParametersID,
                                                         interestRateModelParameters.Alpha_1,
                                                         interestRateModelParameters.Sigma_1[0.0]));

            return true;
        }
    }

    /// <summary>
    /// Calibrator class for Inflation Rate Model.
    /// </summary>
    /// <typeparam name="THwModelParameters">The type of HW parameters.</typeparam>
    [Serializable]
    public class HullWhiteInflationModelCalibrator<THwModelParameters> : GlobalOptimisationBase
        where THwModelParameters : IHullWhiteModelParameters
    {
        public THwModelParameters fModelParameters;
        public double fModelCorrelation;

        private readonly bool fUseFixedCorrelation;

        /// <summary>
        /// Initialises a new instance of the calibrator.
        /// </summary>
        public HullWhiteInflationModelCalibrator(string inflationMarketPriceID, string modelParametersKey, bool useFixedCorrelation)
        {
            Instruments                 = new List<CalibrationInflationInstrument>();
            InflationMarketPriceID      = inflationMarketPriceID;
            InflationModelParametersID  = modelParametersKey;

            fUseFixedCorrelation        = useFixedCorrelation;
        }

        /// <summary>
        /// ID of Market Price to calibrate to.
        /// </summary>
        public string InflationMarketPriceID { get; set; }

        /// <summary>
        /// ID of Market Price to calibrate to.
        /// </summary>
        public string InflationModelParametersID { get; set; }

        /// <summary>
        /// Model is calibrated to this list of instruments.
        /// </summary>
        public List<CalibrationInflationInstrument> Instruments { get; set; }

        /// <summary>
        /// Add instruments created from list of instrument definitions.
        /// </summary>
        public void CreateInstruments(IEnumerable<CalibrationInflationInstrumentDefinition> instrumentDefinitions, InstrumentSelectionParameters instrumentSelectionParameters, ErrorList errorList)
        {
            foreach (var instrumentDefinition in instrumentDefinitions)
            {
                // Ignore any definition where the market price is 0.0.
                if (!instrumentDefinition.Validate(errorList))
                    continue;

                if (instrumentDefinition.Maturity <= instrumentSelectionParameters.Max_Maturity &&
                    instrumentDefinition.Maturity >= instrumentSelectionParameters.Min_Maturity)
                {
                    Instruments.Add(instrumentDefinition.CreateInstrument());
                }
            }
        }

        /// <summary>
        /// Get discount curves of interest rate and inflation rate.
        /// </summary>
        public bool TryPrepareInstrumentsForValuation(PriceFactorList priceFactorList, ValuationSelector valuationConfig, string inflationRateID, string interestRateID, 
                                                      string priceIndexVolID, ErrorList errorList)
        {
            if (string.IsNullOrWhiteSpace(interestRateID))
            {
                errorList.Add(ErrorLevel.Error,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Implied Calibration of {0} failed - Interest_Rate cannot be empty.", InflationModelParametersID));
                return false;
            }

            // Get interest and inflation rates from the price factor list
            var interestRate = priceFactorList.GetInterface<IInterestRate>(interestRateID);
            Debug.Assert(interestRate != null, "interestRate cannot be null.");

            var inflationRate = priceFactorList.GetInterface<IInflationRate>(new FactorID(inflationRateID));
            Debug.Assert(inflationRate != null, "inflationRate cannot be null.");
            
            // Get Price Index Reference lag.
            IPriceIndexReference indexReference = InflationRate.GetPriceIndexReference(inflationRate.GetReferenceName());

            var priceIndex = priceFactorList.GetInterface<IPriceIndex>(inflationRate.GetPriceIndexID());
            Debug.Assert(priceIndex != null, "priceIndex cannot be null.");

            errorList.Add(ErrorLevel.Info,
                          string.Format(CultureInfo.InvariantCulture,
                                        "Using Price Index Reference {0} for Implied Calibration of {1}.", inflationRate.GetReferenceName(), InflationModelParametersID));

            // Remove all instruments that are not valid for calibration or without a valid market price.
            var invalidInstruments = new List<CalibrationInflationInstrument>();
            var validInstruments = new List<CalibrationInflationInstrument>();

            foreach (var instrument in Instruments)
            {
                instrument.PrepareForValuation(priceFactorList, errorList, interestRate, inflationRate, priceIndex, indexReference);

                // Calculate market price of instrument here using cloned price factor.
                if (instrument.TrySetMarketPrice(priceFactorList, errorList, valuationConfig, interestRate, inflationRate, priceIndexVolID))
                {
                    validInstruments.Add(instrument);
                }
                else
                {
                    invalidInstruments.Add(instrument);
                }
            }

            Instruments = validInstruments;

            if (Instruments.Count == 0)
            {
                errorList.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture,
                                            "Implied Calibration of {0} failed - no valid instrument to calibrate to.", InflationModelParametersID));
                return false;
            }

            if (invalidInstruments.Count > 0)
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "The following instrument definitions in {0} are not valid: {1}.", InflationMarketPriceID, string.Join(";", invalidInstruments)));
            }

            return true;
        }

        /// <summary>
        /// Calibrator needs to optimise over Alpha, Sigma and Correlation.
        /// </summary>
        public override int GetDimension()
        {
            return fUseFixedCorrelation
                ? InflationModelCalibrationOptimisationParameters.DimensionWithKnownCorrelation
                : InflationModelCalibrationOptimisationParameters.DimensionWithUnknownCorrelation;
        }

        /// <summary>
        /// Update the graphs of market/model values.
        /// </summary>
        public void GetCurves(ResultSeriesList graphData, bool needUpdating)
        {
            var marketCurves = new Dictionary<string, Curve>();
            var modelCurves = new Dictionary<string, Curve>();
            var forwardCurves = new Dictionary<string, Curve>();

            var hullWhite1FactorModelParams = fModelParameters as HullWhite1FactorModelParameters;
            if (hullWhite1FactorModelParams == null)
            {
                throw new AnalyticsException(" Null model parameters detected.");
            }
            
            foreach (var instrument in Instruments)
            {
                if (needUpdating)
                    instrument.SetModelPrice(instrument.CalculateModelImpliedPrice(hullWhite1FactorModelParams, hullWhite1FactorModelParams.Alpha, hullWhite1FactorModelParams.Sigma[0.0], fModelCorrelation));

                double expiry = instrument.Maturity;
                string label = instrument.Start.ToString() + " " + instrument.Maturity.ToString();

                if (!marketCurves.ContainsKey(label))
                {
                    marketCurves.Add(label, new Curve());
                    modelCurves.Add(label, new Curve());
                    forwardCurves.Add(label, new Curve());
                }

                marketCurves[label][expiry]  = instrument.MarketPrice;
                modelCurves[label][expiry]   = instrument.GetModelPrice();
                forwardCurves[label][expiry] = instrument.Strike;
            }

            // Add curves to graph data and set axis titles
            graphData.fXAxis.fLabel = "Time (Years)";
            graphData.fYAxis.fLabel = "Value";
            foreach (string label in marketCurves.Select(kvp => kvp.Key))
            {
                graphData.Add(new ResultSeries(string.Format("{0} Inflation: Market Price", label), LineStyle.Solid, marketCurves[label]));
                graphData.Add(new ResultSeries(string.Format("{0} Inflation: Model Price", label), LineStyle.Dashed, modelCurves[label]));
                graphData.Add(new ResultSeries(string.Format("{0} Inflation: ATM Strike", label), LineStyle.Solid, forwardCurves[label]));
            }
        }

        /// <summary>
        /// Calculate error between Model Implied Prices and Market Prices. Return true if successful.
        /// </summary>
        protected override bool TryCalculateError(double[] inflationModelParameters, IGlobalOptimisationData data, out double distance)
        { 
            var sigma = inflationModelParameters[InflationModelCalibrationOptimisationParameters.SigmaIndex];

            // Strict bounds for sigma.
            if (sigma < 0.0)
            {
                distance = double.MaxValue;
                return false;
            }

            double correlation;
            if (fUseFixedCorrelation)
            {
                correlation = GetFixedCorrelation(data);
            }
            else
            {
                correlation = inflationModelParameters[InflationModelCalibrationOptimisationParameters.CorrelationIndex];

                // Strict bounds for correlation.
                if (correlation < -1.0 || correlation > 1.0)
                {
                    distance = double.MaxValue;
                    return false;
                }
            }

            var optimisationData            = (InflationModelCalibrationOptimisationData<THwModelParameters>)data;
            var instrumentsParameters       = optimisationData.Instruments;
            var interestRateModelParameters = optimisationData.InterestRateModelParameters;
            var alpha                       = inflationModelParameters[InflationModelCalibrationOptimisationParameters.AlphaIndex];

            distance = 0.0;
            foreach (var instrument in instrumentsParameters)
            {
                double error = GetError(instrument, interestRateModelParameters, alpha, sigma, correlation);
                distance += error * error;
            }

            return true;
        }

        /// <summary>
        /// Final Diagnostics output based on optimal run.
        /// </summary>
        protected override void OutputFinalDiagnostics(OptimisationRun optimalRun, IGlobalOptimisationData optimisationData, ErrorList errorList)
        {
            double alphaIOptimal    = optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.AlphaIndex];
            double sigmaIOptimal    = optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.SigmaIndex];
            double correlation      = fUseFixedCorrelation
                ? GetFixedCorrelation(optimisationData)
                : optimalRun.LocalMinimum[InflationModelCalibrationOptimisationParameters.CorrelationIndex];
            
            errorList.Add(ErrorLevel.Info,
                          string.Format(CultureInfo.InvariantCulture,
                                        "Calibrated {3}: Alpha = {0:0.0000}, Sigma = {1:0.0000} and Correlation = {2:0.0000}.",
                                        alphaIOptimal, sigmaIOptimal, correlation, InflationModelParametersID));

            var output = new StringBuilder();
            output.Append("Calibrated ");
            output.Append(InflationModelParametersID);
            output.Append(": Calibration error = ");
            output.AppendFormat(CultureInfo.InvariantCulture, "{0:0.000000}", optimalRun.ErrorAtLocalMinimum);
            output.Append(" (");
            output.AppendFormat(CultureInfo.InvariantCulture, "([Instrument], Model Price, %Error):");

            THwModelParameters interestRateModelParameters =
                ((InflationModelCalibrationOptimisationData<THwModelParameters>)optimisationData).InterestRateModelParameters;

            foreach (var instrument in Instruments)
            {
                double error = Percentage.OverPercentagePoint *
                               GetError(instrument, interestRateModelParameters, alphaIOptimal, sigmaIOptimal, correlation);
                double priceBp = BasisPoint.OverBasisPoint * 
                               instrument.CalculateModelImpliedPrice(interestRateModelParameters, alphaIOptimal, sigmaIOptimal, correlation);

                output.AppendFormat(CultureInfo.InvariantCulture, "({0}, {1:0.0} bp, {2:0.00}%);", instrument, priceBp, error);
            }

            // Removing last ";".
            output.Remove(output.Length - 1, 1);

            output.Append(")");
            errorList.Add(ErrorLevel.Info, output.ToString());
        }

        /// <summary>
        /// Return the % error of an instrument between market price and model-implied price.
        /// </summary>
        private double GetError(CalibrationInflationInstrument instrument, THwModelParameters interestRateModelParameters,
                                double alpha, double sigma, double correlation)
        {
            double marketPrice = instrument.MarketPrice;

            Debug.Assert(!double.IsNaN(marketPrice), "The market price of the instrument cannot be NaN.");

            double modelImpliedPrice =
                instrument.CalculateModelImpliedPrice(interestRateModelParameters, alpha, sigma, correlation);

            Debug.Assert(!double.IsNaN(modelImpliedPrice), "The model=implied price of the instrument cannot be NaN.");

            return (marketPrice - modelImpliedPrice) / marketPrice;
        }

        private double GetFixedCorrelation(IGlobalOptimisationData data)
        {
            var optimisationData = (InflationModelCalibrationOptimisationData<THwModelParameters>)data;
            if (optimisationData == null || optimisationData.FixedCorrelation == null)
                throw new AnalyticsException("A known correlation must be supplied to optimiser.");

            return optimisationData.FixedCorrelation.Value;
        }
    }

    /// <summary>
    /// Container class for market data used to calculate model-implied price of instruments.
    /// </summary>
    /// <typeparam name="THwModelParameters">The type of interest rate parameters.</typeparam>
    [Serializable]
    public class InflationModelCalibrationOptimisationData<THwModelParameters> : IGlobalOptimisationData
        where THwModelParameters : IHullWhiteModelParameters
    {
        /// <summary>
        /// Known correlation.
        /// </summary>
        public double? FixedCorrelation { get; set; }

        /// <summary>
        /// List of instruments to calibrate to.
        /// </summary>
        public IEnumerable<CalibrationInflationInstrument> Instruments { get; set; }

        /// <summary>
        /// Model parameter of Interest Rate Model.
        /// </summary>
        public THwModelParameters InterestRateModelParameters { get; set; }

        /// <summary>
        /// Optimisation parameters.
        /// </summary>
        public IGlobalOptimisationParameters OptimisationParameters { get; set; }
    }

    /// <summary>
    /// Optimisation paramters for the Inflation Model Calibration.
    /// </summary>
    [Serializable]
    public class InflationModelCalibrationOptimisationParameters : GlobalOptimisationParametersBase
    {
        public const int DimensionWithKnownCorrelation      = 2;
        public const int DimensionWithUnknownCorrelation    = 3;

        public const int AlphaIndex         = 0;
        public const int SigmaIndex         = 1;
        public const int CorrelationIndex   = 2;

        protected double[] fInitialAlphas;
        protected double[] fInitialSigmas;
        protected double[] fInitialCorrelations;

        private const string DefaultInitialCorrelation  = "-0.5,0.0,0.5";
        private const string DefaultCorrelationBounds   = "[-1.0,1.0]";

        private double fModelAlpha;
        private double fModelSigma;
        private double fModelCorrelation;

        private CorrelationBootstrapperMethod fCorrelationMethod;
        private bool fUseFixedCorrelation;
        private OptimisationBound[] fBounds;

        /// <summary>
        /// Initialise optimisation parameters.
        /// </summary>
        public InflationModelCalibrationOptimisationParameters()
        {
            Use_Last_Model_Parameters       = YesNo.No;
            Use_Simulated_Annealing         = YesNo.Yes;
            Output_Single_Run_Diagnostics   = YesNo.No;

            Downhill_Simplex_Parameters     = new DownhillSimplexParameters();
            Simulated_Annealing_Parameters  = new SimulatedAnnealingParameters();

            Initial_Alpha                   = "0.1,0.5";
            Initial_Sigma                   = "0.01";
            Initial_Correlation             = DefaultInitialCorrelation;

            fUseFixedCorrelation            = false;
            fCorrelationMethod              = CorrelationBootstrapperMethod.Optimize;
            Bounds                          = string.Format("[0.0,10.0],[0.0,10.0],{0}", DefaultCorrelationBounds);
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public InflationModelCalibrationOptimisationParameters(InflationModelCalibrationOptimisationParameters other) : base(other)
        {
            Use_Last_Model_Parameters       = other.Use_Last_Model_Parameters;
            Use_Simulated_Annealing         = other.Use_Simulated_Annealing;
            Output_Single_Run_Diagnostics   = other.Output_Single_Run_Diagnostics;

            Downhill_Simplex_Parameters     = new DownhillSimplexParameters(other.Downhill_Simplex_Parameters);
            Simulated_Annealing_Parameters  = new SimulatedAnnealingParameters(other.Simulated_Annealing_Parameters);

            Initial_Alpha                   = other.Initial_Alpha;
            Initial_Sigma                   = other.Initial_Sigma;
            Initial_Correlation             = other.Initial_Correlation;

            fUseFixedCorrelation            = other.fUseFixedCorrelation;
            fCorrelationMethod              = other.fCorrelationMethod;
            Bounds                          = other.Bounds;
        }

        /// <summary>
        /// Specifies whether to use a known correlation or not.
        /// </summary>
        public CorrelationBootstrapperMethod Correlation_Method
        {
            get
            {
                return fCorrelationMethod;
            }
            set
            {
                if (value != fCorrelationMethod)
                {
                    if (value == CorrelationBootstrapperMethod.Optimize)
                    {
                        fUseFixedCorrelation    = false;
                        fBounds                 = new[] { fBounds[AlphaIndex], fBounds[SigmaIndex], OptimisationBound.Parse(DefaultCorrelationBounds) };
                        Initial_Correlation     = DefaultInitialCorrelation;
                    }
                    else
                    {
                        fUseFixedCorrelation    = true;
                        fBounds                 = new[] { fBounds[AlphaIndex], fBounds[SigmaIndex] };
                        Initial_Correlation     = string.Empty;
                    }
                }

                fCorrelationMethod = value;
            }
        }

        /// <summary>
        /// Specifies whether to use the last calibrated model parameters as initial estimate.
        /// </summary>
        public YesNo Use_Last_Model_Parameters { get; set; }

        /// <summary>
        /// Lower and upper bounds for estimates in the form of tuples.
        /// </summary>
        public string Bounds
        {
            get
            {
                return GlobalOptimisationHelper.ArrayToString(fBounds);
            }
            set
            {
                var parsedBounds = GlobalOptimisationHelper.ParseStringToOptimisationBoundArray(value, GetDimension());
                if (fUseFixedCorrelation && parsedBounds.Length == 2 || !fUseFixedCorrelation && parsedBounds.Length == 3)
                {
                    fBounds = parsedBounds;
                }
                else
                {
                    throw new ArgumentException(fUseFixedCorrelation
                        ? "Bound expected for Alpha and Sigma only."
                        : "Bounds expected for Alpha, Sigma and Correlation.");
                }
            }
        }

        /// <summary>
        /// Initial estimate for Alpha.
        /// </summary>
        public string Initial_Alpha
        {
            get
            {
                return GlobalOptimisationHelper.ArrayToString(fInitialAlphas);
            }
            set
            {
                fInitialAlphas = GlobalOptimisationHelper.ParseStringToDoubleArray(value).ToArray();
            }
        }

        /// <summary>
        /// Initial estimate for Sigma.
        /// </summary>
        public string Initial_Sigma
        {
            get
            {
                return GlobalOptimisationHelper.ArrayToString(fInitialSigmas);
            }
            set
            {
                fInitialSigmas = GlobalOptimisationHelper.ParseStringToDoubleArray(value).ToArray();
            }
        }

        /// <summary>
        /// Initial estimate for Correlation.
        /// </summary>
        public string Initial_Correlation
        {
            get
            {
                return GlobalOptimisationHelper.ArrayToString(fInitialCorrelations);
            }
            set
            {
                fInitialCorrelations = GlobalOptimisationHelper.ParseStringToDoubleArray(value);
            }
        }

        /// <inheritdoc />
        public override int GetDimension()
        {
            return fUseFixedCorrelation ? DimensionWithKnownCorrelation : DimensionWithUnknownCorrelation;
        }

        /// <inheritdoc />
        public override IEnumerable<OptimisationBound> GetBounds()
        {
            return fBounds;
        }

        /// <summary>
        /// Return list of initial starting points.
        /// </summary>
        public override IEnumerable<double[]> GetInitialStartingPoints()
        {
            if (Use_Last_Model_Parameters == YesNo.Yes)
            {
                if (fUseFixedCorrelation)
                    yield return new[] { fModelAlpha, fModelSigma };
                else
                    yield return new[] { fModelAlpha, fModelSigma, fModelCorrelation };

                yield break;
            }

            foreach (var initialAlphaEstimate in fInitialAlphas)
            {
                foreach (var initialSigmaEstimate in fInitialSigmas)
                {
                    if (fUseFixedCorrelation)
                    {
                        yield return new[] { initialAlphaEstimate, initialSigmaEstimate };
                    }
                    else
                    {
                        foreach (var initialCorrelationEstimate in fInitialCorrelations)
                            yield return new[] { initialAlphaEstimate, initialSigmaEstimate, initialCorrelationEstimate };
                    }
                }
            }
        }

        /// <summary>
        /// Set the current inflation rate model parameters.
        /// </summary>
        public virtual void SetCurrentInflationRateModelParameters(double modelAlpha, double modelSigma, double modelInflationCorrelation)
        {
            fModelAlpha         = modelAlpha;
            fModelSigma         = modelSigma;
            fModelCorrelation   = modelInflationCorrelation;
        }

        /// <summary>
        /// Return true if using a fixed correlation, e.g., user-defined or read from historical archive.
        /// </summary>
        public bool UseKnownCorrelation()
        {
            switch (fCorrelationMethod)
            {
                case CorrelationBootstrapperMethod.Optimize:
                    return false;
                case CorrelationBootstrapperMethod.Known:
                    return true;
                case CorrelationBootstrapperMethod.Historical:
                    return true;
                default:
                    throw new AnalyticsException("Unsupported correlation bootstrapper method.");
            }
        }
    }

    /// <summary>
    /// Instrument selection paramters as a nestable input.
    /// </summary>
    [Serializable]
    public class InstrumentSelectionParameters : NestedPresentableObject
    {
        private Period fMinMaturity;
        private Period fMaxMaturity;

        /// <summary>
        /// Initialise optimisation parameters.
        /// </summary>
        public InstrumentSelectionParameters()
        {
            fMinMaturity    = 0.0;
            fMaxMaturity    = 10.0;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public InstrumentSelectionParameters(InstrumentSelectionParameters other)
        {
            fMinMaturity = other.fMinMaturity;
            fMaxMaturity = other.fMaxMaturity;
        }

        /// <summary>
        /// Specifies minimum maturity.
        /// </summary>
        public Period Min_Maturity
        {
            get
            {
                return fMinMaturity;
            }
            set
            {
                if (value > fMaxMaturity)
                    throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture,
                                                               "Min Maturity {0} is greater than Max Maturity {1}.",
                                                               value, fMaxMaturity));
                fMinMaturity = value;
            }
        }

        /// <summary>
        /// Specifies maximum maturity.
        /// </summary>
        public Period Max_Maturity
        {
            get
            {
                return fMaxMaturity;
            }
            set
            {
                if (value < fMinMaturity)
                    throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture,
                                                               "Max Maturity {0} is less than Min Maturity {1}.",
                                                               value, fMinMaturity));
                fMaxMaturity = value;
            }
        }
    }

    /// <summary>
    /// Parameters to calculate a historical correlation.
    /// </summary>
    [Serializable]
    public class HistoricalCorrelationParameters : NestedPresentableObject
    {
        /// <summary>
        /// Initialise a new instance of the parameters.
        /// </summary>
        public HistoricalCorrelationParameters()
        {
            // Data retrieval parameters with a default of 1D for the frequency.
            Data_Retrieval_Parameters = new BootstapperDataRetrievalParameters
            {
                Frequency   = new Term(1),
                Horizon     = string.Empty
            };

            Return_Method = ReturnMethod.Log;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public HistoricalCorrelationParameters(HistoricalCorrelationParameters other)
        {
            Data_Retrieval_Parameters   = new BootstapperDataRetrievalParameters(other.Data_Retrieval_Parameters);
            Return_Method               = other.Return_Method;
        }

        /// <summary>
        /// Parameters to extract market data from historical archive.
        /// </summary>
        public BootstapperDataRetrievalParameters Data_Retrieval_Parameters { get; set; }

        /// <summary>
        /// Return method used to calculate correlation from archive.
        /// </summary>
        public ReturnMethod Return_Method                                   { get; set; }
    }
}