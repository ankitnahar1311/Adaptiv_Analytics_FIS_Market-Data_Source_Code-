using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Represents an inflation curve.
    /// </summary>
    [Serializable]
    public class InflationRatePrices : BenchmarkDealCurveJacobianSupport
    {
        /// <summary>
        /// Default sampling grid for calculated inflation rates.
        /// </summary>
        private const string DefaultInflationRateGrid = "0d 1d 2d 1w 2w 1m 3m 6m 9m 1y 1y6m 2y 2y6m 3y 3y6m 4y 4y6m 5y 6y 7y 8y 9y 10y 15y 20y 25y";

        /// <summary>
        /// Constructs a new instance of the <see cref="InflationRatePrices"/> class.
        /// </summary>
        public InflationRatePrices()
        {
            Currency = "USD";
            Inflation_Rate_Grid = DefaultInflationRateGrid;
            Discount_Rate = Currency;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InflationRatePrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The inflation curve that is to be copied.</param>
        public InflationRatePrices(InflationRatePrices other)
            : base(other)
        {
            Currency = other.Currency;
            Inflation_Rate_Grid = other.Inflation_Rate_Grid;
            Discount_Rate = other.Discount_Rate;
        }

        /// <summary>
        /// Gets or sets the currency of the curve.
        /// </summary>
        public string Currency { get; set; }

        /// <summary>
        /// Gets or sets the discount rate of the quotes on the curve.
        /// </summary>
        public string Discount_Rate { get; set; }

        /// <summary>
        /// Defines the grid onto which the calculated discount factors will be bucketed.
        /// </summary>
        public string Inflation_Rate_Grid { get; set; }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "InflationRatePrices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get { return this; }
        }

        /// <summary>
        /// Makes a clone of this inflation curve.
        /// </summary>
        /// <returns>A clone of this inflation curve.</returns>
        public override MarketPrice Clone()
        {
            return new InflationRatePrices(this);
        }

        /// <summary>
        /// Perturb the curve for i'th sensitivity point.
        /// </summary>
        public override void ShiftForPriceFactor(DoubleCurve shiftCurve, int i, double perturbation)
        {
            if (i >= shiftCurve.Count || i < 0)
            {
                throw new ArgumentOutOfRangeException("shiftCurve");
            }

            if (i == 0)
            {
                shiftCurve.Y[i] += perturbation * PriceFactorPerturbationScalar(shiftCurve.X[i]);
            }

            shiftCurve.Y[i + 1] += perturbation * PriceFactorPerturbationScalar(shiftCurve.X[i + 1]);
        }

        /// <summary>
        /// Creates a shift curve for a price factor.
        /// </summary>
        /// <returns>The shift curve.</returns>
        public override DoubleCurve MakeShiftCurve(PriceFactor factor, List<IBenchmarkDealCurvePoint> activeInstruments, TDate baseDate)
        {
            var inflationRate = factor as IInflationRate;
            if (inflationRate == null)
            {
                throw new AnalyticsException("inflationRate should not be null here.");
            }

            var shiftCurve = new DoubleCurve();
            shiftCurve[0.0] = 0.0;
            using (var cache = Vector.Cache(factor.fParent.NumScenarios))
            {
                Vector vout = cache.Get();

                foreach (var point in activeInstruments)
                {
                    TDate dateOfLastCashFlow = point.PriceFactorSensitivityDate();
                    TDate comparisonDate = inflationRate.GetPriceIndex().ObservationDateToFirstIndexDate(baseDate);
                    double dateDifferenceInYears = CalcUtils.DaysToYears(dateOfLastCashFlow - comparisonDate);
                    if (dateDifferenceInYears <= 0.0)
                        throw new AnalyticsException("Only instruments with uncertain future values may be used in sensitivity analysis.");
                    shiftCurve[dateDifferenceInYears] = 0.0;
                }
            }

            return shiftCurve;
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
            return Validate("Inflation curve", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        protected override bool Validate(string marketPriceName, ErrorList errors)
        {
            if (!base.Validate(marketPriceName, errors))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(Currency))
            {
                errors.Add(ErrorLevel.Error, string.Format("{0} market prices {1} require a currency", marketPriceName, ID.ID));
                return false;
            }

            if (string.IsNullOrWhiteSpace(Discount_Rate))
                errors.Add(ErrorLevel.Warning, string.Format("{0} market prices {1}. Discount rate is empty", marketPriceName, ID.ID));

            return true;
        }
    }

    /// <summary>
    /// Defines an inflation curve point for the inflation curve.
    /// </summary>
    /// <typeparam name="TIRDeal">The type of benchmark inflation curve deal held by the derived class.</typeparam>
    [Serializable]
    public abstract class InflationCurvePoint<TIRDeal> : BenchmarkDealCurvePointJacobian<TIRDeal> where TIRDeal : Deal
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="InflationCurvePoint"/> class.
        /// </summary>
        protected InflationCurvePoint()
        {
            InitialiseInflationCurvePoint();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InflationCurvePoint"/> class.
        /// </summary>
        /// <param name="parent">The parent inflation curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected InflationCurvePoint(IPointDescriptor descriptor, InflationRatePrices parent)
            : base(descriptor, parent)
        {
            InitialiseInflationCurvePoint();
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  The form of this will vary by point
        /// type - for example for a swap on a inflation curve it might be the breakeven fixed rate, for a
        /// CDS on a inflation curve it would be the inflation spread in basis points etc.  For some types
        /// of point the quoted market value will be a property of the underlying AA deal, for other types it
        /// might be a property of the point itself.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Return the type of quote associated with this point.
        /// </summary>
        public override string QuoteType()
        {
            return "ATM";
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters.
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}", QuoteType(), Quoted_Market_Value);
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // ATM quoted in pts.
            return Percentage.OverPercentagePoint;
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

            // flag Effective_Date and Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Maturity_Date", true, true, false));
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant termca relative to the base date, it might further involve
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
            ParentInflationCurve();

            if (fBenchmarkDeal == null)
                throw new InvalidOperationException(string.Format("No valid deal attached to quote point {0}.{1}", Parent().ID.ID, Descriptor));

            return true;
        }

        /// <summary>
        /// Return Parent curve as a InflationRatePrices
        /// </summary>
        protected InflationRatePrices ParentInflationCurve()
        {
            if (Parent() == null)
                throw new InvalidOperationException(string.Format("Inflation curve {0} has null benchmark curve", ID));

            var parentInflationCurve = Parent() as InflationRatePrices;
            if (parentInflationCurve == null)
                throw new InvalidOperationException(string.Format("Inflation curve not defined correctly for benchmark curve {0}", Parent().ID.ID));

            return parentInflationCurve;
        }

        /// <summary>
        /// Common Initialise function for the constructors.
        /// </summary>
        private void InitialiseInflationCurvePoint()
        {
            // In points.
            Quoted_Market_Value = 3;
        }
    }

    /// <summary>
    /// Defines a bond point for an inflation curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(InflationRatePrices), typeof(InflationLinkedBond), PointDescriptorType.TermOrDate)]
    public class InflationLinkedBondPoint : InflationCurvePoint<InflationLinkedBond>, IBenchmarkPointParallelShiftSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="InflationLinkedBondPoint"/> class.
        /// </summary>
        public InflationLinkedBondPoint()
        {
            InitialiseInflationCurveBondPoint();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InflationLinkedBondPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent inflation curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public InflationLinkedBondPoint(TermPointDescriptorIncludingDate descriptor, InflationRatePrices parent)
            : base(descriptor, parent)
        {
            InitialiseInflationCurveBondPoint();
        }

        /// <summary>
        /// Bond quote types. 
        /// </summary>
        public enum QuoteTypes
        {
            ATM
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.
        /// </summary>
        public override double Quoted_Market_Value
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the quote type associated with this point.
        /// </summary>
        public QuoteTypes Quote_Type { get; set; }

        /// <summary>
        /// Controls the default date difference between the bond issue date and the base reference date.
        /// </summary>
        private Term DefaultBaseDateLag { get; set; }

        /// <summary>
        /// Returns the quote type associated with this point as a string.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Override to return true if we need a secondary valuation
        /// </summary>
        public override bool RequiresSecondaryValuation(IBenchmarkDealCurvePoint point)
        {
            return true;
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
        /// Return a friendly string to describe a quote and any parameters.
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1} for {2}", QuoteType(), Quoted_Market_Value, 
                DateTime.FromOADate(fBenchmarkDeal.Bond_Maturity_Date).ToString("ddMMMyyyy", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Quote scalar (to scale quote in market from value returned by valuation).
        /// </summary>
        public override double QuoteScalar()
        {
            // ATM and yield both quoted in pts.
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            if (Deal == null)
                throw new InvalidOperationException("No Deal defined.");

            base.SetDefaults(parentCurve);

            InflationRatePrices parentInflationCurve = ParentInflationCurve();

            var term = new Term(0, 1, 0, 0);
            fBenchmarkDeal.Principal = 1;
            fBenchmarkDeal.Issuer = string.Empty;
            fBenchmarkDeal.Discount_Rate = parentInflationCurve.Discount_Rate;
            fBenchmarkDeal.Currency = parentInflationCurve.Currency;
            fBenchmarkDeal.Coupon_Interval = new Period(term);
            fBenchmarkDeal.Index = string.Empty;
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
            Debug.Assert(propertyInfo != null);

            base.AddDealPropertiesInfo(propertyInfo);

            // Flag Settlement_Date and Issue_Date, and Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Settlement_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Issue_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Bond_Maturity_Date", true, true, false));

            // Flag the Price as not-for-serialization, as we don't want it serialized as a static deal property.
            propertyInfo.Add(new CurvePointDealPropertyInfo("Price", true, false, false));
        }

        /// <summary>
        /// Gets the date to perturb during sensitivity calculations.
        /// </summary>
        /// <returns>The date of the final cashflow.</returns>
        public override TDate PriceFactorSensitivityDate()
        {
            // The deal skin must be built
            var dealSkin = fBenchmarkDeal as DealSkin;
            Debug.Assert(dealSkin != null);
            Debug.Assert(dealSkin.IsBuilt());
            Debug.Assert(dealSkin.fItems.Count > 0);
            var deal = (IInflationCashflowListDeal)(dealSkin.fItems[0]);
            Debug.Assert(deal != null);
                
            const int Lag = IndexReferenceInterpolated3M.Lag;
            var cashflows = deal.GetCashflows();
            var inflationCashFlowList = (InflationCashflowList<CFYieldInflation>)cashflows;
            var finalCashFlowDate = DateTime.FromOADate(inflationCashFlowList[inflationCashFlowList.Count() - 1].Final_Reference_Date);
            var referenceMonth = new DateTime(finalCashFlowDate.Year, finalCashFlowDate.Month, 1);
            var backMonth = referenceMonth.AddMonths(-Lag);

            if ((TDate)finalCashFlowDate > (TDate)referenceMonth)
                return backMonth.AddMonths(1);

            return backMonth;
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendar">Calender for this calculation.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // If the system date is not set assume current time to match the assumptions of valuation.
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            if (!base.TryResolveInitialize(baseDate, calendar, staticData, errors))
                return false;

            // Fill in issue and settlement dates.
            fBenchmarkDeal.Issue_Date = baseDate;
            fBenchmarkDeal.Settlement_Date = DateAdjuster.Add(baseDate, 3, fBenchmarkDeal.GetHolidayCalendar()); // Settlement date is 3BD.

            // Calculate maturity date because we're assuming that the bond is a liquid bond defined by its tenor.
            // The bond maturity date is derived from the point descriptor which contains either a date or a tenor which is applied to the base date.
            var pointTerm = new GeneralizedInterestRateTerm(Descriptor);
            fBenchmarkDeal.Bond_Maturity_Date = pointTerm.MaturityDate(baseDate);

            if (fBenchmarkDeal.Base_Reference_Date == 0)
            {
                fBenchmarkDeal.Base_Reference_Date = DateAdjuster.Subtract(fBenchmarkDeal.Issue_Date, DefaultBaseDateLag, fBenchmarkDeal.GetHolidayCalendar());
            }

            InflationRatePrices parentInflationCurve = ParentInflationCurve();

            if (fBenchmarkDeal.Issue_Date > baseDate)
            {
                errors.Add(ErrorLevel.Error, "Bond issued after quote date for " + Descriptor);
                return false;
            }

            if (fBenchmarkDeal.Bond_Maturity_Date <= baseDate)
            {
                errors.Add(ErrorLevel.Error, string.Format("{0} bond matured at quote date {1}", Description, DateTime.FromOADate(baseDate).ToString("ddMMMyyyy", CultureInfo.InvariantCulture)));
                return false;
            }

            if (!string.IsNullOrEmpty(fBenchmarkDeal.Issuer))
            {
                errors.Add(ErrorLevel.Warning, string.Format("Unsetting issuer because we are assuming risk free valuation."));
                fBenchmarkDeal.Issuer = string.Empty;
            }

            if (Quote_Type == QuoteTypes.ATM)
            {
                // This is critical because the quoted market value must equal the coupon rate for a par instrument.
                fBenchmarkDeal.Coupon_Rate = Quoted_Market_Value / QuoteScalar();

                if (fBenchmarkDeal.Price <= 0.0)
                {
                    fBenchmarkDeal.Price = 100.0;
                }
            }

            if (string.IsNullOrEmpty(fBenchmarkDeal.Currency))
            {
                fBenchmarkDeal.Currency = parentInflationCurve.Currency;
            }
            else if (fBenchmarkDeal.Currency != parentInflationCurve.Currency)
            {
                errors.Add(ErrorLevel.Warning, string.Format("{0}.{1} currency {2} differs from parent curve currency {3}", parentInflationCurve.ID.ID, Descriptor, fBenchmarkDeal.Currency, parentInflationCurve.Currency));
            }

            // This sets the bond discount according to the discount rate of inflation curve.
            if (string.IsNullOrEmpty(fBenchmarkDeal.Discount_Rate))
            {
                fBenchmarkDeal.Discount_Rate = parentInflationCurve.Discount_Rate;
            }
            else if (!string.IsNullOrEmpty(parentInflationCurve.Discount_Rate) && fBenchmarkDeal.Discount_Rate != parentInflationCurve.Discount_Rate)
            {
                errors.Add(ErrorLevel.Warning, string.Format("{0}.{1} discount rate {2} differs from parent curve discount rate {3}",
                    parentInflationCurve.ID.ID, Descriptor, fBenchmarkDeal.Discount_Rate, parentInflationCurve.Discount_Rate));
            }

            return true;
        }

        /// <summary>
        /// Common initialise function for the constructors.
        /// </summary>
        private void InitialiseInflationCurveBondPoint()
        {
            Quoted_Market_Value = 3; // In points.
            Quote_Type = QuoteTypes.ATM;
            fBenchmarkDeal = new InflationLinkedBond { Index = string.Format("CPI") };
            DefaultBaseDateLag = new Term(0, 6, 0, 0);
        }
    }
}
