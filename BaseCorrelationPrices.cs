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
    /// Benchmark deal surface object holding base correlation price data.
    /// </summary>
    [Serializable]
    public class BaseCorrelationPrices : BenchmarkDealSurface
    {
        /// <summary>
        /// Backup field for Extrapolation_Weight
        /// </summary>
        private Percentage fExtrapolationWeight = 0.5;

        /// <summary>
        /// Constructor for BaseCorrelationPrices.
        /// </summary>
        public BaseCorrelationPrices()
        {
            Currency = "USD";
            Pay_Frequency = 0.25;
            Pay_Day_Count = DayCount.ACT_360;
            Index_Prices = new DisplayableList<IndexParams>();
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public BaseCorrelationPrices(BaseCorrelationPrices other) : base(other)
        {
            Index_Prices = other.Index_Prices;
            Currency = other.Currency;
            Discount_Rate = other.Discount_Rate;
            Pay_Day_Count = other.Pay_Day_Count;
            Pay_Frequency = other.Pay_Frequency;
            Extrapolation_Weight = other.Extrapolation_Weight;
        }

        /// <summary>
        /// Gets or sets the index prices for these CDO prices.
        /// </summary>
        public DisplayableList<IndexParams> Index_Prices
        {
            get; 
            set;
        }

        /// <summary>
        /// Gets or sets the currency of the base correlation deals common to all points.
        /// </summary>
        public string Currency
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the discount rate of the base correlation deals common to all points.
        /// </summary>
        public string Discount_Rate
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the day count for a base correlation deals.
        /// </summary>
        public DayCount Pay_Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the frequency of the collection of base correlation deals .
        /// </summary>
        public Period Pay_Frequency
        {
            get;
            set;
        }

        /// <summary>
        /// The weight of extrapolation to high strikes.
        /// A weight of zero means no extrapolation i.e. use highest strike value for all higher strikes. 
        /// A weight of 100% means extrapolate to 100% correlation at 100% detachment.
        /// </summary>
        public Percentage Extrapolation_Weight
        {
            get
            {
                return fExtrapolationWeight;
            }
            set
            {
                fExtrapolationWeight = Math.Max(Math.Min(value, 1.0), 0.0);
                if (value < 0.0 || value > 1.0)
                    throw new ArgumentOutOfRangeException("value", "Must be in the range 0.0 to 1.0 inclusive");
            }
        }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "BaseCorrelationPrices")]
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
            return new BaseCorrelationPrices(this);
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
            return Validate("Base correlation", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <summary>
        /// Access the index quotes
        /// </summary>
        public bool TryFindIndexParameters(Term term, out IndexParams indexParams)
        {
            indexParams = new IndexParams();
            foreach (var v in this.Index_Prices)
            {
                if (v.Term.CompareTo(term) != 0)
                    continue;
                indexParams = v;
                return true;
            }

            return false;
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

            errors.Add(ErrorLevel.Error, String.Format("{0} prices {1} require a currency", marketPriceName, ID.ID));
            return false;
        }

        /// <summary>
        /// Index parameters
        /// </summary>
        [Serializable]
        public class IndexParams : IStringConverter
        {
            /// <summary>
            /// Index Term
            /// </summary>
            public Term Term { get; set; }

            /// <summary>
            /// Index coupon
            /// </summary>
            public BasisPoint Coupon { get; set; }

            /// <summary>
            /// Index quote recovery rate
            /// </summary>
            public Percentage Quote_Recovery_Rate { get; set; }

            /// <summary>
            /// Index daily reference quote
            /// </summary>
            public BasisPoint Index_Reference_Quote { get; set; }

            /// <summary>
            /// Index end of day quote
            /// </summary>
            public BasisPoint Index_Quote { get; set; }

            /// <summary>
            /// Create this index price parameters from string representation.
            /// </summary>
            /// <param name="value">The packed property string representation of a <see cref="BenchmarkDealSurface"/> that is to be set.</param>
            public virtual void FromString(string value)
            {
                Property.SetPropPacked(this, value);
            }

            /// <summary>
            /// Return string representation of index price parameters.
            /// </summary>
            /// <returns>IStringConverter implementation.</returns>
            public override string ToString()
            {
                return Property.GetPropPacked(this);
            }
        }
    }

    /// <summary>
    /// A point on the base correlation surface, determined by tenor, expiry and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(BaseCorrelationPrices), typeof(DealCDO), PointDescriptorType.TenorDetachment)]
    public class CDOTranchePoint : BenchmarkDealSurfacePoint<DealCDO>
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CDOTranchePoint"/> class.
        /// </summary>
        public CDOTranchePoint()
        {
            fBenchmarkDeal = new DealCDO();
        }

        /// <summary>
        /// Constructs a new instance of <see cref="CDOTranchePoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public CDOTranchePoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            fBenchmarkDeal = new DealCDO();

            var tenorDetachmentPoint = new TenorDetachmentPoint();
            tenorDetachmentPoint.TrySetValue(DescriptorAsString(), errors);

            Tenor = tenorDetachmentPoint.Tenor;
            fBenchmarkDeal.Detachment = tenorDetachmentPoint.Detachment * Percentage.PercentagePoint;
        }

        /// <summary>
        /// Quote types.
        /// </summary>         
        public enum QuoteTypes
        {
            ATM,
            Points_Up_Front,
            Base_Correlation
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.  
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Get or set the quoted market value of the point in percentage points.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Gets or sets the tenor of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Tenor { get; set; }

        /// <summary>
        /// Gets or sets the index delta of the point.
        /// </summary>
        public double Index_Delta { get; set; }

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>Less than zero if this point should come before the other point, greater than zero if this point should come after the other point, and zero if the two points are equal.</returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherAsThisType = other as CDOTranchePoint;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to CDOTranchePoint");

            int result = Tenor.CompareTo(otherAsThisType.Tenor);
            if (result != 0)
                return result;

            result = ((double)fBenchmarkDeal.Detachment).CompareTo(otherAsThisType.fBenchmarkDeal.Detachment);
            if (result != 0)
                return result;

            return ((double)fBenchmarkDeal.Attachment).CompareTo(otherAsThisType.fBenchmarkDeal.Attachment);
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            switch (Quote_Type)
            {
                case QuoteTypes.ATM:
                    return string.Format("{0} {1}", QuoteType(), new BasisPoint(Quoted_Market_Value / QuoteScalar()));
                case QuoteTypes.Points_Up_Front:
                    return string.Format("{0} {1}+{2}", QuoteType(), fBenchmarkDeal.Spread, new Percentage(Quoted_Market_Value / QuoteScalar()));
                case QuoteTypes.Base_Correlation:
                    return string.Format("{0} Base correlation {1}", QuoteType(), new Percentage(Quoted_Market_Value / QuoteScalar()));
                default:
                    return "Unknown quote type";
            }
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public double QuoteScalar()
        {
            // premium is quoted in basis points
            return Quote_Type == QuoteTypes.ATM ? BasisPoint.OverBasisPoint : Percentage.OverPercentagePoint;
        } 

        /// <summary>
        /// Return parent base correlation prices.
        /// </summary>
        public BaseCorrelationPrices ParentAsBaseCorrelationPrices()
        {
            var parentAsBaseCorrelationPrices = Parent() as BaseCorrelationPrices;
            if (parentAsBaseCorrelationPrices == null)
                throw new AnalyticsException("Cannot cast parent curve as BaseCorrelationPrices");
                     
            return parentAsBaseCorrelationPrices;
        }

        /// <summary>
        /// Return underlying Benchmark Deal.
        /// </summary>
        public DealCDO CDOTranche()
        {
            return fBenchmarkDeal;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parentAsBaseCorrelationPrices = ParentAsBaseCorrelationPrices();

            SetInvariantDealProperties(parentAsBaseCorrelationPrices);
            fBenchmarkDeal.Spread            = Quoted_Market_Value;
            fBenchmarkDeal.Discount_Rate     = parentAsBaseCorrelationPrices.Discount_Rate;
            fBenchmarkDeal.Accrual_Day_Count = parentAsBaseCorrelationPrices.Pay_Day_Count;
            fBenchmarkDeal.Pay_Frequency     = parentAsBaseCorrelationPrices.Pay_Frequency;

            // Find the highest detachment in the points in base correlation market data with this Tenor.
            double lastDetachment = 0.0;
            foreach (IBenchmarkDealSurfacePoint point in parentAsBaseCorrelationPrices)
            {
                var cdoPoint = point as CDOTranchePoint;
                if (cdoPoint == null)
                    continue;

                var cdo = point.Deal as DealCDO;
                if (cdo == null)
                    continue;

                if (Tenor.CompareTo(cdoPoint.Tenor) == 0)
                    lastDetachment = Math.Max(lastDetachment, cdo.Detachment);
            }

            fBenchmarkDeal.Attachment = lastDetachment;
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
            SetInvariantDealProperties((BaseCorrelationPrices)parentSurface);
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
            // flag Settlement_Date, Upfront_Date and Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Maturity_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Reference_Index", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Upfront_Date", true, true, false));
        }

        /// <summary>
        /// Return the type of quote associated with this point.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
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
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            var parentAsBaseCorrelationPrices = ParentAsBaseCorrelationPrices();

            var tranche = fBenchmarkDeal;

            switch (Quote_Type)
            {
                case QuoteTypes.ATM:
                    tranche.Spread = Quoted_Market_Value / QuoteScalar();
                    tranche.Upfront_Amount = 0.0;
                    break;
                case QuoteTypes.Points_Up_Front:
                    tranche.Upfront_Amount = tranche.Principal * Quoted_Market_Value / QuoteScalar();
                    break;
                case QuoteTypes.Base_Correlation:
                    break;
            }

            tranche.Reference = Description;
            tranche.Effective_Date = DateAdjuster.StandardCdsRollBeginDate(baseDate + 1.0, tranche.GetHolidayCalendar());
            tranche.Upfront_Date = DateAdjuster.Add(baseDate, 3, tranche.GetHolidayCalendar());

            // Set Maturity date as Term from tranche Effective_Date.
            if (Tenor.IsDefinedAsDate())
            {
                tranche.Maturity_Date = Tenor.MaturityDate(baseDate);
            }
            else
            {
                // standard ISDA maturity date
                TDate rollEndDate = DateAdjuster.StandardCdsRollEndDateUnadjusted(baseDate + 1.0, tranche.GetHolidayCalendar());

                Term term;
                if (!Tenor.TryGetTerm(out term))
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "{0}:{1} tranche Tenor {2} is not a invalid Date or Term",
                        parentAsBaseCorrelationPrices.ID, Descriptor, Tenor));

                tranche.Maturity_Date = DateAdjuster.Add(rollEndDate, term);
            }

            if (tranche.Maturity_Date <= tranche.Effective_Date)
                errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "{0}.{1} cdo tenor must be at least one day", parentAsBaseCorrelationPrices, Descriptor));

            // If Discount_Rate on deal is empty set it to the parent Discount_Rate
            if (string.IsNullOrEmpty(tranche.Discount_Rate))
                tranche.Discount_Rate = parentAsBaseCorrelationPrices.Discount_Rate;

            tranche.Validate(calendarData, staticData, errors);
            return true;
        }

        /// <summary>
        /// Return market data Id. Identifies the unknown of the bootstrap.
        /// </summary>
        protected string ParentMarketDataID()
        {
            return ParentAsBaseCorrelationPrices().ID.ID;
        }

        /// <summary>
        /// Set invariant properties of benchmark deal.
        /// </summary>
        private void SetInvariantDealProperties(BaseCorrelationPrices parent)
        {
            fBenchmarkDeal.Buy_Sell        = BuySell.Buy;
            fBenchmarkDeal.Currency        = parent.Currency;
            fBenchmarkDeal.Principal       = 1.0;
            fBenchmarkDeal.Reference_Index = parent.ID.ID;
        }
    }

    /// <summary>
    /// MDO Bootstrapper implementation for base correlation surface.
    /// </summary>
    [Serializable]
    public class BaseCorrelationBootstrapper : BenchmarkDealSurfaceBootstrapper, IBootstrapperParameters 
    {
        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        public BaseCorrelationBootstrapper()
        {
            Lower_Bracket = 0.0;
            Upper_Bracket = 1.0;
            Tolerance = 1e-08;
        }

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
            get { return typeof(BaseCorrelationPrices); }
        }

        /// <summary>
        /// Price factor targets for this bootstrapper.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(BaseCorrelation); }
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

            var baseCorrelationPrices = marketPrice as BaseCorrelationPrices;

            if (baseCorrelationPrices == null)
            {
                errors.Add(ErrorLevel.Error, string.Format("Unexpected type of market prices: {0} passed to {1}", marketPrice.DisplayName(), GetType().Name));
                return false;
            }

            try
            {
                // solve for Base Correlation 
                var baseCorrelationProblem = new BaseCorrelationProblem 
                                                                        {   
                                                                            Settings = this,
                                                                            Extrapolation_Weight = baseCorrelationPrices.Extrapolation_Weight
                                                                        };

                var builtPriceFactors = baseCorrelationProblem.CalculateUnknowns(baseCorrelationPrices, bootstrappingData, new BrentRootFinder(), priceFactors, errors);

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

            errors.Add(ErrorLevel.Error, "Failed to calculate Base Correlation Surface " + baseCorrelationPrices.ID.ID);
            return false;
        }
    }
}
