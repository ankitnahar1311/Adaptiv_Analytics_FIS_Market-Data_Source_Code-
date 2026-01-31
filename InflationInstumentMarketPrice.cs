using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{    
    /// <summary>
    /// Types of inflation indexed instruments.
    /// </summary>
    [Serializable]
    public enum CalibrationInflationInstrumentType
    {
        Cap, Caplet
    }
    
    /// <summary>
    /// Helper class to price a caplet under the Hull-White 1-Factor Inflation Rate Implied Model.
    /// </summary>
    public static class InflationInstrumentPricingHelper
    {
        /// <summary>
        /// Price inflation cap as an AA deal using AA Valuation Model.
        /// </summary>
        /// <remarks>
        /// Return false if instrument cannot be priced.
        /// </remarks>
        public static bool TryValueInflationInstrument(CalibrationInflationInstrument instrument, 
                                                       PriceFactorList priceFactorList, ErrorList errorList, ValuationSelector valuationConfig, 
                                                       IInterestRate interestRate, IInflationRate inflationRate, string priceIndexVolID, out double pv)
        {
            pv = 0.0;

            InflationOptionCashflowListDeal inflationDeal = instrument.CreateInflationDeal(priceFactorList.BaseDate, interestRate, inflationRate, priceIndexVolID);

            // Calculate market price of inflation instrument using AA Valuation Model.
            var valuationErrorList  = new ErrorList();
            var valuationList       = new ValuationList(valuationConfig, new DealList { inflationDeal }, valuationErrorList);

            valuationList.RegisterFactors(priceFactorList, valuationErrorList);

            if (valuationErrorList.MaxLevel() > ErrorLevel.Info)
            {
                errorList.Add(ErrorLevel.Warning,
                              string.Format(CultureInfo.InvariantCulture,
                                            "Cannot price inflation deal {0} - error in valuation.", inflationDeal));
                return false;
            }
            
            int numScenarios    = priceFactorList.NumScenarios;
            var baseTimeGrid    = new BaseTimeGrid(new List<int> { 0 }, false, false);
            var resultsRequired = new StandardRequiredResults(numScenarios, baseTimeGrid, false);

            valuationList.FullInitialize(priceFactorList, baseTimeGrid, resultsRequired);

            var valuationResults = new ValuationResults(resultsRequired);

            valuationList.AggregateValue(valuationResults, priceFactorList, baseTimeGrid, AggregationMode.Auto, false);

            double pvInBaseCurrency = valuationResults.Results<PVProfiles>().Y[0][0];
            using (var cache = Vector.Cache(numScenarios))
            {
                Vector fx = cache.Get(priceFactorList.GetInterface<IFxRate>(inflationDeal.DealCurrency()).Get(0.0));
                pv = pvInBaseCurrency / fx[0];
            }

            return true;
        }

        /// <summary>
        /// Create an Inflation Option Cashflow List (IOCL) with no cashflow.
        /// </summary>
        public static InflationOptionCashflowListDeal GetEmptyInflationOptionCashflowListDeal(IInterestRate interestRate, IInflationRate inflationRate, string priceIndexVolID)
        {
            var inflationDeal = new InflationOptionCashflowListDeal
            {
                Buy_Sell                = BuySell.Buy,
                Index                   = inflationRate.GetPriceIndexID(),
                Price_Index_Volatility  = priceIndexVolID,
                Currency                = interestRate.GetCurrency(),
                Discount_Rate           = interestRate.GetID().ToCode(),
                Issuer                  = string.Empty,
                Survival_Probability    = string.Empty,
                Recovery_Rate           = string.Empty,
                Repo_Rate               = string.Empty,
                Settlement_Date         = 0.0
            };

            return inflationDeal;
        }
        
        /// <summary>
        /// Create a caplet where the compounding year fraction and the strike are given.
        /// </summary>
        public static CFInflationOption GetCFInflationOption(TDate baseDate, IInflationRate inflationRate, CalibrationCapletInflationInstrument capletInstrument,
                                                             DayCount compoundingDayCount, double strike)
        {
            if (capletInstrument.StartDate < baseDate)
                throw new AnalyticsException("Start Date of an inflation instrument must be on or after Base Date.");

            if (capletInstrument.MaturityDate <= capletInstrument.StartDate)
                throw new AnalyticsException("Maturity Date of an inflation instrument must be after Start Date.");

            double paymentFrequency = CalcUtils.DayCountFraction(capletInstrument.StartDate,
                                                                 capletInstrument.MaturityDate, DayCount.ACT_365);

            TDate startDate     = capletInstrument.StartDate;
            TDate maturityDate  = capletInstrument.MaturityDate;

            // Create an Inflation Option Cashflow (IOC).
            var capletDeal = new CFInflationOption
            {
                Payment_Date            = maturityDate,
                Notional                = 1.0,
                Strike                  = strike,
                Margin                  = 0.0,
                Rate_Multiplier         = 1.0,
                Cap_Floor               = CapFloor.Cap,
                Base_Reference_Date     = startDate,
                Final_Reference_Date    = maturityDate,
                Compounding_Start_Date  = startDate,
                Compounding_End_Date    = maturityDate,
                Compounding_Day_Count   = compoundingDayCount,
                Accrual_Start_Date      = startDate,
                Accrual_End_Date        = maturityDate,
                Accrual_Day_Count       = capletInstrument.AccrualDayCount,
                Payment_Frequency       = paymentFrequency
            };

            // Set accrual year fraction and compounding year fraction.
            capletDeal.PreCloneInitialize(baseDate, inflationRate, null);

            return capletDeal;
        }

        /// <summary>
        /// Get a reference time (relative to the Base Date) given a Price Index Reference convention.
        /// </summary>
        public static double GetReferenceTime(TDate date, TDate baseDate, IPriceIndex priceIndex, IPriceIndexReference indexReference)
        {
            if (indexReference == null) 
                throw new AnalyticsException("Price Index Reference cannot be null.");

            // If no index value dates are provided, we return the base date, i.e., t = 0.
            if (indexReference.IndexValueCount == 0)
            {
                return 0.0;
            }

            TDate referenceDate = indexReference.GetObservationDates(date, priceIndex).First();

            return CalcUtils.DayCountFraction(baseDate, referenceDate, DayCount.ACT_365);
        }
        
        /// <summary>
        /// Calculate the ATM Strike of a Cap.
        /// </summary>
        public static double CalculateCapATMStrike(List<CalibrationCapletInflationInstrument> caplets)
        {
            double numerator    = 0.0;
            double denominator  = 0.0;
            foreach (var caplet in caplets)
            {
                double factor = caplet.AccrualYearFraction * caplet.NominalRateDiscountCurve[caplet.T2];
                numerator   += caplet.Strike * factor;
                denominator += factor;
            }

            return numerator / denominator;
        }

        /// <summary>
        /// Calculate the ATM Strike of a Caplet.
        /// </summary>
        public static double CalculateCapletATMStrike(double tReference1, double tReference2, RateCurve inflationDiscountFactor)
        {
            return inflationDiscountFactor[tReference1] / inflationDiscountFactor[tReference2] - 1.0;
        }

        /// <summary>
        /// We consider only the first factor of the HW 2-Factor Model to calculate the price of a caplet under the Hull White Model.
        /// See Theory Guide for more details about the pricing.
        /// </summary>
        public static double CalculateCapletModelImpliedPrice(CalibrationCapletInflationInstrument caplet, double alpha, double sigma, double alphaI, double sigmaI, double rho, double strike)
        {
            double termF = GetExponentialTermforF(caplet.TReference1, caplet.TReference2, caplet.T2, alpha, sigma, alphaI, sigmaI, rho) *
                           caplet.InflationRateDiscountCurve[caplet.TReference1] / caplet.InflationRateDiscountCurve[caplet.TReference2];
            double termK = (1.0 + strike);
            double stdev = GetStDevCaplet(caplet.TReference1, caplet.TReference2, alphaI, sigmaI);

            return caplet.NominalRateDiscountCurve[caplet.T2] * PricingFunctions.BlackFunction(OptionType.Call, termF, termK, stdev) * caplet.AccrualYearFraction;
        }

        /// <summary>
        /// Returns B, where B = (1 - exp(-alpha * tau) / alpha. See the Theory Guide.
        /// </summary>
        public static double GetB(double alpha, double tau)
        {
            // Handling the case where alpha is small.
            if (Math.Abs(alpha) < CalcUtils.SQRT_DOUBLE_PREC)
                return tau;

            return (1.0 - Math.Exp(-alpha * tau)) / alpha;
        }

        /// <summary>
        /// Calculates the vol of a caplet instrument.
        /// </summary>
        public static double GetStDevCaplet(double t1, double t2, double alphaI, double sigmaI)
        {
            double tau      = t2 - t1;
            double termB    = GetB(alphaI, tau);
            double termBSqr = termB * termB;

            // The term converges when alphaI converges to 0 - derived using L'hopital's Rule in multiple steps. 
            // When Math.Abs(alphaI) < CalcUtils.SQRT_DOUBLE_PREC, term1 = tau^3 / 3.
            double term1 = Math.Abs(alphaI) < CalcUtils.SQRT_DOUBLE_PREC
                               ? Math.Pow(tau, 3.0) / 3.0 :
                               (tau - termB - 0.5 * alphaI * termBSqr) / (alphaI * alphaI);
            double term2 = GetB(2.0 * alphaI, t1) * termBSqr;

            return sigmaI * Math.Sqrt(term1 + term2);
        }

        /// <summary>
        /// Convexity function.
        /// </summary>
        /// <remarks>
        /// We ignore the second factor of the HW 2-F Interest Rate Model, setting alpha2, sigma2, rho12 and rho23 to 0.
        /// </remarks>
        public static double GetConvexityTerm(double t1, double t2, double alpha, double sigma, double alphaI, double sigmaI, double rho)
        {
            // The term converges when alphaI converges to 0 - derived using L'hopital's Rule.
            double term1 = Math.Abs(alphaI) < CalcUtils.SQRT_DOUBLE_PREC
                                   ? (1.0 - Math.Exp(-alpha * t1) * (1.0 + alpha * t1)) / (alpha * alpha)
                                   : (GetB(alpha, t1) - GetB(alphaI + alpha, t1)) / alphaI;

            return sigma * sigmaI * rho * GetB(alpha, t2 - t1) * term1;
        }

        /// <summary>
        /// Returns the exponential part of F(0, t1, t2) - See the Theory Guide.
        /// </summary>
        public static double GetExponentialTermforF(double t1, double t2, double tPay, double alpha, double sigma, double alphaI, double sigmaI, double rho)
        {
            double termB1   = GetB(alphaI, t1);
            double term3    = -0.5 * sigmaI * sigmaI * termB1 * termB1 * GetB(alphaI, t2 - t1);

            return Math.Exp(-GetConvexityTerm(t2, tPay, alpha, sigma, alphaI, sigmaI, rho) +
                            GetConvexityTerm(t1, tPay, alpha, sigma, alphaI, sigmaI, rho) + term3);
        }
    }

    /// <summary>
    /// Specifies the market instruments to which to calibrate/bootstrap the inflation rate model.
    /// </summary>
    [Serializable, DisplayName("Hull-White 1-Factor Inflation Model Prices")]
    public class HullWhite1FactorInflationModelPrices : MarketPrice
    {
        private DoubleNull fKnownCorrelation;

        /// <summary>
        /// Initialise an instance of the class.
        /// </summary>
        public HullWhite1FactorInflationModelPrices()
        {
            Instrument_Definitions          = new DisplayableList<CalibrationInflationInstrumentDefinition>();
            Interest_Rate                   = string.Empty;
            Price_Index_Volatility          = string.Empty;
            fKnownCorrelation               = null;
            Historical_Correlation_Factor_1 = string.Empty;
            Historical_Correlation_Factor_2 = string.Empty;
        }

        /// <summary>
        /// Private constructor for cloning.
        /// </summary>
        private HullWhite1FactorInflationModelPrices(HullWhite1FactorInflationModelPrices other)
        {
            other.CopyTo(this);
        }

        /// <summary>
        /// List of instrument definitions.
        /// </summary>
        public DisplayableList<CalibrationInflationInstrumentDefinition> Instrument_Definitions { get; set; }

        /// <summary>
        /// ID of interest rate.
        /// </summary>
        public string Interest_Rate             { get; set; }

        /// <summary>
        /// ID of price index volatility to be used to calculate the price of an instrument if Market Price = 0 (i.e., not provided).
        /// </summary>
        public string Price_Index_Volatility    { get; set; }

        /// <summary>
        /// Know correlation value.
        /// </summary>
        public DoubleNull Known_Correlation         
        {
            get
            {
                return fKnownCorrelation;
            }
            set
            {
                if (value.Exists)
                {
                    double correl = value.Value;
                    if (correl > 1.0 || correl < -1.0)
                        throw new ArgumentException("Known_Correlation must be a valid value between -1 and 1, inclusive.");
                }

                fKnownCorrelation = value;
            }
        }

        /// <summary>
        /// ID of first historical correlation to read from archive.
        /// </summary>
        public string Historical_Correlation_Factor_1 { get; set; }

        /// <summary>
        /// ID of second historical correlation to read from archive.
        /// </summary>
        public string Historical_Correlation_Factor_2 { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            return new HullWhite1FactorInflationModelPrices(this);
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            var otherMarketDataObject = (HullWhite1FactorInflationModelPrices)other;

            base.CopyTo(other);

            otherMarketDataObject.Historical_Correlation_Factor_1   = Historical_Correlation_Factor_1;
            otherMarketDataObject.Historical_Correlation_Factor_2   = Historical_Correlation_Factor_2;
            otherMarketDataObject.Known_Correlation                 = Known_Correlation;
            otherMarketDataObject.Interest_Rate                     = Interest_Rate;
            otherMarketDataObject.Price_Index_Volatility            = Price_Index_Volatility;
            otherMarketDataObject.Instrument_Definitions            = Instrument_Definitions;
        }

        /// <summary>
        /// Return the known correlation.
        /// </summary>
        public double GetKnownCorrelation()
        {
            if (!fKnownCorrelation.Exists)
                throw new AnalyticsException("Known Correlation is undefined.");

            return fKnownCorrelation.Value;
        }
    }

    /// <summary>
    /// Base class for inflation instruments that the model is calibrated to. 
    /// </summary>
    [Serializable]
    public class CalibrationInflationInstrumentDefinition : IStringConverter
    {
        private Period fStart;
        private Period fMaturity;
        private BasisPoint fMarketPrice;
        private Percentage? fStrike;

        /// <summary>
        /// Initialises an instance of the class.
        /// </summary>
        public CalibrationInflationInstrumentDefinition()
        {
            Start               = new Period("1Y");
            Maturity            = new Period("5Y");
            Strike              = string.Empty; 
            Market_Price        = new BasisPoint(0.0);
            Accrual_Day_Count   = DayCount.ACT_365;
            Instrument_Type     = CalibrationInflationInstrumentType.Cap;
        }

        /// <summary>
        /// Type of instrument.
        /// </summary>
        public CalibrationInflationInstrumentType Instrument_Type { get; set; }

        /// <summary>
        /// Start of instrument.
        /// </summary>
        public Period Start
        {
            get
            {
                return fStart;
            }
            set
            {
                if (value < 0.0)
                    throw new AnalyticsException(
                        string.Format(
                            "Unable to set the Start property of the calibration instrument to {0}. The value must be positive.", value));
                
                fStart = value;
            }
        }

        /// <summary>
        /// Length of instrument - will be used to calculate the number of payments in an instrument with multiple payments.
        /// </summary>
        public Period Maturity
        {
            get
            {
                return fMaturity;
            }
            set
            {
                if (value <= 0.0)
                    throw new AnalyticsException(
                        string.Format(
                            "Unable to set the Maturity property of the calibration instrument to {0}. The value must greater than 0.", value));

                fMaturity = value;
            }
        }

        /// <summary>
        /// Strike - if empty, we will use the ATM strike.
        /// </summary>
        /// <remarks>
        /// When Strike is not set, fStrike = NaN.
        /// </remarks>
        public string Strike
        {
            get
            {
                return fStrike.HasValue ? fStrike.Value.ToString() : string.Empty;
            } 
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    fStrike = null;
                    return;
                }

                fStrike = Percentage.Parse(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// Accrual day count.
        /// </summary>
        public DayCount Accrual_Day_Count   { get; set; }

        /// <summary>
        /// Specified market price in bps.
        /// </summary>
        /// <remarks>
        /// When Market_Price is not set (i.e., left to 0 bps), fMarketPrice = NaN.
        /// </remarks>
        public BasisPoint Market_Price
        {
            get
            {
                return fMarketPrice;
            }
            set
            {
                if (value < 0.0)
                    throw new AnalyticsException(
                        string.Format(
                            "Unable to set the Market_Price property of the calibration instrument to {0}. The value must be positive.", value));

                fMarketPrice = value;
            }
        }

        /// <summary>
        /// Validate instrument properties.
        /// </summary>
        public bool Validate(ErrorList errorList)
        {
            bool isValid = true;

            if (Instrument_Type == CalibrationInflationInstrumentType.Cap && Maturity < 1.0)
            {
                errorList.Add(ErrorLevel.Warning, string.Format("Ignoring invalid instrument {0}: Maturity of Year-on-Year Cap < 1Y.", ToString()));
                isValid =  false;
            }

            return isValid;
        }

        /// <summary>
        /// Create instrument from instrument definition.
        /// </summary>
        /// <remarks>
        /// We only consider year on year cap.
        /// </remarks>
        public virtual CalibrationInflationInstrument CreateInstrument()
        {
            switch (Instrument_Type)
            {
                case CalibrationInflationInstrumentType.Cap:
                    return new CalibrationYearOnYearCapInflationInstrument(Start, Maturity, fStrike, Accrual_Day_Count, fMarketPrice);
                case CalibrationInflationInstrumentType.Caplet:
                    return new CalibrationCapletInflationInstrument(Start, Maturity, fStrike, Accrual_Day_Count, fMarketPrice);
                default:
                    throw new AnalyticsException("Trying to create an unsupported inflation indexed market instrument.");
            }
        }

        /// <inheritdoc />
        public void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        /// <summary>
        /// Copy the properties on this instance to the supplied instance.
        /// </summary>
        public void CopyTo(CalibrationInflationInstrumentDefinition target)
        {
            Ensure.ArgumentNotNull(target, "target");

            target.Start                = Start;
            target.Maturity             = Maturity;
            target.Accrual_Day_Count    = Accrual_Day_Count;
            target.Market_Price         = Market_Price;
        }
    }

    /// <summary>
    /// Market instrument for an Inflation Year-On-Year Cap given a HW-1F Interest Rate Model.
    /// </summary>
    [Serializable]
    public class CalibrationYearOnYearCapInflationInstrument : CalibrationCapInflationInstrument
    {
        public static readonly Period fYearOnYearFrequency = new Period("1Y");

        /// <summary>
        /// Initialises a new instance of the class.
        /// </summary>
        public CalibrationYearOnYearCapInflationInstrument(Period start, Period tenor, Percentage? strike, DayCount accrualDayCount, BasisPoint marketPrice)
            : base(start, tenor, fYearOnYearFrequency, strike, accrualDayCount, marketPrice)
        {
        }

        /// <summary>
        /// Setup cap deal here.
        /// </summary>
        public override InflationOptionCashflowListDeal CreateInflationDeal(TDate baseDate, IInterestRate interestRate, IInflationRate inflationRate, string priceIndexVolID)
        {
            // Create an Inflation Option Cashflow List (IOCL).
            var inflationDeal = InflationInstrumentPricingHelper.GetEmptyInflationOptionCashflowListDeal(interestRate, inflationRate, priceIndexVolID);

            var capletList = inflationDeal.Cashflows.Items;

            // Cap is a set of caplets.
            foreach (var caplet in fCapletInstrumentsList)
            {
                // Compounding year fraction of 1 using Cap Strike.
                CFInflationOption cashflow = InflationInstrumentPricingHelper.GetCFInflationOption(baseDate, inflationRate, caplet, DayCount._1_1, Strike);

                // Replace all caplet Strike with cap Strike (ATM or user-defined).
                cashflow.Strike = Strike;

                capletList.Add(cashflow);
            }

            return inflationDeal;
        }
    }
    
    /// <summary>
    /// Abstract class for an inflation market instrument.
    /// </summary>
    /// <remarks>
    /// Strike and MarketPrice can be NaN until they are set. They are optional parameters of the instrument definition.
    /// </remarks>
    [Serializable]
    public abstract class CalibrationInflationInstrument
    {
        protected double fModelPrice;

        /// <summary>
        /// Initialise an instance of the class.
        /// </summary>
        protected CalibrationInflationInstrument(Period start, Period maturity, Percentage? strike, DayCount dayCount, BasisPoint marketPrice)
        {
            MarketPrice     = marketPrice < CalcUtils.SQRT_DOUBLE_PREC ? double.NaN : (double)marketPrice;
            Start           = start;
            Maturity        = maturity;
            Strike          = strike.HasValue ? (double)strike.Value : double.NaN;
            AccrualDayCount = dayCount;
        }

        /// <summary>
        /// Start of cap instrument.
        /// </summary>
        public Period Start             { get; private set; }

        /// <summary>
        /// Maturity of cap instrument.
        /// </summary>
        public Period Maturity          { get; private set; }
        
        /// <summary>
        /// Strike of cap instrument.
        /// </summary>
        public double Strike            { get; protected set; }

        /// <summary>
        /// Specified market price in bps.
        /// </summary>
        /// <remarks>
        /// When Market_Price is not set (i.e., left to 0 bps), fMarketPrice = NaN.
        /// </remarks>
        public double MarketPrice       { get; protected set; }

        /// <summary>
        /// Accrual day count.
        /// </summary>
        public DayCount AccrualDayCount { get; private set; }

        /// <summary>
        /// Returns model price.
        /// </summary>
        public double GetModelPrice()
        {
            return fModelPrice;
        }

        /// <summary>
        /// Sets model price.
        /// </summary>
        public void SetModelPrice(double value)
        {
            fModelPrice = value;
        }

        /// <summary>
        /// Prepare the instrument for valuation - getting the interest rate and inflation rate discount factors.
        /// </summary>
        public abstract void PrepareForValuation(PriceFactorList priceFactorList, ErrorList errorList, IInterestRate interestRate, 
                                                 IInflationRate inflationRate, IPriceIndex priceIndex, IPriceIndexReference indexReference);

        /// <summary>
        /// Check if instrument is valid for calibration.
        /// </summary>
        public abstract bool IsValidForCalibration();
        
        /// <summary>
        /// Calculates the price of the instrument under the Inflation Rate Model given a HW Interest Rate Model.
        /// </summary>
        public abstract double CalculateModelImpliedPrice(HullWhite2FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho);

        /// <summary>
        /// Calculates the price of the instrument under the Inflation Rate Model given a HW Interest Rate Model.
        /// </summary>
        public abstract double CalculateModelImpliedPrice(HullWhite1FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho);

        /// <summary>
        /// Calculates the price of the instrument under the Inflation Rate Model given a HW Interest Rate Model.
        /// </summary>
        public double CalculateModelImpliedPrice(IHullWhiteModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho)
        {
            var hw1FactorModelParams = interestRateModelParameters as HullWhite1FactorModelParameters;
            if (hw1FactorModelParams != null)
            {
                return CalculateModelImpliedPrice(hw1FactorModelParams, alphaI, sigmaI, rho);
            }

            var hw2FactorModelParams = interestRateModelParameters as HullWhite2FactorModelParameters;
            if (hw2FactorModelParams != null)
            {
                return CalculateModelImpliedPrice(hw2FactorModelParams, alphaI, sigmaI, rho);
            }

            throw new AnalyticsException("Wrong rate model parameters type.");
        }

        /// <summary>
        /// Calculate the market price.
        /// </summary>
        /// <remarks>
        /// If the Market Price is not set and cannot be calculated using the valuation model, it remains NaN and the instrument is then invalid.
        /// </remarks>
        public virtual bool TrySetMarketPrice(PriceFactorList priceFactorList, ErrorList errorList, ValuationSelector valuationConfig,
                                              IInterestRate interestRate, IInflationRate inflationRate, string priceIndexVolID)
        {
            // Check if instrument is valid for calibration first.
            if (!IsValidForCalibration())
                return false;

            // Check if Market Price has already been specified.
            if (!double.IsNaN(MarketPrice))
                return true;

            // Calculating the market price using the AA valuation model.
            double pv;
            if (InflationInstrumentPricingHelper.TryValueInflationInstrument(this, priceFactorList, errorList, valuationConfig,
                                                                             interestRate, inflationRate, priceIndexVolID, out pv))
            {
                MarketPrice = pv;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Setup and return the corresponding inflation deal in AA.
        /// </summary>
        public abstract InflationOptionCashflowListDeal CreateInflationDeal(TDate baseDate, IInterestRate interestRate, IInflationRate inflationRate,
                                                                            string priceIndexVolID);
    }

    /// <summary>
    /// Market instrument for an Inflation Caplet given a HW-1F Interest Rate Model.
    /// </summary>
    [Serializable]
    public class CalibrationCapletInflationInstrument : CalibrationInflationInstrument
    {
        // Default compounding day count.
        private const DayCount DefaultCompoundingDayCount = DayCount.ACT_365;

        /// <summary>
        /// Initialise an instance of the class.
        /// </summary>
        public CalibrationCapletInflationInstrument(Period start, Period maturity, Percentage? strike, DayCount accrualDayCount, BasisPoint marketPrice)
            : base(start, maturity, strike, accrualDayCount, marketPrice)
        {
            T1 = start;
            T2 = maturity;

            NominalRateDiscountCurve    = new RateCurve();
            InflationRateDiscountCurve  = new RateCurve();
        }

        /// <summary>
        /// Time t1.
        /// </summary>
        public double T1                    { get; protected set; }

        /// <summary>
        /// Time t2.
        /// </summary>
        public double T2                    { get; protected set; }

        /// <summary>
        /// Reference time of T1.
        /// </summary>
        public double TReference1           { get; protected set; }

        /// <summary>
        /// Reference time of T2.
        /// </summary>
        public double TReference2           { get; protected set; }

        /// <summary>
        /// Start date.
        /// </summary>
        public TDate StartDate              { get; protected set; }

        /// <summary>
        /// Maturity date.
        /// </summary>
        public TDate MaturityDate           { get; protected set; }

        /// <summary>
        /// Accrual day count.
        /// </summary>
        public double AccrualYearFraction   { get; protected set; }

        /// <summary>
        /// Interest Rate discount curve.
        /// </summary>
        public RateCurve NominalRateDiscountCurve   { get; protected set; }

        /// <summary>
        /// Inflation rate discount curve.
        /// </summary>
        public RateCurve InflationRateDiscountCurve { get; protected set; }

        /// <summary>
        /// Prepare the instrument for valuation - getting the interest rate and inflation rate discount factors.
        /// </summary>
        public override void PrepareForValuation(PriceFactorList priceFactorList, ErrorList errorList, IInterestRate interestRate, 
                                                 IInflationRate inflationRate, IPriceIndex priceIndex, IPriceIndexReference indexReference)
        {
            TDate baseDate  = priceFactorList.BaseDate;

            StartDate       = DateAdjuster.Add(baseDate, Period.ValueToTerm(T1));
            MaturityDate    = DateAdjuster.Add(baseDate, Period.ValueToTerm(T2));

            // Get reference time for T1.
            TReference1 = InflationInstrumentPricingHelper.GetReferenceTime(StartDate, baseDate, inflationRate.GetPriceIndex(), indexReference);

            // No need to prepare the instrument for valuation if caplet cannot be used for calibration.
            if (!IsValidForCalibration())
                return;

            // Get reference time for T2.
            TReference2 = InflationInstrumentPricingHelper.GetReferenceTime(MaturityDate, baseDate, inflationRate.GetPriceIndex(), indexReference);

            // Get required interest and inflation discount factors.
            SetInflationDiscountCurves(inflationRate, new[] { TReference1, TReference2 });
            SetInterestDiscountCurves(interestRate, new[] { T2 });

            // Set accrual year fraction.
            AccrualYearFraction = CalcUtils.DayCountFraction(StartDate, MaturityDate, AccrualDayCount);

            // Set ATM Strike for caplet if strike is not provided.
            if (double.IsNaN(Strike))
                Strike = InflationInstrumentPricingHelper.CalculateCapletATMStrike(TReference1, TReference2, InflationRateDiscountCurve);
        }

        /// <summary>
        /// Description of the instrument.
        /// </summary>
        public override string ToString()
        {
            if (!IsValidForCalibration())
                return string.Format(CultureInfo.InvariantCulture, "[Inflation Caplet {0}, {1}]", Start, Maturity);

            return string.Format(CultureInfo.InvariantCulture, "[Inflation Caplet {0}, {1}, {2:0.000}%, {3:0.0} bp]", Start, Maturity,
                                 Strike * Percentage.OverPercentagePoint, MarketPrice * BasisPoint.OverBasisPoint);
        }

        /// <summary>
        /// We consider only the first factor of the HW 2-Factor Model to calculate the price of a caplet under the Hull White Model.
        /// See Theory Guide for more details about the pricing.
        /// </summary>
        public override double CalculateModelImpliedPrice(HullWhite2FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho)
        {
            double alpha = interestRateModelParameters.Alpha_1;
            double sigma = interestRateModelParameters.Sigma_1[0.0];
            fModelPrice = InflationInstrumentPricingHelper.CalculateCapletModelImpliedPrice(this, alpha, sigma, alphaI, sigmaI, rho, Strike);
            return fModelPrice;
        }

        /// <summary>
        /// We consider only the first factor of the HW 2-Factor Model to calculate the price of a caplet under the Hull White Model.
        /// See Theory Guide for more details about the pricing.
        /// </summary>
        public override double CalculateModelImpliedPrice(HullWhite1FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho)
        {
            double alpha = interestRateModelParameters.Alpha;
            double sigma = interestRateModelParameters.Sigma[0.0];
            fModelPrice = InflationInstrumentPricingHelper.CalculateCapletModelImpliedPrice(this, alpha, sigma, alphaI, sigmaI, rho, Strike);
            return fModelPrice;
        }

        /// <summary>
        /// Setup caplet deal here.
        /// </summary>
        public override InflationOptionCashflowListDeal CreateInflationDeal(TDate baseDate, IInterestRate interestRate, IInflationRate inflationRate, string priceIndexVolID)
        {
            // Create an Inflation Option Cashflow List (IOCL) with a single cashflow.
            var inflationDeal = InflationInstrumentPricingHelper.GetEmptyInflationOptionCashflowListDeal(interestRate, inflationRate, priceIndexVolID);

            inflationDeal.Cashflows.Items.Add(InflationInstrumentPricingHelper.GetCFInflationOption(baseDate, inflationRate, this, DefaultCompoundingDayCount, Strike));

            return inflationDeal;
        }
        
        /// <summary>
        /// Caplet is valid for calibration if T1Reference less or equal to BaseDate.
        /// </summary>
        public override bool IsValidForCalibration()
        {
            return TReference1 > 0.0;
        }
        
        /// <summary>
        /// Set up the inflation discount curves.
        /// </summary>
        /// <remarks>
        /// Given the discount factor is fDiscountFactorI[T] = 1/D_I(0,T) in AA, fDiscountFactorsI[T] = 1 / D_I[0,T].
        /// </remarks>
        protected void SetInflationDiscountCurves(IInflationRate inflationRate, IEnumerable<double> times)
        {
            using (var cache = Vector.Cache(1))
            {
                Vector inflationRateVector = cache.Get();

                foreach (double t in times)
                {
                    // We get the inflation discount factor from the breakeven factor.
                    inflationRate.BreakevenFactor(inflationRateVector, 0.0, t);
                    InflationRateDiscountCurve[t] = 1.0 / inflationRateVector[0];
                }
            }
        }

        /// <summary>
        /// Set up the interest discount curves.
        /// </summary>
        protected void SetInterestDiscountCurves(IInterestRate interestRate, IEnumerable<double> times)
        {
            using (var cache = Vector.Cache(1))
            {
                Vector interestRateVector = cache.Get();

                foreach (double t in times)
                {
                    interestRate.GetValue(interestRateVector, 0.0, t);
                    NominalRateDiscountCurve[t] = interestRateVector[0];
                }
            }
        }
    }

    /// <summary>
    /// Market instrument for an Inflation Cap given a HW-1F Interest Rate Model.
    /// </summary>
    [Serializable]
    public abstract class CalibrationCapInflationInstrument : CalibrationInflationInstrument
    {
        // Cap instrument is a list of non-overlapping caplets.
        protected List<CalibrationCapletInflationInstrument> fCapletInstrumentsList;

        // Frequency of payment.
        protected double fFrequency;

        /// <summary>
        /// Initialise an instance of the class.
        /// </summary>
        protected CalibrationCapInflationInstrument(Period start, Period maturity, Period frequency, Percentage? strike, DayCount accrualDayCount, BasisPoint marketPrice)
            : base(start, maturity, strike, accrualDayCount, marketPrice)
        {
            fCapletInstrumentsList = new List<CalibrationCapletInflationInstrument>();

            fFrequency = frequency;

            var numCoupons = (int)Math.Floor((maturity - start) / frequency);
            for (int i = 0; i < numCoupons; i++)
            {
                double t1 = start + i * frequency;
                double t2 = t1 + frequency;

                // We set the strike to an arbitrary value of 0.0 to ensure the ATM Strike of each caplet is not calculated
                // if the Strike of the cap if specified.
                fCapletInstrumentsList.Add(new CalibrationCapletInflationInstrument(t1, t2, strike, accrualDayCount, double.NaN));
            }
        }

        /// <summary>
        /// Description of the instrument.
        /// </summary>
        public override string ToString()
        {
            if (!IsValidForCalibration())
                return string.Format(CultureInfo.InvariantCulture, "[Inflation Cap {0}, {1}]", Start, Maturity);

            return string.Format(CultureInfo.InvariantCulture, "[Inflation Cap {0}, {1}, {2:0.000}%, {3:0.0} bp]", Start,
                                 Maturity, Strike * Percentage.OverPercentagePoint, MarketPrice * BasisPoint.OverBasisPoint);
        }
        
        /// <summary>
        /// Cap is valid is there is at least 1 valid caplet.
        /// </summary>
        public override bool IsValidForCalibration()
        {
            return fCapletInstrumentsList.Count > 0;
        }

        /// <summary>
        /// Prepare the instrument for valuation - getting the interest rate and inflation rate discount factors.
        /// </summary>
        public override void PrepareForValuation(PriceFactorList priceFactorList, ErrorList errorList, IInterestRate interestRate, IInflationRate inflationRate,
                                                 IPriceIndex priceIndex, IPriceIndexReference indexReference)
        {
            foreach (CalibrationCapletInflationInstrument caplet in fCapletInstrumentsList)
            {
                caplet.PrepareForValuation(priceFactorList, errorList, interestRate, inflationRate, priceIndex, indexReference);
            }

            // Filter out all caplets that are invalid for calibration.
            fCapletInstrumentsList.RemoveAll(item => !item.IsValidForCalibration());
            
            // No need to calculate strike if no valid caplet available for calibration.
            if (!IsValidForCalibration())
                return;

            // Calculate ATM Strike of cap if Strike is not provided.
            if (double.IsNaN(Strike))
                Strike = InflationInstrumentPricingHelper.CalculateCapATMStrike(fCapletInstrumentsList);
        }

        /// <inheritdoc />
        /// <remarks>
        /// Implementation provided assuming a Hull White 1-Factor and a Hull White 2-Factor Interest Rate Model.
        /// </remarks>
        public override double CalculateModelImpliedPrice(HullWhite2FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho)
        {
            double alpha = interestRateModelParameters.Alpha_1;
            double sigma = interestRateModelParameters.Sigma_1[0.0];

            fModelPrice = fCapletInstrumentsList.Sum(caplet =>
                    InflationInstrumentPricingHelper.CalculateCapletModelImpliedPrice(caplet, alpha, sigma, alphaI, sigmaI, rho, Strike));

            return fModelPrice;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Implementation provided assuming a Hull White 1-Factor and a Hull White 1-Factor Interest Rate Model.
        /// </remarks>
        public override double CalculateModelImpliedPrice(HullWhite1FactorModelParameters interestRateModelParameters, double alphaI, double sigmaI, double rho)
        {
            double alpha = interestRateModelParameters.Alpha;
            double sigma = interestRateModelParameters.Sigma[0.0];
            fModelPrice = fCapletInstrumentsList.Sum(caplet =>
                    InflationInstrumentPricingHelper.CalculateCapletModelImpliedPrice(caplet, alpha, sigma, alphaI, sigmaI, rho, Strike));

            return fModelPrice;
        }
    }
}