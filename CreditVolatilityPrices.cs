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
    /// Benchmark deal surface object holding credit volatility prices.
    /// </summary>
    [Serializable]
    [DisplayName("Credit Volatility Prices")]
    public class CreditVolatilityPrices : BenchmarkDealSurface
    {
        /// <summary>
        /// Default constructor for CreditVolatilityPrices.
        /// </summary>
        public CreditVolatilityPrices()
        {
            Currency = "USD";

            Effective_Date_Offset = 1;

            Pay_Day_Count = DayCount.ACT_360;
            Pay_Frequency = 0.25;
            Accrual_Day_Count = DayCount.ACT_360;
            Accrue_Fee = YesNo.Yes;

            Strike_Type = StrikeType.Fixed;
            Quote_Type = SwaptionQuoteType.Payer;
            Premium_Timing = PremiumTimingType.Spot;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public CreditVolatilityPrices(CreditVolatilityPrices other) : base(other)
        {
            Currency = other.Currency;
            Pay_Day_Count = other.Pay_Day_Count;
            Discount_Rate = other.Discount_Rate;
            Accrual_Day_Count = other.Accrual_Day_Count;
            Accrue_Fee = other.Accrue_Fee;

            Effective_Date_Offset = other.Effective_Date_Offset;
            Quote_Type = other.Quote_Type;
            Strike_Type = other.Strike_Type;
            Premium_Timing = other.Premium_Timing;
            Pay_Frequency = other.Pay_Frequency;
        }

        /// <summary>
        /// Gets or sets the currency of the surface.
        /// </summary>
        public string Currency
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the pay day count of the surface.
        /// </summary>
        public DayCount Pay_Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the discount rate of the surface.
        /// </summary>
        public string Discount_Rate
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the accrual day count of the surface.
        /// </summary>
        public DayCount Accrual_Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the accrual fee flag.
        /// </summary>
        public YesNo Accrue_Fee
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the offset (in days) used to calculate the effective date from the expiry date.
        /// </summary>
        [NonMandatory]
        public int Effective_Date_Offset
        {
            get; 
            set;
        }

        /// <summary>
        /// Gets, sets type of underlying Default Swap option. 
        /// </summary>
        public SwaptionQuoteType Quote_Type
        {
            get;
            set;
        }

        /// <summary>
        /// Gets, sets flag for strike type. 
        /// </summary>
        public StrikeType Strike_Type
        {
            get;
            set;
        }

        /// <summary>
        /// Gets, sets flag to indicate this point is a forward price. 
        /// </summary>
        public PremiumTimingType Premium_Timing
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the pay frequency of the surface.
        /// </summary>
        public Period Pay_Frequency
        {
            get;
            set;
        }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "Credit Volatility Prices")]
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
            return new CreditVolatilityPrices(this);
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
            return Validate("Credit volatility", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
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

            errors.Add(ErrorLevel.Error, string.Format("{0} prices {1} require a currency", marketPriceName, ID.ID));
            return false;
        }
    }

    /// <summary>
    /// A point on the Default Swap option volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(CreditVolatilityPrices), typeof(DealDefaultSwapOption), PointDescriptorType.TenorExpiryStrike)]
    public class CreditDefaultSwapOptionPoint : BenchmarkDealSurfacePoint<DealDefaultSwapOption>
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CreditDefaultSwapOptionPoint"/> class.
        /// </summary>
        public CreditDefaultSwapOptionPoint()
        {
            fBenchmarkDeal = new DealDefaultSwapOption();
            Effective_Date_Offset = 1;
        }

        /// <summary>
        /// Constructs a new instance of <see cref="CreditDefaultSwapOptionPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public CreditDefaultSwapOptionPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            fBenchmarkDeal = new DealDefaultSwapOption();
            Effective_Date_Offset = 1;

            var tenorExpiryStrikePoint = new TenorExpiryStrikePoint();
            tenorExpiryStrikePoint.TrySetValue(DescriptorAsString(), errors);

            Expiry = tenorExpiryStrikePoint.Expiry;
            Tenor = tenorExpiryStrikePoint.Tenor;
            Strike = tenorExpiryStrikePoint.Strike * BasisPoint.BasisPointValue;
        }

        /// <summary>
        /// Gets, sets type of underlying Default Swap option. 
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
        /// Gets, sets type of strike for this point.
        /// </summary>         
        [ExcludeFromPartialClone]
        public StrikeType Strike_Type { get; set; }

        /// <summary>
        /// Gets or sets the strike of this point.
        /// </summary>
        public BasisPoint Strike { get; set; }

        /// <summary>
        /// Gets or sets the premium timing associated with this point.  
        /// </summary>
        public PremiumTimingType Premium_Timing { get; set; }

        /// <summary>
        /// Gets or sets the offset (in days) used to calculate the effective date from the expiry date.
        /// </summary>
        [NonMandatory]
        public int Effective_Date_Offset { get; set; }

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>Less than zero if this point should come before the other point, greater than zero if this point should come after the other point, and zero if the two points are equal.</returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherAsThisType = other as CreditDefaultSwapOptionPoint;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to CreditDefaultSwapOptionPoint");

            int result = Expiry.CompareTo(otherAsThisType.Expiry);
            if (result != 0)
                return result;

            result = Tenor.CompareTo(otherAsThisType.Tenor);
            if (result != 0)
                return result;

            result = ((double)Strike).CompareTo(otherAsThisType.Strike);
            return result;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}{2}{3} Premium={4}",
                QuoteType(),
                Strike_Type == StrikeType.Floating ? "Moneyness=" : "Strike=",
                fBenchmarkDeal.Strike_Price >= 0.0 ? "+" : "-",
                fBenchmarkDeal.Strike_Price,
                new Percentage(Quoted_Market_Value / QuoteScalar()));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public double QuoteScalar()
        {
            // premium is quoted in percentage points
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Return parent Default Swap option surface
        /// </summary>
        public CreditVolatilityPrices ParentAsCreditVolatilityPrices()
        {
            var parentAsDefaultSwapOptionPrices = Parent() as CreditVolatilityPrices;
            if (parentAsDefaultSwapOptionPrices == null)
                throw new AnalyticsException("Cannot cast parent curve as CreditVolatilityPrices");

            return parentAsDefaultSwapOptionPrices;
        }

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public DealDefaultSwapOption DefaultSwapOption()
        {
            return fBenchmarkDeal;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parentAsCreditVolatilityPrices = ParentAsCreditVolatilityPrices();

            SetInvariantDealProperties(parentAsCreditVolatilityPrices);

            fBenchmarkDeal.Discount_Rate = parentAsCreditVolatilityPrices.Discount_Rate;
            fBenchmarkDeal.Recovery_Rate = string.Empty;

            Premium_Timing = parentAsCreditVolatilityPrices.Premium_Timing;
            Quote_Type = parentAsCreditVolatilityPrices.Quote_Type;

            Strike_Type = parentAsCreditVolatilityPrices.Strike_Type;

            Effective_Date_Offset = parentAsCreditVolatilityPrices.Effective_Date_Offset;

            var defaultSwapOption = fBenchmarkDeal;

            defaultSwapOption.Strike_Price = Strike;
            defaultSwapOption.Accrue_Fee = parentAsCreditVolatilityPrices.Accrue_Fee;

            defaultSwapOption.Pay_Frequency = parentAsCreditVolatilityPrices.Pay_Frequency;
            defaultSwapOption.Accrual_Day_Count = parentAsCreditVolatilityPrices.Accrual_Day_Count;

            defaultSwapOption.Is_Digital = YesNo.No;
            defaultSwapOption.Digital_Recovery = 0;

            defaultSwapOption.Amortisation = new Amortisation();
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
            SetInvariantDealProperties((CreditVolatilityPrices)parentSurface);
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a curve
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
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Expiry_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Maturity_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Name", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Strike_Price", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Volatility", true, true, false));

            // Hide properties
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Digital_Recovery", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Is_Digital", false, false, false));
        }

        /// <summary>
        /// Return the type of quote associated with this point.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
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
        /// <param name="calendarData">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            var parentAsCreditVolatilityPrices = ParentAsCreditVolatilityPrices();

            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            var defaultSwapOption = fBenchmarkDeal;
            defaultSwapOption.Reference = Description;

            // the option Effective Date, first date of protection, is assumed to be the base date.
            // maturity date is Term after expiry.
            defaultSwapOption.Strike_Price = Strike;
            defaultSwapOption.Payer_Receiver = Quote_Type == SwaptionQuoteType.Payer
                ? PayerReceiver.Payer
                : PayerReceiver.Receiver;

            defaultSwapOption.Expiry_Date = Expiry.MaturityDate(baseDate, defaultSwapOption.GetHolidayCalendar());

            // Set Effective_Date as Term from defaultSwapOption Expiry_Date as a standard ISDA maturity date
            // TODO: Effective and maturity dates are hardcoded to use the ISDA09 standard. Once the underlying deal has an ISDA03/ISDA09 switch implemented, add corresponding branch here.
            defaultSwapOption.Effective_Date = DateAdjuster.StandardCdsRollBeginDate(defaultSwapOption.Expiry_Date + Effective_Date_Offset, defaultSwapOption.GetHolidayCalendar());
            
            // Set Maturity date as Term from defaultSwapOption Effective_Date.
            if (Tenor.IsDefinedAsDate())
            {
                defaultSwapOption.Maturity_Date = Tenor.MaturityDate(baseDate);
            }
            else
            {
                // standard ISDA maturity date
                TDate nextCdsDate = DateAdjuster.StandardCdsRollEndDateUnadjusted(defaultSwapOption.Effective_Date, defaultSwapOption.GetHolidayCalendar());

                Term term;
                if (!Tenor.TryGetTerm(out term))
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "{0}:{1} Default swap option Tenor {2} is not a invalid Date or Term",
                        parentAsCreditVolatilityPrices.ID, Descriptor, Tenor));

                defaultSwapOption.Maturity_Date = DateAdjuster.Add(nextCdsDate, term);
            }

            if (string.IsNullOrEmpty(defaultSwapOption.Discount_Rate))
                defaultSwapOption.Discount_Rate = parentAsCreditVolatilityPrices.Discount_Rate;

            defaultSwapOption.Validate(calendarData, staticData, errors);
            return true;
        }

        /// <summary>
        /// Return market data Id. Identifies the unknown of the bootstrap.
        /// </summary>
        protected string ParentMarketDataID()
        {
            return ParentAsCreditVolatilityPrices().ID.ID;
        }

        private void SetInvariantDealProperties(CreditVolatilityPrices parent)
        {
            fBenchmarkDeal.Buy_Sell      = BuySell.Buy;
            fBenchmarkDeal.Currency      = parent.Currency;
            fBenchmarkDeal.Name          = parent.ID.ID;
            fBenchmarkDeal.Principal     = 1.0;
            fBenchmarkDeal.Volatility    = parent.ID.ID;
        }
    }

    /// <summary>
    /// MDO Bootstrapper implementation for Default Swap option volatility surface.
    /// </summary>
    [Serializable]
    public class CDSSpreadVolBootstrapper : BenchmarkDealSurfaceBootstrapper, IBootstrapperParameters
    {
        /// <summary>
        /// Type name for cds spread volatility risk data.
        /// </summary>
        public const string CDSSpreadVolatilityPriceFactorTypeName = "CDS Spread Volatility";

        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        public CDSSpreadVolBootstrapper()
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
            get { return typeof(CreditVolatilityPrices); }
        }

        /// <summary>
        /// Price factor targets for this bootstrapper.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(CDSSpreadVol); }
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

            var defaultSwapOptionPrices = marketPrice as CreditVolatilityPrices;

            if (defaultSwapOptionPrices == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market data: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            try
            {
                // solve for Default Swap option volatility 
                var volProblem = new CDSSpreadVolProblem { Settings = this };
                var builtPriceFactors = volProblem.CalculateUnknowns(defaultSwapOptionPrices, bootstrappingData, new BrentRootFinder(), priceFactors, errors);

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

            errors.Add(ErrorLevel.Error, "Failed to calculate Default Swap option Volatility Surface " + defaultSwapOptionPrices.ID.ID);
            return false;
        }
    }
}
