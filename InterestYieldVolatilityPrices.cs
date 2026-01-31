using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Interface for all BenchmarkDealSurfacePoint which can be inserted into <see cref="InterestYieldVolPrices"/>.
    /// </summary>
    /// <typeparam name="T"> Type parameter corresponding to the class of the parameters object.</typeparam>
    public interface IInterestYieldVolSurfacePoint<out T> 
    {
        /// <summary>
        /// Quote value.
        /// </summary>
        double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Strike of the underlying benchmark deal as a double.
        /// </summary>
        double GetStrike();

        /// <summary>
        /// Calculates tenor of the underlying benchmark deal which will be used for calculation of forward price volatility.
        /// </summary>
        double CalculateTenor(TDate maturityDate);

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        int ComparePointsInSurface(IBenchmarkSurfacePoint other);

        /// <summary>
        /// Returns the quote for $1 nominal.
        /// </summary>
        double ScaledQuotedMarketValue();

        /// <summary>
        /// Calculates time to expiry of underlying benchmark deal given the baseDate.
        /// </summary>
        double GetTimeToExpiry(double baseDate);

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        T BenchmarkDeal();

        /// <summary>
        /// Return the Currency of underlying Benchmark Deal.
        /// </summary>
        string GetCurrency();

        /// <summary>
        /// Return the expiry of underlying Benchmark Deal.
        /// </summary>
        TDate GetEndDate();

        /// <summary>
        /// Return the maturity date of underlying Benchmark Deal.
        /// </summary>
        TDate GetMaturity();

        /// <summary>
        /// Return the quote type as a string.
        /// </summary>
        string QuoteType();

        /// <summary>
        /// Return the point's description.
        /// </summary>
        string GetDescription();
    }

    /// <summary>
    /// Benchmark deal surface object holding interest yield volatility prices.
    /// </summary>
    [Serializable]
    [DisplayName("Interest Yield Volatility Prices")]
    public class InterestYieldVolPrices : BenchmarkDealSurface
    {
        /// <summary>
        /// Constructor for InterestYieldVolPrices.
        /// </summary>
        public InterestYieldVolPrices()
        {
            Currency = "USD";
            Distribution_Type = ProbabilityDistribution.Lognormal;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public InterestYieldVolPrices(InterestYieldVolPrices other)
            : base(other)
        {
            Distribution_Type = other.Distribution_Type;
            Currency = other.Currency;
            Discount_Rate = other.Discount_Rate;
            Futures_Contract = other.Futures_Contract;
            Futures_Contract_Size = other.Futures_Contract_Size;
        }

        /// <summary>
        /// Gets, sets the distribution type of the underlying interest yield. The bootstrapped volatility surface assumes underlying interest yield of this distribution. 
        /// </summary>
        public ProbabilityDistribution Distribution_Type
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the default currency of the deals for all points.
        /// </summary>
        public string Currency
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the discount rate of the deals for all points.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the bond futures option contract.
        /// </summary>
        public string Futures_Contract
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the bond futures option contract size.
        /// </summary>
        public double Futures_Contract_Size
        {
            get;
            set;
        }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "InterestYieldVolPrices")]
        [Browsable(false)]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }

        /// <summary>
        /// Clones this object.
        /// </summary>
        public override MarketPrice Clone()
        {
            return new InterestYieldVolPrices(this);
        }

        /// <summary>
        /// Attempt to resolve all points so that the contained AA Deals are configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The basMae date for which we require the underlying AA deals to be resolved to.</param>
        /// <param name="calendarData">Holiday calendar info to use for date adjustments during the resolution.  If null, the default holiday calendar data will be used.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        public override bool TryResolve(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            return Validate("Interest yield volatility", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        protected override bool Validate(string marketPriceName, ErrorList errors)
        {
            if (!base.Validate(marketPriceName, errors))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(Currency)) 
                return true;

            errors.Add(ErrorLevel.Error, String.Format("{0} volatility prices {1} require a default currency", marketPriceName, ID.ID));
            return false;
        }
    }

    /// <summary>
    /// A point on the swaption volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(InterestYieldVolPrices), typeof(SwaptionDeal), PointDescriptorType.TenorExpiryStrike)]
    public class SwaptionPoint : BenchmarkDealSurfacePoint<SwaptionDeal>, IInterestYieldVolSurfacePoint<SwaptionDeal>
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SwaptionPoint"/> class.
        /// </summary>
        public SwaptionPoint()
        {
            fBenchmarkDeal = new SwaptionDeal();
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SwaptionPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent surface of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public SwaptionPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            fBenchmarkDeal = new SwaptionDeal();

            var tenorExpiryStrikePoint = new TenorExpiryStrikePoint();
            
            if (!tenorExpiryStrikePoint.TrySetValue(DescriptorAsString(), errors))
                return;

            Expiry = tenorExpiryStrikePoint.Expiry;
            Tenor = tenorExpiryStrikePoint.Tenor;
            Strike = tenorExpiryStrikePoint.Strike * Percentage.PercentagePoint;
        }

        /// <summary>
        /// Gets, sets type of underlying swaption. e.g. Payers, Receivers, Straddle, Implied Volatility etc.
        /// </summary>
        public SwaptionQuoteType Quote_Type { get; set; }

        /// <summary>
        /// Get or set the quoted market value of the point in percentage points.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Gets or sets the expiry of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Expiry { get; set; }

        /// <summary>
        /// Gets or sets the tenor of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Tenor { get; set; }

        /// <summary>
        /// Gets, sets strike type.
        /// </summary>         
        public StrikeType Strike_Type { get; set; }

        /// <summary>
        /// Gets or sets the strike of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public Percentage Strike { get; set; }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public PremiumTimingType Premium_Timing { get; set; }

        /// <summary>
        /// Strike of the underlying benchmark deal.
        /// </summary>
        public double GetStrike()
        {
            return Strike;
        }

        /// <summary>
        /// Return the expiry of underlying Benchmark Deal.
        /// </summary>
        public TDate GetEndDate()
        {
            return BenchmarkDeal().EndDate();
        }

        /// <summary>
        /// Return the maturity date of underlying Benchmark Deal.
        /// </summary>
        public TDate GetMaturity()
        {
            return BenchmarkDeal().Swap_Maturity_Date;
        }

        /// <summary>
        /// Calculates time to expiry given the baseDate.
        /// </summary>
        public double GetTimeToExpiry(double baseDate)
        {
            return BenchmarkDeal().GetTimeToExpiry(baseDate);
        }

        /// <summary>
        /// Calculates tenor of the underlying benchmark deal which will be used for calculation of forward price volatility.
        /// </summary>
        public double CalculateTenor(TDate maturityDate)
        {
            var swaption = BenchmarkDeal();
            return CalcUtils.DaysToYears(maturityDate - swaption.Swap_Effective_Date);
        }

        /// <summary>
        /// Return the Currency of underlying Benchmark Deal.
        /// </summary>
        public string GetCurrency()
        {
            return BenchmarkDeal().Currency;
        }

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>Less than zero if this point should come before the other point, greater than zero if this point should come after the other point, and zero if the two points are equal.</returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherAsThisType = other as SwaptionPoint;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to SwaptionPoint");

            int result = Expiry.CompareTo(otherAsThisType.Expiry);
            if (result != 0)
                return result;

            result = Tenor.CompareTo(otherAsThisType.Tenor);
            if (result != 0)
                return result;

            return ((double)Strike).CompareTo(otherAsThisType.Strike);
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}{2}{3} Premium={4}",
                QuoteType(),
                Strike_Type == StrikeType.Floating ? "Moneyness=" : "Strike=",
                Strike >= 0.0 ? "+" : "-",
                Strike,
                new Percentage(Quoted_Market_Value / QuoteScalar()));
        }

        /// <summary>
        /// Returns the quote for $1 nominal..
        /// </summary>
        public double ScaledQuotedMarketValue()
        {
            return Quoted_Market_Value / QuoteScalar();
        }

        /// <summary>
        /// Return parent swaption surface
        /// </summary>
        public InterestYieldVolPrices ParentAsInterestYieldVolPrices()
        {
            var parentAsInterestYieldVolPrices = Parent() as InterestYieldVolPrices;
            if (parentAsInterestYieldVolPrices == null)
                throw new InvalidCastException("Cannot cast parent surface as InterestYieldVolPrices");

            return parentAsInterestYieldVolPrices;
        }

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public SwaptionDeal BenchmarkDeal()
        {
            return fBenchmarkDeal;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parentDealSurface = ParentAsInterestYieldVolPrices();

            SetInvariantDealProperties(parentDealSurface);

            Premium_Timing = PremiumTimingType.Spot;
            Quote_Type = SwaptionQuoteType.Straddle;

            var swaption = fBenchmarkDeal;

            swaption.Swap_Rate = Strike * Percentage.OverPercentagePoint;
            swaption.Discount_Rate = parentDealSurface.Discount_Rate;

            swaption.Pay_Day_Count     = DayCount.ACT_360;
            swaption.Receive_Day_Count = DayCount.ACT_360;
            swaption.Index_Day_Count   = DayCount.ACT_360;

            swaption.Pay_Frequency = 0.25;
            swaption.Receive_Frequency = 0.5;
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
            SetInvariantDealProperties((InterestYieldVolPrices)parentSurface);
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a surface
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");
            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // flag Settlement_Date, Option_Expiry_Date and Swap_Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Forecast_Rate_Volatility", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Option_Expiry_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Settlement_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Swap_Maturity_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Swap_Rate", true, true, false));

            // Hide properties
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Margin_Schedule", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Pay_Amortisation", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Rate_Schedule", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Receive_Amortisation", false, false, false));
        }

        /// <summary>
        /// Return the type of quote associated with this point.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Returns point's description.
        /// </summary>
        public string GetDescription()
        {
            return Description;
        }

        /// <summary>
        /// Return if this point is a straddle. 
        /// </summary>
        public bool IsStraddle()
        {
            return Quote_Type == SwaptionQuoteType.Straddle;
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendarData">Holiday calendar info to use for date adjustments during the resolution.</param>
        /// <param name="staticData">A reference to the static data for use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            var swaption = fBenchmarkDeal;
            swaption.Swap_Rate = Strike * Percentage.OverPercentagePoint;

            TDate spotDate = DateAdjuster.Add(baseDate, 0, swaption.GetHolidayCalendar());
            swaption.Payer_Receiver = Quote_Type == SwaptionQuoteType.Payer ? PayerReceiver.Payer : PayerReceiver.Receiver;
            swaption.Option_Expiry_Date = Expiry.MaturityDate(spotDate, swaption.GetHolidayCalendar());
            swaption.Settlement_Date = DateAdjuster.Add(swaption.Option_Expiry_Date, 1, swaption.GetHolidayCalendar());
            swaption.Swap_Effective_Date = DateAdjuster.Add(swaption.Option_Expiry_Date, 1, swaption.GetHolidayCalendar());
            swaption.Swap_Maturity_Date = Tenor.MaturityDate(swaption.Swap_Effective_Date);
            swaption.Reference = Description;

            if (swaption.Swap_Maturity_Date - swaption.Swap_Effective_Date < CalcUtils.DAYS_IN_YEAR - 5)
            {
                errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "{0}.{1} swaption tenor must be at least one year", ParentMarketDataID(), Descriptor));
                return false;
            }
            else if (CalcUtils.DaysToYears(swaption.Swap_Maturity_Date - swaption.Swap_Effective_Date) < 1)
            {
                swaption.Swap_Maturity_Date = swaption.Swap_Effective_Date + CalcUtils.DAYS_IN_YEAR + 1;
                errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "{0}.{1} swaption tenor must be at least one year. Adjusted to {2}", ParentMarketDataID(), Descriptor, swaption.Swap_Maturity_Date));
            }

            var parentSwaptionSurface = ParentAsInterestYieldVolPrices();

            if (string.IsNullOrEmpty(swaption.Discount_Rate))
                swaption.Discount_Rate = parentSwaptionSurface.Discount_Rate;

            swaption.Validate(calendarData, staticData, errors);
            return true;
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        protected double QuoteScalar()
        {
            // premium is quoted in percentage points
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Return market data Id. Identifies the unknown of the bootstrap.
        /// </summary>
        protected string ParentMarketDataID()
        {
            return ParentAsInterestYieldVolPrices().ID.ID;
        }

        private void SetInvariantDealProperties(InterestYieldVolPrices parent)
        {
            fBenchmarkDeal.Buy_Sell = BuySell.Buy;
            fBenchmarkDeal.Currency = parent.Currency;
            fBenchmarkDeal.Forecast_Rate_Volatility = parent.ID.ID;
            fBenchmarkDeal.Principal = 1.0;
        }
    }

    /// <summary>
    /// A bond option point, determined by expiry, maturity and strike.
    /// </summary>
    /// <typeparam name="T">The type of benchmark deal held by the derived class.  Must be a class derived from Deal.</typeparam>
    [Serializable]
    public abstract class BondOptionPointBase<T> : BenchmarkDealSurfacePoint<T>, IInterestYieldVolSurfacePoint<T> where T : Deal, IBondForwardOption, new()
    {
        protected TermPointDescriptorIncludingDate fExpiry;
        protected TermPointDescriptorIncludingDate fMaturity;
        protected double fStrike;
        protected InterestYieldVolPrices fInterestYieldVolPrices;

        /// <summary>
        /// Constructs a new instance of the <see cref="SunGard.Adaptiv.Analytics.Models.BondOptionPoint"/> class.
        /// </summary>
        protected BondOptionPointBase()
        {
            Init();
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SunGard.Adaptiv.Analytics.Models.BondOptionPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent surface of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        protected BondOptionPointBase(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            Init();
            BondOptionExpiryMaturityStrikePoint.GetExpiryMaturityStrike((BondOptionPointDescriptor)fDescriptor, out fExpiry, out fMaturity, out fStrike, errors);
        }

        /// <summary>
        /// Gets or sets quote type of the underlying bond option. e.g. Implied Volatility.
        /// </summary>
        public BondOptionQuoteType Quote_Type { get; set; }

        /// <inheritdoc />
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Strike of the underlying benchmark deal.
        /// </summary>
        public double GetStrike()
        {
            return BenchmarkDeal().GetStrikePrice();
        }

        /// <summary>
        /// Return the expiry of underlying benchmark deal.
        /// </summary>
        public TDate GetEndDate()
        {
            return BenchmarkDeal().EndDate();
        }

        /// <summary>
        /// Return the maturity date of underlying Benchmark Deal.
        /// </summary>
        public abstract TDate GetMaturity();

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public abstract T BenchmarkDeal();

        /// <summary>
        /// Calculates time to expiry given the baseDate.
        /// </summary>
        public double GetTimeToExpiry(double baseDate)
        {
            return BenchmarkDeal().GetTimeToExpiry(baseDate);
        }

        /// <summary>
        /// Returns point's description.
        /// </summary>
        public string GetDescription()
        {
            return Description;
        }

        /// <summary>
        /// Return the Currency of underlying Benchmark Deal.
        /// </summary>
        public string GetCurrency()
        {
            return BenchmarkDeal().GetCurrency();
        }

        /// <summary>
        /// Returns the quote for $1 nominal.
        /// </summary>
        public double ScaledQuotedMarketValue()
        {
            var notional = Quote_Type == BondOptionQuoteType.Premium ? BenchmarkDeal().GetNotional() : 1.0;
            return notional * Quoted_Market_Value * Percentage.PercentagePoint;
        }

        /// <summary>
        /// Calculates tenor of the underlying benchmark deal which will be used for calculation of forward price volatility.
        /// </summary>
        public double CalculateTenor(TDate maturityDate)
        {
            return CalcUtils.DaysToYears(maturityDate - BenchmarkDeal().GetSettlementDate());
        }

        /// <inheritdoc />
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherDealPoint = other as IInterestYieldVolSurfacePoint<Deal>;

            if (otherDealPoint == null)
                throw new InvalidCastException("Cannot cast other to BondOptionPoint nor to BondFuturesOptionPoint.");

            var result = this.GetEndDate().CompareTo(otherDealPoint.GetEndDate());
            if (result != 0)
                return result;

            result = this.GetMaturity().CompareTo(otherDealPoint.GetMaturity());
            return result != 0 ? result : this.GetStrike().CompareTo(otherDealPoint.GetStrike());
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} Strike={1} Premium={2}", QuoteType(), BenchmarkDeal().GetStrikePrice(), Quoted_Market_Value);
        }

        /// <inheritdoc />
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
            SetInvariantDealProperties((InterestYieldVolPrices)parentSurface);
        }

        /// <inheritdoc />
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a surface
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // flag Expiry_Date and Bond_Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Expiry_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Yield_Volatility", false, false, false));
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parentAsInterestYieldVolPrices = ParentAsInterestYieldVolPrices();
            SetInvariantDealProperties(parentAsInterestYieldVolPrices);
            fBenchmarkDeal.SetStrikePrice(fStrike);
            fBenchmarkDeal.SetDiscountRate(string.IsNullOrWhiteSpace(parentAsInterestYieldVolPrices.Discount_Rate) ?
                                           parentAsInterestYieldVolPrices.Currency : parentAsInterestYieldVolPrices.Discount_Rate);
        }

        /// <summary>
        /// Returns the given date as base date or today's date if given date is 0.
        /// </summary>
        protected static double GetBaseDate(double baseDate)
        {
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            return baseDate;
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            var bondForwardOption = BenchmarkDeal();
            bondForwardOption.SetStrikePrice(fStrike);

            TDate expiry;
            if (fExpiry.TryGetAdjustedDate(baseDate, bondForwardOption.GetHolidayCalendar(), out expiry))
                bondForwardOption.SetExpiryDate(expiry);

            bondForwardOption.Reference = Description;
            var parentYieldPrices = ParentAsInterestYieldVolPrices();

            if (string.IsNullOrEmpty(bondForwardOption.GetDiscountRate()))
                bondForwardOption.SetDiscountRate(parentYieldPrices.Discount_Rate);

            return true;
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentAsInterestYieldVolPrices">The parent surface of this point.</param>
        protected abstract void SetInvariantDealProperties(InterestYieldVolPrices parentAsInterestYieldVolPrices);

        /// <summary>
        /// Return parent bond option yield vol prices.
        /// </summary>
        protected InterestYieldVolPrices ParentAsInterestYieldVolPrices()
        {
            if (fInterestYieldVolPrices == null)
            {
                var parentAsBondYieldVolPrices = Parent() as InterestYieldVolPrices;
                if (parentAsBondYieldVolPrices == null)
                    throw new InvalidCastException("Cannot cast parent surface as InterestYieldVolPrices");

                fInterestYieldVolPrices = parentAsBondYieldVolPrices;
            }

            return fInterestYieldVolPrices;
        }

        /// <summary>
        /// Initializes the point.
        /// </summary>
        private void Init()
        {
            Quote_Type = BondOptionQuoteType.Premium;
        }
    }

    /// <summary>
    /// A bond option point, determined by expiry, maturity and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(InterestYieldVolPrices), typeof(BondOptionDeal), PointDescriptorType.BondOption)]
    public class BondOptionPoint : BondOptionPointBase<BondOptionDeal>
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SunGard.Adaptiv.Analytics.Models.BondOptionPoint"/> class.
        /// </summary>
        public BondOptionPoint()
        {
            Init();
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SunGard.Adaptiv.Analytics.Models.BondOptionPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent surface of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public BondOptionPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            Init();
        }

        /// <summary>
        /// Return the maturity date of underlying Benchmark Deal.
        /// </summary>
        public override TDate GetMaturity()
        {
            return BenchmarkDeal().Bond_Maturity_Date;
        }

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public override BondOptionDeal BenchmarkDeal()
        {
            return fBenchmarkDeal;
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            base.SetDefaults(parentSurface);
            fBenchmarkDeal.Strike_Is_Clean = YesNo.Yes;
            fBenchmarkDeal.Coupon_Interval = 0.25;
            fBenchmarkDeal.Accrual_Day_Count = DayCount.ACT_360;
            fBenchmarkDeal.Notional = 100.0;
            fBenchmarkDeal.Issue_Date = DefaultIssueDate();
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a surface
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // flag Expiry_Date and Bond_Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Bond_Maturity_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Strike_Price", true, true, false));

            // Hide properties
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Recovery_Rate", false, false, false));
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            baseDate = GetBaseDate(baseDate);
            base.TryResolveInitialize(baseDate, calendarData, staticData, errors);

            TDate maturity;
            if (fMaturity.TryGetAdjustedDate(baseDate, fBenchmarkDeal.GetHolidayCalendar(), out maturity))
                fBenchmarkDeal.Bond_Maturity_Date = maturity;
            
            fBenchmarkDeal.Validate(calendarData, errors);
            return true;
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parent">The parent surface of this point.</param>
        protected override void SetInvariantDealProperties(InterestYieldVolPrices parent)
        {
            fBenchmarkDeal.Buy_Sell = BuySell.Buy;
            fBenchmarkDeal.Currency = parent.Currency;
            fBenchmarkDeal.Yield_Volatility = parent.ID.ID;
        }

        /// <summary>
        /// Initializes the point.
        /// </summary>
        private void Init()
        {
            fBenchmarkDeal = new BondOptionDeal();
        }

        /// <summary>
        /// Returns the default issue date.
        /// </summary>
        private TDate DefaultIssueDate()
        {
            var today = DateTime.Today.ToOADate();
            TDate issueDate = today;

            TDate maturityDate;
            if (fMaturity.TryGetAdjustedDate(today, null, out maturityDate))
                issueDate = maturityDate;

            return issueDate - Math.Ceiling((issueDate - today) / CalcUtils.DAYS_IN_YEAR) * CalcUtils.DAYS_IN_YEAR;
        }
    }

    /// <summary>
    /// A bond option point, determined by option expiry, bond futures maturity and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(InterestYieldVolPrices), typeof(BondFutureOption), PointDescriptorType.BondOption)]
    public class BondFuturesOptionPoint : BondOptionPointBase<BondFutureOption>
    {
        private readonly TermPointDescriptorIncludingDate fSettlement;

        /// <summary>
        /// Constructs a new instance of the <see cref="SunGard.Adaptiv.Analytics.Models.BondFuturesOptionPoint"/> class.
        /// </summary>
        public BondFuturesOptionPoint()
        {
            Init();
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SunGard.Adaptiv.Analytics.Models.BondFuturesOptionPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent surface of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public BondFuturesOptionPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            Init();

            // For bond futures option point we the second date of the desciptor is settlement date
            fSettlement = fMaturity;
        }

        /// <summary>
        /// Return the settlement date of bond futures option.
        /// </summary>
        public override TDate GetMaturity()
        {
            return BenchmarkDeal().Settlement_Date;
        }

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public override BondFutureOption BenchmarkDeal()
        {
            return fBenchmarkDeal;
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            base.SetDefaults(parentSurface);

            var parentAsInterestYieldVolPrices = ParentAsInterestYieldVolPrices();
            fBenchmarkDeal.Contract = parentAsInterestYieldVolPrices.Futures_Contract;
            fBenchmarkDeal.Contract_Size = parentAsInterestYieldVolPrices.Futures_Contract_Size;
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a surface
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // flag Expiry_Date and Bond_Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Units", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Settlement_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Strike", true, true, false));

            // Hide properties
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Issuer", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Recovery_Rate", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Survival_Probability", false, false, false));
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            baseDate = GetBaseDate(baseDate);

            // if the system date is not set assume current time to match the assumptions of valuation
            base.TryResolveInitialize(baseDate, calendarData, staticData, errors);

            TDate settlementDate;
            if (fSettlement.TryGetAdjustedDate(baseDate, fBenchmarkDeal.GetHolidayCalendar(), out settlementDate))
                fBenchmarkDeal.Settlement_Date = settlementDate;

            fBenchmarkDeal.Validate(calendarData, errors);

            return true;
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parent">The parent surface of this point.</param>
        protected override void SetInvariantDealProperties(InterestYieldVolPrices parent)
        {
            fBenchmarkDeal.Buy_Sell = BuySell.Buy;
            fBenchmarkDeal.Currency = parent.Currency;
            fBenchmarkDeal.Yield_Volatility = parent.ID.ID;
            fBenchmarkDeal.Units = 1.0;
        }

        /// <summary>
        /// Initializes the point.
        /// </summary>
        private void Init()
        {
            fBenchmarkDeal = new BondFutureOption();
        }
    }

    /// <summary>
    /// MDO Bootstrapper implementation for interest yield volatility surface.
    /// </summary>
    [Serializable]
    public class InterestYieldVolBootstrapper : BenchmarkDealSurfaceBootstrapper, IBootstrapperParameters
    {
        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        public InterestYieldVolBootstrapper()
        {
            Lower_Bracket = CalcUtils.MinVolatility;
            Upper_Bracket = CalcUtils.MaxVolatility;
            Tolerance = 1e-08;
        }

        /// <summary>
        /// The base date to use for calculating the value of deals in the spread bootstrapper.
        /// </summary>
        public TDate Base_Date { get; set; }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Lower_Bracket { get; set; }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Upper_Bracket { get; set; }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero.
        /// </summary>
        public double Tolerance { get; set; }

        /// <summary>
        /// Market Price sources for this bootstrapper.
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(InterestYieldVolPrices); }
        }

        /// <summary>
        /// Price factor targets for this bootstrapper.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(InterestYieldVol); }
        }

        /// <summary>
        /// Register dependencies on any other price factors for the target price factor we will be calculating.  
        /// We depend on all the price factors that the valuation models depend on except the factors to be calculated.
        /// </summary>
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactorList, "priceFactorList");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");

            base.RegisterDependent(targetId, marketPrice, priceFactorList, bootstrappingData);

            var yieldVolMarketPrice = marketPrice as InterestYieldVolPrices;

            if (yieldVolMarketPrice == null)
                throw new InvalidCastException("Cannot cast market price to an InterestYieldVolPrices.");

            foreach (var point in yieldVolMarketPrice)
            {
                var bondFuturesOptionPoint = point as BondFuturesOptionPoint;

                if (bondFuturesOptionPoint == null)
                    continue;

                if (string.IsNullOrWhiteSpace(yieldVolMarketPrice.Futures_Contract))
                    throw new AnalyticsException("Contract must be specified on all bond futures option points.");

                priceFactorList.Register<BondFuturesBasis>(FutureBase.GetFactorID(yieldVolMarketPrice.Futures_Contract, bondFuturesOptionPoint.GetMaturity()));
            }
        }

        /// <summary>
        /// Calculate the given market data, which we expect to be of a type derived from <see cref="BenchmarkDealCurve"/>, to produce
        /// a derived price factor.  This base class implementation ensures that a valuation list is built from the deals underlying
        /// the points that the <see cref="BenchmarkDealCurve"/> comprises.
        /// </summary>
        /// <param name="targetPriceFactor">The <see cref="PriceFactor"/> that the bootstrapper calculates.</param>
        /// <param name="marketPrice">The market data that is to be bootstrapped, which we expect to be of a type derived from <see cref="BenchmarkDealCurve"/>.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> containing price factors that the bootstrapper has reported as dependencies.</param>
        /// <param name="bootstrappingData">An <see cref="IBootstrappingData"/> instance containing any additional info required by the bootstrapper.</param>
        /// <param name="log">May be null. If not, an output stream to write any intermediate data to.</param>
        /// <param name="errors">An error log with which to record any errors that may occur during the bootstrapping process.</param>
        /// <returns>True if the bootstrapping process completed without error, false otherwise.</returns>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            if (!base.Calculate(targetPriceFactor, marketPrice, priceFactors, bootstrappingData, log, errors))
                return false;

            var interestYieldVolPrices = marketPrice as InterestYieldVolPrices;

            if (interestYieldVolPrices == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market prices: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            try
            {
                // solve for interest yield volatility 
                var interestYieldVolProblem = new InterestYieldVolProblem { Settings = this };
                var builtPriceFactors = interestYieldVolProblem.CalculateUnknowns(interestYieldVolPrices, bootstrappingData, new BrentRootFinder(), priceFactors, errors);

                if (builtPriceFactors == null || builtPriceFactors.Count == 0)
                    return false;

                PriceFactor priceFactor = builtPriceFactors.First();

                if (priceFactor == null)
                    return false;

                priceFactor.CopyTo(targetPriceFactor);
                return true;
            }
            catch (Exception e)
            {
                errors.Add(e);
            }

            errors.Add(ErrorLevel.Error, "Failed to calculate interest yield volatility surface for " + interestYieldVolPrices.ID.ID);
            return false;
        }
    }
}
