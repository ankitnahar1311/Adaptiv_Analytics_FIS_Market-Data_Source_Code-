using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Available methods of cap volatility bootstrapping.
    /// </summary>
    public enum CapVolBootstrapperMethod 
    {
        Knop,
        Step        
    }

    /// <summary>
    /// The cap volatility bootstrapper.
    /// </summary>
    public class CapVolBootstrapper : Bootstrapper
    {
        private const double MinVolatility = 0.0;
        private const double MaxVolatility = 100.0;

        private readonly ErrorList fErrors = new ErrorList();

        private double fLowerBracket;
        private double fUpperBracket;
        private ValuationList fValuationList;

        /// <summary>
        /// Initializes a new instance of the <see cref="CapVolBootstrapper"/> class.
        /// </summary>
        public CapVolBootstrapper()
        {
            Lower_Bracket = MinVolatility;
            Upper_Bracket = MaxVolatility;
            Tolerance = 1e-08;
        }

        /// <summary>
        /// Gets or sets the method to be used for bootstrapping.
        /// </summary>
        public CapVolBootstrapperMethod Method
        {
            get;
            set;
        }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Lower_Bracket
        {
            get
            {
                return fLowerBracket;
            }
            set
            {
                ValidateLowerBracket(value);
                fLowerBracket = value;
            }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Upper_Bracket
        {
            get
            {
                return fUpperBracket;
            }
            set
            {
                ValidateUpperBracket(value);
                fUpperBracket = value;
            }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerance applies to the x value in the equation F(x) = 0,
        /// rather than how close F(x) is to zero.
        /// </summary>
        public double Tolerance
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(InterestRateVolPrices); }
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(InterestRateVol); }
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactorList, "priceFactorList");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");

            base.RegisterDependent(targetId, marketPrice, priceFactorList, bootstrappingData);

            var dealSurface = (BenchmarkDealSurface)marketPrice;

            try
            {
                if (fValuationList != null)
                    return;

                var pointDeals = new DealList();

                if (!dealSurface.TryResolve(priceFactorList.BaseDate, priceFactorList.CalendarData, priceFactorList.StaticData, fErrors))
                    throw new AnalyticsException("Unable to resolve benchmark deal surface: " + dealSurface.DisplayName());

                var buildParams = new DealSkin.BuildParameters(fErrors, bootstrappingData.IssueData, priceFactorList.CalendarData, priceFactorList.StaticData);

                foreach (var point in dealSurface.OfType<IBenchmarkDealSurfacePoint>())
                {
                    var pointDealSkin = point.Deal as DealSkin;

                    if (pointDealSkin != null)
                        pointDealSkin.TryBuild(false, buildParams);

                    pointDeals.Add(point.Deal);
                }

                fValuationList = new ValuationList(bootstrappingData.MarketData.ValuationConfig, pointDeals, fErrors);

                fValuationList.RegisterFactors(priceFactorList, fErrors);
            }
            catch (AnalyticsException e)
            {
                fErrors.Add(e);
            }
        }

        /// <inheritdoc />
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            Ensure.ArgumentNotNull(targetPriceFactor, "targetPriceFactor");
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            // Check the internal error list for errors, as we may have generated some whilst recording dependencies.
            if (fErrors.MaxLevel() >= ErrorLevel.Error)
            {
                errors.Merge(fErrors);
                fErrors.Clear();
                return false;
            }

            var irVolPrices = marketPrice as InterestRateVolPrices;

            if (irVolPrices == null)
                throw new AnalyticsException("Could not calculate price factors as the market price was not a InterestRateVolPrices object.");

            var fxRate = priceFactors.RegisterInterface<IFxRate>(irVolPrices.Currency);

            // Work with a copy of the benchmark deals.
            List<CapPoint> capPoints = CloneCapPoints(irVolPrices, errors);

            // Set the distribution type of the target volatility surface to that of the interest rate underlying the benchmark quotes.
            var irVol = (InterestRateVol)targetPriceFactor;
            irVol.Distribution_Type = irVolPrices.Distribution_Type;

            // Set up a temporary copy of the target interest rate volatility price factor.
            var irVolCopy = new InterestRateVol();
            irVol.CopyTo(irVolCopy);
            irVolCopy.fID = new FactorID(irVol.fID.ToCode() + "_Temp");
            irVolCopy.Surface.Clear();

            try
            {
                priceFactors.Add(irVolCopy);
                try
                {
                    PreparePoints(capPoints, irVolCopy, fxRate, priceFactors, bootstrappingData, errors);
                    StripVolatilities(capPoints, irVolPrices, irVolCopy, irVol, priceFactors, bootstrappingData, errors);
                }
                finally
                {
                    priceFactors.Remove(irVolCopy);
                }

                if (errors.MaxLevel() >= ErrorLevel.Error)
                    return false;

                errors.Add(ErrorLevel.Info, string.Format("Bootstrapping of {0} {1} successful.", targetPriceFactor.GetID(), targetPriceFactor.DisplayName()));
                return true;
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Error, string.Format("Could not bootstrap {0} {1}.", targetPriceFactor.GetID(), targetPriceFactor.DisplayName()), e);
                return false;
            }
        }

        /// <summary>
        /// Validates the lower bracket.
        /// </summary>
        protected void ValidateLowerBracket(double value)
        {
            if (value < MinVolatility)
                throw new AnalyticsException("The lower bracket for the interest rate volatility must be greater than " + MinVolatility);

            if (value > MaxVolatility)
                throw new AnalyticsException("The lower bracket for the interest rate volatility must not be greater than " + MaxVolatility);
        }

        /// <summary>
        /// Validates the upper bracket.
        /// </summary>
        protected void ValidateUpperBracket(double value)
        {
            if (value < MinVolatility)
                throw new AnalyticsException("The upper bracket for the interest rate volatility must be greater than " + MinVolatility);

            if (value > MaxVolatility)
                throw new AnalyticsException("The upper bracket for the interest rate volatility must not be greater than " + MaxVolatility);
        }

        /// <summary>
        /// Returns the volatility applicable to the given point.  If the point is quoted by volatility, this will just return the
        /// quoted volatility appropriately scaled.  If the point is quoted by a premium, the implied volatility will be calculated from
        /// the premium.
        /// </summary>
        /// <param name="point">The market price point for which an implied volatility is required.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> to be used to calculate an implied volatility if the point is quoted by premium.</param>
        /// <param name="valuationSelector">A <see cref="ValuationSelector"/> to be used to calculate an implied volatility if the point is quoted by premium.</param>
        /// <param name="volProblem">A <see cref="VolatilityForCapValueProblem"/> to be used to calculate an implied volatility if the point is quoted by premium.</param>
        /// <param name="rootFinder">A <see cref="BrentRootFinder"/> to be used to calculate an implied volatility if the point is quoted by premium.</param>
        /// <param name="errors">A <see cref="ErrorList"/> to be used for message logging.</param>
        /// <returns>The volatility applicable to the given point.</returns>
        private static double GetOrCalculatePointVolatility(CapPoint point, PriceFactorList priceFactors, ValuationSelector valuationSelector, VolatilityForCapValueProblem volProblem, BrentRootFinder rootFinder, ErrorList errors)
        {
            Debug.Assert(point != null, "point cannot be null.");
            Debug.Assert(valuationSelector != null, "valuationSelector cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(volProblem != null, "volProblem cannot be null.");
            Debug.Assert(rootFinder != null, "rootFinder cannot be null.");
            Debug.Assert(errors != null, "errors cannot be null.");

            // We don't need to calculate this point if the original data was given as a volatility.
            if (point.Quote_Type == CapQuoteType.Implied_Volatility)
                return point.Quoted_Market_Value * Percentage.PercentagePoint;

            point.PrepareForValuation(priceFactors, valuationSelector, errors);

            return point.CalculateVolatility(volProblem, rootFinder);
        }

        /// <summary>
        /// Given a set of points from a cap volatility surface, add any additional points necessary to form a complete surface
        /// with points for all caplet expiries and strikes.  Par vols are interpolated for those points that are added from the
        /// par vols supplied (or implied by in the case of points quoted by premium) with the given set of points.
        /// </summary>
        /// <param name="capPoints">The <see cref="CapPoint"/>s that represent the sparse surface.</param>
        /// <param name="templateCapPoint">A template <see cref="CapPoint"/> to be cloned when creating any additional points.</param>
        /// <param name="tempVol">A temporary <see cref="InterestRateVol"/> price factor that is used to calculate point premiums from par vols.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> that is used to calculate point premiums from par vols.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="volProblem">A <see cref="VolatilityForCapValueProblem"/> to be used to calculate par vols for any points quoted by premium.</param>
        /// <param name="rootFinder">A <see cref="BrentRootFinder"/> to be used to calculate par vols for any points quoted by premium.</param>
        /// <param name="errors">An error list.</param>
        /// <returns>The points that represent a complete surface with a point for every solvable caplet expiry and strike.</returns>
        private static IEnumerable<CapPoint> TransformToCompleteSurface(IEnumerable<CapPoint> capPoints, CapPoint templateCapPoint, InterestRateVol tempVol, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, VolatilityForCapValueProblem volProblem, BrentRootFinder rootFinder, ErrorList errors)
        {
            Debug.Assert(capPoints != null, "capPoints cannot be null.");
            Debug.Assert(templateCapPoint != null, "templateCapPoint cannot be null.");
            Debug.Assert(tempVol != null, "tempVol cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrapping data cannot be null.");
            Debug.Assert(volProblem != null, "volProblem cannot be null.");
            Debug.Assert(rootFinder != null, "rootFinder cannot be null.");
            Debug.Assert(errors != null, "errors cannot be null.");

            if (!capPoints.Any())
                yield break;

            // Get the expiry terms for all solvable caplets from a cap point with the longest expiry and build
            // a dictionary to be used to map an expiry into an index into the first dimension of the completeSurfacePoints array below.
            var expiries = GetSolvableCapletExpiries(capPoints.Last()).ToList();
            var expiryIndexes = expiries.Select((expiry, index) => new { expiry, index }).ToDictionary(x => x.expiry, x => x.index);

            // Get all the strikes from the given cap points and build a dictionary to be used to map
            // a strike into an index into the second dimension of the completeSurfacePoints array below.
            var strikes = capPoints.Select(p => p.Strike).Distinct().OrderBy(p => p).ToList();
            var strikeIndexes = strikes.Select((strike, index) => new { strike, index }).ToDictionary(x => x.strike, x => x.index);

            var completeSurfacePoints = new CapPoint[expiries.Count, strikes.Count];

            var parVolGrid = PopulateCompleteSurfaceFromGivenPoints(capPoints, completeSurfacePoints, priceFactors, bootstrappingData, volProblem, rootFinder, expiryIndexes, strikeIndexes, errors);

            GeneratePointsToCompleteSurface(completeSurfacePoints, priceFactors, bootstrappingData, templateCapPoint, expiries, strikes, parVolGrid, tempVol, errors);

            for (int expiryIndex = 0; expiryIndex < expiries.Count; ++expiryIndex)
                for (int strikeIndex = 0; strikeIndex < strikes.Count; ++strikeIndex)
                    yield return completeSurfacePoints[expiryIndex, strikeIndex];
        }

        /// <summary>
        /// Add points from the original surface to <paramref name="completeSurfacePoints"/>.  Return a two-dimensional surface
        /// that contains par vols for the original surface points for each point's expiry and strike; this surface will be
        /// used to interpolate par vols for any points we add to build the complete surface.
        /// </summary>
        /// <param name="capPoints">The points supplied with the original surface.</param>
        /// <param name="completeSurfacePoints">A two-dimensional array indexed by expiry and strike large enough to hold the complete surface.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> that is used to calculate point premiums from par vols.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="volProblem">A <see cref="VolatilityForCapValueProblem"/> to be used to calculate par vols for any points quoted by premium.</param>
        /// <param name="rootFinder">A <see cref="BrentRootFinder"/> to be used to calculate par vols for any points quoted by premium.</param>
        /// <param name="expiryIndexes">A dictionary that maps caplet expiry terms into indexes into the first dimension of the <paramref name="completeSurfacePoints"/> array.</param>
        /// <param name="strikeIndexes">A dictionary that maps strikes into indexes into the second dimension of the <paramref name="completeSurfacePoints"/> array.</param>
        /// <param name="errors">An error list.</param>
        /// <returns>A two-dimensional surface that contains par vols for the original surface points for each point's expiry and strike.</returns>
        private static Surface PopulateCompleteSurfaceFromGivenPoints(IEnumerable<CapPoint> capPoints, CapPoint[,] completeSurfacePoints, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, VolatilityForCapValueProblem volProblem, BrentRootFinder rootFinder, Dictionary<GeneralizedInterestRateTerm, int> expiryIndexes, Dictionary<Percentage, int> strikeIndexes, ErrorList errors)
        {
            Debug.Assert(capPoints != null, "capPoints cannot be null.");
            Debug.Assert(completeSurfacePoints != null, "completeSurfacePoints cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrapping data cannot be null.");
            Debug.Assert(volProblem != null, "volProblem cannot be null.");
            Debug.Assert(rootFinder != null, "rootFinder cannot be null.");
            Debug.Assert(expiryIndexes != null, "expiryIndexes cannot be null.");
            Debug.Assert(strikeIndexes != null, "strikeIndexes cannot be null.");
            Debug.Assert(errors != null, "errors cannot be null.");

            var parVolGrid = new Surface(2);
            var parVolIndexes = new double[2];

            foreach (var point in capPoints)
            {
                int expiryIndex = expiryIndexes[point.Expiry];

                completeSurfacePoints[expiryIndexes[point.Expiry], strikeIndexes[point.Strike]] = point;

                SetParVolGridIndexes(expiryIndex, point.Strike, parVolIndexes);

                parVolGrid.SetValue(parVolIndexes, GetOrCalculatePointVolatility(point, priceFactors, bootstrappingData.MarketData.ValuationConfig, volProblem, rootFinder, errors));
            }

            return parVolGrid;
        }

        /// <summary>
        /// Generate any points necessary to complete the surface so that it has a point for every solvable caplet expiry
        /// and strike.  Add these points to <paramref name="completeSurfacePoints"/>.
        /// </summary>
        /// <param name="completeSurfacePoints">A two-dimensional array indexed by expiry then strike that will hold the complete surface.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> that is used to calculate point premiums from par vols.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="templateCapPoint">A template <see cref="CapPoint"/> to be cloned when creating any additional points.</param>
        /// <param name="expiries">All the solvable caplet expiry terms in the surface.</param>
        /// <param name="strikes">All the strikes in the surface.</param>
        /// <param name="parVolGrid">A two-dimensional surface that has been populated with par vols for those points supplied in the original surface.</param>
        /// <param name="tempVol">A temporary <see cref="InterestRateVol"/> price factor that is used to calculate point premiums from par vols.</param>
        /// <param name="errors">An error list.</param>
        private static void GeneratePointsToCompleteSurface(CapPoint[,] completeSurfacePoints, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, CapPoint templateCapPoint, List<GeneralizedInterestRateTerm> expiries, List<Percentage> strikes, Surface parVolGrid, InterestRateVol tempVol, ErrorList errors)
        {
            Debug.Assert(completeSurfacePoints != null, "completeSurfacePoints cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrapping data cannot be null.");
            Debug.Assert(templateCapPoint != null, "templateCapPoint cannot be null.");
            Debug.Assert(expiries != null, "expiries cannot be null.");
            Debug.Assert(strikes != null, "strikes cannot be null.");
            Debug.Assert(parVolGrid != null, "parVolGrid cannot be null.");
            Debug.Assert(tempVol != null, "tempVol cannot be null.");
            Debug.Assert(errors != null, "errors cannot be null.");

            BenchmarkSurfacePointErrors surfacePointErrors = new BenchmarkSurfacePointErrors(errors);

            for (int expiryIndex = 0; expiryIndex < expiries.Count; ++expiryIndex)
            {
                var expiry = expiries[expiryIndex];

                for (int strikeIndex = 0; strikeIndex < strikes.Count; ++strikeIndex)
                {
                    var strike = strikes[strikeIndex];

                    if (completeSurfacePoints[expiryIndex, strikeIndex] != null)
                        continue;

                    var newPoint = (CapPoint)templateCapPoint.Clone(templateCapPoint.Parent(), surfacePointErrors);

                    newPoint.SetVolatilityPriceFactor(tempVol);

                    double parVol = parVolGrid[strike][expiryIndex].Get();

                    newPoint.Quote_Type = CapQuoteType.Implied_Volatility;
                    newPoint.Quoted_Market_Value = parVol * Percentage.OverPercentagePoint;
                    newPoint.SetVolatility(parVol);

                    PrepareTemporaryPoint(newPoint, expiry, strike, priceFactors, bootstrappingData, errors);

                    completeSurfacePoints[expiryIndex, strikeIndex] = newPoint;
                }
            }
        }

        /// <summary>
        /// Populate <paramref name="gridIndexes"/> with indexes necessary to obtain an interpolated
        /// par vol from the par vol surface.
        /// </summary>
        /// <param name="expiryIndex">The index of the caplet expiry in an array of all caplet expiries.</param>
        /// <param name="strike">The strike.</param>
        /// <param name="gridIndexes">The array to be passed to the par vol grid <see cref="Surface"/>.</param>
        private static void SetParVolGridIndexes(int expiryIndex, Percentage strike, double[] gridIndexes)
        {
            Debug.Assert(gridIndexes != null, "gridIndexes cannot be null.");
            Debug.Assert(gridIndexes.Length == 2, "gridIndexes must have two elements.");

            gridIndexes[0] = strike;
            gridIndexes[1] = expiryIndex;
        }

        /// <summary>
        /// Gets an expiry <see cref="GeneralizedInterestRateTerm"/> for each solvable caplet in the given point.
        /// We don't return an expiry for the first caplet as we don't use this to calculate an implied vol.
        /// </summary>
        /// <param name="point">The <see cref="CapPoint"/> from which we require the solvable caplet expiries.</param>
        /// <returns>An expiry <see cref="GeneralizedInterestRateTerm"/> for each solvable caplet in the given point.</returns>
        private static IEnumerable<GeneralizedInterestRateTerm> GetSolvableCapletExpiries(CapPoint point)
        {
            Debug.Assert(point != null, "point cannot be null.");

            Term tenorTerm;
            if (!point.Tenor.TryGetTerm(out tenorTerm))
                throw new AnalyticsException(string.Format("Cap volatility surface Tenor {0} cannot be interpreted as a term.", point.Tenor.ToString()));

            Term expiryTerm;
            if (!point.Expiry.TryGetTerm(out expiryTerm))
                throw new AnalyticsException(string.Format("Cap volatility surface Expiry {0} cannot be interpreted as a term.", point.Expiry.ToString()));

            Term capletExpiryTerm = new Term(tenorTerm);
            for (capletExpiryTerm += tenorTerm; capletExpiryTerm <= expiryTerm; capletExpiryTerm += tenorTerm)
                yield return new GeneralizedInterestRateTerm(capletExpiryTerm.ToString().ToUpper());
        }

        /// <summary>
        /// Adds a point for each caplet to the supplied volatility surface.
        /// </summary>
        /// <param name="volatility">The volatility value to add to the surface.</param>
        /// <param name="capletPoints">The caplet points of the market price point from which the volatility is obtained.</param>
        /// <param name="irVol">The target interest rate volatility surface.</param>
        private static void AddVolatilityToSurface(double volatility, IEnumerable<CapPoint.CapletPoint> capletPoints, InterestRateVol irVol)
        {
            Debug.Assert(capletPoints != null, "capletPoints cannot be null.");
            Debug.Assert(irVol != null, "irVol cannot be null.");
            Debug.Assert(irVol.Surface != null, "irVol.Surface cannot be null.");

            foreach (var caplet in capletPoints)
            {
                irVol.Surface.SetValue(new[] { caplet.Moneyness, caplet.Expiry, caplet.Term }, volatility);
            }
        }

        /// <summary>
        /// Clones and returns the points of the supplied benchmark deal surface.
        /// </summary>
        /// <param name="capSurface">A benchmark cap deal surface.</param>
        /// <param name="errors">An error list.</param>
        /// <returns>A list of cloned cap points.</returns>
        private static List<CapPoint> CloneCapPoints(IBenchmarkDealSurface capSurface, ErrorList errors)
        {
            Debug.Assert(capSurface != null, "capSurface cannot be null.");

            var pointErrors = new BenchmarkSurfacePointErrors(errors);

            return capSurface
                .OfType<CapPoint>()
                .Where(point => point.Use == YesNo.Yes)
                .Select(point => (CapPoint)point.Clone(capSurface, pointErrors))
                .ToList();
        }

        /// <summary>
        /// Prepare the cap quote points:
        /// 1. Convert any quoted volatilities to premiums.
        /// 2. Point the caps to the supplied temporary interest rate volatility price factor.
        /// 3. Set the strike of any ATM caps.
        /// </summary>
        /// <param name="capPoints">A collection of cap price points.</param>
        /// <param name="tempVol">Temporary interest rate volatility price factor.</param>
        /// <param name="fxRate">FX rate of market price currency.</param>
        /// <param name="priceFactors">The list of price factors.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="errors">An error list.</param>
        private static void PreparePoints(IEnumerable<CapPoint> capPoints, InterestRateVol tempVol, IFxRate fxRate, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, ErrorList errors)
        {
            Debug.Assert(capPoints != null, "capPoints cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrappingData cannot be null.");
            Debug.Assert(bootstrappingData.MarketData != null, "bootstrappingData.MarketData cannot be null.");

            foreach (var point in capPoints)
            {
                point.SetVolatilityPriceFactor(tempVol);
                point.RebuildCap(errors, bootstrappingData.IssueData, priceFactors.CalendarData, priceFactors.StaticData);
                point.RemoveFirstCashflow(errors);
                point.SetStrikeIfAtm(priceFactors, bootstrappingData.IssueData, errors);

                if (point.Quote_Type == CapQuoteType.Premium)
                {
                    point.SetPremium(point.Quoted_Market_Value * Percentage.PercentagePoint * fxRate.BaseCurrencySpotPrice());
                }
                else
                {
                    point.SetVolatility(point.Quoted_Market_Value * Percentage.PercentagePoint);
                    point.PrepareForValuation(priceFactors, bootstrappingData.MarketData.ValuationConfig, errors);
                    point.SetPremium(point.GetValue(priceFactors));
                }
            }
        }

        /// <summary>
        /// Set up a supplied cap point with a new expiry and strike. Calculate its premium accordingly.
        /// </summary>
        /// <param name="tempPoint">The point to prepare.</param>
        /// <param name="expiry">The new expiry for the point.</param>
        /// <param name="strike">The new strike for the point.</param>
        /// <param name="priceFactors">The price factors.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="errors">An error list.</param>
        /// <returns>The prepared point.</returns>
        private static CapPoint PrepareTemporaryPoint(CapPoint tempPoint, GeneralizedInterestRateTerm expiry, Percentage strike, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, ErrorList errors)
        {
            Debug.Assert(tempPoint != null, "tempPoint cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrappingData cannot be null.");
            Debug.Assert(bootstrappingData.MarketData != null, "bootstrappingData.MarketData cannot be null.");

            tempPoint.Expiry = expiry;
            tempPoint.Strike = strike;
            tempPoint.RebuildCap(errors, bootstrappingData.IssueData, priceFactors.CalendarData, priceFactors.StaticData);
            tempPoint.RemoveFirstCashflow(errors);
            tempPoint.PrepareForValuation(priceFactors, bootstrappingData.MarketData.ValuationConfig, errors);
            tempPoint.SetPremium(tempPoint.GetValue(priceFactors));

            return tempPoint;
        }

        /// <summary>
        /// When using a lognormal distribution, this adds a warning for the given point if any of its caplets have negative forward rates.
        /// </summary>
        /// <param name="point">The cap point that produced the caplets.</param>
        /// <param name="capletPoints">The caplet points that are to be checked.</param>
        /// <param name="distributionType">The distribution type.</param>
        /// <param name="errors">An <see cref="ErrorList"/> with which to log the warnings.</param>
        private static void CheckNegativeForwardRates(CapPoint point, IEnumerable<CapPoint.CapletPoint> capletPoints, ProbabilityDistribution distributionType, ErrorList errors)
        {
            if (distributionType != ProbabilityDistribution.Lognormal)
                return;

            var negFwdRateCaplet = capletPoints.FirstOrDefault(c => c.ForwardRate < 0.0);

            if (negFwdRateCaplet == null)
                return;

            errors.Add(ErrorLevel.Warning, string.Format("A negative forward rate of {0:F4} has been calculated for the caplet with expiry time {1:F4} for point {2}.", negFwdRateCaplet.ForwardRate, negFwdRateCaplet.Expiry, point.QuoteDescription()));
        }

        /// <summary>
        /// Checks to see whether a given point's strike is valid in the context of the given distribution type.
        /// </summary>
        /// <param name="point">The point for which strike validation will be performed.</param>
        /// <param name="distributionType">The distribution type.</param>
        /// <param name="errors">An <see cref="ErrorList"/> to be used to warn the user about any invalid strikes.</param>
        /// <returns>True if the strike for the given point is valid, false otherwise.</returns>
        private static bool StrikeIsValid(CapPoint point, ProbabilityDistribution distributionType, ErrorList errors)
        {
            if (distributionType != ProbabilityDistribution.Lognormal)
                return true;

            if (point.Strike <= 0.0)
            {
                errors.Add(ErrorLevel.Warning, string.Format("Point {0} has a strike that is not greater than zero.  This is not permitted using a lognormal distribution.  The point will be ignored.", point.QuoteDescription()));
                return false;
            }

            return true;
        }

        /// <summary>
        /// Strip the volatilities from the cap quotes.
        /// </summary>
        /// <param name="capPoints">A collection of cap price points.</param>
        /// <param name="capSurface">The parent benchmark cap deal surface.</param>
        /// <param name="irVol">The target interest rate volatility price factor.</param>
        /// <param name="priceFactors">The price factors.</param>
        /// <param name="bootstrappingData">The bootstrapping data.</param>
        /// <param name="errors">An error list.</param>
        private void StripVolatilities(IEnumerable<CapPoint> capPoints, BenchmarkDealSurface capSurface, InterestRateVol tempVol, InterestRateVol irVol, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, ErrorList errors)
        {
            Debug.Assert(capPoints != null, "capPoints cannot be null.");
            Debug.Assert(priceFactors != null, "priceFactors cannot be null.");
            Debug.Assert(bootstrappingData != null, "bootstrappingData cannot be null.");
            Debug.Assert(bootstrappingData.MarketData != null, "bootstrappingData.MarketData cannot be null.");

            if (!capPoints.Any())
                return;

            // Create a reusable temporary cap point out of a clone of the first point.
            var pointErrors = new BenchmarkSurfacePointErrors(errors);
            var tempPoint = (CapPoint)capPoints.First().Clone(capSurface, pointErrors);

            var volProblem = new VolatilityForCapValueProblem(Lower_Bracket, Upper_Bracket, Tolerance, priceFactors, errors);
            var rootFinder = new BrentRootFinder();

            // Build a complete surface with a point for every caplet expiry and strike that is present in the given surface.
            // The par vols of the points added to form the complete surface are interpolated from the given points.
            var points = capPoints;
            
            if (Method == CapVolBootstrapperMethod.Knop)
                points = TransformToCompleteSurface(capPoints, tempPoint, tempVol, priceFactors, bootstrappingData, volProblem, rootFinder, errors).ToList();

            // Set the temporary cap point's volatility price factor to the target volatility price factor,
            // as we will value it using the surface obtained so far.
            tempPoint.SetVolatilityPriceFactor(irVol);

            List<GeneralizedInterestRateTerm> expiries = points.Select(point => point.Expiry).Distinct().ToList();

            if (expiries.Count < 1)
                return;

            // Loop through the points, which have been set up so that they are ordered by expiry and then strike.
            int expiryIdx = 0;
            foreach (CapPoint point in points)
            {
                // Increment the expiry index if we have moved to a new distinct expiry.
                if (!point.Expiry.Equals(expiries[expiryIdx]))
                    expiryIdx++;

                // Ignore points with an invalid strike that is <= 0.0 when using a lognormal distribution.
                if (!StrikeIsValid(point, irVol.Distribution_Type, errors))
                    continue;

                double volatility;

                if (expiryIdx == 0)
                {
                    volatility = GetOrCalculatePointVolatility(point, priceFactors, bootstrappingData.MarketData.ValuationConfig, volProblem, rootFinder, errors);
                }
                else
                {
                    // Obtain the cap point with at the lower expiry.
                    // If there is no lower-expiry point, set up the temporary point to expire at the lower term.
                    CapPoint lowerExpiryPoint = points.SingleOrDefault(p => p.Strike == point.Strike && p.Expiry.Equals(expiries[expiryIdx - 1]))
                        ?? PrepareTemporaryPoint(tempPoint, expiries[expiryIdx - 1], point.Strike, priceFactors, bootstrappingData, errors);

                    // Modify the effective date of the cap so that it begins on the maturity date of the lower-expiry cap.
                    point.SetEffectiveDate(((CapDeal)lowerExpiryPoint.Deal).Maturity_Date);
                    point.RebuildCap(errors, bootstrappingData.IssueData, priceFactors.CalendarData, priceFactors.StaticData);
                    point.PrepareForValuation(priceFactors, bootstrappingData.MarketData.ValuationConfig, errors);

                    // Temporarily reset its premium to the difference between the premiums of the current and the lower-expiry cap.
                    double premium = point.GetPremium();
                    point.SetPremium(premium - lowerExpiryPoint.GetPremium());

                    volatility = point.CalculateVolatility(volProblem, rootFinder);
                    point.SetPremium(premium);
                }

                var capletPoints = point.GetCapletPoints(priceFactors);

                // Check for negative forward rates, warning the user if any are found.
                CheckNegativeForwardRates(point, capletPoints, irVol.Distribution_Type, errors);

                AddVolatilityToSurface(volatility, capletPoints, irVol);
                priceFactors.Replace(irVol);
            }
        }
    }
}