/// <summary>
/// Market data to calibrate interest rates to match given market swap rates, deposits, futures and bond prices/yields. 
/// This is intended to be used for bootstrapping yield curves. 
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices
{
    /// <summary>
    /// Represents a yield curve to be bootstrapped from single-currency market prices.
    /// </summary>
    [Serializable]
    public class InterestRatePrices : InterestRatePricesBase
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRatePrices"/> class.
        /// </summary>
        public InterestRatePrices()
        {
            Discount_Rate = string.Empty;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRatePrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The yield curve that is to be copied.</param>
        public InterestRatePrices(InterestRatePrices other)
            : base(other)
        {
            Discount_Rate = other.Discount_Rate;
            Forecast_Rate = other.Forecast_Rate;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public enum PointPriority
        {
            InterestRateFuture = 1,
            FixedRateDeposit,
            FRA,
            BasisSwap,
            OvernightIndexSwap,
            InterestRateSwapPoint,
            OvernightIndexBasisSwap,
            SpreadPoint,
            Bond,
        }

        /// <summary>
        /// Gets or sets the discount rate of the quotes on the curve.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate { get; set; }

        /// <summary>
        /// Gets or sets the forecast rate of the quotes on the curve.
        /// </summary>
        [NonMandatory]
        public string Forecast_Rate { get; set; }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "InterestRatePrices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get
            {
                return this;
            }
        }

        /// <summary>
        /// Makes a clone of this yield curve.
        /// </summary>
        /// <returns>A clone of this yield curve.</returns>
        public override MarketPrice Clone()
        {
            return new InterestRatePrices(this);
        }

        /// <inheritdoc />
        public override string DiscountRateOrDefaultCurveID()
        {
            return string.IsNullOrWhiteSpace(Discount_Rate) ? ID.ID : Discount_Rate;
        }

        /// <inheritdoc />
        public override string ForecastRateOrDefaultCurveID()
        {
            return string.IsNullOrWhiteSpace(Forecast_Rate) ? ID.ID : Forecast_Rate;
        }

        /// <summary>
        /// Replace all references in this to the price factor identified by 'factorType' and 'oldId' to 'newId'.
        /// </summary>
        public override void ChangePriceFactorReferences(Type factorType, string oldId, string newId)
        {
            base.ChangePriceFactorReferences(factorType, oldId, newId);

            if (factorType.Name == "InterestRate")
            {
                if (Discount_Rate == oldId)
                    Discount_Rate = newId;

                if (Forecast_Rate == oldId)
                    Forecast_Rate = newId;
            }
        }

        /// <summary>
        /// Sets the discount rate of this and all underlying bootstrapping instruments to given discount rate.
        /// </summary>
        public void SetDiscountRates(string discountRate)
        {
            Discount_Rate = discountRate;

            // Loop over all points in zero market data
            foreach (var point in this)
            {
                ((IYieldCurveDeal)(point.Deal)).SetDiscountRates(discountRate);
            }
        }
    }

    /// <summary>
    /// Defines a yield curve point for the interest rate yield curve.
    /// </summary>
    /// <typeparam name="TIRDeal">The type of benchmark yield curve deal held by the derived class.  Must be a class derived from InterestRateSwap.</typeparam>
    [Serializable]
    public abstract class YieldCurvePoint<TIRDeal> : YieldCurvePointBase<TIRDeal, InterestRatePrices>
        where TIRDeal : Deal
    {
        /// <summary>
        /// Constructs a new instance of <see cref="YieldCurvePoint{TIRDeal}"/>
        /// </summary>
        protected YieldCurvePoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="YieldCurvePoint{T}"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected YieldCurvePoint(IPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
        }
    }

    /// <summary>
    /// Defines an interest rate swap point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(SwapInterestDeal), PointDescriptorType.Term)]
    public class InterestRateSwapPoint : YieldCurvePoint<SwapInterestDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRateSwapPoint"/> class.
        /// </summary>
        public InterestRateSwapPoint()
        {
            fBenchmarkDeal = new SwapInterestDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRateSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public InterestRateSwapPoint(TermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new SwapInterestDeal();
        }

        /// <summary>
        /// Swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            ATM
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a credit curve it would be the credit spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Return true if the discounting rate is the unknown curve and therefore contributes to the sensitivity date
        /// a <see cref="CFFloatingInterestListDeal"/>
        /// </summary>
        public override bool CheckSensitivityDateForDiscountRate()
        {
            return fBenchmarkDeal.Discount_Rate == ParentMarketDataID();
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.ATM;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.InterestRateSwapPoint;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("IRSwap {0} {1}", QuoteType(), Quoted_Market_Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // atm quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            if (fBenchmarkDeal == null)
                return;

            var swap = fBenchmarkDeal;
            swap.Principal = 1.0;
            swap.Pay_Rate_Type = InterestRateType.Fixed;
            swap.Currency = ParentYieldCurve().Currency;
            swap.Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            swap.Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            swap.Pay_Frequency = 0.25;
            swap.Receive_Frequency = 0.25;
            swap.Index_Tenor = 0.25;
            swap.Index_Frequency = 0.25;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Swap_Rate is calculated from Quoted_Market_Value.
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Type", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Swap_Rate", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Penultimate_Coupon_Date", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Discount_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();

            var swap = fBenchmarkDeal;
            swap.Principal = 1.0;
            swap.Swap_Rate = Quoted_Market_Value;
            swap.Effective_Date = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, swap.GetHolidayCalendar());
            swap.Maturity_Date = DateAdjuster.Add(swap.Effective_Date, new Term(Descriptor));

            // Set up currency and Interest Rate properties.
            swap.Currency = SetPropertyRespectingCurveDefault(swap.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            swap.Discount_Rate = SetPropertyRespectingCurveDefault(swap.Discount_Rate, "Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            swap.Interest_Rate = SetPropertyRespectingCurveDefault(swap.Interest_Rate, "Interest Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { swap.Discount_Rate, swap.Interest_Rate }, errors);
        }
    }

    /// <summary>
    /// Defines an overnight index swap point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(OISDeal), PointDescriptorType.Term)]
    public class OvernightIndexSwapPoint : YieldCurvePoint<OISDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="OvernightIndexSwapPoint"/> class.
        /// </summary>
        public OvernightIndexSwapPoint()
        {
            fBenchmarkDeal = new OISDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="OvernightIndexSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public OvernightIndexSwapPoint(TermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new OISDeal();
        }

        /// <summary>
        /// Swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            ATM
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a credit curve it would be the credit spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.ATM;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.OvernightIndexSwap;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("OIS {0} {1}", QuoteType(), Quoted_Market_Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // ATM are quoted in points.
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Return true if the discounting rate is the unknown curve and therefore contributes to the sensitivity date
        /// a <see cref="CFFloatingInterestListDeal"/>
        /// </summary>
        public override bool CheckSensitivityDateForDiscountRate()
        {
            return fBenchmarkDeal.Discount_Rate == ParentMarketDataID();
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            if (fBenchmarkDeal == null)
                return;

            var ois = fBenchmarkDeal;
            ois.Principal = 1.0;
            ois.Pay_Rate_Type = InterestRateType.Fixed;
            ois.Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            ois.Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            ois.Pay_Frequency = 0.25;
            ois.Receive_Frequency = 0.25;
            ois.Currency = ParentYieldCurve().Currency;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Swap_Rate is calculated from Quoted_Market_Value.
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Type", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Swap_Rate", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Rate_Multiplier", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Known_Rates", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, false));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Discount_Rate", true, true, false));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();

            var ois = fBenchmarkDeal;
            ois.Principal = 1.0;
            ois.Swap_Rate = Quoted_Market_Value;
            ois.Effective_Date = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, ois.GetHolidayCalendar());
            ois.Maturity_Date = DateAdjuster.Add(ois.Effective_Date, new Term(Descriptor));

            // Set up currency and Interest Rate properties.
            ois.Currency = SetPropertyRespectingCurveDefault(ois.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            ois.Discount_Rate = SetPropertyRespectingCurveDefault(ois.Discount_Rate, "Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            ois.Interest_Rate = SetPropertyRespectingCurveDefault(ois.Interest_Rate, "Interest Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { ois.Discount_Rate, ois.Interest_Rate }, errors);
        }
    }

    /// <summary>
    /// Defines a IR deposit point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(DepositDeal), PointDescriptorType.ExtendedTerm)]
    public class FixedRateDepositPoint : YieldCurvePoint<DepositDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="FixedRateDepositPoint"/> class.
        /// </summary>
        public FixedRateDepositPoint()
        {
            fBenchmarkDeal = new DepositDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="FixedRateDepositPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public FixedRateDepositPoint(ExtendedTermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new DepositDeal();
        }

        /// <summary>
        /// Swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            ATM
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.FixedRateDeposit;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("IRDeposit {0} {1}", QuoteType(), Quoted_Market_Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // atm quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.ATM;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            DepositDeal deposit = fBenchmarkDeal;
            deposit.Amount = 1.0;
            deposit.Currency = ParentYieldCurve().Currency;
            deposit.Discount_Rate = string.Empty;
            deposit.Payment_Frequency = Term.IsValid(Descriptor) ? new Period(Descriptor) : new Period("1D");
            deposit.Payment_Timing = PaymentTiming3.End;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Interest_Rate is calculated from Quoted_Market_Value.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amount", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("FX_Reset_Offset", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate_Schedule", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Known_FX_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Rate_Currency", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Penultimate_Coupon_Date", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Discount_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();

            var deposit = fBenchmarkDeal;
            deposit.Amount = 1.0;
            deposit.Interest_Rate = Quoted_Market_Value;

            ValidateSpotOffset(errors, parentYieldCurve);

            var pointTerm = new ExtendedTerm(Descriptor);
            deposit.Effective_Date = DateAdjuster.Add(baseDate, pointTerm.EffectiveDateOffset(parentYieldCurve.Spot_Offset), deposit.GetHolidayCalendar());
                deposit.Maturity_Date = DateAdjuster.Add(deposit.Effective_Date, pointTerm.TermForMaturityDate(), 1, deposit.GetHolidayCalendar(), DateAdjustmentMethod.None);

            if (string.IsNullOrWhiteSpace(deposit.Currency))
                deposit.Currency = parentYieldCurve.Currency;
            else if (deposit.Currency != parentYieldCurve.Currency)
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} currency {2} differs from parent curve currency {3}", ParentMarketDataID(), Descriptor, deposit.Currency, parentYieldCurve.Currency));

            // Set up currency and Interest Rate properties.
            deposit.Currency = SetPropertyRespectingCurveDefault(deposit.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            deposit.Discount_Rate = SetPropertyRespectingCurveDefault(deposit.Discount_Rate, "Discount Rate", string.Empty, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { deposit.Discount_Rate }, errors);
        }
    }

    /// <summary>
    /// Defines a FRA point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(FRADeal), PointDescriptorType.FRAQuote)]
    [DisplayName("FRA Point")]
    public class FRAPoint : YieldCurvePoint<FRADeal>, IBenchmarkPointParallelShiftSupport
    {
        private const int DefaultTenor = 3;

        // Interest Rate sensitivity date is the end of the rate sampling period.
        private TDate fSensitivityDate = new TDate(0);

        /// <summary>
        /// Constructs a new instance of the <see cref="FRAPoint"/> class.
        /// </summary>
        public FRAPoint()
        {
            fBenchmarkDeal = new FRADeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="FRAPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public FRAPoint(FraPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new FRADeal();
        }

        /// <summary>
        /// FRA quote types.
        /// </summary>
        public enum QuoteTypes
        {
            ATM
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.FRA;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("FRA {0} {1}", QuoteType(), Quoted_Market_Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Return the date the price factor is sensitive to for a point and its underlying instrument.
        /// Usually, but not always, the EndDate of the underlying instrument. For example, an Interest Rate Future
        /// defines the interest rate up to the end of the sampling period rather than Future expiry date.
        /// This is finalized by TryResolve. 
        /// </summary>
        public override TDate PriceFactorSensitivityDate()
        {
            if (fSensitivityDate == 0.0)
                throw new AnalyticsException("Logic error - cannot obtain Maturity Date before call to TryResolve");

            return fSensitivityDate;
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // atm quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.ATM;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            FRADeal fraDeal         = fBenchmarkDeal;
            fraDeal.Principal       = 1.0;
            fraDeal.Currency        = ParentYieldCurve().Currency;
            fraDeal.Discount_Rate   = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            fraDeal.Interest_Rate   = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            fraDeal.Payment_Timing  = PaymentTiming3.Discounted;
            fraDeal.Use_Known_Rate  = YesNo.No;
            fraDeal.Borrower_Lender = BorrowerLender.Borrower;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("FRA_Rate", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Borrower_Lender", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Use_Known_Rate", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Known_Rate", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Discount_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();

            var fra = fBenchmarkDeal;
            fra.Principal = 1.0;
            fra.FRA_Rate = Quoted_Market_Value;

            var tenor = DefaultTenor;
            GeneralizedInterestRateTerm generalizedTerm;
            if (!GeneralizedInterestRateTerm.TryParse(Descriptor, out generalizedTerm))
            {
                int effectiveMonth;
                int maturityMonth;
                if (FraPointTerm.TryParseFraPointTerm(Descriptor, out effectiveMonth, out maturityMonth))
                {
                    generalizedTerm = new GeneralizedInterestRateTerm(effectiveMonth.ToString(CultureInfo.InvariantCulture) + Term.MonthChar);
                    tenor = maturityMonth - effectiveMonth;
                }
            }

            TDate spotDate = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, fra.GetHolidayCalendar());
            fra.Effective_Date = generalizedTerm.MaturityDate(spotDate, fra.GetHolidayCalendar());

            // Maturity_Date = Effective_Date + tenor
            fra.Maturity_Date = DateAdjuster.Add(fra.Effective_Date, new Term(0, tenor, 0, 0), fra.GetHolidayCalendar());

            // Sensitivity date is the end of the rate sampling period.
            fSensitivityDate = (fra.Payment_Timing == PaymentTiming3.Begin || fra.Payment_Timing == PaymentTiming3.Discounted) ? fra.Maturity_Date : fra.Effective_Date;

            // Set up currency and Interest Rate properties.
            fra.Currency = SetPropertyRespectingCurveDefault(fra.Currency, "Currency", parentYieldCurve.Currency, errors);
            fra.Discount_Rate = SetPropertyRespectingCurveDefault(fra.Discount_Rate, "Discount Rate", parentYieldCurve.Discount_Rate, errors);
            fra.Interest_Rate = SetPropertyRespectingCurveDefault(fra.Interest_Rate, "Interest Rate", parentYieldCurve.Forecast_Rate, errors);

            return ValidateDependencyOnParentCurve(new List<string> { fra.Discount_Rate, fra.Interest_Rate }, errors);
        }

        /// <inheritdoc />
        protected override void DoCloneProperties(IBenchmarkDealCurvePoint other)
        {
            base.DoCloneProperties(other);
            var fraPoint = other as FRAPoint;
            fraPoint.fSensitivityDate = fSensitivityDate;
        }
    }

    /// <summary>
    /// Defines a IR future point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(IRFuture), PointDescriptorType.IRFutureTerm)]
    public class InterestRateFuturePoint : YieldCurvePoint<IRFuture>, IBenchmarkPointParallelShiftSupport
    {
        // Interest Rate sensitivity date is the end of the rate sampling period.
        private TDate fSensitivityDate = new TDate(0);

        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRateFuturePoint"/> class.
        /// </summary>
        public InterestRateFuturePoint()
        {
            fBenchmarkDeal = new IRFuture();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRateFuturePoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public InterestRateFuturePoint(IRFuturePointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new IRFuture();
        }

        /// <summary>
        /// Swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Price
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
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
            Quote_Type = QuoteTypes.Price;
        }

        /// <summary>
        /// Return relative size of bump to contibute to parallel shift
        /// For example, for interest rates 1.0 for ATM and -1.0 for futures quotes. 
        /// </summary>
        public override double ParallelShift()
        {
            return -1;
        }

        /// <summary>
        /// Return the date the price factor is sensitive to for a point and its underlying instrument.
        /// Usually, but not always, the EndDate of the underlying instrument. For example, an Interest Rate Future
        /// defines the interest rate up to the end of the sampling period rather than Future expiry date.
        /// This is finalized by TryResolve. 
        /// </summary>
        public override TDate PriceFactorSensitivityDate()
        {
            if (fSensitivityDate == 0.0)
                throw new AnalyticsException("Logic error - cannot obtain Maturity Date before call to TryResolve");

            return fSensitivityDate;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.InterestRateFuture;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("IRFuture {0} {1}", QuoteType(), Quoted_Market_Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            if (fBenchmarkDeal == null)
                throw new InvalidOperationException("No benchmark deal");

            var irFuture = fBenchmarkDeal;
            irFuture.Contract_Size = 1.0;
            irFuture.Units = 1.0;
            irFuture.Forecast_Rate = string.Empty;
            irFuture.Currency = ParentYieldCurve().Currency;
            irFuture.Tenor = 0.25;
            irFuture.Day_Count = DayCount.ACT_360;
            irFuture.Contract = string.Empty;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Expiry_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Price", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Units", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Contract", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var irFuture = fBenchmarkDeal;
            irFuture.Units = 1.0;
            irFuture.Contract = string.Empty;
            irFuture.Price = Quoted_Market_Value;

            var parentYieldCurve = ParentYieldCurve();

            // the futures expiry date is derived from the point descriptor which contains either a date or a tenor which is applied to the spot date
            var interestRateFutureTerm = new InterestRateFutureTerm(Descriptor);
            var basePlusSpot = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, irFuture.GetHolidayCalendar());

            irFuture.Settlement_Date = interestRateFutureTerm.MaturityDate(basePlusSpot, irFuture.GetHolidayCalendar());
            irFuture.Expiry_Date = DateAdjuster.Add(irFuture.Settlement_Date, -parentYieldCurve.Spot_Offset, irFuture.GetHolidayCalendar());

            // Sensitivity date is the end of the rate sampling period.
            fSensitivityDate = DateAdjuster.Add(irFuture.Settlement_Date, Period.ValueToTerm(irFuture.Tenor), irFuture.GetHolidayCalendar());

            // Set up currency and Interest Rate properties.
            irFuture.Currency = SetPropertyRespectingCurveDefault(irFuture.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            irFuture.Forecast_Rate = SetPropertyRespectingCurveDefault(irFuture.Forecast_Rate, "Forecast Rate", string.Empty, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { irFuture.Forecast_Rate }, errors);
        }

        /// <inheritdoc />
        protected override void DoCloneProperties(IBenchmarkDealCurvePoint other)
        {
            base.DoCloneProperties(other);
            var irPoint = other as InterestRateFuturePoint;
            irPoint.fSensitivityDate = fSensitivityDate;
        }
    }

    /// <summary>
    /// Defines a bond point for the yield curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(Bond), PointDescriptorType.TermOrDate)]
    public class BondPoint : YieldCurvePoint<Bond>, IBenchmarkPointParallelShiftSupport
    {
        private GeneralizedInterestRateTerm.InterestRateTermType fTermType = GeneralizedInterestRateTerm.InterestRateTermType.Term;

        /// <summary>
        /// Constructs a new instance of the <see cref="BondPoint"/> class.
        /// </summary>
        public BondPoint()
        {
            Settlement_Offset = 3;
            Quote_Type = QuoteTypes.Yield;
            fBenchmarkDeal = new Bond();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="BondPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public BondPoint(TermPointDescriptorIncludingDate descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            Settlement_Offset = 3;
            Quote_Type = QuoteTypes.Yield;
            fBenchmarkDeal = new Bond();
        }

        /// <summary>
        /// Bond quote types. 
        /// </summary>
        public enum QuoteTypes
        {
            Price,
            Yield,
            Par_Yield
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a yield curve it would be the yield spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it would be "ATM", for a
        /// CDS on a yield curve it could be "ATM", "Isda_Yield" or "Points_Upfront" etc.
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the settlement offset.
        /// </summary>
        public int Settlement_Offset { get; set; }

        /// <summary>
        /// Generate bond dates.
        /// </summary>
        public static bool SetBondDates(Bond bond, string pointDescriptor, MarketPriceID parentCurve, double baseDate, GeneralizedInterestRateTerm pointTerm, int settlementOffset, ErrorList errors)
        {
            if (settlementOffset < 0)
            {
                errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: settlement offset cannot be negative.", parentCurve, pointDescriptor));
                return false;
            }

            IHolidayCalendar calendar = bond.GetHolidayCalendar();

            // Bond_Maturity_Date is derived from the point descriptor which is either a date or a tenor.
            bond.Bond_Maturity_Date = pointTerm.MaturityDate(baseDate);

            bool hasSpecifiedMaturityDate = pointTerm.TermType == GeneralizedInterestRateTerm.InterestRateTermType.FixedDate;

            // Calculate Issue_Date if we have a term point or it is empty.
            if (!hasSpecifiedMaturityDate || bond.Issue_Date == 0.0)
            {
                // Issue_Date is a whole number of calendar years before Bond_Maturity_Date and at least one coupon period before settlememt date.
                int years = (int)Math.Ceiling(CalcUtils.DaysToYears(bond.Bond_Maturity_Date - baseDate) + bond.Coupon_Interval);
                bond.Issue_Date = DateAdjuster.Subtract(bond.Bond_Maturity_Date, new Term(years, 0, 0, 0));
            }

            // Settlement_Date is baseDate plus the specified number of business days.
            bond.Settlement_Date = DateAdjuster.Add(baseDate, settlementOffset, calendar);

            return ValidateBondDates(baseDate, hasSpecifiedMaturityDate, pointDescriptor, parentCurve, bond, errors);
        }

        /// <summary>
        /// Override to return true if we need a secondary valuation
        /// </summary>
        public override bool RequiresSecondaryValuation(IBenchmarkDealCurvePoint point)
        {
            return false;
        }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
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
            Quote_Type = QuoteTypes.Yield;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.Bond;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {            
            var matDate = DateTime.FromOADate(fBenchmarkDeal.Bond_Maturity_Date).ToString("ddMMMyyyy", CultureInfo.InvariantCulture);
            var marketQuoteStr = Quoted_Market_Value.ToString(CultureInfo.InvariantCulture);

            if (Quote_Type == QuoteTypes.Par_Yield)
                return string.Format("{0} {1}% {2}", QuoteType(), marketQuoteStr, matDate);

            return string.Format("{0} {1} for {2}% {3}", 
                QuoteType(), marketQuoteStr, fBenchmarkDeal.Coupon_Rate.ToString(CultureInfo.InvariantCulture), matDate);
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // atm and yield both quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            if (Deal == null)
                throw new InvalidOperationException("No Deal defined");

            var bond = fBenchmarkDeal;
            bond.Notional = 1.0;
            bond.Discount_Rate = string.Empty;
            bond.Currency = ParentYieldCurve().Currency;
            bond.Coupon_Interval = 0.5;

            bond.Issuer = string.Empty;
            bond.Is_Defaultable = YesNo.No;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Bond_Maturity_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Notional", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            if (Quote_Type == QuoteTypes.Yield || Quote_Type == QuoteTypes.Par_Yield)
                propertyInfo.Add(new CurvePointDealPropertyInfo("Price_Is_Clean", true, true, false));

            if (Quote_Type == QuoteTypes.Par_Yield)
                propertyInfo.Add(new CurvePointDealPropertyInfo("Coupon_Rate", true, true, false));

            // Flag the Price as not-for-serialization and not for editing, as we don't want it serialized as a static deal property.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Price", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Coupon_Rate_Schedule", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Investment_Horizon", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Issuer", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Recovery_Rate", false, false, false));

            if (fTermType == GeneralizedInterestRateTerm.InterestRateTermType.Term)
            {
                // Issue date should not be editable in this case.
                propertyInfo.Add(new CurvePointDealPropertyInfo("Issue_Date", true, true, false));

                // If the user specified a term hide custom dates.
                propertyInfo.Add(new CurvePointDealPropertyInfo("Penultimate_Coupon_Date", false, false, false));
                propertyInfo.Add(new CurvePointDealPropertyInfo("First_Coupon_Date", false, false, false));
            }

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Discount_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();

            var pointTerm = new GeneralizedInterestRateTerm(Descriptor);
            fTermType = pointTerm.TermType;

            if (!SetBondDates(fBenchmarkDeal, Descriptor, Parent().ID, baseDate, pointTerm, Settlement_Offset, errors))
                return false;
            
            var bond = fBenchmarkDeal;
            bond.Notional = 1.0;
            bond.Issuer = string.Empty;
            bond.Is_Defaultable = YesNo.No;

            if (Quote_Type == QuoteTypes.Price)
            {
                // Quoted market value is a price (in percentage points)
                // Quoted price can be either clean (Price_Is_Clean = Yes) or dirty (Price_Is_Clean = No)
                bond.Price = Quoted_Market_Value;
            }
            else if (Quote_Type == QuoteTypes.Yield)
            {
                // Quoted market value is a yield (in percentage points)
                // Quoted bond price calculated in bootstapping (CalibrateUnknowns)
                bond.Price = 0.0;
                bond.Price_Is_Clean = YesNo.No;
            }
            else if (Quote_Type == QuoteTypes.Par_Yield)
            {
                bond.Coupon_Rate = Quoted_Market_Value;
                bond.Price_Is_Clean = YesNo.Yes;
                bond.Price = Percentage.OverPercentagePoint;
            }

            if (bond.Currency != parentYieldCurve.Currency)
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} currency {2} differs from parent curve currency {3}", ParentMarketDataID(), Descriptor, bond.Currency, parentYieldCurve.Currency));

            // Set up currency and Interest Rate properties.
            bond.Currency = SetPropertyRespectingCurveDefault(bond.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            bond.Discount_Rate = SetPropertyRespectingCurveDefault(bond.Discount_Rate, "Discount Rate", string.Empty, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { bond.Discount_Rate }, errors);
        }

        /// <summary>
        /// Checks that dates on the bond make sense and warns if first and penultimate coupon dates are going to be ignored.
        /// </summary>
        private static bool ValidateBondDates(double baseDate, bool hasSpecifiedMaturityDate, string pointDescriptor, MarketPriceID parentCurve, Bond bond, ErrorList errors)
        {
            int errorCount = errors.Count;

            if (bond.Issue_Date > baseDate)
                errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: bond issue date cannot be after bootstrapping base date.", parentCurve, pointDescriptor));

            // Included for completeness. Should always pass as settlement date is auto-calculated by applying a positive offset to the base date.
            if (bond.Settlement_Date < baseDate)
                errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: bond settlement date cannot be before bootstrapping base date.", parentCurve, pointDescriptor));

            if (bond.Bond_Maturity_Date <= bond.Settlement_Date)
                errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: bond settlement date must be on or before maturity date.", parentCurve, pointDescriptor));

            // We only allow custom dates if the user specified a maturity date.
            if (hasSpecifiedMaturityDate)
            {
                if (bond.First_Coupon_Date != 0.0)
                {
                    if (bond.First_Coupon_Date <= bond.Issue_Date)
                        errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: first coupon date cannot be on or before bond issue date.", parentCurve, pointDescriptor));

                    if (bond.First_Coupon_Date > bond.Bond_Maturity_Date)
                        errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: first coupon date cannot be after bond maturity date.", parentCurve, pointDescriptor));
                }

                if (bond.Penultimate_Coupon_Date != 0.0)
                {
                    if (bond.Penultimate_Coupon_Date <= bond.Issue_Date)
                        errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: penultimate coupon date cannot be on or before bond issue date.", parentCurve, pointDescriptor));

                    if (bond.Penultimate_Coupon_Date > bond.Bond_Maturity_Date)
                        errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: penultimate coupon date cannot be after bond maturity date.", parentCurve, pointDescriptor));

                    if (bond.First_Coupon_Date > bond.Penultimate_Coupon_Date)
                        errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: first coupon date cannot be after penultimate coupon date.", parentCurve, pointDescriptor));
                }
            }
            else
            {
                if (bond.First_Coupon_Date != 0.0)
                {
                    bond.First_Coupon_Date = 0.0;
                    errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: first coupon date has been ignored.", parentCurve, pointDescriptor));
                }

                if (bond.Penultimate_Coupon_Date != 0.0)
                {
                    bond.Penultimate_Coupon_Date = 0.0;
                    errors.Add(ErrorLevel.Warning, string.Format("Curve {0} quote {1}: penultimate coupon date has been ignored.", parentCurve, pointDescriptor));
                }
            }

            return errors.Count <= errorCount;
        }
    }

    /// <summary>
    /// Defines a basis swap point for the yield curve bootstrap.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(SwapBasisDeal), PointDescriptorType.Term)]
    public class BasisSwapPoint : YieldCurvePoint<SwapBasisDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="BasisSwapPoint"/> class.
        /// </summary>
        public BasisSwapPoint()
        {
            fBenchmarkDeal = new SwapBasisDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="BasisSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public BasisSwapPoint(TermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new SwapBasisDeal();
        }

        /// <summary>
        /// Basis swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Margin
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a credit curve it would be the credit spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.Margin;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.BasisSwap;
        }

        /// <summary>
        /// Return true if one the discounting rates is the unknown curve and therefore contributes to the sensitivity date
        /// a <see cref="CFFloatingInterestListDeal"/>
        /// </summary>
        public override bool CheckSensitivityDateForDiscountRate()
        {
            return fBenchmarkDeal.Pay_Discount_Rate == ParentMarketDataID() || fBenchmarkDeal.Receive_Discount_Rate == ParentMarketDataID();
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("Sell {0} {1} {2}{3}bp Buy {0} {4} {5}{6}bp",
                fBenchmarkDeal.Currency,
                fBenchmarkDeal.Pay_Frequency,
                fBenchmarkDeal.Pay_Margin > 0 ? "+" : string.Empty,
                fBenchmarkDeal.Pay_Margin != 0 ? fBenchmarkDeal.Pay_Margin.ToString(CultureInfo.InvariantCulture) : string.Empty,
                fBenchmarkDeal.Receive_Frequency,
                fBenchmarkDeal.Receive_Margin > 0 ? "+" : string.Empty,
                fBenchmarkDeal.Receive_Margin != 0 ? fBenchmarkDeal.Receive_Margin.ToString(CultureInfo.InvariantCulture) : string.Empty);
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // margin quoted in bps
            return BasisPoint.OverBasisPoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            if (fBenchmarkDeal == null)
                return;

            var basisSwap = fBenchmarkDeal;
            basisSwap.Principal = 1.0;
            basisSwap.Currency = ParentYieldCurve().Currency;
            basisSwap.Pay_Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            basisSwap.Receive_Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();

            // Pay_Margin will be set to Quoted_Market_Value in TryResolve
            basisSwap.Pay_Frequency = 0.25;
            basisSwap.Pay_Index_Frequency = 0.0;
            basisSwap.Pay_Margin = 0.0;
            basisSwap.Pay_Interest_Rate = ParentYieldCurve().Forecast_Rate;

            basisSwap.Receive_Frequency = 1.0;
            basisSwap.Receive_Index_Frequency = 0.0;
            basisSwap.Receive_Margin = 0.0;
            basisSwap.Receive_Interest_Rate = string.Empty;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Swap_Rate is calculated from Quoted_Market_Value.
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Swap_Rate", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Penultimate_Coupon_Date", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            var parentYieldCurve = ParentYieldCurve();
            if (string.IsNullOrWhiteSpace(parentYieldCurve.DiscountRateOrDefaultCurveID()))
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} parent curve Discount rate is empty", ParentMarketDataID(), Descriptor));

            // the receive principal will have been converted to the spot fx equivalent of pay notional in the calling function.
            var basisSwap = fBenchmarkDeal;
            if (basisSwap.Principal <= 0.0)
                basisSwap.Principal = 1.0;

            // Apply quoted market value to the shorter of pay and receive index frequency.
            Period payIndexFrequency     = basisSwap.Pay_Index_Tenor     != new Period() ? basisSwap.Pay_Index_Tenor : basisSwap.Pay_Frequency;
            Period receiveIndexFrequency = basisSwap.Receive_Index_Tenor != new Period() ? basisSwap.Receive_Index_Tenor : basisSwap.Receive_Frequency;
            if (payIndexFrequency < receiveIndexFrequency)
            {
                basisSwap.Pay_Margin     = Quoted_Market_Value;
                basisSwap.Receive_Margin = 0.0;
            }
            else
            {
                basisSwap.Pay_Margin     = 0.0; 
                basisSwap.Receive_Margin = Quoted_Market_Value;
            }

            basisSwap.Effective_Date = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, basisSwap.GetHolidayCalendar());
            basisSwap.Maturity_Date = DateAdjuster.Add(basisSwap.Effective_Date, new Term(Descriptor));

            // set up currency and Interest Rate properties
            basisSwap.Currency = SetPropertyRespectingCurveDefault(basisSwap.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            basisSwap.Pay_Discount_Rate = SetPropertyRespectingCurveDefault(basisSwap.Pay_Discount_Rate, "Pay_Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            basisSwap.Receive_Discount_Rate = SetPropertyRespectingCurveDefault(basisSwap.Receive_Discount_Rate, "Receive_Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            basisSwap.Pay_Interest_Rate = SetPropertyRespectingCurveDefault(basisSwap.Pay_Interest_Rate, "Pay Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);
            basisSwap.Receive_Interest_Rate = SetPropertyRespectingCurveDefault(basisSwap.Receive_Interest_Rate, "Receive Rate", string.Empty, errors, ErrorLevel.Info);

            return ValidateDependencyOnParentCurve(new List<string> { basisSwap.Pay_Discount_Rate, basisSwap.Receive_Discount_Rate, basisSwap.Pay_Interest_Rate, basisSwap.Receive_Interest_Rate }, errors);
        }
    }

    /// <summary>
    /// Defines an OIS basis swap point for the yield curve benchmark.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(OvernightIndexBasisSwapDeal), PointDescriptorType.Term)]
    public class OvernightIndexBasisSwapPoint : YieldCurvePoint<OvernightIndexBasisSwapDeal>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="OvernightIndexBasisSwapPoint"/> class.
        /// </summary>
        public OvernightIndexBasisSwapPoint()
        {
            fBenchmarkDeal = new OvernightIndexBasisSwapDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="OvernightIndexBasisSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public OvernightIndexBasisSwapPoint(TermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new OvernightIndexBasisSwapDeal();
        }

        /// <summary>
        /// OIS basis swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Margin,
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a credit curve it would be the credit spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.Margin;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.OvernightIndexBasisSwap;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("Sell {0} {1}{2}{3}bp Buy {4} {5}", 
                fBenchmarkDeal.Currency, 
                fBenchmarkDeal.Pay_Rate_Type == FloatingRateType.Overnight_Index ? "OI" : fBenchmarkDeal.Pay_Frequency.ToString(), 
                Quoted_Market_Value >= 0 ? "+" : string.Empty, 
                Quoted_Market_Value.ToString(CultureInfo.InvariantCulture),
                fBenchmarkDeal.Currency, 
                fBenchmarkDeal.Receive_Rate_Type == FloatingRateType.Overnight_Index ? "OI" : fBenchmarkDeal.Receive_Frequency.ToString());
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // mRrgin quoted in bps
            return BasisPoint.OverBasisPoint;
        }

        /// <summary>
        /// Return true if the discounting rate is the unknown curve and therefore contributes to the sensitivity date
        /// a <see cref="CFFloatingInterestListDeal"/>
        /// </summary>
        public override bool CheckSensitivityDateForDiscountRate()
        {
            return fBenchmarkDeal.Pay_Discount_Rate == ParentMarketDataID() || fBenchmarkDeal.Receive_Discount_Rate == ParentMarketDataID();
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            // The default is a margin quote i.e. boostrap a Libor curve from OIS+margin vs Interbank
            Quote_Type = QuoteTypes.Margin;

            var oisBasisSwap = fBenchmarkDeal;
            oisBasisSwap.Currency = ParentYieldCurve().Currency;
            oisBasisSwap.Principal = 1.0;

            // Set pay leg to ois plus margin from quoted market value.
            // Pay_Interest Rate defaults to OIS which is found in Discount_Rate of parent curve.
            // Discount both sides by OIS which is found in Discount_Rate of parent curve.
            oisBasisSwap.Pay_Rate_Type = FloatingRateType.Overnight_Index;
            oisBasisSwap.Pay_Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            oisBasisSwap.Pay_Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();

            // Set receive leg to libor flat. Libor is the market data parent curve.
            oisBasisSwap.Receive_Rate_Type = FloatingRateType.Interbank;
            oisBasisSwap.Receive_Discount_Rate = ParentYieldCurve().DiscountRateOrDefaultCurveID();
            oisBasisSwap.Receive_Interest_Rate = string.Empty;

            oisBasisSwap.Pay_Frequency = 0.25;
            oisBasisSwap.Pay_Margin = 0.0;

            oisBasisSwap.Receive_Frequency = 0.25;
            oisBasisSwap.Receive_Margin = 0.0;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Pay_Margin is calculated from Quoted_Market_Value.
            // Settlement_Date is recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Margin", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Known_Rates", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Discount_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Discount_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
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

            var oisBasisSwap = fBenchmarkDeal;
            if (oisBasisSwap.Principal <= CalcUtils.TINY)
            {
                oisBasisSwap.Principal = 1.0;
                errors.Add(ErrorLevel.Info, Description + " Principal was non positive. Setting to 1.0");
            }

            oisBasisSwap.Pay_Margin = Quoted_Market_Value;
            oisBasisSwap.Effective_Date = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, oisBasisSwap.GetHolidayCalendar());
            oisBasisSwap.Maturity_Date = DateAdjuster.Add(oisBasisSwap.Effective_Date, new Term(Descriptor));

            // Set up currency and Interest Rate properties.
            oisBasisSwap.Currency = SetPropertyRespectingCurveDefault(oisBasisSwap.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            oisBasisSwap.Pay_Discount_Rate = SetPropertyRespectingCurveDefault(oisBasisSwap.Pay_Discount_Rate, "Pay Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            oisBasisSwap.Receive_Discount_Rate = SetPropertyRespectingCurveDefault(oisBasisSwap.Receive_Discount_Rate, "Receive Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            oisBasisSwap.Pay_Interest_Rate = SetPropertyRespectingCurveDefault(oisBasisSwap.Pay_Interest_Rate, "Pay Interest Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);
            oisBasisSwap.Receive_Interest_Rate = SetPropertyRespectingCurveDefault(oisBasisSwap.Receive_Interest_Rate, "Receive Interest Rate", string.Empty, errors, ErrorLevel.Info);

            // Validate the floating rate types.
            if (oisBasisSwap.Pay_Rate_Type != FloatingRateType.Overnight_Index && oisBasisSwap.Receive_Rate_Type != FloatingRateType.Interbank)
                errors.Add(ErrorLevel.Info, string.Format("{0}.{1} Floating rate types not set up in standard way as {2} {3}", ParentMarketDataID(), Descriptor, FloatingRateType.Overnight_Index, FloatingRateType.Interbank));

            return ValidateDependencyOnParentCurve(new List<string> { oisBasisSwap.Pay_Discount_Rate, oisBasisSwap.Pay_Interest_Rate, oisBasisSwap.Receive_Discount_Rate, oisBasisSwap.Receive_Interest_Rate }, errors);
        }
    }

    /// <summary>
    /// Defines a spread point for the yield curve benchmark.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InterestRatePrices), typeof(SpreadQuoteUnderlyingDeal), PointDescriptorType.Term)]
    public class SpreadPoint : YieldCurvePoint<SpreadQuoteUnderlyingDeal>, IBenchmarkPointParallelShiftSupport
    {
        protected QuoteTypes fQuoteType = QuoteTypes.Floating_Spread;

        /// <summary>
        /// Constructs a new instance of the <see cref="SpreadPoint"/> class.
        /// </summary>
        public SpreadPoint()
        {
            fBenchmarkDeal = new SpreadQuoteUnderlyingDeal();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="SpreadPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public SpreadPoint(TermPointDescriptor descriptor, InterestRatePrices parent)
            : base(descriptor, parent)
        {
            fBenchmarkDeal = new SpreadQuoteUnderlyingDeal();
        }

        /// <summary>
        /// OIS basis swap quote types.
        /// </summary>
        public enum QuoteTypes
        {
            Floating_Spread, Fixed_Spread
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type
        {
            get
            {
                return fQuoteType;
            }
            set
            {
                fQuoteType = value;
                SetRateMultipliersAndConstants();
            }
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it might be the breakeven fixed rate, for a
        /// CDS on a credit curve it would be the credit spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Get, sets base rate for fixed spread.
        /// </summary>
        public Percentage Base_Rate_For_Fixed_Spread { get; set; }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = QuoteTypes.Floating_Spread;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)InterestRatePrices.PointPriority.SpreadPoint;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("Sell {0} {1} disc {2} Buy {3} {4}{5}{6} disc {7}", 
                fBenchmarkDeal.Currency, 
                Quote_Type == QuoteTypes.Floating_Spread 
                    ? fBenchmarkDeal.Pay_Frequency.ToString()
                    : Base_Rate_For_Fixed_Spread.ToString(), 
                fBenchmarkDeal.Pay_Discount_Rate, 
                fBenchmarkDeal.Currency, 
                Quote_Type == QuoteTypes.Floating_Spread 
                    ? fBenchmarkDeal.Receive_Frequency.ToString()
                    : Base_Rate_For_Fixed_Spread.ToString(),
                Quoted_Market_Value >= 0 ? "+" : string.Empty,
                new BasisPoint(Quoted_Market_Value * BasisPoint.BasisPointValue),
                fBenchmarkDeal.Receive_Discount_Rate);
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // margin quoted in bps
            return BasisPoint.OverBasisPoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            // The default is a margin quote i.e. boostrap a Libor curve from OIS+margin vs Interbank
            Quote_Type = QuoteTypes.Floating_Spread;

            var spreadPoint = fBenchmarkDeal;
            spreadPoint.Currency = ParentYieldCurve().Currency;
            spreadPoint.Principal = 1.0;
            spreadPoint.Principal_Exchange = PrincipalExchange.Maturity; 

            // To build a spread discounting curve
            // Set receive leg and pay leg to libor flat. Pay leg will have margin added according to Quoted Market Value.
            // Set Pay_Discount_Rate to the given Libor standard discount rate.
            // and Receive_Discount_Rate to the unknown discount curve, ParentMarketDataID().
            spreadPoint.Pay_Discount_Rate = ParentYieldCurve().Discount_Rate;
            spreadPoint.Receive_Discount_Rate = string.Empty;

            spreadPoint.Pay_Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();
            spreadPoint.Receive_Interest_Rate = ParentYieldCurve().ForecastRateOrDefaultCurveID();

            spreadPoint.Pay_Frequency = 0.25;
            spreadPoint.Receive_Frequency = 0.25;

            spreadPoint.Pay_Margin = 0.0;
            spreadPoint.Receive_Margin = 0.0;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealCurvePointJacobian{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Pay_Margin and Receive_Margin are calculated from Quoted_Market_Value.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Margin", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Margin", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Multiplier", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Constant", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Multiplier", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate_Constant", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Rate_Fixing", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Known_Rates", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_First_Coupon_Date", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Penultimate_Coupon_Date", false, false, false));

            if (Parent() == null || ParentYieldCurve().DisableCustomizationOfInterestRateDependencies() == YesNo.Yes)
            {
                propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Discount_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Interest_Rate", true, true, true));
                propertyInfo.Add(new CurvePointDealPropertyInfo("Receive_Discount_Rate", true, true, true));
            }
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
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

            var spreadPoint = fBenchmarkDeal;
            if (spreadPoint.Principal_Exchange == PrincipalExchange.None || spreadPoint.Principal_Exchange == PrincipalExchange.Start)
            {
                errors.Add(ErrorLevel.Error, string.Format("{0}.{1} for a Spread Point we require principal exchange at maturity", ParentMarketDataID(), Descriptor));
            }

            if (spreadPoint.Principal <= CalcUtils.TINY)
            {
                spreadPoint.Principal = 1.0;
                errors.Add(ErrorLevel.Info, Description + " Principal was non-positive. Setting to 1.0");
            }

            spreadPoint.Pay_Margin = 0.0;
            spreadPoint.Receive_Margin = Quoted_Market_Value;
            SetRateMultipliersAndConstants();

            if (Quote_Type == QuoteTypes.Floating_Spread)
            {
                if (!CalcUtils.IsTiny(Base_Rate_For_Fixed_Spread))
                    errors.Add(ErrorLevel.Info, string.Format("{0}.{1} for Floating Spread quote, Base Rate For Fixed Spread is unused: {2}", ParentMarketDataID(), Descriptor, Base_Rate_For_Fixed_Spread));
            }
            else
            {
                if (CalcUtils.IsTiny(Base_Rate_For_Fixed_Spread))
                    errors.Add(ErrorLevel.Info, string.Format("{0}.{1} for Fixed Spread quote, Base Rate For Fixed Spread is zero: {2}", ParentMarketDataID(), Descriptor, Base_Rate_For_Fixed_Spread));
            }

            spreadPoint.Effective_Date = DateAdjuster.Add(baseDate, parentYieldCurve.Spot_Offset, spreadPoint.GetHolidayCalendar());
            spreadPoint.Maturity_Date = DateAdjuster.Add(spreadPoint.Effective_Date, new Term(Descriptor));

            // Set up currency and Interest Rate properties.
            spreadPoint.Currency = SetPropertyRespectingCurveDefault(spreadPoint.Currency, "Currency", parentYieldCurve.Currency, errors, ErrorLevel.Info);
            spreadPoint.Pay_Discount_Rate = SetPropertyRespectingCurveDefault(spreadPoint.Pay_Discount_Rate, "Pay Discount Rate", parentYieldCurve.Discount_Rate, errors, ErrorLevel.Info);
            spreadPoint.Receive_Discount_Rate = SetPropertyRespectingCurveDefault(spreadPoint.Receive_Discount_Rate, "Receive Discount Rate", string.Empty, errors, ErrorLevel.Info);
            spreadPoint.Pay_Interest_Rate = SetPropertyRespectingCurveDefault(spreadPoint.Pay_Interest_Rate, "Pay Interest Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);
            spreadPoint.Receive_Interest_Rate = SetPropertyRespectingCurveDefault(spreadPoint.Receive_Interest_Rate, "Receive Interest Rate", parentYieldCurve.Forecast_Rate, errors, ErrorLevel.Info);

            // check we depend on the underlying
            List<string> interestRateDependencies = new List<string> { spreadPoint.Pay_Discount_Rate, spreadPoint.Receive_Discount_Rate };
            if (!CalcUtils.IsTiny(spreadPoint.Pay_Rate_Multiplier))
                interestRateDependencies.Add(spreadPoint.Pay_Interest_Rate);

            if (!CalcUtils.IsTiny(spreadPoint.Receive_Rate_Multiplier))
                interestRateDependencies.Add(spreadPoint.Receive_Interest_Rate);

            return ValidateDependencyOnParentCurve(interestRateDependencies, errors);
        }

        private void SetRateMultipliersAndConstants()
        {
            if (fQuoteType == QuoteTypes.Floating_Spread)
            {
                Base_Rate_For_Fixed_Spread             = 0.0;
                fBenchmarkDeal.Pay_Rate_Multiplier     = 1.0;
                fBenchmarkDeal.Receive_Rate_Multiplier = 1.0;
                fBenchmarkDeal.Pay_Rate_Constant       = 0.0;
                fBenchmarkDeal.Receive_Rate_Constant   = 0.0;
            }
            else
            {
                fBenchmarkDeal.Pay_Rate_Multiplier     = 0.0;
                fBenchmarkDeal.Receive_Rate_Multiplier = 0.0;
                fBenchmarkDeal.Pay_Rate_Constant       = Base_Rate_For_Fixed_Spread;
                fBenchmarkDeal.Receive_Rate_Constant   = Base_Rate_For_Fixed_Spread;
            }
        }
    }

    /// <summary>
    /// MDO bootstrapper implementation for zeros curve from swap and bond marks.
    /// 
    /// Accepts par and UF quotes
    /// </summary>
    [Serializable]
    public class InterestRateBootstrapper : InterestRateBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(InterestRatePrices);
            }
        }
    }
}