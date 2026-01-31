/// <summary>
/// Market data to calibrate interest rates to match given market basis swap rates. 
/// This is intended to be used for bootstrapping discount curves for basis swaps
/// in markets that have quoted OIS but are collateralized in the foreign currency
/// in a cross-currency context. The foreign currency must have quoted OIS.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices
{
    /// <summary>
    /// Represents a discount yield curve to be bootstrapped from cross-currency prices.
    /// </summary>
    [DisplayName("Cross-currency Interest Rate Prices")]
    [Serializable]
    public class XccyInterestRatePrices : XccyInterestRatePricesBase
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="XccyInterestRatePrices"/> class.
        /// </summary>
        public XccyInterestRatePrices()
        {
            Forecast_Rate = string.Empty;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="XccyInterestRatePrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The yield curve that is to be copied.</param>
        public XccyInterestRatePrices(XccyInterestRatePrices other)
            : base(other)
        {
            Forecast_Rate = other.Forecast_Rate;
        }

        /// <summary>
        /// Gets or sets the forecast rate of the quotes on the curve.
        /// </summary>
        [NonMandatory]
        public string Forecast_Rate { get; set; }

        /// <inheritdoc />
        [TimeSeriesData(HistoricalName = "XccyInterestRatePrices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get
            {
                return this;
            }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            return new XccyInterestRatePrices(this);
        }

        /// <inheritdoc />
        public override string ForecastRateOrDefaultCurveID()
        {
            return string.IsNullOrWhiteSpace(Forecast_Rate) ? ID.ID : Forecast_Rate;
        }

        /// <inheritdoc />
        public override void ChangePriceFactorReferences(Type factorType, string oldId, string newId)
        {
            base.ChangePriceFactorReferences(factorType, oldId, newId);

            if (factorType.Name == "InterestRate")
            {
                if (Forecast_Rate == oldId)
                    Forecast_Rate = newId;
            }
        }
    }

    /// <summary>
    /// Defines a cross-currency swap point for the cross-currency interest rate price.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(XccyInterestRatePrices), typeof(SwapCurrencyDeal), PointDescriptorType.Term)]
    [DisplayName("Currency Swap Point")]
    public class XccyCurrencySwapPoint : CurrencySwapPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="XccyCurrencySwapPoint"/> class.
        /// </summary>
        public XccyCurrencySwapPoint()
            : base()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="XccyCurrencySwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public XccyCurrencySwapPoint(TermPointDescriptor descriptor, XccyInterestRatePrices parent)
            : base(descriptor, parent)
        {
        }
    }

    /// <summary>
    /// Defines a Forward FX point for the cross-currency interest rate price
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(XccyInterestRatePrices), typeof(FXForwardDeal), PointDescriptorType.ExtendedTerm)]
    [DisplayName("FX Forward Point")]
    public class ForwardFXPoint : XccyYieldCurvePoint<FXForwardDeal>, IBenchmarkPointParallelShiftSupport
    {
        // Interest Rate sensitivity date is the end of the rate sampling period.
        private TDate fSensitivityDate = new TDate(0);

        /// <summary>
        /// Constructs a new instance of the <see cref="ForwardFXPoint"/> class.
        /// </summary>
        public ForwardFXPoint()
        {
            fBenchmarkDeal = new FXForwardDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="ForwardFXPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public ForwardFXPoint(ExtendedTermPointDescriptor descriptor, XccyInterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new FXForwardDeal();
        }

        /// <summary>
        /// FX Forward quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Buy_Amount,
            Forward_Points
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <inheritdoc />
        public override double Quoted_Market_Value { get; set; }

        /// <inheritdoc />
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <inheritdoc />
        public override TDate PriceFactorSensitivityDate()
        {
            if (fSensitivityDate == 0.0)
                throw new AnalyticsException("Logic error - cannot obtain Maturity Date before call to TryResolve");

            return fSensitivityDate;
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.Forward_Points;
        }

        /// <inheritdoc />
        public override string QuoteDescription()
        {
            if (Quote_Type == QuoteTypes.Buy_Amount)
                return string.Format("Sell {0} {1} Buy {2} {3}",
                    fBenchmarkDeal.Sell_Currency,
                    fBenchmarkDeal.Sell_Amount,
                    fBenchmarkDeal.Buy_Currency,
                    fBenchmarkDeal.Buy_Amount);

            return string.Format("Sell {0} {1} Buy {2} Spot{3}{4}",
                fBenchmarkDeal.Sell_Currency,
                fBenchmarkDeal.Sell_Amount,
                fBenchmarkDeal.Buy_Currency,
                Quoted_Market_Value > 0 ? "+" : "",
                Quoted_Market_Value / QuoteScalar());
        }

        /// <inheritdoc />
        public override double QuoteScalar()
        {
            return Quote_Type == QuoteTypes.Buy_Amount
                ? 1.0                           // quote is buy amount
                : BasisPoint.OverBasisPoint;    // quote is forward basis in bps
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            var fxForward = fBenchmarkDeal;

            fxForward.Sell_Currency = ParentYieldCurve().Currency;
            fxForward.Sell_Amount = 1.0;
            fxForward.Sell_Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();

            fxForward.Buy_Currency = ParentYieldCurve().Foreign_Currency;
            fxForward.Buy_Amount = 1.0;
            fxForward.Buy_Discount_Rate = ParentYieldCurve().Foreign_Currency_Discount_Rate;
        }

        /// <inheritdoc />
        public override void SetCalendarData(IBenchmarkDealCurve parentCurve, ICalendarData calendarData)
        {
            var fxForward = fBenchmarkDeal;

            var parentYieldCurve = parentCurve as XccyInterestRatePricesBase;

            if (parentYieldCurve == null)
                throw new InvalidCastException("Expected a XccyInterestRatePricesBase class.");

            fxForward.SetCalendarNames(0, parentYieldCurve.Calendars);
            fxForward.InitialiseHolidayCalendars(calendarData);
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // flag the properties controlled by Quote_Market_Value and the point ID as not-for-serialization and not for editting, as we don't want it serialized as a static deal property
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Amount", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));
        }

        /// <summary>
        /// Calculates and return the settlement date.
        /// </summary>
        internal static TDate GetSettlementDate(double baseDate, string descriptor, int spotOffset, IHolidayCalendar holCal)
        {
            var pointTerm = new ExtendedTerm(descriptor);
            var daysToBeAdded = pointTerm.EffectiveDateOffset(spotOffset);
            var spotDate = DateAdjuster.Add(baseDate, daysToBeAdded, holCal);

            return DateAdjuster.Add(spotDate, pointTerm.TermForMaturityDate(), holCal);
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0)
                baseDate = DateTime.Today.ToOADate();

            // Validate Deal, build deal skins etc.
            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();
            if (string.IsNullOrWhiteSpace(parentYieldCurve.DiscountRateOrDefaultCurveID()))
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} parent curve Discount Rate and ID are empty", ParentMarketDataID(), Descriptor));

            // Check that the sell amount is valid; the buy amount will have been converted to the spot fx equivalent of pay notional in the calling function.
            var fxForward = fBenchmarkDeal;
            if (fxForward.Sell_Amount <= CalcUtils.TINY)
            {
                fxForward.Sell_Amount = 1.0;
                errors.Add(ErrorLevel.Info, Description + " Sell Amount was non positive. Setting to 1.0");
            }

            ValidateSpotOffset(errors, parentYieldCurve);

            fxForward.Settlement_Date = GetSettlementDate(baseDate, Descriptor, parentYieldCurve.Spot_Offset, fxForward.GetHolidayCalendar());

            // Sensitivity date is the end of the rate sampling period.
            fSensitivityDate = fxForward.Settlement_Date;

            // Set up currency and Interest Rate properties.
            fxForward.Sell_Currency = SetPropertyRespectingCurveDefault(fxForward.Sell_Currency, "Sell Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            fxForward.Sell_Discount_Rate = SetPropertyRespectingCurveDefault(fxForward.Sell_Discount_Rate, "Sell Discount Rate", string.Empty, errors, ErrorLevel.Info);

            fxForward.Buy_Currency = SetPropertyRespectingCurveDefault(fxForward.Buy_Currency, "Buy Currency", parentYieldCurve.Foreign_Currency, errors, ErrorLevel.Info);
            fxForward.Buy_Discount_Rate = SetPropertyRespectingCurveDefault(fxForward.Buy_Discount_Rate, "Buy Discount Rate", parentYieldCurve.Foreign_Currency_Discount_Rate, errors, ErrorLevel.Info);

            fxForward.Validate(calendar, staticData, errors);

            return ValidateDependencyOnParentCurve(new List<string> { fxForward.Buy_Discount_Rate, fxForward.Sell_Discount_Rate }, errors);
        }

        /// <inheritdoc />
        protected override void DoCloneProperties(IBenchmarkDealCurvePoint other)
        {
            base.DoCloneProperties(other);
            var fxPoint = other as ForwardFXPoint;
            fxPoint.fSensitivityDate = fSensitivityDate;
        }
    }

    /// <summary>
    /// Bootstraps a domestic discount curve from cross-currency interest rate prices.
    /// </summary>
    [Serializable]
    public class XccyInterestRateBootstrapper : InterestRateBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(XccyInterestRatePrices);
            }
        }
    }
}