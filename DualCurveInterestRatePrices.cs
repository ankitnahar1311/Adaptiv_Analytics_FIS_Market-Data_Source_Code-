/// <summary>
/// Market data to calibrate interest rates to match given market basis swap rates. 
/// This is intended to be used for bootstrapping discount curves in markets without a quoted OIS;
/// an OIS is inferred from a foreign currency market via basis swaps. It is a "dual" curve
/// bootstrapper because the domestic discount and forecast curves must be bootstrapped
/// simultaneously. However, only the discount curve is output from this implementation.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices
{
    /// <summary>
    /// Represents a discount yield curve to be bootstrapped by the dual-curve technique.
    /// </summary>
    [DisplayName("Dual-curve Cross-currency Interest Rate Prices")]
    [Serializable]
    public class DualCurveInterestRatePrices : XccyInterestRatePricesBase
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="DualCurveInterestRatePrices"/> class.
        /// </summary>
        public DualCurveInterestRatePrices()
        {
            Forecast_Curve_Market_Price = string.Empty;
            BootstrapForecastRate = string.Empty;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="DualCurveInterestRatePrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The yield curve that is to be copied.</param>
        public DualCurveInterestRatePrices(DualCurveInterestRatePrices other)
            : base(other)
        {
            Forecast_Curve_Market_Price = other.Forecast_Curve_Market_Price;
            BootstrapForecastRate = other.BootstrapForecastRate;
        }

        /// <summary>
        /// Gets or sets the market price corresponding to the domestic currency forecast curve.
        /// </summary>
        public string Forecast_Curve_Market_Price { get; set; }

        /// <inheritdoc />
        [TimeSeriesData(HistoricalName = "DualCurveInterestRatePrices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get
            {
                return this;
            }
        }

        /// <summary>
        /// The actual forecast rate for valuation is set only during the bootstrap process itself
        /// to avoid triggering circular dependencies.
        /// </summary>
        [Browsable(false)]
        public string BootstrapForecastRate { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            return new DualCurveInterestRatePrices(this);
        }

        /// <inheritdoc />
        /// <remarks>
        /// We want to specify a temporary curve which will not have a bootstrapper associated with it
        /// because we do not want dependency checking to invoke a bootstrap on the forecast
        /// curve before the bootstrapper for this dual curve price is invoked. The temporary forecast
        /// curve will be bootstrapped under control of the dual-curve bootstrapper using the same
        /// market prices that will eventually be fed to the bootstrapper for the real forecast curve.
        /// </remarks>
        public override string ForecastRateOrDefaultCurveID()
        {
            return string.IsNullOrWhiteSpace(BootstrapForecastRate) ? ID.ID : BootstrapForecastRate;
        }

        /// <inheritdoc />
        public override bool IsDualPrice()
        {
            return true;
        }

        /// <inheritdoc />
        /// <remarks>
        /// The secondary dependence is on the market prices which define the forecast curve.
        /// </remarks>
        protected override IEnumerable<MarketPriceID> DoGetSecondaryMarketPrices()
        {
            MarketPriceID forecastPriceID = new MarketPriceID(typeof(InterestRatePrices).Name, Forecast_Curve_Market_Price);
            return new List<MarketPriceID>() { forecastPriceID };
        }
    }

    /// <summary>
    /// Defines a cross-currency swap point for the dual-curve interest rate price.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(typeof(DualCurveInterestRatePrices), typeof(SwapCurrencyDeal), PointDescriptorType.Term)]
    [DisplayName("Dual-curve Currency Swap Point")]
    public class DualCurveCurrencySwapPoint : CurrencySwapPoint
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="DualCurveCurrencySwapPoint"/> class.
        /// </summary>
        public DualCurveCurrencySwapPoint()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CurrencySwapPoint"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public DualCurveCurrencySwapPoint(TermPointDescriptor descriptor, DualCurveInterestRatePrices parent)
            : base(descriptor, parent)
        {
        }

        /// <inheritdoc />
        /// <remarks>
        /// Swap out the domestic forecast rate sensitivity with an interest rate swap.
        /// </remarks>
        protected override Valuation DoCreateHedgeIfRequired(DealList deals, ErrorList errors, PriceFactorList priceFactors, ValuationSelector valuationConfig, ValuationResults results,
            MultipleValuationResults multipleResults, NullDealResultAssociations dealResultAssociations, BaseTimeGrid timeGrid, ValuationOptions valuationOptions, RequiredResults requiredResults)
        {
            var crossCcySwap = (SwapCurrencyDeal)this.Deal;
            var interestRatePrices = (DualCurveInterestRatePrices)this.Parent();

            // Build interest rate swap to replace cross ccy swap receive floating cash flows with fixed.
            SwapInterestDeal swap = new SwapInterestDeal
            {
                Reference = crossCcySwap.Reference + " Hedge",
                Currency = crossCcySwap.Receive_Currency, // ccy is receive side of the point
                Interest_Rate = crossCcySwap.Receive_Interest_Rate,         // matches forecast rate of cross currency swap
                Discount_Rate = interestRatePrices.ForecastRateOrDefaultCurveID(),
                Principal = crossCcySwap.Receive_Principal,
                Pay_Rate_Type = InterestRateType.Floating, // pay ccy floating - receive fixed
                Effective_Date = crossCcySwap.Effective_Date,
                Maturity_Date = crossCcySwap.Maturity_Date,
                Known_Rates = crossCcySwap.Receive_Known_Rates,
                Index_Day_Count = crossCcySwap.Receive_Index_Day_Count,
                Pay_Day_Count = crossCcySwap.Receive_Day_Count, // floating flows day count to match the receive side of point underlying
                Pay_Frequency = crossCcySwap.Receive_Frequency, // floating flows frequency to match the receive side of point underlying
                Pay_Timing = crossCcySwap.Receive_Timing == PaymentTiming3.Begin ? PaymentTiming.Begin : PaymentTiming.End,
                Pay_First_Coupon_Date = crossCcySwap.Receive_First_Coupon_Date,
                Pay_Penultimate_Coupon_Date = crossCcySwap.Receive_Penultimate_Coupon_Date,
                Receive_Day_Count = crossCcySwap.Receive_Day_Count, // setting all receive terms to match the pay terms
                Receive_Frequency = crossCcySwap.Receive_Frequency,
                Receive_Timing = crossCcySwap.Receive_Timing == PaymentTiming3.Begin ? PaymentTiming.Begin : PaymentTiming.End,
                Receive_First_Coupon_Date = crossCcySwap.Receive_First_Coupon_Date,
                Receive_Penultimate_Coupon_Date = crossCcySwap.Receive_Penultimate_Coupon_Date,
                Swap_Rate = 0.0, // will be set programmatically
            };

            // Calculate par swap rate for hedge swap
            swap.BuildIfValid(new DealSkin.BuildParameters(errors, priceFactors.CalendarData, priceFactors.StaticData));
            var hedgeValuation = new ValuationList(valuationConfig, new DealList { swap }, errors)[0];
            hedgeValuation.FullInitialize(priceFactors, timeGrid, requiredResults);
            results.Clear();
            hedgeValuation.AggregateValueMultiple(multipleResults, dealResultAssociations, priceFactors, timeGrid, valuationOptions);
            double pv0 = results.Profile.Y[0][0];

            swap.Swap_Rate += 0.01;
            swap.BuildIfValid(new DealSkin.BuildParameters(errors, priceFactors.CalendarData, priceFactors.StaticData));
            hedgeValuation = new ValuationList(valuationConfig, new DealList { swap }, errors)[0];
            hedgeValuation.FullInitialize(priceFactors, timeGrid, requiredResults);
            results.Clear();
            hedgeValuation.AggregateValueMultiple(multipleResults, dealResultAssociations, priceFactors, timeGrid, valuationOptions);
            double pv1 = results.Profile.Y[0][0];

            swap.Swap_Rate -= 0.01 * pv1 / (pv1 - pv0);

            // Now set hedge's Discount Curve to the unknown curve.
            swap.Discount_Rate = Parent().ID.ID;
            swap.BuildIfValid(new DealSkin.BuildParameters(errors, priceFactors.CalendarData, priceFactors.StaticData));
            hedgeValuation = new ValuationList(valuationConfig, new DealList { swap }, errors)[0];
            hedgeValuation.FullInitialize(priceFactors, timeGrid, requiredResults);

            deals.Add(swap);
            return hedgeValuation;
        }

        /// <inheritdoc />
        protected override void DoPostBootstrap()
        {
            var crossCcySwap = this.Deal as SwapCurrencyDeal;
            crossCcySwap.Receive_Interest_Rate = string.Empty;
        }
    }

    /// <summary>
    /// Bootstraps a domestic discount curve using dual-curve interest rate prices.
    /// </summary>
    [Serializable]
    public class DualCurveInterestRateBootstrapper : InterestRateBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(DualCurveInterestRatePrices);
            }
        }

        /// <summary>
        /// Convert the yield curve market price into a zero rate price factor containing the implied rates.
        /// This will use a solver to perform the bootstrapping.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var discountCurveMktData = marketPrice as DualCurveInterestRatePrices;
            if (discountCurveMktData == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market data: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            if (string.IsNullOrWhiteSpace(discountCurveMktData.Forecast_Curve_Market_Price))
            {
                errors.Add(ErrorLevel.Error, "Forecast curve market data must be specified in " + marketPrice.ID.ToString() + " for " + GetType().Name);
                return false;
            }

            var forecastPriceID = marketPrice.GetSecondaryMarketPrices().First();
            MarketPrice forecastMarketPrice = bootstrappingData.MarketData.MarketPrices[forecastPriceID];
            if (forecastMarketPrice == null)
            {
                errors.Add(ErrorLevel.Error, "Required forecast curve market data " + forecastPriceID.ToString() + " associated with " + marketPrice.ID.ToString() + " not found");
                return false;
            }

            // Clone the market price because:
            // The marketDataContainer is (usually) from the market data cache, so its contents are also available to any other request being handled in this process
            // The more complex market prices (e.g. BenchmarkDealCurves) have considerable state that is created and destroyed during bootstrapping, so they must only be used by one thread at a time
            // Even within this request the bootstrapping may be multithreaded, and the same marketPriceID requested by multiple threads.
            var forecastCurveMktData = (InterestRatePrices)forecastMarketPrice.Clone();

            // Set the discount curve for the forecast curve bootstrap to itself for the first-level approximation (the true discount
            // curve isn't available because it should be the one we are trying to bootstrap here.)
            forecastCurveMktData.SetDiscountRates(forecastCurveMktData.ID.ID);

            string forecastRateName = forecastCurveMktData.ForecastRateOrDefaultCurveID();

            InterestRate originalForecastRate = null;
            DiscountRate discountRate = null;
            InterestRate temporaryForecastRate = null;
            DiscountRate temporaryDiscountRate = null;

            try
            {
                var targetForecastRate = priceFactors.Get<InterestRate>(forecastRateName);
                originalForecastRate = (InterestRate)targetForecastRate.Clone();

                // Ensure that the discount rate for the target forecast rate is present in the price factor list
                discountRate = (DiscountRate)Factory.fFactors.CreateObject(typeof(DiscountRate));
                discountRate.fID.FromCode(forecastRateName);
                if (priceFactors.Contains(discountRate))
                    discountRate = null;
                else
                    priceFactors.Add(discountRate);

                // Bootstrap the temporary domestic forecast rate.
                var forecastBootstrapper = new InterestRateBootstrapper();
                if (!forecastBootstrapper.Calculate(targetForecastRate, forecastCurveMktData, priceFactors, bootstrappingData, log, errors))
                    return false;

                // Create the temporary forecast rate and copy in all-in values
                string temporaryForecastName = CreateUniqueAllInName(forecastCurveMktData.ID.ID, priceFactors);
                temporaryForecastRate = CreateInterestRateCopy(temporaryForecastName, (InterestRate)targetForecastRate, priceFactors);
                priceFactors.Add(temporaryForecastRate);

                temporaryDiscountRate = (DiscountRate)Factory.fFactors.CreateObject(typeof(DiscountRate));
                temporaryDiscountRate.fID.FromCode(temporaryForecastName);
                priceFactors.Add(temporaryDiscountRate);

                // Set the domestic forecast rate in all points to use the temporary curve bootstrapped above.
                discountCurveMktData.BootstrapForecastRate = temporaryForecastName;

                // Now bootstrap the domestic discount rate using this temporary forecast rate.
                var discountBootstrapper = new InterestRateBootstrapper();
                if (!discountBootstrapper.Calculate(targetPriceFactor, discountCurveMktData, priceFactors, bootstrappingData, log, errors))
                    return false;
            }
            catch (AnalyticsException e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Failed to calculate Yield Curve " + discountCurveMktData.ID.ID);
                return false;
            }
            catch (Exception e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Exception in calculate Yield Curve " + discountCurveMktData.ID.ID);
                return false;
            }
            finally
            {
                discountCurveMktData.BootstrapForecastRate = string.Empty;
                priceFactors.Remove(temporaryForecastRate);
                priceFactors.Remove(temporaryDiscountRate);
                priceFactors.Replace(originalForecastRate);
                if (discountRate != null)
                    priceFactors.Remove(discountRate);
            }

            return true;
        }

        /// <summary>
        /// Create the name of an all-in interest rate price factor.
        /// </summary>
        /// <remarks>
        /// The created name is based on the initial name passed in but differs in that
        /// all code separators are removed in order to create an all-in name, and the created name
        /// is guaranteed not to be the name of any interest rate price factor in the list passed in.
        /// </remarks>
        private string CreateUniqueAllInName(string initialName, PriceFactorList priceFactors)
        {
            FactorID id = new FactorID();
            id.FromCode(initialName);
            var forecastNameBuilder = new StringBuilder();
            for (int i = 0; i < id.Count; ++i)
                forecastNameBuilder.Append(id[i]);

            // Ensure that there is no existing curve with the same ID
            id.FromCode(forecastNameBuilder.ToString());
            while (priceFactors.Contains(typeof(InterestRate), id))
            {
                forecastNameBuilder.Append("_BTS");
                id.FromCode(forecastNameBuilder.ToString());
            }

            return forecastNameBuilder.ToString();
        }

        /// <summary>
        /// Create a temporary interest rate factor with values the same as the all0in values of the source passed in.
        /// </summary>
        /// <remarks>
        /// The given name is expected to to be an all-in name but that is not enforced here. If the given name is a
        /// spread, then the source curve values will be treated as a spread over any parent curves. It is up to the
        /// caller to ensure that any such parent curves exist.
        /// </remarks>
        private InterestRate CreateInterestRateCopy(string temporaryName, InterestRate source, PriceFactorList priceFactors)
        {
            var temporaryForecastRate = (InterestRate)source.Clone();
            temporaryForecastRate.fParent = priceFactors;
            temporaryForecastRate.fID.FromCode(temporaryName);
            temporaryForecastRate.Curve.Assign(source.GetTotalCurve().DoubleSlice(0));
            return temporaryForecastRate;
        }
    }
}