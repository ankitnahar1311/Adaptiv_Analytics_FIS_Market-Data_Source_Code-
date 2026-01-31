/// <summary>
/// Market data to calibrate survival probabilities match given credit market ATM/prices/ISDA yields etc. 
/// </summary>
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
    /// Interface for credit default swap curve points.
    /// </summary>
    interface ICDSInterface
    {
        /// <summary>
        /// Return the MTM (clean UF settlement amount)
        /// </summary>
        double MTM();
    }

    /// <summary>
    /// Represents a credit curve.
    /// </summary>
    [Serializable]
    public class CreditPrices : BenchmarkDealCurveJacobianSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CreditPrices"/> class.
        /// </summary>
        public CreditPrices()
        {
            Obligation_Currency = "USD";
            Recovery_Rate = 0.4;
            Index_Inception_Date = 0.0;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditPrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The credit curve that is to be copied.</param>
        public CreditPrices(CreditPrices other)
            : base(other)
        {
            Obligation_Currency = other.Obligation_Currency;
            Discount_Rate = other.Discount_Rate;
            Recovery_Rate = other.Recovery_Rate;
            Index_Inception_Date = other.Index_Inception_Date;

            // Reset the invariants because for instance Obligation_Currency is used by BaseCreditCurveDefaultSwap points
            foreach (var point in this)
            {
                point.SetInvariants(this);
            }
        }

        /// <summary>
        /// The priority of the various quote instruments.
        /// </summary>
        public enum PointPriority
        {
            IndexDefaultSwap = 1,
            DefaultSwap,
            Bond,
        }

        /// <summary>
        /// Gets or sets the obligation currency of the curve.
        /// </summary>
        public string Obligation_Currency { get; set; }

        /// <summary>
        /// Gets or sets the discount rate of the curve.
        /// </summary>
        public string Discount_Rate { get; set; }

        /// <summary>
        /// Gets or sets the recovery rate to be applied to points on the curve (by default).
        /// </summary>
        public Percentage Recovery_Rate { get; set; }

        /// <summary>
        /// Gets or sets the date on which the credit index was initiated (only required for index default swap points)
        /// </summary>
        public TDate Index_Inception_Date { get; set; }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "CreditPrices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get
            {
                return this;
            }
        }

        /// <summary>
        /// Makes a clone of this credit curve.
        /// </summary>
        /// <returns>A clone of this credit curve.</returns>
        public override MarketPrice Clone()
        {
            return new CreditPrices(this);
        }

        /// <summary>
        /// Perturb the curve for i'th sensitivity point
        /// </summary>
        public override void ShiftForPriceFactor(DoubleCurve shiftCurve, int i, double perturbation)
        {
            if (i < 0 || i + 1 >= shiftCurve.Count)
                throw new AnalyticsException(string.Format("ShiftForPriceFactor. Index {0}. Out of range", i));

            if (i >= 0)
                shiftCurve.Y[i + 1] += perturbation * PriceFactorPerturbationScalar(shiftCurve.X[i + 1]);
        }

        /// <summary>
        /// Price factor scalar for point at time t.
        /// Because matrices calculated as one bp on a rate to make matrix scaling predictable
        /// but we want one bp on the price factor actual definition.
        /// </summary>
        public override double PriceFactorPerturbationScalar(double t)
        {
            return t;
        }

        /// <summary>
        /// Attempt to resolve all points so that the contained AA Deals are configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deals to be resolved to.</param>
        /// <param name="calendarData">Holiday calendar info to use for date adjustments during the resolution.  If null, the default holiday calendar data will be used.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        public override bool TryResolve(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            return Validate("Credit curve", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        protected override bool Validate(string marketPriceName, ErrorList errors)
        {
            if (!base.Validate(marketPriceName, errors))
            {
                return false;
            }

            if (Recovery_Rate >= 0.0 || Recovery_Rate < 1.0) 
                return true;

            errors.Add(ErrorLevel.Error, String.Format("{0} market prices {1}. Recovery rate must be in range [0 to 1.0)", marketPriceName, ID.ID));

            return false;
        }
    }

    /// <summary>
    /// Defines a credit default point for the credit curve.
    /// </summary>
    /// <typeparam name="TDeal">The type of benchmark deal held by the derived class.  Must be a class derived from Deal.</typeparam>
    [Serializable]
    public abstract class CreditCurvePoint<TDeal> : BenchmarkDealCurvePointJacobian<TDeal>
        where TDeal : Deal
    {
        protected double fMtm = double.NaN;

        /// <summary>
        /// Constructs a new instance of <see cref="CreditCurvePoint{TDeal}"/>
        /// </summary>
        protected CreditCurvePoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditCurvePoint{TDeal}"/> class.
        /// </summary>
        /// <param name="parent">The parent credit curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected CreditCurvePoint(IPointDescriptor descriptor, CreditPrices parent)
            : base(descriptor, parent)
        {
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
        /// Return the type of quote associated with this point.  
        /// </summary>
        public override string QuoteType()
        {
            return "Par";
        }

        /// <summary>
        /// Set the invariant properties of the point or the deal.
        /// </summary>
        /// <remarks>This method is called by the framework when a point is added to a curve, either via a UI or during deserialization, 
        /// to ensure that all the properties of a point and its embedded deal that must be set to a fixed value and remain at this value are configured appropriately.</remarks>
        /// <param name="parentCurve">The parent curve for this point.</param>
        public override void SetInvariants(IBenchmarkDealCurve parentCurve)
        {
            base.SetInvariants(parentCurve);
            SetInvariantDealProperties(ParentCreditCurve());
        }

        /// <summary>
        /// Return the MTM (clean UF settlement amount)
        /// </summary>
        public double MTM()
        {
            return fMtm;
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
            // This call generates a throw if there is a problem.
            ParentCreditCurve();

            if (fBenchmarkDeal == null)
                throw new InvalidOperationException(string.Format("No valid deal attached to quote point {0}.{1}", Parent().ID.ID, Descriptor));

            return true;
        }

        /// <summary>
        /// Return Parent curve as a CreditPrices
        /// </summary>
        protected CreditPrices ParentCreditCurve()
        {
            if (Parent() == null)
                throw new InvalidOperationException(string.Format("Credit curve {0} has null benchmark curve", ID));

            var parentCreditCurve = Parent() as CreditPrices;
            if (parentCreditCurve == null)
                throw new InvalidOperationException(string.Format("Credit curve not defined correctly for benchmark curve {0}", Parent().ID.ID));

            return parentCreditCurve;
        }

        /// <summary>
        /// Allow the point to set deal properties from it's parent curve
        /// </summary>
        /// <param name="parent">The parent curve</param>
        protected abstract void SetInvariantDealProperties(CreditPrices parent);
    }

    /// <summary>
    /// Defines a credit default swap point for the credit curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(CreditPrices), typeof(DealDefaultSwapBase), PointDescriptorType.Term)]
    public abstract class BaseCreditCurveDefaultSwapPoint : CreditCurvePoint<DealDefaultSwapBase>, ICDSInterface
    {
        private static readonly Dictionary<CDSQuoteType, string> fQuoteTypeToMetric = new Dictionary<CDSQuoteType, string>()
        {
            { CDSQuoteType.Par, ValuationMetricConstants.Par },
            { CDSQuoteType.Isda_Yield, ValuationMetricConstants.IsdaYield },
            { CDSQuoteType.Points_Up_Front, ValuationMetricConstants.PointsUpfront }
        };

        /// <summary>
        /// Constructs a new instance of the <see cref="BaseCreditCurveDefaultSwapPoint"/> class.
        /// </summary>
        protected BaseCreditCurveDefaultSwapPoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="BaseCreditCurveDefaultSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent credit curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected BaseCreditCurveDefaultSwapPoint(TermPointDescriptor descriptor, CreditPrices parent)
            : base(descriptor, parent)
        {
        }

        /// <summary>
        /// Quote types for CDS .
        /// </summary>
        public enum CDSQuoteType
        {
            Par, Isda_Yield, Points_Up_Front
        }

        /// <summary>
        /// CDS quote types.
        /// </summary>
        public CDSQuoteType Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the recovery for converting ISDA yield to settlement upfront.  
        /// </summary>
        public Percentage Isda_Quote_Recovery { get; set; }

        /// <summary>
        /// Return the date the price factor is sensitive to for a point and its underlying instrument.
        /// Usually, but not always, the EndDate of the underlying instrument. For example, an Interest Rate Future
        /// defines the interest rate up to the end of the sampling period rather than Future expiry date.
        /// This is finalized by TryResolve. 
        /// </summary>
        public override TDate PriceFactorSensitivityDate()
        {
            return fBenchmarkDeal.Maturity_Date;
        }

        /// <summary>
        /// Return true if the point requires a valuation metric to return an adjusted value
        /// </summary>
        public override bool RequiresValuationMetric(ErrorList errorList)
        {
            return true;
        }

        /// <inheritdoc />
        public override string ValuationMetricName()
        {
            return fQuoteTypeToMetric[Quote_Type];
        }

        /// <summary>
        /// Return the set of required results
        /// </summary>
        public override RequiredResults BuildRequiredResults(BaseTimeGrid baseTimeGrid, ErrorList errorList)
        {
            var requiredResults = base.BuildRequiredResults(baseTimeGrid, errorList);

            // valuation metric for a single scenario 
            if (RequiresValuationMetric(errorList))
            {
                // A quote may or may not be a standard CDS point. Only standard CDS points have a quote recovery parameter.
                var requiredQuote = new ValuationMetrics();
                requiredQuote.RequestMetric(ValuationMetricName());
                if (ValuationMetricName() == ValuationMetricConstants.IsdaYield)
                    requiredQuote.SetMetricParameter(ValuationMetricParameterConstants.IsdaRecovery, fBenchmarkDeal.ISDA_Standard == ISDAStandard.ISDA_09 ? (double)Isda_Quote_Recovery : 0.0);   // quote recovery for ISDA yield quotes 

                requiredResults.Add(requiredQuote);
            }

            return requiredResults;
        }

        /// <summary>
        /// Gets the recovery for converting ISDA yield to settlement upfront (applicable for standard CDS and index CDS points)
        /// </summary>
        /// <returns>The quoted ISDA recovery</returns>
        public virtual double GetISDARecovery()
        {
            throw new InvalidOperationException("Quote could not provide required ISDA Recovery");
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // ATM quoted in bps
            return BasisPoint.OverBasisPoint;
        }

        /// <summary>
        /// Return relative size of bump to contibute to parallel shift
        /// For example, for interest rates 1.0 for ATM and -1.0 for futures quotes. 
        /// </summary>
        public override double ParallelShift()
        {
            return 100.0;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            var parentAsCreditPrices = ParentCreditCurve();

            SetInvariantDealProperties(parentAsCreditPrices);
            fBenchmarkDeal.Discount_Rate = parentAsCreditPrices.Discount_Rate;
            fBenchmarkDeal.Recovery_Rate = string.Empty;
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
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // flag Effective_Date and Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Maturity_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Principal", true, true, false));

            // Hide properties
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Is_Digital", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Digital_Recovery", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Upfront", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Upfront_Date", false, false, false));

            // flag the Pay_Rate as not-for-serialization, as we don't want it serialized as a static deal property
            propertyInfo.Add(new CurvePointDealPropertyInfo("Pay_Rate", true, false, false));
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

            // for an upfront quote the benchmark deal pays the quoted market value.
            // for an isda_yield quote the UF is calculated from the isda yield using the standard ISDA converter function.
            // for par CDS quote there is zero upfront and the benchmark Pay_Rate is ignored in preference for the quoted market value. 
            switch (Quote_Type)
            {
                case CDSQuoteType.Par:
                    fMtm = 0.0;
                    fBenchmarkDeal.Pay_Rate = BasisPoint.BasisPointValue * Quoted_Market_Value;
                    break;
                case CDSQuoteType.Points_Up_Front:
                    // for points UF set the pay_rate from the pay rate property and the MTM from the market quote 
                    fMtm = Quoted_Market_Value;
                    if (fBenchmarkDeal.Pay_Rate > 0.1)
                        errors.Add(ErrorLevel.Info, string.Format("{0}. Pay Rate is {1}, greater than 10pts", Description, fBenchmarkDeal.Pay_Rate));
                    break;
                case CDSQuoteType.Isda_Yield:
                    // for ISDA yield set the pay_rate from the pay rate property and the MTM from the ISDA converter
                    fMtm = 0.0; // ISDA_Conversion_Function from yield to Upfront
                    if (fBenchmarkDeal.Pay_Rate > 0.1)
                        errors.Add(ErrorLevel.Info, string.Format("{0}. Pay Rate is {1}, greater than 10pts", Description, fBenchmarkDeal.Pay_Rate));
                    break;
                default:
                    errors.Add(ErrorLevel.Error, string.Format("{0}. Unknown quote type {1}", Description, QuoteType()));
                    return false;
            }

            if (fBenchmarkDeal.Pay_Rate < 0.0)
            {
                errors.Add(ErrorLevel.Error, string.Format("{0}. Pay Rate is {1}. Must be non-negative", Description, fBenchmarkDeal.Pay_Rate));
                return false;
            }

            if (string.IsNullOrEmpty(fBenchmarkDeal.Discount_Rate))
                fBenchmarkDeal.Discount_Rate = ParentCreditCurve().Discount_Rate;

            return true;
        }

        /// <summary>
        /// Allow the point to set deal properties from its parent curve
        /// </summary>
        /// <param name="parent">The parent curve</param>
        protected override void SetInvariantDealProperties(CreditPrices parent)
        {
            fBenchmarkDeal.Buy_Sell = BuySell.Buy;
            fBenchmarkDeal.Currency = parent.Obligation_Currency;
            fBenchmarkDeal.Principal = 1.0;
        }
    }

    /// <summary>
    /// Defines a credit default swap point for the credit curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(CreditPrices), typeof(DealDefaultSwap), PointDescriptorType.Term)]
    public class CreditDefaultSwapPoint : BaseCreditCurveDefaultSwapPoint, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CreditDefaultSwapPoint"/> class.
        /// </summary>
        public CreditDefaultSwapPoint()
        {
            InitDefaultValues();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditDefaultSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent credit curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public CreditDefaultSwapPoint(TermPointDescriptor descriptor, CreditPrices parent)
            : base(descriptor, parent)
        {
            InitDefaultValues();
        }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)CreditPrices.PointPriority.DefaultSwap;
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = CDSQuoteType.Par;
        }

        /// <summary>
        /// Gets the recovery for converting ISDA yield to settlement upfront (applicable for standard CDS and index CDS points)
        /// </summary>
        /// <returns>The quoted ISDA recovery</returns>
        public override double GetISDARecovery()
        {
            return Isda_Quote_Recovery;
        }

        /// <summary>
        /// Return relative size of bump to contibute to parallel shift
        /// For example, for interest rates 1.0 for ATM and -1.0 for futures quotes. 
        /// </summary>
        public override double ParallelShift()
        {
            return 100.0;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            if (Quote_Type == CDSQuoteType.Isda_Yield)
                return string.Format("{0}+{1}Running@RR={2}", QuoteType(), fBenchmarkDeal.Pay_Rate, Isda_Quote_Recovery);

            if (Quote_Type == CDSQuoteType.Points_Up_Front)
                return string.Format("{0}+{1}Running", QuoteType(), fBenchmarkDeal.Pay_Rate);

            return string.Format("{0}@{1}", QuoteType(), Quoted_Market_Value);
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            if (Quote_Type == CDSQuoteType.Points_Up_Front)
            {
                // up front quoted in pts
                return Percentage.OverPercentagePoint;
            }

            // ATM quoted in bps
            return BasisPoint.OverBasisPoint;
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);
            propertyInfo.Add(new CurvePointDealPropertyInfo("Name", true, true, false));
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            var spotDate = baseDate + 1.0;

            // Get the end date of the current roll on the spot date (trade date + 1), and calculate the maturity date from it
            // by adding the term of this quote.
            TDate rollEndDate = DateAdjuster.StandardCdsRollEndDateUnadjusted(spotDate, fBenchmarkDeal.GetHolidayCalendar());
            fBenchmarkDeal.Maturity_Date = DateAdjuster.Add(rollEndDate, new Term(Descriptor));

            if (fBenchmarkDeal.ISDA_Standard == ISDAStandard.ISDA_03)
            {
                if (Quote_Type != CDSQuoteType.Par)
                {
                    errors.Add(ErrorLevel.Warning, "CDS quotes that do not follow ISDA09 standard can only be of quote type 'par'.");
                    return false;
                }

                // ISDA 03 CDS start accrual on the spot date
                fBenchmarkDeal.Effective_Date = new TDate(spotDate);
            }
            else 
            {
                // ISDA standard CDS start accrual at the start date of the current CDS roll on the spot date
                fBenchmarkDeal.Effective_Date = new TDate(DateAdjuster.StandardCdsRollBeginDate(spotDate, fBenchmarkDeal.GetHolidayCalendar()));

                if (Quote_Type != CDSQuoteType.Par)
                {
                    // for ISDA quotes the pay rate in bps must be 25, 50, 250, or a multiple of 100bps
                    if (!CalcUtils.IsClose(fBenchmarkDeal.Pay_Rate, 0.0025)
                        && !CalcUtils.IsClose(fBenchmarkDeal.Pay_Rate, 0.005)
                        && !CalcUtils.IsClose(fBenchmarkDeal.Pay_Rate, 0.025)
                        && !CalcUtils.IsTiny(fBenchmarkDeal.Pay_Rate % 0.01))
                    { 
                        errors.Add(ErrorLevel.Warning, string.Format("{0}. Pay rate is {1} for ISDA quotes should be 25, 50, 250 or a multiple of 100bps: ", Description, fBenchmarkDeal.Pay_Rate * BasisPoint.OverBasisPoint));
                    }
                }

                if (Quote_Type == CDSQuoteType.Isda_Yield)
                {
                    // for ISDA yield quotes the quote recovery must be less than 1.0
                    if (Isda_Quote_Recovery < 0 || Isda_Quote_Recovery >= 1.0)
                    {
                        errors.Add(ErrorLevel.Error, string.Format("{0}. isda quote recovery must be in the range [0.0, 1.0)", Description));
                        return false;
                    }
                }
            }

            return true;
        }

        /// <inheritdoc />
        protected override void SetInvariantDealProperties(CreditPrices parent)
        {
            base.SetInvariantDealProperties(parent);
            ((DealDefaultSwap)fBenchmarkDeal).Name = parent.ID.ID;
        }

        /// <summary>
        /// Helper method to set default property/field values, only meant to be called by constructor.
        /// </summary>
        private void InitDefaultValues()
        {
            Isda_Quote_Recovery = 0.4;
            Quote_Type = CDSQuoteType.Par;
            fBenchmarkDeal = new DealDefaultSwap();
        }
    }

    /// <summary>
    /// Defines a credit index default swap point for the credit curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(CreditPrices), typeof(DealIndexDefaultSwap), PointDescriptorType.Term)]
    public class CreditIndexDefaultSwapPoint : BaseCreditCurveDefaultSwapPoint, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CreditDefaultSwapPoint"/> class.
        /// </summary>
        public CreditIndexDefaultSwapPoint()
        {
            InitDefaultValues();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditDefaultSwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent credit curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public CreditIndexDefaultSwapPoint(TermPointDescriptor descriptor, CreditPrices parent)
            : base(descriptor, parent)
        {
            InitDefaultValues();
        }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Gets the recovery for converting ISDA yield to settlement upfront (applicable for standard CDS and index CDS points)
        /// </summary>
        /// <returns>The quoted ISDA recovery</returns>
        public override double GetISDARecovery()
        {
            return Isda_Quote_Recovery;
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)CreditPrices.PointPriority.IndexDefaultSwap;
        }

        /// <summary>
        /// Set to the quote type which best forms the element of a parallel shift.
        /// </summary>
        /// (for Inverse Bootstrap only. Quoted_Market_Value is now invalid)
        public void SetQuoteTypeForParallelShift()
        {
            Quote_Type = CDSQuoteType.Par;
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);
            propertyInfo.Add(new CurvePointDealPropertyInfo("Index", true, true, false));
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
            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            IHolidayCalendar dealCalendar = fBenchmarkDeal.GetHolidayCalendar();

            // Error if inception date is not set
            TDate inceptionDate = ParentCreditCurve().Index_Inception_Date;
            if (inceptionDate == 0.0)
            {
                errors.Add(ErrorLevel.Error, string.Format("{0}: Index_Inception_Date is not set, cannot resolve point", Description));
                return false;
            }
            
            if (fBenchmarkDeal.ISDA_Standard == ISDAStandard.ISDA_09)
            {
                TDate adjustedInceptionDate = DateAdjuster.AdjustDate(inceptionDate, dealCalendar, DateAdjustmentMethod.Following);

                fBenchmarkDeal.Effective_Date = DateAdjuster.StandardCdsRollBeginDate(adjustedInceptionDate, dealCalendar);
                TDate rollEndDate = DateAdjuster.StandardCdsRollEndDateUnadjusted(fBenchmarkDeal.Effective_Date, dealCalendar);
                fBenchmarkDeal.Maturity_Date = DateAdjuster.Add(rollEndDate, new Term(Descriptor));

                // Issue warning if the inception date is not a standard CDS date
                if (fBenchmarkDeal.Effective_Date != adjustedInceptionDate)
                {
                    errors.Add(ErrorLevel.Warning, string.Format("{0}: index inception date is not a standard CDS date as required for ISDA09 quotes.", Description));
                }
            }
            else
            {
                // Set maturity date to (inception date + 1 coupon period + quote tenor)
                fBenchmarkDeal.Effective_Date = DateAdjuster.AdjustDate(inceptionDate, dealCalendar, DateAdjustmentMethod.Following);
                TDate inceptionPlusPaymentFreq = DateAdjuster.Add(inceptionDate, new Term(fBenchmarkDeal.Pay_Frequency.ToString()));
                fBenchmarkDeal.Maturity_Date = DateAdjuster.Add(inceptionPlusPaymentFreq, new Term(Descriptor));                 
            }

            return true;
        }

        /// <inheritdoc />
        protected override void SetInvariantDealProperties(CreditPrices parent)
        {
            base.SetInvariantDealProperties(parent);
            ((DealIndexDefaultSwap)fBenchmarkDeal).Index = parent.ID.ID;
        }

        /// <summary>
        /// Helper method to set default property/field values, only meant to be called by constructor.
        /// </summary>
        private void InitDefaultValues()
        {
            Isda_Quote_Recovery = 0.4;
            fBenchmarkDeal = new DealIndexDefaultSwap();
            Quote_Type = CDSQuoteType.Par;
        }
    }

    /// <summary>
    /// Defines a bond point for the credit curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(CreditPrices), typeof(Bond), PointDescriptorType.TermOrDate)]
    public class CreditBondPoint : CreditCurvePoint<Bond>
    {
        private GeneralizedInterestRateTerm.InterestRateTermType fTermType = GeneralizedInterestRateTerm.InterestRateTermType.Term;

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditBondPoint"/> class.
        /// </summary>
        public CreditBondPoint()
        {
            Settlement_Offset = 3;
            Quote_Type = QuoteTypes.Price;
            fBenchmarkDeal = new Bond();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CreditBondPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent credit curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public CreditBondPoint(TermPointDescriptorIncludingDate descriptor, CreditPrices parent)
            : base(descriptor, parent)
        {
            Settlement_Offset = 3;
            Quote_Type = QuoteTypes.Price;
            fBenchmarkDeal = new Bond();
        }

        /// <summary>
        /// Bond quote types. - TODO Need to add Yield and Spread 
        /// </summary>
        public enum QuoteTypes
        {
            Price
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
        /// Gets or sets the quote type associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a yield curve it would be "ATM", for a
        /// CDS on a credit curve it could be "ATM", "Isda_Yield" or "Points_Upfront" etc.
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the settlement offset.
        /// </summary>
        public int Settlement_Offset { get; set; }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Return the priority of the point.
        /// </summary>
        public override int Priority()
        {
            return (int)CreditPrices.PointPriority.Bond;
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} on {1} {2}", QuoteType(), fBenchmarkDeal.Coupon_Rate,
                DateTime.FromOADate(fBenchmarkDeal.Bond_Maturity_Date).ToString("ddMMMyyyy", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // prices and yields quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            base.SetDefaults(parentCurve);

            var parentAsCreditPrices = ParentCreditCurve();

            SetInvariantDealProperties(parentAsCreditPrices);            
            fBenchmarkDeal.Discount_Rate   = parentAsCreditPrices.Discount_Rate;
            fBenchmarkDeal.Recovery_Rate   = string.Empty;
            fBenchmarkDeal.Coupon_Interval = 0.25;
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
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties:
            // Bond_Maturity_Date and Settlement_Date are recalculated from the base date when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Bond_Maturity_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Issuer", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Notional", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));

            // Hide properties:
            propertyInfo.Add(new CurvePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Coupon_Rate_Schedule", false, false, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Investment_Horizon", false, false, false));

            if (fTermType == GeneralizedInterestRateTerm.InterestRateTermType.Term)
            {
                // Issue date should not be editable in this case.
                propertyInfo.Add(new CurvePointDealPropertyInfo("Issue_Date", true, true, false));

                // If the user specified a term hide custom dates.
                propertyInfo.Add(new CurvePointDealPropertyInfo("Penultimate_Coupon_Date", false, false, false));
                propertyInfo.Add(new CurvePointDealPropertyInfo("First_Coupon_Date", false, false, false));
            }

            // Flag the Price as not-for-serialization, as we don't want it serialized as a static deal property.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Price", true, false, false));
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

            var term = new GeneralizedInterestRateTerm(Descriptor);
            fTermType = term.TermType;

            if (!YieldCurve.MarketPrices.BondPoint.SetBondDates(fBenchmarkDeal, Descriptor, Parent().ID, baseDate, term, Settlement_Offset, errors))
                return false;

            fBenchmarkDeal.Price = Quoted_Market_Value;
            fBenchmarkDeal.Is_Defaultable = YesNo.Yes;

            if (string.IsNullOrEmpty(fBenchmarkDeal.Discount_Rate))
                fBenchmarkDeal.Discount_Rate = ParentCreditCurve().Discount_Rate;

            return true;
        }

        /// <summary>
        /// Allow the point to set deal properties from it's parent curve
        /// </summary>
        /// <param name="parent">The parent curve</param>
        protected override void SetInvariantDealProperties(CreditPrices parent)
        {
            fBenchmarkDeal.Buy_Sell      = BuySell.Buy;
            fBenchmarkDeal.Currency      = parent.Obligation_Currency;
            fBenchmarkDeal.Issuer        = parent.ID.ID;
            fBenchmarkDeal.Notional      = 1.0;
        }
    }

    /// <summary>
    /// MDO bootstrapper implementation for survival probability curve from CDS and bond marks.
    /// 
    /// Accepts par and UF quotes
    /// </summary>
    [Serializable]
    public class SurvivalProbBootstrapper : BenchmarkDealCurveBootstrapper, IBootstrapperParameters
    {
        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        public SurvivalProbBootstrapper()
        {
            Lower_Bracket = 0.0;
            Upper_Bracket = 100.0;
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
        /// Indicates the type of input MarketPrice-derived class that this bootstrapper can support.
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(CreditPrices); }
        }

        /// <summary>
        /// Indicates the type of output PriceFactor-derived class that this bootstapper produces.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(SurvivalProb); }
        }

        /// <summary>
        /// Populate some properties of the given inflation rate price factor that is to be
        /// calculated by the bootstrapper.
        /// </summary>
        /// <param name="marketPrice">The market price that will ultimately be passed to the bootstrapper.
        /// Note that the framework will call this method with a null marketPrice parameter in the event that a
        /// Bootstrapper for the given price factor has been configured, but the required market price is unavailable.</param>
        /// <param name="priceFactor">The price factor to be calculated.</param>
        public override void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
        }

        /// <summary>
        /// Convert the credit curve market data into a survival probability price factor containing the implied hazard rates.
        /// This will use a solver to perform the bootstrapping.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            // call BenchmarkDealCurveBootstrapper.Calculate() to ensure fValuationList is set-up from the
            // curve points' deals.
            if (!base.Calculate(targetPriceFactor, marketPrice, priceFactors, bootstrappingData, log, errors))
                return false;

            var creditCurveMktData = marketPrice as CreditPrices;

            if (creditCurveMktData == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market data: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            try
            {
                var cdsSpreadProblem = new SurvivalProbabilityProblem
                {
                    Settings = this
                };

                // solve for log of inverse survival probability
                var builtPriceFactors = cdsSpreadProblem.CalculateUnknowns(creditCurveMktData, bootstrappingData, new BrentRootFinder(), priceFactors, errors);

                if (builtPriceFactors == null || builtPriceFactors.Count == 0)
                    return false;

                PriceFactor priceFactor = builtPriceFactors.First();

                if (priceFactor == null)
                    return false;

                priceFactor.CopyTo(targetPriceFactor);
            }
            catch (AnalyticsException e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Failed to calculate Credit Curve " + creditCurveMktData.ID.ID);
                return false;
            }
            catch (Exception e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Exception in calculate Credit Curve " + creditCurveMktData.ID.ID);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Determine the ID of the discount interest rate price factor to use when bootstrapping
        /// the given CDS spread curve.  This will be the specific discount curve specified in the
        /// CDS spread curve if one exists, or the currency of the CDS spread curve if not.
        /// </summary>
        /// <param name="marketPrice">The CDS spread curve that is to be bootstrapped.</param>
        /// <returns>The name of the interest rate price factor to be used when bootstrapping.</returns>
        public string DiscountCurveID(MarketPrice marketPrice)
        {
            var creditCurveMarketData = marketPrice as CreditPrices;
            if (creditCurveMarketData == null)
                throw new AnalyticsException("DiscountCurveID " + marketPrice.ID.ID + " is not a CreditPrices");

            foreach (var point in creditCurveMarketData)
            {
                var cdsDeal = point.Deal as DealDefaultSwapBase;
                if (cdsDeal == null)
                    continue;
                return cdsDeal.Discount_Rate;
            }

            return "Unknown";
        }

        /// <summary>
        /// Determine DayCount to use for bootstrapping
        /// </summary>
        /// <param name="marketPrice">The CDS spread curve that is to be bootstrapped.</param>
        /// <returns>The name of the DayCount to be used when bootstrapping.</returns>
        public DayCount GetDayCount(MarketPrice marketPrice)
        {
            var creditCurveMarketData = marketPrice as CreditPrices;
            if (creditCurveMarketData == null)
                throw new AnalyticsException("DiscountCurveID " + marketPrice.ID.ID + " is not a CreditPrices");

            foreach (var point in creditCurveMarketData)
            {
                var cdsDeal = point.Deal as DealDefaultSwapBase;
                if (cdsDeal == null)
                    continue;
                return cdsDeal.Accrual_Day_Count;
            }

            return DayCount.ACT_360;
        }

        /// <summary>
        /// Determine cds Frequency to use for bootstrapping
        /// </summary>
        /// <param name="marketPrice">The CDS spread curve that is to be bootstrapped.</param>
        /// <returns>The name of the DayCount to be used when bootstrapping.</returns>
        public Period GetFrequency(MarketPrice marketPrice)
        {
            var creditCurveMarketData = marketPrice as CreditPrices;
            if (creditCurveMarketData == null)
                throw new AnalyticsException("DiscountCurveID " + marketPrice.ID.ID + " is not a CreditPrices");

            foreach (var point in creditCurveMarketData)
            {
                var cdsDeal = point.Deal as DealDefaultSwapBase;
                if (cdsDeal == null)
                    continue;
                return cdsDeal.Pay_Frequency;
            }

            return Period.Parse("3M");
        }

        /// <summary>
        /// Determine if accrued cds fee is paid for bootstrapping
        /// </summary>
        /// <param name="marketPrice">The CDS spread curve that is to be bootstrapped.</param>
        /// <returns>The value of pay accrued to be used when bootstrapping.</returns>
        public bool GetPayAccrued(MarketPrice marketPrice)
        {
            var creditCurveMarketData = marketPrice as CreditPrices;
            if (creditCurveMarketData == null)
                throw new AnalyticsException("DiscountCurveID " + marketPrice.ID.ID + " is not a CreditPrices");

            foreach (var point in creditCurveMarketData)
            {
                var cdsDeal = point.Deal as DealDefaultSwapBase;
                if (cdsDeal == null)
                    continue;
                return cdsDeal.Accrue_Fee == YesNo.Yes;
            }

            return true;
        }
    }

    /// <summary>
    /// Bootstrapper for survival probability curve using the <see cref="HazardCurveCalculator"/>.
    /// </summary>
    /// <remarks>MDO restricted to par cds</remarks>
    [Serializable]
    public class SurvivalProbBootstrapperHazardCurveCalculator : SurvivalProbBootstrapper
    {
        /// <summary>
        /// Convert the given CDS spread curve into a survival probability price factor containing the implied hazard rates.
        /// This uses the HazardCurveCalculator to perform the bootstrapping.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var creditCurveMktData = marketPrice as CreditPrices;

            if (creditCurveMktData == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market prices: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            string discountCurveId = DiscountCurveID(creditCurveMktData);
            if (string.IsNullOrWhiteSpace(discountCurveId))
            {
                errors.Add(ErrorLevel.Error, "Unable to determine the discount interest rate curve to use during calculation of the CDS spread curve " + marketPrice.ID.ID + " as both its Currency and Discount properties are empty.");
                return false;
            }

            Period frequency = GetFrequency(creditCurveMktData);
            DayCount dayCount = GetDayCount(creditCurveMktData);
            bool payAccrued = GetPayAccrued(creditCurveMktData);

            try
            {
                // get the appropriate discounting curve
                IInterestRate discount = DiscountRate.Get(priceFactors, discountCurveId);

                // construct a "no default risk" base integral hazard rate curve
                var integralCurve = SurvivalProb.AllocateVectorCurve();
                var marks = new List<double>();
                foreach (var point in creditCurveMktData)
                {
                    var cdsPoint = point as CreditDefaultSwapPoint;

                    if (cdsPoint == null || cdsPoint.QuoteType() != "Par")
                    {
                        errors.Add(ErrorLevel.Error, "hazard calculator bootstrapper can only accept CDS Par Quotes");
                        return false;
                    }

                    Term pointTerm;
                    if (Term.TryParse(point.Descriptor, out pointTerm))
                    {
                        integralCurve.AppendZeroVector(pointTerm.ToDays() / 365.0);
                        marks.Add(BasisPoint.BasisPointValue * point.Quoted_Market_Value);
                    }
                }

                // construct a hazard curve calculator with the inputs we've just prepared
                var hazardCurveCalculator = new HazardCurveCalculator(integralCurve,
                                                                        discount.GetTotalCurve(),
                                                                        creditCurveMktData.Recovery_Rate,
                                                                        priceFactors.BaseDate,
                                                                        integralCurve.LastX(),
                                                                        frequency, dayCount, payAccrued);

                // ask the hazard curve calculator to solve for the input CDS spreads
                var resultHazardCurve = SurvivalProb.AllocateVectorCurve();

                // shift curve
                var shiftErrors = new ErrorList();
                hazardCurveCalculator.CalculateShiftedCurve(integralCurve.X.ToArray(), marks.ToArray(), HazardCurveCalculator.ShiftType.Absolute, resultHazardCurve, shiftErrors);
                foreach (var e in shiftErrors)
                {
                    // prepend curve ID to message
                    e.Message = String.Format("Shifting curve {0}: {1}", creditCurveMktData.ID, e.Message);
                    errors.Add(e);
                }

                if (resultHazardCurve.Count == 0)
                    return false;

                var survProb = new SurvivalProb
                {
                    Curve = resultHazardCurve.DoubleSlice(0),
                    Recovery_Rate = creditCurveMktData.Recovery_Rate,
                    Property_Aliases = new PropertyAliases()
                };

                survProb.fID.FromCode(creditCurveMktData.ID.ID);
                survProb.Property_Aliases.AddPointAliases("Curve");

                survProb.CopyTo(targetPriceFactor);
            }
            catch (AnalyticsException e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Failed to calculate Credit Curve " + creditCurveMktData.ID.ID);
                return false;
            }
            catch (Exception e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Exception in calculate Credit Curve " + creditCurveMktData.ID.ID);
                return false;
            }

            return true;
        }
    }
}
