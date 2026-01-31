using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// A point on the cap price surface, determined by tenor, expiry and strike.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(InterestRateVolPrices), typeof(CapDeal), PointDescriptorType.CapVolPoint)]
    public class CapPoint : BenchmarkDealSurfacePoint<CapDeal>
    {
        private readonly BaseTimeGrid fBaseTimeGrid;
        private readonly StandardRequiredResults fRequiredResults;
        private readonly bool fIsAtm;

        [NonSerialized]
        private readonly ValuationResults fValuationResults;

        private InterestRateVol fInterestRateVol;
        private double fPremium;
        private Valuation fValuation;
        private GeneralizedInterestRateTerm fExpiry;
        private Percentage fStrike;

        // If this cap point is a copy, keep a reference to its originating point.
        private CapPoint fSibling;

        /// <summary>
        /// Initializes a new instance of the <see cref="CapPoint"/> class.
        /// </summary>
        public CapPoint()
        {
            fBenchmarkDeal = new CapDeal();

            fBaseTimeGrid = new BaseTimeGrid(0, false);
            fRequiredResults = new StandardRequiredResults(1, fBaseTimeGrid, false);
            fValuationResults = new ValuationResults(fRequiredResults);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CapPoint"/> class.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent deal surface of this point.</param>
        /// <param name="errors">An error list.</param>
        public CapPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            fBenchmarkDeal = new CapDeal();

            fBaseTimeGrid = new BaseTimeGrid(0, false);
            fRequiredResults = new StandardRequiredResults(1, fBaseTimeGrid, false);
            fValuationResults = new ValuationResults(fRequiredResults);

            var descriptor = DescriptorAsString();
            var capVolPoint = new CapVolPoint();

            if (!capVolPoint.TrySetValue(descriptor, errors))
                throw new AnalyticsException(descriptor + " is not a valid point descriptor.");

            Expiry = capVolPoint.Expiry;
            Tenor = capVolPoint.Tenor;
            Strike = capVolPoint.Strike * Percentage.PercentagePoint ?? 0;

            fIsAtm = !capVolPoint.Strike.HasValue;
        }

        /// <summary>
        /// Gets or sets the quote type.
        /// </summary>
        public CapQuoteType Quote_Type { get; set; }

        /// <inheritdoc />
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Gets or sets the expiry of this point. Sets the maturity date of the underlying cap accordingly.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Expiry
        {
            get
            {
                return fExpiry;
            }
            set
            {
                fExpiry = value;

                if (fBenchmarkDeal != null && fBenchmarkDeal.Effective_Date > DateAdjuster.fZeroDate)
                    fBenchmarkDeal.Maturity_Date = fExpiry.MaturityDate(fBenchmarkDeal.Effective_Date);
            }
        }

        /// <summary>
        /// Gets or sets the tenor of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Tenor { get; set; }

        /// <summary>
        /// Gets or sets the strike of this point. Sets the cap rate of the underlying cap accordingly.
        /// </summary>
        [ExcludeFromPartialClone]
        public Percentage Strike
        {
            get
            {
                return fStrike;
            }
            set
            {
                fStrike = value;

                if (fBenchmarkDeal != null)
                    fBenchmarkDeal.Cap_Rate = fStrike * Percentage.OverPercentagePoint;
            }
        }

        /// <summary>
        /// Get the premium.
        /// </summary>
        public double GetPremium()
        {
            return fPremium;
        }

        /// <summary>
        /// Set the premium.
        /// </summary>
        public void SetPremium(double premium)
        {
            fPremium = premium;
        }

        /// <summary>
        /// Sets the volatility.
        /// </summary>
        public void SetVolatility(double volatility)
        {
            Debug.Assert(fInterestRateVol != null, "fInterestRateVol cannot be null.");
            Debug.Assert(fInterestRateVol.Surface != null, "fInterestRateVol.Surface cannot be null.");

            fInterestRateVol.Surface.Clear();
            fInterestRateVol.Surface.SetValue(new double[] { 0, 0, 0 }, volatility);
        }

        /// <inheritdoc />
        public override IBenchmarkSurfacePoint Clone(IBenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
        {
            var other = (CapPoint)base.Clone(parent, errors);

            other.SetPremium(fPremium);
            other.fSibling = this;

            return other;
        }

        /// <inheritdoc />
        public override string QuoteDescription()
        {
            return string.Format("Expiry={0} Tenor={1} Strike={2} {3}={4}",
                Expiry,
                Tenor,
                fIsAtm ? "ATM" : Strike.ToString(),
                QuoteType(),
                new Percentage(Quoted_Market_Value * Percentage.PercentagePoint));
        }

        /// <inheritdoc />
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <inheritdoc />
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parent = ParentAsInterestRateVolPrices(parentSurface);

            SetInvariantDealProperties(parent);

            Quote_Type = parent.Quote_Type;
        }

        /// <inheritdoc />
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
            SetInvariantDealProperties(ParentAsInterestRateVolPrices(parentSurface));
        }

        /// <inheritdoc />
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherCapPoint = (CapPoint)other;

            int result = Tenor.CompareTo(otherCapPoint.Tenor);

            if (result != 0)
                return result;

            result = Expiry.CompareTo(otherCapPoint.Expiry);

            if (result != 0)
                return result;

            return Strike.CompareTo(otherCapPoint.Strike);
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Read-only properties.
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Accrual_Calendars", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Accrual_Day_Count", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Buy_Sell", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Cap_Rate", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Discount_Rate", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Forecast_Rate", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Forecast_Rate_Volatility", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Calendars", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Day_Count", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Frequency", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Offset", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Publication_Calendars", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Tenor", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Maturity_Date", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Payment_Calendars", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Payment_Interval", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Payment_Offset", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Payment_Timing", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Principal", true, true, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Reset_Type", true, true, false));

            // Hidden properties.
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Amortisation", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Averaging_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Discount_Rate_Volatility", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("First_Coupon_Date", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Known_Rates", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Penultimate_Coupon_Date", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Rate_Fixing", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Roll_Convention", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Roll_Day_Of_Month", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Roll_Direction", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Accrual_Adjustment_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Payment_Adjustment_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Index_Adjustment_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Effective_Date_Adjustment_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Maturity_Date_Adjustment_Method", false, false, false));
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Reset_Frequency", false, false, false));
        }

        /// <inheritdoc />
        public override PropertyDescriptorCollection GetProperties(Attribute[] attributes)
        {
            var propDescs = base.GetProperties(attributes);

            if (fIsAtm)
                propDescs.Remove(propDescs.Find("Strike", false));

            return propDescs;
        }

        /// <summary>
        /// Sets the volatility price factor.
        /// </summary>
        /// <param name="interestRateVol">The interest rate volatility price factor.</param>
        public void SetVolatilityPriceFactor(InterestRateVol interestRateVol)
        {
            fInterestRateVol = interestRateVol;

            if (interestRateVol == null)
            {
                fBenchmarkDeal.Discount_Rate_Volatility = string.Empty;
                fBenchmarkDeal.Forecast_Rate_Volatility = string.Empty;
            }
            else
            {
                fBenchmarkDeal.Discount_Rate_Volatility = interestRateVol.fID.ToCode();
                fBenchmarkDeal.Forecast_Rate_Volatility = interestRateVol.fID.ToCode();
            }
        }

        /// <summary>
        /// Rebuild the underlying cap.
        /// </summary>
        /// <param name="errors">An error list.</param>
        /// <param name="issueData">An optional issue data object.</param>
        /// <param name="calendarData">An optional calendar data object.</param>
        /// <param name="staticData">An optional static data object.</param>
        public void RebuildCap(ErrorList errors, IssueData issueData, ICalendarData calendarData, IStaticDataObjects staticData)
        {
            Ensure.ArgumentNotNull(errors, "errors");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            if (fBenchmarkDeal.IsBuilt())
                fBenchmarkDeal.UnBuild();

            var buildParams = new DealSkin.BuildParameters(errors, issueData, calendarData, staticData);

            if (!fBenchmarkDeal.TryBuild(false, buildParams))
                throw new AnalyticsException("Unable to build cap.");
        }

        /// <summary>
        /// Remove the first cashflow from the underlying cap.
        /// </summary>
        /// <param name="errors">An error list.</param>
        public void RemoveFirstCashflow(ErrorList errors)
        {
            Ensure.ArgumentNotNull(errors, "errors");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            if (!fBenchmarkDeal.IsBuilt())
                throw new AnalyticsException("Underlying cap must be built.");

            var cashflowItems = ((CFFloatingInterestListDeal)this.fBenchmarkDeal.fItems[0]).Cashflows.Items;

            if (cashflowItems.Count < 2)
                return;

            cashflowItems.RemoveAt(0);
        }

        /// <summary>
        /// Prepare for valuation by initialising the price factors and valuation models.
        /// </summary>
        /// <param name="priceFactors">The list of price factors.</param>
        /// <param name="valuationConfig">The valuation configuration.</param>
        /// <param name="errors">An error list.</param>
        public void PrepareForValuation(PriceFactorList priceFactors, ValuationSelector valuationConfig, ErrorList errors)
        {
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(valuationConfig, "valuationConfig");
            Ensure.ArgumentNotNull(errors, "errors");

            if (!fBenchmarkDeal.IsBuilt())
                throw new AnalyticsException("Underlying cap must be built.");

            priceFactors.InitializeForSingleScenario();

            var valuationModels = new ValuationList(valuationConfig, new DealList { fBenchmarkDeal.fItems[0] }, errors);
            valuationModels.FullInitialize(priceFactors, fBaseTimeGrid, fRequiredResults);
            fValuation = valuationModels[0];
        }

        /// <summary>
        /// Value the cap.
        /// </summary>
        /// <param name="priceFactors">The list of price factors.</param>
        /// <returns>The value of the cap.</returns>
        public double GetValue(PriceFactorList priceFactors)
        {
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");

            if (fValuation == null)
                throw new AnalyticsException("Cap point has not been prepared for valuation.");

            fValuationResults.PrepareForValuation();
            fValuation.Value(fValuationResults, priceFactors, fBaseTimeGrid);

            return fValuationResults.Profile.Y[0][0];
        }

        /// <summary>
        /// Set the cap effective date and optionally reset the maturity date accordingly.
        /// </summary>
        /// <param name="effectiveDate">The effective date.</param>
        /// <param name="resetMaturityDate">Specifies whether to reset the maturity date.</param>
        public void SetEffectiveDate(TDate effectiveDate, bool resetMaturityDate = false)
        {
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            fBenchmarkDeal.Effective_Date = effectiveDate;

            if (resetMaturityDate)
                Expiry = Expiry;
        }

        /// <summary>
        /// Calculates the implied volatility of the cap.
        /// </summary>
        /// <param name="volProblem">The volatility problem.</param>
        /// <param name="rootFinder">The root finder.</param>
        /// <returns>The volatility.</returns>
        public double CalculateVolatility(VolatilityForCapValueProblem volProblem, IRootFinder1D rootFinder)
        {
            Ensure.ArgumentNotNull(volProblem, "volProblem");

            volProblem.SetCapPoint(this);
            return volProblem.Calculate(rootFinder, fPremium);
        }

        /// <summary>
        /// Get the details of the caplet points.
        /// </summary>
        /// <param name="priceFactors">The price factors.</param>
        /// <returns>A list of caplet points.</returns>
        public List<CapletPoint> GetCapletPoints(PriceFactorList priceFactors)
        {
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            if (!fBenchmarkDeal.IsBuilt())
                throw new AnalyticsException("Benchmark cap deal has not been built.");

            var result = new List<CapletPoint>();

            var forecastRate = priceFactors.GetInterface<IInterestRate>(fBenchmarkDeal.Forecast_Rate);

            var tDfStart = double.NegativeInfinity;
            var tDfEnd = double.NegativeInfinity;
            var baseDate = priceFactors.BaseDate;

            using (var cache = Vector.Cache(1))
            {
                Vector dfStart = cache.Get();
                Vector dfEnd = cache.Get();
                Vector forwardRate = cache.Get();

                var cashflows = ((CFFloatingInterestListDeal)fBenchmarkDeal.fItems[0]).Cashflows;

                VectorEngine.For(
                    0,
                    cashflows.Count(),
                    i =>
                        {
                            var cashflow = cashflows[i];
                            var reset = cashflow.Resets.Single();

                            double tReset = CalcUtils.DaysToYears(reset.Reset_Date - baseDate);
                            double tStart = CalcUtils.DaysToYears(reset.Rate_Start_Date - baseDate);
                            double tEnd = CalcUtils.DaysToYears(reset.Rate_End_Date - baseDate);

                            InterestRateUtils.LiborRate(forwardRate, forecastRate, 0.0, tReset, tStart, tEnd, reset.Rate_Year_Fraction, dfStart, ref tDfStart, dfEnd, ref tDfEnd);

                            result.Add(new CapletPoint { Moneyness = forwardRate[0] - Strike, Expiry = tReset, Term = reset.Rate_Tenor, ForwardRate = forwardRate[0] });

                            return LoopAction.Continue;
                        });
            }

            return result;
        }

        /// <summary>
        /// Set the strike equal to the forward rate if this is an ATM point.
        /// </summary>
        /// <param name="priceFactors">The price factors.</param>
        /// <param name="issueData">An optional issue data object.</param>
        /// <param name="errors">An error list.</param>
        public void SetStrikeIfAtm(PriceFactorList priceFactors, IssueData issueData, ErrorList errors)
        {
            if (!fIsAtm)
                return;

            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            if (!fBenchmarkDeal.IsBuilt())
                throw new AnalyticsException("Benchmark cap deal has not been built.");

            Strike = SwapRate(priceFactors);

            RebuildCap(errors, issueData, priceFactors.CalendarData, priceFactors.StaticData);
            RemoveFirstCashflow(errors);

            if (fSibling != null)
            {
                fSibling.Strike = Strike;
                fSibling.fBenchmarkDeal.Cap_Rate = fBenchmarkDeal.Cap_Rate;
            }
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            Debug.Assert(errors != null, "Errors cannot be null.");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");

            if (Expiry.CompareTo(Tenor) < 1)
            {
                errors.Add(ErrorLevel.Error, "The expiry must be greater than the tenor.");
                return false;
            }

            double expiry = Expiry.DoubleValueForSorting();
            double tenor = Tenor.DoubleValueForSorting();

            if (Math.Abs(expiry - tenor * (int)(expiry / tenor)) > 1.0)
            {
                errors.Add(ErrorLevel.Error, "The expiry must be a whole number multiple of the tenor.");
                return false;
            }

            if (baseDate <= 0.0)
                baseDate = DateTime.Today.ToOADate();

            var parent = ParentAsInterestRateVolPrices(fParentSurface);

            SetEffectiveDate(DateAdjuster.Add(baseDate, parent.Spot_Offset, fBenchmarkDeal.GetHolidayCalendar()), true);

            fBenchmarkDeal.Validate(calendarData, staticData, errors);
            fBenchmarkDeal.Cap_Rate = Strike * Percentage.OverPercentagePoint;
            return true;
        }

        /// <summary>
        /// Return parent benchmark deal surface cast to InterestRateVolPrices.
        /// </summary>
        /// <param name="parent">The parent deal surface.</param>
        private InterestRateVolPrices ParentAsInterestRateVolPrices(IEnumerable<IBenchmarkSurfacePoint> parent)
        {
            var castParent = parent as InterestRateVolPrices;

            if (castParent == null)
                throw new AnalyticsException("Cannot cast parent curve as InterestRateVolPrices.");

            return castParent;
        }

        /// <summary>
        /// Set the invariant properties of the underlying deal.
        /// </summary>
        /// <param name="parent">The parent deal surface.</param>
        private void SetInvariantDealProperties(InterestRateVolPrices parent)
        {
            Debug.Assert(parent != null, "Parent cannot be null.");

            var frequency = Period.Parse(Tenor.ToString());

            fBenchmarkDeal.Accrual_Calendars = parent.Holiday_Calendar;
            fBenchmarkDeal.Accrual_Day_Count = parent.Day_Count;
            fBenchmarkDeal.Buy_Sell = BuySell.Buy;
            fBenchmarkDeal.Currency = parent.Currency;
            fBenchmarkDeal.Discount_Rate = parent.Discount_Rate ?? parent.Currency;
            fBenchmarkDeal.Discount_Rate_Volatility = parent.ID.ID;
            fBenchmarkDeal.Forecast_Rate = parent.Forecast_Rate ?? parent.Currency;
            fBenchmarkDeal.Forecast_Rate_Volatility = parent.ID.ID;
            fBenchmarkDeal.Index_Calendars = parent.Holiday_Calendar;
            fBenchmarkDeal.Index_Day_Count = parent.Day_Count;
            fBenchmarkDeal.Index_Frequency = frequency;
            fBenchmarkDeal.Index_Offset = parent.Spot_Offset;
            fBenchmarkDeal.Index_Publication_Calendars = parent.Holiday_Calendar;
            fBenchmarkDeal.Index_Tenor = frequency;
            fBenchmarkDeal.Payment_Calendars = parent.Holiday_Calendar;
            fBenchmarkDeal.Payment_Interval = frequency;
            fBenchmarkDeal.Payment_Offset = 0;
            fBenchmarkDeal.Payment_Timing = PaymentTiming3.End;
            fBenchmarkDeal.Principal = 1.0;
            fBenchmarkDeal.Reset_Type = ResetType.Standard;
        }

        /// <summary>
        /// Calculate the swap rate for the cap.
        /// </summary>
        /// <param name="priceFactors">The price factors.</param>
        /// <returns>The swap rate.</returns>
        private double SwapRate(PriceFactorList priceFactors)
        {
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Debug.Assert(fBenchmarkDeal != null, "fBenchmarkDeal cannot be null.");
            Debug.Assert(fBenchmarkDeal.IsBuilt(), "Benchmark cap deal must be built.");

            var forecastRate = priceFactors.GetInterface<IInterestRate>(fBenchmarkDeal.Forecast_Rate);

            var tDfStart = double.NegativeInfinity;
            var tDfEnd = double.NegativeInfinity;
            var baseDate = priceFactors.BaseDate;

            using (var cache = Vector.Cache(1))
            {
                Vector floatPv = cache.GetClear();
                Vector pvbp = cache.GetClear();
                Vector dfStart = cache.Get();
                Vector dfEnd = cache.Get();
                Vector forwardRate = cache.Get();
                Vector df = cache.Get();
                Vector swapRate = cache.Get();

                var cashflows = ((CFFloatingInterestListDeal)fBenchmarkDeal.fItems[0]).Cashflows;

                VectorEngine.For(
                    0,
                    cashflows.Count(),
                    i =>
                    {
                        var cashflow = cashflows[i];
                        var reset = cashflow.Resets.Single();

                        double tReset = CalcUtils.DaysToYears(reset.Reset_Date - baseDate);
                        double tStart = CalcUtils.DaysToYears(reset.Rate_Start_Date - baseDate);
                        double tEnd = CalcUtils.DaysToYears(reset.Rate_End_Date - baseDate);
                        double tPay = CalcUtils.DaysToYears(cashflow.Payment_Date - baseDate);

                        InterestRateUtils.LiborRate(forwardRate, forecastRate, 0.0, tReset, tStart, tEnd, reset.Rate_Year_Fraction, dfStart, ref tDfStart, dfEnd, ref tDfEnd);
                        forecastRate.GetValue(df, 0.0, tPay);

                        floatPv.AddProduct(cashflow.Accrual_Year_Fraction, forwardRate * df);
                        pvbp.AddProduct(cashflow.Accrual_Year_Fraction, df);

                        return LoopAction.Continue;
                    });

                swapRate.Assign(floatPv / VectorMath.Max(pvbp, CalcUtils.TINY));

                return swapRate[0];
            }
        }

        /// <summary>
        /// Represents a caplet point.
        /// </summary>
        public class CapletPoint
        {
            /// <summary>
            /// Gets or sets the moneyness (forward rate - strike).
            /// </summary>
            public double Moneyness { get; set; }

            /// <summary>
            /// Gets or sets the expiry in years.
            /// </summary>
            public double Expiry { get; set; }

            /// <summary>
            /// Gets or sets the term in years.
            /// </summary>
            public double Term { get; set; }

            /// <summary>
            /// Gets or sets the forward rate.
            /// </summary>
            public double ForwardRate { get; set; }
        }
    }
}