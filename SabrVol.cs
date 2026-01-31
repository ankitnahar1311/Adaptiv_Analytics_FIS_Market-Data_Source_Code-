using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    [DisplayName("SABR Equity Price Volatility Market Price")]
    [Serializable]
    public class SabrEquityVolMarketPrice : SabrNonTenoredVolMarketPrice
    {
        /// <summary>
        /// Initialises the parameters.
        /// </summary>
        public SabrEquityVolMarketPrice()
        {
            Equity = string.Empty;
        }

        public SabrEquityVolMarketPrice(SabrEquityVolMarketPrice other) : base(other)
        {
            Equity = other.Equity;
        }

        /// <summary>
        /// Name of equity asset.
        /// </summary>
        public string Equity
        {
            get; set;
        }

        public override MarketPrice Clone()
        {
            return new SabrEquityVolMarketPrice(this);
        }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "SABR Equity Volatility Surface")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }
    }

    [DisplayName("SABR FX Volatility Market Price")]
    [Serializable]
    public class SabrFXVolMarketPrice : SabrNonTenoredVolMarketPrice
    {
        public SabrFXVolMarketPrice()
        {
        }

        public SabrFXVolMarketPrice(SabrFXVolMarketPrice other) : base(other)
        {
        }

        public override MarketPrice Clone()
        {
            return new SabrFXVolMarketPrice(this);
        }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "SABR FX Volatility Surface")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }
    }

    [DisplayName("SABR Price Index Volatility Market Price")]
    [Serializable]
    public class SabrPriceIndexVolMarketPrice : SabrTenoredVolMarketPrice
    {
        public SabrPriceIndexVolMarketPrice()
        {
        }

        public SabrPriceIndexVolMarketPrice(SabrPriceIndexVolMarketPrice other) : base(other)
        {
        }

        public override MarketPrice Clone()
        {
            return new SabrPriceIndexVolMarketPrice(this);
        }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "SABR Vol Inflation Surface")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }
    }

    [DisplayName("SABR Interest Rate Volatility Market Price")]
    [Serializable]
    public class SabrInterestRateVolMarketPrice : SabrInterestVolMarketPrice
    {
        public SabrInterestRateVolMarketPrice()
        {
        }

        public SabrInterestRateVolMarketPrice(SabrInterestRateVolMarketPrice other) : base(other)
        {
        }

        public override MarketPrice Clone()
        {
            return new SabrInterestRateVolMarketPrice(this);
        }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "SABR Interest Rate Volatility Surface")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }
    }

    [DisplayName("SABR Interest Yield Volatility Market Price")]
    [Serializable]
    public class SabrInterestYieldVolMarketPrice : SabrInterestVolMarketPrice
    {
        public SabrInterestYieldVolMarketPrice()
        {
            Fixed_Frequency = 0.5;
        }

        public SabrInterestYieldVolMarketPrice(SabrInterestYieldVolMarketPrice other) : base(other)
        {
            Fixed_Frequency = other.Fixed_Frequency;
        }

        /// <summary>
        /// The fixed side payment frequency of the swap's underlying yield quotes (default 6M).
        /// </summary>
        public Period Fixed_Frequency { get; set; }

        public override MarketPrice Clone()
        {
            return new SabrInterestYieldVolMarketPrice(this);
        }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "SABR Interest Yield Volatility Surface")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }
    }

    [Serializable]
    public abstract class SabrInterestVolMarketPrice : SabrTenoredVolMarketPrice
    {
        protected SabrInterestVolMarketPrice()
        {
            // For additive moneyness, default to ATM only.
            fMoneynessGrid = new TDoubleArray(0.0);
        }

        protected SabrInterestVolMarketPrice(SabrInterestVolMarketPrice other)
            : base(other)
        {
            Interest_Rate = other.Interest_Rate;
            Rate_Day_Count = other.Rate_Day_Count;
        }

        /// <summary>
        /// The ID of the interest rate price factor to be used to calculate a forward price if not provided in any given point.
        /// </summary>
        public string Interest_Rate { get; set; }

        /// <summary>
        /// Day count of the fixed side of the swap's underlying yield quotes.
        /// </summary>
        public DayCount Rate_Day_Count { get; set; }

        protected override string SabrPointToString(SabrVolPoint point)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0},Forward_Rate={1}", base.SabrPointToString(point), point.ForwardPrice);
        }
    }

    [Serializable]
    public abstract class SabrTenoredVolMarketPrice : SabrVolMarketPrice
    {
        protected SabrTenoredVolMarketPrice()
        {
        }

        protected SabrTenoredVolMarketPrice(SabrTenoredVolMarketPrice other) : base(other)
        {
        }

        protected override double? GetTenor(SabrVolBenchmarkPoint point)
        {
            return ((SabrVolTenoredBenchmarkPoint)point).Tenor.ToYears();
        }

        protected override string SabrPointToString(SabrVolPoint point)
        {
            return point.Tenor == null ?
                base.SabrPointToString(point) :
                string.Format(CultureInfo.InvariantCulture, "{0},Tenor={1}", base.SabrPointToString(point), point.Tenor.Value);
        }
    }

    [Serializable]
    public abstract class SabrNonTenoredVolMarketPrice : SabrVolMarketPrice
    {
        protected SabrNonTenoredVolMarketPrice()
        {
        }

        protected SabrNonTenoredVolMarketPrice(SabrNonTenoredVolMarketPrice other) : base(other)
        {
        }

        protected override double? GetTenor(SabrVolBenchmarkPoint point)
        {
            return null;
        }
    }

    /// <summary>
    /// The base class for all SABR Market data objects
    /// </summary>
    [Serializable]
    public abstract class SabrVolMarketPrice : BenchmarkDealSurface
    {
        protected TDoubleArray fMoneynessGrid;

        private List<SabrVolPoint> fSabrVolPoints;

        protected SabrVolMarketPrice()
        {
            // Default set of typical multiplicative moneyness values.
            fMoneynessGrid = new TDoubleArray(0.5, 0.6, 0.7, 0.8, 0.9, 1.0, 1.1, 1.2, 1.3, 1.4, 1.5);
        }

        protected SabrVolMarketPrice(SabrVolMarketPrice other) : base(other)
        {
            fMoneynessGrid = new TDoubleArray(other.Moneyness_Grid);
            Currency = other.Currency;
        }

        /// <summary>
        /// The moneynesses on which volatility is reported by the bootstrapper.
        /// </summary>
        public TDoubleArray Moneyness_Grid
        {
            get { return fMoneynessGrid; }
            set { fMoneynessGrid.Set(value, s => s.Distinct().OrderBy(f => f)); }
        }

        public string Currency
        {
            get;
            set;
        }

        public IEnumerable<SabrVolPoint> SabrPoints()
        {
            if (fSabrVolPoints != null)
                return fSabrVolPoints;

            fSabrVolPoints = new List<SabrVolPoint>();

            var enumerator = GetEnumerator();
            while (enumerator.MoveNext())
            {
                var point = enumerator.Current;

                if (point.Use == YesNo.No)
                    continue;

                var sabrPoint = (SabrVolBenchmarkPoint)point;

                fSabrVolPoints.Add(
                    new SabrVolPoint(SabrPointToString)
                    {
                        TimeToExpiry = sabrPoint.Expiry.ToYears(),
                        Tenor = GetTenor(sabrPoint),
                        AtmVol = sabrPoint.ATM_Volatility,
                        ForwardPrice = sabrPoint.GetForwardPrice(),
                        Beta = sabrPoint.Beta,
                        Nu = sabrPoint.Nu,
                        Rho = sabrPoint.Rho
                    });
            }

            return fSabrVolPoints;
        }

        protected abstract double? GetTenor(SabrVolBenchmarkPoint point);

        protected virtual string SabrPointToString(SabrVolPoint point)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "Time_To_Expiry={0},ATM_Volatility={1},Nu={2},Rho={3},Beta={4}",
                point.TimeToExpiry,
                point.AtmVol,
                point.Nu,
                point.Rho,
                point.Beta);
        }
    }

    [Serializable]
    public abstract class SabrInterestVolBootstrapperBase<TSabrSurface, TPriceFactor> : SabrTenoredBootstrapperBase<TSabrSurface, TPriceFactor>
        where TSabrSurface : SabrInterestVolMarketPrice
        where TPriceFactor : PriceFactor, new()
    {
        protected IInterestRate fInterestRate;
        protected DayCount fDayCount;

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetID, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            base.RegisterDependent(targetID, marketPrice, priceFactorList, bootstrappingData);

            var sabrSurface = (TSabrSurface)marketPrice;

            var points = sabrSurface.SabrPoints();

            // The interest rate (defaulting to that of the currency) will be used to calculate any missing forward rates.
            if (points.Any(point => point.ForwardPrice <= CalcUtils.TINY))
                fInterestRate = priceFactorList.RegisterInterface<IInterestRate>(InterestRateUtils.GetRateId(sabrSurface.Interest_Rate, sabrSurface.Currency));
        }

        /// <inheritdoc />
        protected override bool PreCalculate(SabrVolMarketPrice sabrSurface, IPriceFactor targetPriceFactor, ErrorList errors)
        {
            if (!base.PreCalculate(sabrSurface, targetPriceFactor, errors))
                return false;

            var interestVolSurface = sabrSurface as SabrInterestVolMarketPrice;

            if (interestVolSurface == null)
                throw new ArgumentException("sabrSurface must be an SabrInterestVolMarketPrice", "sabrSurface");

            fDayCount = interestVolSurface.Rate_Day_Count;

            return true;
        }

        /// <inheritdoc />
        protected override void PrepareSabrPoint(SabrVolPoint sabrPoint, SabrVolMarketPrice sabrSurface, PriceFactorList priceFactors)
        {
            if (sabrPoint.ForwardPrice > CalcUtils.TINY)
                return;

            // Set the forward rate on the supplied SABR point.
            double tStart = sabrPoint.TimeToExpiry;
            double tEnd = tStart + (sabrPoint.Tenor ?? 0.0);

            using (var cache = Vector.Cache(1))
            {
                var forwardRate = cache.Get();
                CalculateForwardRate(forwardRate, tStart, tEnd);
                sabrPoint.ForwardPrice = forwardRate[0];
            }
        }

        /// <inheritdoc />
        protected override IEnumerable<double> GetValidMoneyness(ErrorList errors)
        {
            return fMoneynessGrid;
        }

        /// <inheritdoc />
        protected override IEnumerable<BlackVolSurfacePoint> CalculateSlice(SabrVolPoint sabrPoint, IEnumerable<double> moneynessCollection, ErrorList errorlist)
        {
            if (sabrPoint.ForwardPrice < CalcUtils.TINY)
            {
                errorlist.Add(ErrorLevel.Warning, string.Format("Forward rate for {0} must be positive.", sabrPoint));
                yield break;
            }

            double adjustedAlpha = sabrPoint.FindAdjustedAlpha();

            foreach (var addMoneyness in moneynessCollection)
            {
                double strike = sabrPoint.ForwardPrice - addMoneyness;

                if (strike < CalcUtils.TINY)
                {
                    errorlist.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Moneyness {0} does not imply a positive strike for {1}.", addMoneyness, sabrPoint));
                    continue;
                }

                double multiplicativeMoneyness = sabrPoint.ForwardPrice / strike;
                double vol = sabrPoint.GetBlackVol(adjustedAlpha, multiplicativeMoneyness);

                yield return new BlackVolSurfacePoint
                {
                    TimeToExpiry = sabrPoint.TimeToExpiry,
                    Tenor = sabrPoint.Tenor,
                    Moneyness = addMoneyness,
                    Vol = vol
                };
            }
        }

        /// <summary>
        /// Calculate the forward rate between the supplied start and end times.
        /// </summary>
        protected abstract void CalculateForwardRate(Vector forwardRate, double tStart, double tEnd);
    }

    [Serializable]
    public abstract class SabrTenoredBootstrapperBase<TSabrSurface, TPriceFactor> : SabrBootstrapperBase<TSabrSurface, TPriceFactor>
        where TSabrSurface : SabrTenoredVolMarketPrice
        where TPriceFactor : PriceFactor, new()
    {
        public override sealed Type PriceFactorType
        {
            get { return typeof(TPriceFactor); }
        }

        protected override int DerivedSurfaceDimension
        {
            get { return 3; }
        }

        protected override double[] MapSabrPointsToCoordinates(BlackVolSurfacePoint point)
        {
            Debug.Assert(point.Tenor.HasValue);
            return new[] { point.Moneyness, point.TimeToExpiry, point.Tenor.Value };
        }

        protected override Surface ApplyResultsToGrids(Surface surface, DoubleArray moneynessGrid)
        {
            var outputSurface = new Surface(DerivedSurfaceDimension, ExtrapolationMethod.Flat, InterpolationDirection.Linear);

            // Take the tenor grid to be the tenor of all SABR points.
            var tenorGrid = GetGrid(surface, 2).ToList();

            // Take the time to expiry grid to be the time to expiry of all SABR points.
            var timeToExpiryGrid = GetGrid(surface, 1).ToList();

            foreach (var timeToExpiry in timeToExpiryGrid)
            {
                foreach (var moneyness in moneynessGrid)
                {
                    foreach (var tenor in tenorGrid)
                    {
                        outputSurface.SetValue(new double[] { moneyness, timeToExpiry, tenor }, surface.GetValueVarArgs(new double[] { moneyness, timeToExpiry, tenor }));
                    }
                }
            }

            return outputSurface;
        }
    }

    /// <summary>
    /// The base for all sabr bootstrapper classes
    /// </summary>
    /// <typeparam name="TSabrSurface">The sabr surface type</typeparam>
    /// <typeparam name="TPriceFactor">The price factor type</typeparam>
    [Serializable]
    public abstract class SabrNonTenoredBootstrapperBase<TSabrSurface, TPriceFactor> : SabrBootstrapperBase<TSabrSurface, TPriceFactor>
        where TSabrSurface : SabrNonTenoredVolMarketPrice
        where TPriceFactor : PriceFactor, new()
    {
        public override Type PriceFactorType
        {
            get { return typeof(TPriceFactor); }
        }

        protected override int DerivedSurfaceDimension
        {
            get { return 2; }
        }

        protected override double[] MapSabrPointsToCoordinates(BlackVolSurfacePoint point)
        {
            return new[] { point.Moneyness, point.TimeToExpiry };
        }

        /// <summary>
        /// Construct a surface by filtering the input surface through the date and moneyness grids provided.
        /// </summary>
        /// <param name="surface">The surface to filter.</param>
        /// <param name="moneynessGrid">Moneyness grid.</param>
        protected override Surface ApplyResultsToGrids(Surface surface, DoubleArray moneynessGrid)
        {
            var outputSurface = new Surface(DerivedSurfaceDimension, ExtrapolationMethod.Flat, InterpolationDirection.Linear);

            // Take the time to expiry grid to be the time to expiry of all SABR points.
            var timeToExpiryGrid = GetGrid(surface, 1).ToList();

            foreach (var timeToExpiry in timeToExpiryGrid)
            {
                foreach (var moneyness in moneynessGrid)
                {
                    outputSurface.SetValue(new[] { moneyness, timeToExpiry },
                        surface.GetValueVarArgs(new[] { moneyness, timeToExpiry }));
                }
            }

            return outputSurface;
        }
    }

    /// <summary>
    /// Base class for bootstrapper.
    /// </summary>
    /// <typeparam name="TSabrSurface">The Market Price</typeparam>
    /// <typeparam name="TPriceFactor">The price factor type</typeparam>
    [Serializable]
    public abstract class SabrBootstrapperBase<TSabrSurface, TPriceFactor> : Bootstrapper
        where TSabrSurface : SabrVolMarketPrice
        where TPriceFactor : PriceFactor, new()
    {
        protected DoubleArray fMoneynessGrid;

        /// <summary>
        /// Indicate the type of MarketPrice class that this Bootstrapper can be used with.
        /// </summary>
        public override sealed Type MarketDataType
        {
            get { return typeof(TSabrSurface); }
        }

        /// <summary>
        /// Number of inputs.
        /// </summary>
        protected abstract int DerivedSurfaceDimension
        {
            get;
        }

        /// <summary>
        /// Produce a PriceFactor containing derived market data produced by calculating (or bootstrapping) the
        /// market-quoted market data held by the given market data class.  The PriceFactorList will contain
        /// derived market data upon which this Bootstrapper has reported it has dependencies.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var volatilitySurface = new Surface(DerivedSurfaceDimension, ExtrapolationMethod.Flat, InterpolationDirection.Linear);
            var sabrSurface = marketPrice as SabrVolMarketPrice;

            Debug.Assert(sabrSurface != null);

            if (!PreCalculate(sabrSurface, targetPriceFactor, errors))
                return false;

            var blackSurfacePoints = new List<IEnumerable<BlackVolSurfacePoint>>();

            foreach (var sabrPoint in sabrSurface.SabrPoints())
            {
                PrepareSabrPoint(sabrPoint, sabrSurface, priceFactors);
                blackSurfacePoints.Add(CalculateSlice(sabrPoint, GetValidMoneyness(errors), errors));
            }

            if (!blackSurfacePoints.Any())
            {
                errors.Add(ErrorLevel.Error, string.Format("Bootstrapping of {0} failed: 0 SABR points specified.", targetPriceFactor));
                return false;
            }

            errors.Add(ErrorLevel.Info, string.Format("Bootstrapping of {0}: {1} SABR points specified.", targetPriceFactor, blackSurfacePoints.Count));

            foreach (var strikePoints in blackSurfacePoints)
            {
                foreach (var point in strikePoints)
                {
                    volatilitySurface.SetValue(MapSabrPointsToCoordinates(point), point.Vol);
                }
            }

            volatilitySurface = ApplyResultsToGrids(volatilitySurface, fMoneynessGrid);

            if (PopulatePriceFactor(volatilitySurface, targetPriceFactor))
            {
                errors.Add(ErrorLevel.Info, string.Format("Bootstrapping of {0} successful.", targetPriceFactor));
                return true;
            }

            errors.Add(ErrorLevel.Error, string.Format("Bootstrapping of {0} failed.", targetPriceFactor));
            return false;
        }

        /// <summary>
        /// Prepare the bootrapper for calculation.
        /// </summary>
        protected virtual bool PreCalculate(SabrVolMarketPrice sabrSurface, IPriceFactor targetPriceFactor, ErrorList errors)
        {
            fMoneynessGrid = sabrSurface.Moneyness_Grid;

            if (fMoneynessGrid.Count != 0)
                return true;

            errors.Add(ErrorLevel.Error, string.Format("Bootstrapping of {0} failed: no moneyness grid specified.", targetPriceFactor));
            return false;
        }

        /// <summary>
        /// Prepare a SABR point for calculation.
        /// </summary>
        protected virtual void PrepareSabrPoint(SabrVolPoint sabrPoint, SabrVolMarketPrice sabrSurface, PriceFactorList priceFactors)
        {
        }

        /// <summary>
        /// Return a subset of the moneyness grid of valid values, reporting warnings for any that are excluded.
        /// </summary>
        protected virtual IEnumerable<double> GetValidMoneyness(ErrorList errors)
        {
            // Use only positive moneyness.
            foreach (var moneyness in fMoneynessGrid)
            {
                if (moneyness > CalcUtils.TINY)
                    yield return moneyness;
                else
                    errors.Add(ErrorLevel.Warning, string.Format("Moneyness of SABR Vol Market Price is {0}. It must positive.", moneyness));
            }
        }

        /// <summary>
        /// Get the surface of the volatility price factor.
        /// </summary>
        protected abstract Surface GetSurface(TPriceFactor priceFactor);

        /// <summary>
        /// Map a bootstrapped Black Vol point to coordinates on the surface of the volatility price factor.
        /// </summary>
        protected abstract double[] MapSabrPointsToCoordinates(BlackVolSurfacePoint point);

        /// <summary>
        /// Interpolate result across a set of tenored and non-tenored grids and a moneyness grid.
        /// </summary>
        protected abstract Surface ApplyResultsToGrids(Surface surface, DoubleArray moneynessGrid);

        /// <summary>
        /// Return a set of values at a particular index from points on a surface.
        /// </summary>
        protected IEnumerable<double> GetGrid(Surface surface, int index)
        {
            var iterator = new SurfaceIter(surface);

            while (!iterator.AtEnd)
            {
                var args = new double[DerivedSurfaceDimension];
                double value = 0;
                iterator.GetPoint(ref args, ref value);

                yield return args[index];
                iterator.Next();
            }
        }

        /// <summary>
        /// Calculate a set of Black Vol point given a SABR Vol point and a moneyness grid.
        /// </summary>
        protected virtual IEnumerable<BlackVolSurfacePoint> CalculateSlice(SabrVolPoint sabrPoint, IEnumerable<double> moneynessCollection, ErrorList errorlist)
        {
            double adjustedAlpha = sabrPoint.FindAdjustedAlpha();

            foreach (var moneyness in moneynessCollection)
            {
                double vol = sabrPoint.GetBlackVol(adjustedAlpha, moneyness);
                yield return new BlackVolSurfacePoint
                {
                    TimeToExpiry = sabrPoint.TimeToExpiry,
                    Tenor = sabrPoint.Tenor,
                    Moneyness = moneyness,
                    Vol = vol
                };
            }
        }

        /// <summary>
        /// Set the surface of the volatility price factor.
        /// </summary>
        private bool PopulatePriceFactor(Surface derivedVolatilitySurface, IPriceFactor derivedPriceFactor)
        {
            var output = (TPriceFactor)derivedPriceFactor;

            // Copy over surface.
            GetSurface(output).Assign(derivedVolatilitySurface);

            return true;
        }
    }

    /// <summary>
    /// SABR bootstrapper for PriceIndexVolatility.
    /// </summary>
    [DisplayName("SABR Price Index Volatility Bootstrapper")]
    [Serializable]
    public class SabrPriceIndexVolBootstrapper : SabrTenoredBootstrapperBase<SabrPriceIndexVolMarketPrice, PriceIndexVolatility>
    {
        protected override Surface GetSurface(PriceIndexVolatility priceFactor)
        {
            return priceFactor.Surface;
        }
    }

    /// <summary>
    /// SABR bootstrapper for InterestYieldVol.
    /// </summary>
    [DisplayName("SABR Interest Yield Volatility Bootstrapper")]
    [Serializable]
    public class SabrInterestYieldVolBootstrapper : SabrInterestVolBootstrapperBase<SabrInterestYieldVolMarketPrice, InterestYieldVol>
    {
        private double fFrequency;

        /// <inheritdoc />
        protected override Surface GetSurface(InterestYieldVol priceFactor)
        {
            return priceFactor.Surface;
        }

        /// <inheritdoc />
        protected override bool PreCalculate(SabrVolMarketPrice sabrSurface, IPriceFactor targetPriceFactor, ErrorList errors)
        {
            if (!base.PreCalculate(sabrSurface, targetPriceFactor, errors))
                return false;

            var yieldVolSurface = sabrSurface as SabrInterestYieldVolMarketPrice;

            if (yieldVolSurface == null)
                throw new ArgumentException("sabrSurface must be an SabrInterestYieldVolMarketPrice", "sabrSurface");

            fFrequency = yieldVolSurface.Fixed_Frequency;

            return true;
        }

        /// <inheritdoc />
        protected override void CalculateForwardRate(Vector forwardRate, double tStart, double tEnd)
        {
            InterestRateUtils.SwapRate(forwardRate, fInterestRate, 0.0, tStart, tStart, tEnd, fFrequency, fDayCount);
        }
    }

    /// <summary>
    /// SABR bootstrapper for InterestRateVol.
    /// </summary>
    [DisplayName("SABR Interest Rate Volatility Bootstrapper")]
    [Serializable]
    public class SabrInterestRateVolBootstrapper : SabrInterestVolBootstrapperBase<SabrInterestRateVolMarketPrice, InterestRateVol>
    {
        /// <inheritdoc />
        protected override Surface GetSurface(InterestRateVol priceFactor)
        {
            return priceFactor.Surface;
        }

        /// <inheritdoc />
        protected override void CalculateForwardRate(Vector forwardRate, double tStart, double tEnd)
        {
            InterestRateUtils.LiborRate(forwardRate, fInterestRate, 0.0, tStart, tStart, tEnd, fDayCount);
        }
    }

    /// <summary>
    /// SABR bootstrapper for EquityPriceVol.
    /// </summary>
    [DisplayName("SABR Equity Price Volatility Bootstrapper")]
    [Serializable]
    public class SabrEquityPriceVolBootstrapper : SabrNonTenoredBootstrapperBase<SabrEquityVolMarketPrice, EquityPriceVol>
    {
        protected override Surface GetSurface(EquityPriceVol priceFactor)
        {
            return priceFactor.Surface;
        }

        /// <summary>
        /// Set "Currency" and "Equity" parameters of the EquityPriceVol price factor as well as the black vol surface.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice,
            PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var equityVol                   = (EquityPriceVol)targetPriceFactor;
            var equityVolSurfaceMarketPrice = (SabrEquityVolMarketPrice)marketPrice;

            // Set price factor parameters.
            equityVol.Equity    = equityVolSurfaceMarketPrice.Equity;
            equityVol.Currency  = equityVolSurfaceMarketPrice.Currency;

            return base.Calculate(targetPriceFactor, marketPrice, priceFactors, bootstrappingData, log, errors);
        }
    }

    /// <summary>
    /// SABR bootstrapper for FXVol.
    /// </summary>
    [DisplayName("SABR FX Volatility Bootstrapper")]
    [Serializable]
    public class SabrFXVolBootstrapper : SabrNonTenoredBootstrapperBase<SabrFXVolMarketPrice, FXVol>
    {
        protected override Surface GetSurface(FXVol priceFactor)
        {
            return priceFactor.Surface;
        }
    }

    /// <summary>
    /// Output point.
    /// </summary>
    [Serializable]
    public struct BlackVolSurfacePoint
    {
        /// <summary>
        /// Tenor of this surface point, in years. Nullable as not all points carry a tenor.
        /// </summary>
        public double? Tenor        { get; set; }

        /// <summary>
        /// Time to expiry in years of this sabr volatility surface.
        /// </summary>
        public double TimeToExpiry  { get; set; }

        /// <summary>
        /// Moneyness.
        /// </summary>
        public double Moneyness     { get; set; }

        /// <summary>
        /// Model vol.
        /// </summary>
        public double Vol           { get; set; }
    }

    /// <summary>
    /// Input point.
    /// </summary>
    [Serializable]
    public class SabrVolPoint
    {
        private const double over24 = 1.0 / 24.0;
        private readonly Func<SabrVolPoint, string> fToString;

        public SabrVolPoint(Func<SabrVolPoint, string> toString)
        {
            fToString = toString;
        }

        /// <summary>
        /// Tenor of SABR point, in years. Nullable as not all points carry a tenor.
        /// </summary>
        public double? Tenor { get; set; }

        /// <summary>
        /// Time to expiry in years of SABR point.
        /// </summary>
        public double TimeToExpiry { get; set; }

        /// <summary>
        /// The ATM volatility of SABR point.
        /// </summary>
        public double AtmVol { get; set; }

        /// <summary>
        /// The forward price of SABR point.
        /// </summary>
        public double ForwardPrice { get; set; }

        /// <summary>
        /// Beta parameter of SABR point.
        /// </summary>
        public double Beta { get; set; }

        /// <summary>
        /// Smile of SABR point.
        /// </summary>
        public double Nu { get; set; }

        /// <summary>
        /// Skew of SABR point.
        /// </summary>
        public double Rho { get; set; }

        /// <summary>
        /// String representation of SABR point.
        /// </summary>
        public override string ToString()
        {
            return string.Format("SABR Point=[{0}]", fToString(this));
        }

        /// <summary>
        /// Calculate adjustedAlpha = alpha / Pow(F, 1 - Beta).
        /// adjustedAlpha is the least positive root of a cubic equation with coefficients 
        /// depending on Beta, Nu, Rho and AtmVol.
        /// </summary>
        public double FindAdjustedAlpha()
        {
            double cubic        = over24 * CalcUtils.Sqr(1.0 - Beta) * TimeToExpiry;
            double quadratic    = 0.25 * Rho * Nu * Beta * TimeToExpiry;
            double linear       = 1.0 + over24 * (2.0 - 3.0 * Rho * Rho) * Nu * Nu * TimeToExpiry;
            double constant     = -AtmVol;

            return CubicRoot(cubic, quadratic, linear, constant);
        }

        /// <summary>
        /// Calculate the Black vol - Uses an algorithm given in Haug's Complete Guide to Option Pricing Formulas.
        /// </summary>
        /// <remarks>
        /// Moneyness is multiplicative and cannot be 0.0.
        /// </remarks>
        public double GetBlackVol(double adjustedAlpha, double moneyness)
        {
            // Multiplicative moneyness cannot be 0.0.
            Debug.Assert(moneyness > 0.0);

            double oneMinusBeta         = 1.0 - Beta;
            double oneMinusBetaSquared  = oneMinusBeta * oneMinusBeta;
            double oneMinusBetaQuartic  = oneMinusBetaSquared * oneMinusBetaSquared;
            double logMoneyness         = Math.Log(moneyness);
            double logMoneynessSquared  = logMoneyness * logMoneyness;
            double lambda               = adjustedAlpha * Math.Exp(logMoneyness * 0.5 * oneMinusBeta);

            double blackVol = lambda / (1.0 + over24 * (oneMinusBetaSquared * logMoneynessSquared +
                                  0.0125 * oneMinusBetaQuartic * logMoneynessSquared * logMoneynessSquared));
            double z = Nu * logMoneyness / lambda;
            blackVol *= x(z, Rho);
            blackVol *= (1.0 + (over24 * oneMinusBetaSquared * lambda * lambda +
                                0.25 * Rho * Beta * Nu * lambda +
                                over24 * Nu * Nu * (2.0 - 3.0 * Rho * Rho)) * TimeToExpiry);

            return blackVol;
        }

        /// <summary>
        /// Calculate x(z, rho) = z / log((Math.Sqrt(1 - 2 * rho * z + z * z) + z - rho) / (1 - rho))
        /// </summary>
        /// <remarks>
        /// x(z, rho) is positive when abs(rho) lt 1.
        /// Limit as z goes to zero exists and equals 1.
        /// Limits as abs(rho) goes to 1 exist but we estimate them by capping/flooring rho just below/above 1.
        /// </remarks>
        private double x(double z, double rho)
        {
            if (Math.Abs(z) < CalcUtils.TINY)
                return 1.0;

            // Cap correlation just below 1 and floor just above -1
            rho = Math.Max(Math.Min(rho, 1.0 - CalcUtils.TINY), -1.0 + CalcUtils.TINY);

            var temp = 1.0 - 2.0 * rho * z + z * z;
            Debug.Assert(temp > 0.0); // temp > rho * rho - 2.0 * rho * z + z * z = (z - rho) * (z - rho)

            temp = (Math.Sqrt(temp) + z - rho) / (1.0 - rho);
            Debug.Assert(temp > 0.0);

            return z / Math.Log(temp);
        }

        /// <summary>
        /// Returns the solution of the linear equation a*x + b = 0
        /// </summary>
        private static double LinearRoot(double linear, double constant)
        {
            Debug.Assert(Math.Abs(linear) > CalcUtils.TINY, "linear term should not be zero");
            return (-constant / linear);
        }

        /// <summary>
        /// Returns the least positive root of the quadratic * x^2 + linear * x + constant.
        /// </summary>
        private static double QuadraticRoot(double quadratic, double linear, double constant)
        {
            if (Math.Abs(quadratic) < CalcUtils.TINY)
                return LinearRoot(linear, constant);

            // Reduce to case x^2 + 2 * a * x + b = 0.
            var a = linear / (2 * quadratic);
            var b = constant / quadratic;

            var descriminant = Math.Sqrt(a * a - b);

            var root1 = -a - descriminant;
            var root2 = -a + descriminant;

            // root1 <= root2 as descriminant >= 0
            if (root1 > 0.0)
                return root1;

            return root2 > 0.0 ? root2 : double.NaN;
        }

        /// <summary>
        /// Find the least positive root of the cubic with coefficients provided, using an algorithm
        /// given in Haug's Complete Guide to Option Pricing Formulas (with a few bugs fixed).
        /// </summary>
        private static double CubicRoot(double cubic, double quadratic, double linear, double constant)
        {
            // If cubic is zero then we're dealing with a quadratic.
            if (Math.Abs(cubic) < CalcUtils.TINY)
                return QuadraticRoot(quadratic, linear, constant);

            double a = quadratic / cubic;
            double b = linear / cubic;
            double c = constant / cubic;

            double q = (a * a - 3.0 * b) / 9.0;
            double r = (2.0 * a * a * a - 9.0 * a * b + 27.0 * c) / 54.0;

            if (r * r - q * q * q >= 0.0)
            {
                double capA = -1.0 * Math.Sign(r) * Math.Pow((Math.Abs(r) + Math.Sqrt(r * r - q * q * q)), 1.0 / 3.0);
                double capB = Math.Abs(capA) < CalcUtils.TINY ? 0.0 : q / capA;

                return capA + capB - a / 3.0;
            }

            const double TwoPiOverThree = 2.0 * Math.PI / 3.0;
            var theta = Math.Acos(r / Math.Pow(q, 1.5));
            var roots = new double[3];

            roots[0] = -2 * Math.Sqrt(q) * Math.Cos(theta / 3.0) - a / 3.0;
            roots[1] = -2 * Math.Sqrt(q) * Math.Cos(theta / 3.0 + TwoPiOverThree) - a / 3.0;
            roots[2] = -2 * Math.Sqrt(q) * Math.Cos(theta / 3.0 - TwoPiOverThree) - a / 3.0;

            return roots.Where(x => x > 0.0).Min();
        }
    }

    /// <summary>
    /// A point on the inflation volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [DisplayName("SABR Price Index Volatility Point")]
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(SabrPriceIndexVolMarketPrice), typeof(SabrPriceIndexVolBenchmarkPoint), PointDescriptorType.TenorExpiry)]
    public class SabrPriceIndexVolBenchmarkPoint : SabrVolTenoredBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrPriceIndexVolBenchmarkPoint"/> class.
        /// </summary>
        public SabrPriceIndexVolBenchmarkPoint()
        {
        }

        public SabrPriceIndexVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }
    }

    /// <summary>
    /// A point on the swaption volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [DisplayName("SABR Interest Yield Volatility Point")]
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(SabrInterestYieldVolMarketPrice), typeof(SabrInterestYieldVolBenchmarkPoint), PointDescriptorType.TenorExpiry)]
    public class SabrInterestYieldVolBenchmarkPoint : SabrInterestVolBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrInterestYieldVolBenchmarkPoint"/> class.
        /// </summary>
        public SabrInterestYieldVolBenchmarkPoint()
        {
        }

        public SabrInterestYieldVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }
    }

    /// <summary>
    /// A point on the cap volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [DisplayName("SABR Interest Rate Volatility Point")]
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(SabrInterestRateVolMarketPrice), typeof(SabrInterestRateVolBenchmarkPoint), PointDescriptorType.TenorExpiry)]
    public class SabrInterestRateVolBenchmarkPoint : SabrInterestVolBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrInterestRateVolBenchmarkPoint"/> class.
        /// </summary>
        public SabrInterestRateVolBenchmarkPoint()
        {
        }

        public SabrInterestRateVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }
    }

    /// <summary>
    /// A point on the equity volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [DisplayName("SABR Equity Price Volatility Point")]
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(SabrEquityVolMarketPrice), typeof(SabrEquityVolBenchmarkPoint), PointDescriptorType.Term)]
    public class SabrEquityVolBenchmarkPoint : SabrVolNonTenoredBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrEquityVolBenchmarkPoint"/> class.
        /// </summary>
        public SabrEquityVolBenchmarkPoint()
        {
        }

        public SabrEquityVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }
    }

    /// <summary>
    /// A point on the FX volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [DisplayName("SABR FX Volatility Point")]
    [Serializable]
    [BenchmarkDealSurfacePointUsage(typeof(SabrFXVolMarketPrice), typeof(SabrFXVolBenchmarkPoint), PointDescriptorType.Term)]
    public class SabrFXVolBenchmarkPoint : SabrVolNonTenoredBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrFXVolBenchmarkPoint"/> class.
        /// </summary>
        public SabrFXVolBenchmarkPoint()
        {
        }

        public SabrFXVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }
    }

    /// <summary>
    /// A SABR point for interest rate or yield volatilities.
    /// </summary>
    [Serializable]
    public abstract class SabrInterestVolBenchmarkPoint : SabrVolTenoredBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrInterestVolBenchmarkPoint"/> class.
        /// </summary>
        protected SabrInterestVolBenchmarkPoint()
        {
        }

        protected SabrInterestVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }

        /// <summary>
        /// Gets or sets the forward rate of this point.
        /// </summary>
        public double Forward_Rate
        {
            get; set;
        }

        /// <summary>
        /// Return the forward price.
        /// </summary>
        public override double GetForwardPrice()
        {
            return Forward_Rate;
        }
    }

    /// <summary>
    /// A tenored SABR point.
    /// </summary>
    [Serializable]
    public abstract class SabrVolTenoredBenchmarkPoint : SabrVolBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrVolTenoredBenchmarkPoint"/> class.
        /// </summary>
        protected SabrVolTenoredBenchmarkPoint()
        {
        }

        protected SabrVolTenoredBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            var tenorExpiryPoint = new TenorExpiryPoint();
            tenorExpiryPoint.TrySetValue(DescriptorAsString(), errors);

            Term term;
            tenorExpiryPoint.Expiry.TryGetTerm(out term);
            Expiry = term;

            tenorExpiryPoint.Tenor.TryGetTerm(out term);
            Tenor = term;
        }

        /// <summary>
        /// Gets or sets the tenor of this point.
        /// </summary>
        public Term Tenor { get; set; }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}", Expiry, Tenor);
        }

        /// <inheritdoc />
        /// <remarks>
        /// We convert to years as terms are converted to years before being used.
        /// </remarks>
        public override string ID
        {
            get
            {
                return string.Format("{0} {1}", Expiry.ToYears().ToString(CultureInfo.InvariantCulture),
                    Tenor.ToYears().ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    /// <summary>
    /// A non-tenored SABR point.
    /// </summary>
    [Serializable]
    public abstract class SabrVolNonTenoredBenchmarkPoint : SabrVolBenchmarkPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="SabrVolNonTenoredBenchmarkPoint"/> class.
        /// </summary>
        protected SabrVolNonTenoredBenchmarkPoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SabrVolNonTenoredBenchmarkPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        protected SabrVolNonTenoredBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            Expiry = new Term(DescriptorAsString());
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return Expiry;
        }

        /// <inheritdoc />
        /// <remarks>
        /// We convert to years as terms are converted to years before being used.
        /// </remarks>
        public override string ID
        {
            get { return Expiry.ToYears().ToString(CultureInfo.InvariantCulture); }
        }
    }

    /// <summary>
    /// A SABR point.
    /// </summary>
    [Serializable]
    public abstract class SabrVolBenchmarkPoint : BenchmarkSurfacePointBase
    {
        private double fNu;
        private double fRho;
        private double fBeta;
        private double fAtmVolatility;

        /// <summary>
        /// Constructs a new instance of the <see cref="SabrVolBenchmarkPoint"/> class.
        /// </summary>
        protected SabrVolBenchmarkPoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of <see cref="SabrVolBenchmarkPoint"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">
        /// An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.
        /// </param>
        protected SabrVolBenchmarkPoint(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent, BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }

        /// <summary>
        /// Get or set the quoted market value of the point in percentage points.
        /// </summary>
        public override double Quoted_Market_Value
        {
            get; set;
        }

        /// <summary>
        /// ID used to compare two SABR Vol Points to avoid duplicate.
        /// </summary>
        public override string ID
        {
            get { return QuoteDescription(); }
        }

        /// <summary>
        /// Gets or sets the expiry of this point.
        /// </summary>
        public Term Expiry
        {
            get;
            set;
        }

        /// <summary>
        /// The ATM volatility. Represented by \sigma_{atm} in the literature. This takes any positive value.
        /// </summary>
        /// <remarks>
        /// We also set the quoted market value to the ATM Volatility.
        /// </remarks>
        public double ATM_Volatility
        {
            get { return fAtmVolatility; }
            set
            {
                if (value < CalcUtils.TINY)
                    throw new AnalyticsException("ATM Volatility must be greater than 0.0.");

                fAtmVolatility      = value;
                Quoted_Market_Value = value;
            }
        }

        /// <summary>
        /// Reflects the curvature of the surface. It is the Sabr volatility of volatility parameter. Referred to as
        /// \nu greek letter in the literature. This takes any positive value.
        /// </summary>
        public double Nu
        {
            get { return fNu; }
            set
            {
                if (value < CalcUtils.TINY)
                    throw new AnalyticsException("Nu must be greater than 0.0.");

                fNu = value;
            }
        }

        /// <summary>
        /// Reflects the skew of the surface (i.e. the correlation between the spot and volatility). Referred to as
        /// \rho greek letter in the literature. This takes any value in [-1, 1].
        /// </summary>
        public double Rho
        {
            get { return fRho; }
            set
            {
                if (value < -1.0 || value > 1.0)
                    throw new AnalyticsException("Rho must take a value in [-1, 1].");

                fRho = value;
            }
        }

        /// <summary>
        /// Defines the structure of the underlying stochastic process and has influence on the skew. Referred to as
        /// \beta greek letter in the literature.  This takes values in [0, 1].
        /// </summary>
        public double Beta
        {
            get { return fBeta; }
            set
            {
                if (value < 0.0 || value > 1.0)
                    throw new AnalyticsException("Beta must take a value in [0, 1].");

                fBeta = value;
            }
        }

        /// <summary>
        /// Return the forward price.
        /// </summary>
        /// <remarks>Not required when moneyness on price factor is multiplicative.</remarks>
        public virtual double GetForwardPrice()
        {
            return double.NaN;
        }

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>
        /// Less than zero if this point should come before the other point, greater than zero
        /// if this point should come after the other point, and zero if the two points are equal.
        /// </returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherAsThisType = other as SabrVolBenchmarkPoint;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to SabrVolBenchmarkPoint");

            return  Expiry.CompareTo(otherAsThisType.Expiry);
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
        }

        /// <summary>
        /// No invariants to set from parent surface.
        /// </summary>
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
        }

        /// <summary>
        /// Nothing to resolve as benchmark deal here is only a container.
        /// </summary>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            return true;
        }

        /// <summary>
        /// Return the type of quote associated with this point.
        /// </summary>
        public override string QuoteType()
        {
            return string.Empty;
        }

        /// <summary>
        /// Hide unused Quoted_Market_Value parameter.
        /// </summary>
        public override PropertyDescriptorCollection GetProperties(Attribute[] attributes)
        {
            PropertyDescriptorCollection propDescs = base.GetProperties(attributes);
            propDescs.Remove(propDescs.Find("Quoted_Market_Value", false));
            return propDescs;
        }
    }
}