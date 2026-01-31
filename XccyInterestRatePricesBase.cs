/// <summary>
/// Base class for cross-currency interest rate prices.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Design;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices
{
    /// <summary>
    /// Represents a cross-currency yield curve.
    /// </summary>
    [Serializable]
    public abstract class XccyInterestRatePricesBase : InterestRatePricesBase
    {
        private readonly List<string> fCalendarNames = new List<string>();

        /// <summary>
        /// Constructs a new instance of the <see cref="XccyInterestRatePricesBase"/> class.
        /// </summary>
        protected XccyInterestRatePricesBase()
        {
            Foreign_Currency = string.Empty;
            Foreign_Currency_Discount_Rate = string.Empty;
            Foreign_Currency_Forecast_Rate = string.Empty;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="XccyInterestRatePricesBase"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The yield curve that is to be copied.</param>
        protected XccyInterestRatePricesBase(XccyInterestRatePricesBase other)
            : base(other)
        {
            Foreign_Currency = other.Foreign_Currency;
            Foreign_Currency_Discount_Rate = other.Foreign_Currency_Discount_Rate;
            Foreign_Currency_Forecast_Rate = other.Foreign_Currency_Forecast_Rate;
            Calendars = other.Calendars;
        }

        /// <summary>
        /// Gets or sets the foreign currency of the curve.
        /// </summary>
        public string Foreign_Currency { get; set; }

        /// <summary>
        /// Gets or sets the foreign currency forecast rate of the quotes on the curve.
        /// </summary>
        public string Foreign_Currency_Discount_Rate { get; set; }

        /// <summary>
        /// Gets or sets the foreign currency discount rate of the quotes on the curve.
        /// </summary>
        public string Foreign_Currency_Forecast_Rate { get; set; }

        /// <summary>
        /// Calendar to be used for calculation of settlement date of FX Forward deal points.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Calendars
        {
            get { return GetCalendarNames(0); }
            set { SetCalendarNames(0, value); }
        }

        /// <summary>
        /// Return true iff this price requires the dual curve bootstrap method.
        /// </summary>
        public virtual bool IsDualPrice()
        {
            return false;
        }

        /// <summary>
        /// Return the calendar names for the specified calendar type, ensuring that we have sufficient space.
        /// </summary>
        /// <remarks>
        /// For deal types with a Calendars property (or a more specialised property such as Pay_Calendars),
        /// the get method of the Calendars property calls this method.
        /// </remarks>
        protected string GetCalendarNames(int calTypeIndex)
        {
            return DealCalendarUtilityMethods.GetCalendarNames(fCalendarNames, calTypeIndex);
        }

        /// <summary>
        /// Set the given calendar names for the specified calendar type, ensuring that we have sufficient space.
        /// </summary>
        /// <remarks>
        /// For deal types with a Calendars property (or a more specialised property such as Pay_Calendars),
        /// the set method of the Calendars property calls this method.
        /// </remarks>
        protected void SetCalendarNames(int calTypeIndex, string names)
        {
            DealCalendarUtilityMethods.SetCalendarNames(fCalendarNames, calTypeIndex, names);
        }
    }

    /// <summary>
    /// Defines a cross-currency yield curve point for the yield curve.
    /// </summary>
    /// <typeparam name="TIRDeal">The type of benchmark yield curve deal held by the derived class.</typeparam>
    [Serializable]
    public abstract class XccyYieldCurvePoint<TIRDeal> : YieldCurvePointBase<TIRDeal, XccyInterestRatePricesBase>
        where TIRDeal : Deal
    {
        /// <summary>
        /// Constructs a new instance of <see cref="XccyYieldCurvePoint{TIRDeal}"/>
        /// </summary>
        protected XccyYieldCurvePoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="XccyYieldCurvePoint{TIRDeal}"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected XccyYieldCurvePoint(IPointDescriptor descriptor, XccyInterestRatePricesBase parent)
            : base(descriptor, parent)
        {
        }
    }

    /// <summary>
    /// Defines a cross-currency swap point for interest rate prices.
    /// </summary>
    [Serializable]
    public abstract class CurrencySwapPoint : XccyYieldCurvePoint<SwapCurrencyDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CurrencySwapPoint"/> class.
        /// </summary>
        protected CurrencySwapPoint()
        {
            fBenchmarkDeal = new SwapCurrencyDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CurrencySwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected CurrencySwapPoint(TermPointDescriptor descriptor, XccyInterestRatePricesBase parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new SwapCurrencyDeal();
        }

        /// <summary>
        /// Cross currency swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Receive_Margin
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

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.Receive_Margin;
        }

        /// <inheritdoc />
        public override string QuoteDescription()
        {
            return string.Format("Sell {0} {1} Buy {2} {3}{4}{5}bp",
                fBenchmarkDeal.Pay_Currency,
                fBenchmarkDeal.Pay_Frequency,
                fBenchmarkDeal.Receive_Currency,
                fBenchmarkDeal.Receive_Frequency,
                Quoted_Market_Value >= 0 ? "+" : string.Empty,
                Quoted_Market_Value);
        }

        /// <inheritdoc />
        public override double QuoteScalar()
        {
            // margin quoted in pts
            return BasisPoint.OverBasisPoint;
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            var ccySwap = fBenchmarkDeal;
            Period dealPeriod = Period.TermToValue(new Term(Descriptor));
            Period defaultPeriod = new Period("3M");
            Period dealFrequency = dealPeriod > defaultPeriod ? defaultPeriod : dealPeriod;

            ccySwap.Pay_Frequency = dealFrequency;
            ccySwap.Pay_Margin = 0.0;
            ccySwap.Pay_Principal = 1.0;
            ccySwap.Pay_Rate_Type = InterestRateType.Floating;
            ccySwap.Pay_Currency = ParentYieldCurve().Foreign_Currency;
            ccySwap.Pay_Discount_Rate = ParentYieldCurve().Foreign_Currency_Discount_Rate;
            ccySwap.Pay_Interest_Rate = ParentYieldCurve().Foreign_Currency_Forecast_Rate;

            // Initialise ccySwap Receive Interest Rate to the domestic interest rate as it is already built and once hedged
            // we will be indifferent to the forecast rates from this price factor.
            ccySwap.Receive_Frequency = dealFrequency;
            ccySwap.Receive_Margin = 0.0;
            ccySwap.Receive_Principal = 1.0;
            ccySwap.Receive_Rate_Type = InterestRateType.Floating;
            ccySwap.Receive_Currency = ParentYieldCurve().Currency;
            ccySwap.Receive_Discount_Rate = ParentYieldCurve().ID.ID;
            ccySwap.Receive_Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            ccySwap.Principal_Exchange = PrincipalExchange.Maturity;
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // flag the property controlled by Quote_Market_Value as not-for-serialization and not for editting, as we don't want it serialized as a static deal property
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Margin", true, true, false));

            // Don't allow the receive (domestic) interest rate to be edited if this is for a dual curve price because that means it will be assigned in the dual-currency bootstrapper.
            if (Parent() != null && ParentYieldCurve().IsDualPrice())
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Interest_Rate", true, true, false));

            // Hide properties
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Known_Rates", false, false, false));
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            // Validate Deal, build deal skins etc.
            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();
            if (string.IsNullOrWhiteSpace(parentYieldCurve.DiscountRateOrDefaultCurveID()))
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} parent curve Discount Rate and ID are empty", ParentMarketDataID(), Descriptor));

            // Check that the pay principal is valid; the receive principal will have been converted to the spot fx equivalent of pay notional in the calling function.
            var ccySwap = fBenchmarkDeal;
            if (ccySwap.Pay_Principal <= CalcUtils.TINY)
            {
                ccySwap.Pay_Principal = 1.0;
                errors.Add(ErrorLevel.Info, Description + " Pay Principal was non positive. Setting to 1.0");
            }

            ccySwap.Effective_Date = DateAdjuster.Add(baseDate, new Term(parentYieldCurve.Spot_Offset), ccySwap.GetHolidayCalendar());
            ccySwap.Maturity_Date = DateAdjuster.Add(ccySwap.Effective_Date, new Term(Descriptor));

            // Set up currency and Interest Rate properties.
            ccySwap.Pay_Currency = SetPropertyRespectingCurveDefault(ccySwap.Pay_Currency, "Pay Currency", parentYieldCurve.Foreign_Currency, errors, ErrorLevel.Info);
            ccySwap.Pay_Discount_Rate = SetPropertyRespectingCurveDefault(ccySwap.Pay_Discount_Rate, "Pay Discount Rate", parentYieldCurve.Foreign_Currency_Discount_Rate, errors, ErrorLevel.Info);
            ccySwap.Pay_Interest_Rate = SetPropertyRespectingCurveDefault(ccySwap.Pay_Interest_Rate, "Pay Interest Rate", parentYieldCurve.Foreign_Currency_Forecast_Rate, errors, ErrorLevel.Info);

            // No QuoteScalar in this call because Quoted Market Value is in bps which matches the convention of the benchmark deal 
            ccySwap.Receive_Margin = Quoted_Market_Value;
            ccySwap.Receive_Currency = SetPropertyRespectingCurveDefault(ccySwap.Receive_Currency, "Receive Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            ccySwap.Receive_Discount_Rate = SetPropertyRespectingCurveDefault(ccySwap.Receive_Discount_Rate, "Receive Discount Rate", ParentYieldCurve().DiscountRateOrDefaultCurveID(), errors, ErrorLevel.Info);
            
            if (ParentYieldCurve().IsDualPrice())
            {
                // Use the domestic rate even no matter what the current value is.
                ccySwap.Receive_Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            }
            else
            {
                // In the case where domestic interest rate is specified, use the domestic interest rate here as it has already been built and also because
                // once we have hedged out the floating rates we are indifferent to the forecast rates from this price factor.
                string defaultReceiveInterestRate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
                ccySwap.Receive_Interest_Rate = SetPropertyRespectingCurveDefault(ccySwap.Receive_Interest_Rate, "Receive Interest Rate", defaultReceiveInterestRate, errors, ErrorLevel.Info);
            }

            ccySwap.Validate(calendar, staticData, errors);

            return ValidateDependencyOnParentCurve(new List<string> { ccySwap.Pay_Discount_Rate, ccySwap.Pay_Interest_Rate, ccySwap.Receive_Discount_Rate, ccySwap.Receive_Interest_Rate }, errors);
        }
    }
}