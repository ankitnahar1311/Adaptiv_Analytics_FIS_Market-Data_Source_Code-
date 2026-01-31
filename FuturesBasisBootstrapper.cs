using System;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Base class for future basis bootstrappers which contains logic to calculate the basis. 
    /// The base class is responsible for properties which are declared at the level of the Future deal type.
    /// </summary>
    [Serializable]
    public abstract class FuturesBasisBootstrapperBase : Bootstrapper
    {
        private readonly BaseTimeGrid fBaseTimeGrid;
        private readonly StandardRequiredResults fResultsRequired;
        private readonly ValuationResults fSingleResults;
        private readonly NullDealResultAssociations fDealResultAssociations;
        private readonly ValuationOptions fValuationOptions;
        private readonly MultipleValuationResults fValuationResults;

        /// <summary>
        /// Initialises a new instance of <see cref="FuturesBasisBootstrapperBase"/>.
        /// </summary>
        protected FuturesBasisBootstrapperBase()
        {
            fBaseTimeGrid = new BaseTimeGrid(0, false);
            fResultsRequired = new StandardRequiredResults(1, fBaseTimeGrid, false);
            fSingleResults = new ValuationResults(fResultsRequired);
            fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
            fValuationOptions = new ValuationOptions(fDealResultAssociations, false);
            fValuationResults = new MultipleValuationResults(fSingleResults);
        }
        
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(FuturesBasis); }
        }

        /// <summary>
        /// Casts the price factor to the specified futures basis type. Throws AnalyticsException is not sucessful.
        /// </summary>
        /// <typeparam name="TFuturesBasis">Future basis type.</typeparam>
        public static TFuturesBasis CastTargetPriceFactor<TFuturesBasis>(IPriceFactor targetPriceFactor)
            where TFuturesBasis : FuturesBasis
        {
            var futuresBasis = targetPriceFactor as TFuturesBasis;

            if (futuresBasis == null)
                throw new AnalyticsException(targetPriceFactor.GetID() + " is not a " + typeof(TFuturesBasis));
            return futuresBasis;
        }

        /// <summary>
        /// Casts the market price to the specified market price type. Throws AnalyticsException is not sucessful.
        /// </summary>
        /// <typeparam name="TFutureMarketPrice">Future market price type.</typeparam>
        public static TFutureMarketPrice CastMarketPrice<TFutureMarketPrice>(MarketPrice marketPrice)
            where TFutureMarketPrice : FuturesMarketPrice
        {
            var bfmp = marketPrice as TFutureMarketPrice;

            if (bfmp == null)
                throw new AnalyticsException("Market price is not a " + typeof(TFutureMarketPrice));
            return bfmp;
        }

        /// <summary>
        /// Casts the future deal to the specified future deal type. Throws AnalyticsException is not sucessful.
        /// </summary>
        /// <typeparam name="TFuture">Future deal type.</typeparam>
        public static TFuture CastDeal<TFuture>(IFuturesDeal future)
            where TFuture : Future
        {
            var futureDeal = future as TFuture;

            if (futureDeal == null)
                throw new AnalyticsException("Future deal is not a " + typeof(TFuture));
            return futureDeal;
        }

        /// <inheritdoc />
        public override void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            base.PreCalculatePopulate(priceFactor, marketPrice);

            var futuresBasis       = (FuturesBasis)priceFactor;
            var futuresMarketPrice = (FuturesMarketPrice)marketPrice;

            SetStaticDetails(futuresBasis, futuresMarketPrice);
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

            var fmp = CastMarketPrice<FuturesMarketPrice>(marketPrice);
            string expectedDeliveryCode;
            if (!FutureBase.HasValidFactorID(targetId, fmp.Settlement_Date, out expectedDeliveryCode))
                return;

            if (priceFactorList.BaseDate > fmp.Expiry_Date)
            {
                return;
            }

            var errors = new ErrorList();
            var futureDeal = CreateFuturesDeal(targetId, fmp, priceFactorList.CalendarData, priceFactorList.StaticData, errors);
            var valuationList = GetValuationList(bootstrappingData,  errors, futureDeal);
            valuationList.RegisterFactors(priceFactorList, errors);
        }

        /// <summary>
        /// Calculate the futures basis.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            Ensure.ArgumentNotNull(targetPriceFactor, "targetPriceFactor");
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            var futuresMarketPrice = CastMarketPrice<FuturesMarketPrice>(marketPrice);
            var futuresBasis       = CastTargetPriceFactor<FuturesBasis>(targetPriceFactor);

            // Set all properties, and set Basis to zero.
            SetStaticDetails(futuresBasis, futuresMarketPrice);

            ICalendarData calendar    = priceFactors.CalendarData;
            Future        futuresDeal = CreateFuturesDeal(futuresBasis.fID, futuresMarketPrice, calendar, priceFactors.StaticData, errors);

            Validate(errors, priceFactors.BaseDate, calendar, priceFactors.StaticData, futuresDeal, futuresBasis, futuresMarketPrice);

            if (errors.Count > 0 && errors.MaxLevel() > ErrorLevel.Warning)
            {
                errors.Add(ErrorLevel.Error, String.Format("Could not bootstrap {0} - the deal was not valid.", targetPriceFactor.GetID()));
                return false;
            }  

            // Valuation is in base currency so need the fx rate.
            var fxRate = priceFactors.RegisterInterface<IFxRate>(futuresMarketPrice.Currency);
            bool result = false;

            try
            {
                priceFactors.InitializeForSingleScenario();
                var models = GetValuationList(bootstrappingData, errors, futuresDeal);

                // This ensures that holiday calendars are initialised (amoung other things).
                models.FullInitialize(priceFactors, fBaseTimeGrid, fResultsRequired);

                // Calculate the futures deal pv
                var valuation = (FutureBaseValuation)models[0];
                valuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, priceFactors, fBaseTimeGrid, fValuationOptions);
                var pv = fSingleResults.Profile.Y[0][0] / fxRate.BaseCurrencySpotPrice();
                
                // Divide pv by minus scaling factor to get basis = market futures price - theoretical futures price
                futuresBasis.Basis = pv / (-valuation.ScalingFactor());

                result = true;
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Error, String.Format("Could not bootstrap {0}. The bootstrapper encountered an exception of type {1}: {2}", targetPriceFactor.GetID(), e.GetType(), e.Message));
            }

            return result;
        }

        /// <summary>
        /// Populate the properties of the futures deal suitably to calculate the basis. Note that the contract
        /// is deliberabately blank and the properties that define the scale are 1.0.
        /// </summary>
        public virtual void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            string contractName = FutureBase.TryGetContractName(futuresID);

            future.Contract         = contractName ?? string.Empty;
            future.Currency         = fmp.Currency;
            future.Expiry_Date      = fmp.Expiry_Date;
            future.Settlement_Date  = fmp.Settlement_Date;
            future.Price            = fmp.Price;
            future.Buy_Sell         = BuySell.Buy;
            future.Units            = 1.0;
            future.Contract_Size    = 1.0;
        }

        /// <summary>
        /// Validate the target price factor, deal, and market price.
        /// </summary>
        protected virtual void Validate(ErrorList errors, TDate baseDate, ICalendarData calendar, IStaticDataObjects staticData, Future futuresDeal, FuturesBasis targetPriceFactor, FuturesMarketPrice futuresMarketPrice)
        { 
            // Validate the futures expiry date.
            if (baseDate > futuresMarketPrice.Expiry_Date)
            {
                errors.Add(ErrorLevel.Error, String.Format("Could not bootstrap {0} - the contract has expired.", targetPriceFactor.fID));
            }

            // Validate proper target Price Factor ID.
            string expectedDeliveryCode;
            if (!FutureBase.HasValidFactorID(targetPriceFactor.fID, futuresMarketPrice.Settlement_Date, out expectedDeliveryCode))
                errors.Add(ErrorLevel.Error, String.Format("Could not bootstrap Futures Basis {0} - ID of the target price factor must be in the format of Name.DeliveryCode, where for settlement date of {1}, the delivery code must be {2}.", targetPriceFactor.fID, futuresMarketPrice.Settlement_Date, expectedDeliveryCode));

            // Validate the deal; no need to reproduce validation implemented in the deal itself.
            futuresDeal.Validate(calendar, staticData, errors);
        }

        /// <summary>
        /// Instantiates the correct type of futures deal for the bootstraper to value.
        /// </summary>
        protected abstract IFuturesDeal CreateDeal();

        /// <summary>
        /// Virtual method to allow details to be set on the price factor that are not the basis itself.
        /// Does nothing in the base class.
        /// </summary>
        protected virtual void SetStaticDetails(FuturesBasis basis, FuturesMarketPrice marketPrice)
        {
            basis.Basis = 0.0;
        }

        /// <summary>
        /// Create a valuation list containing the future deal.
        /// </summary>
        private static ValuationList GetValuationList(IBootstrappingData bootstrappingData, ErrorList errors, Future futuresDeal)
        {
            var deals = new DealList { futuresDeal };
            return new ValuationList(bootstrappingData.MarketData.ValuationConfig, deals, errors);
        }

        /// <summary>
        /// Create a futures deal that will be valued to get the basis.
        /// NB The contract field is deliberately left blank so that the value will be the transformed basis.
        /// </summary>
        private Future CreateFuturesDeal(FactorID futuresID, FuturesMarketPrice fmp, ICalendarData calendars, IStaticDataObjects staticData, ErrorList errors)
        {
            IFuturesDeal future = CreateDeal();

            PopulateFuturesProperties(future, fmp, futuresID);

            var dealSkin = future as DealSkin;

            if (dealSkin == null)
                return future as Future;

            // It's a deal skin that builds to a futures deal.
            var buildParameters = new DealSkin.BuildParameters(errors, null, calendars, staticData);

            if (!dealSkin.TryBuild(false, buildParameters))
                throw new AnalyticsException("Could not build the deal skin into a futures deal.");
            
            return dealSkin.fItems[0] as Future;
        }
    }

    /// <summary>
    /// Basis bootstrapper for average IR futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class AverageIRExplicitFuturesBasisBootstrapper : IRFuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(AverageIRExplicitFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var airfe = CastDeal<AverageIRFutureExplicit>(future);
            var airfemp = CastMarketPrice<AverageIRExplicitFuturesMarketPrice>(fmp);

            // IRAverageFutureExplicit properties
            airfe.Index_Calendars             = airfemp.Index_Calendars;
            airfe.Index_Publication_Calendars = airfemp.Index_Publication_Calendars;
            airfe.Sampling_Data               = airfemp.Sampling_Data;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new AverageIRFutureExplicit();
        }
    }

    /// <summary>
    /// Basis bootstrapper for volatility index futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class AverageIRFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(AverageIRFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var airf = future as AverageIRFuture;

            if (airf == null)
                throw new AnalyticsException("Future deal is not a " + typeof(AverageIRFuture));
            
            var airfmp = CastMarketPrice<AverageIRFuturesMarketPrice>(fmp);

            airf.Forecast_Rate                  = airfmp.Forecast_Rate;
            airf.Forecast_Rate_Volatility       = airfmp.Forecast_Rate_Volatility;
            airf.Tenor                          = airfmp.Tenor;
            airf.Day_Count                      = airfmp.Day_Count;
            airf.Weighted_Average               = airfmp.Weighted_Average;
            airf.Index_Calendars                = airfmp.Index_Calendars;
            airf.Index_Publication_Calendars    = airfmp.Index_Publication_Calendars;
            airf.First_Sample_Date              = airfmp.First_Sample_Date;
            airf.Last_Sample_Date               = airfmp.Last_Sample_Date;
            airf.Sampling_Frequency             = airfmp.Sampling_Frequency;
            airf.Average_Rate                   = airfmp.Average_Rate;
            airf.Average_Date                   = airfmp.Average_Date;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new AverageIRFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for bond futures, creates BondFuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class BondFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(BondFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(BondFuturesBasis); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var bf = CastDeal<BondFuture>(future);
            var bfmp = CastMarketPrice<BondFuturesMarketPrice>(fmp);

            bf.Calendars                    = bfmp.Calendars;
            bf.Discount_Rate                = bfmp.Discount_Rate;
            bf.Issuer                       = bfmp.Issuer;
            bf.Recovery_Rate                = bfmp.Recovery_Rate;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new BondFuture();
        }

        /// <inheritdoc />
        protected override void SetStaticDetails(FuturesBasis futuresBasis, FuturesMarketPrice fmp)
        {
            base.SetStaticDetails(futuresBasis, fmp);

            var bfmp = CastMarketPrice<BondFuturesMarketPrice>(fmp);
            var bfb = CastTargetPriceFactor<BondFuturesBasis>(futuresBasis);
            
            // Set basic details
            bfb.CTD_Issue_Date              = bfmp.CTD_Issue_Date;
            bfb.CTD_Maturity_Date           = bfmp.CTD_Maturity_Date;
            bfb.CTD_Coupon_Interval         = bfmp.CTD_Coupon_Interval;
            bfb.CTD_First_Coupon_Date       = bfmp.CTD_First_Coupon_Date;
            bfb.CTD_Penultimate_Coupon_Date = bfmp.CTD_Penultimate_Coupon_Date;
            bfb.CTD_Day_Count               = bfmp.CTD_Day_Count;
            bfb.CTD_Coupon_Rate             = bfmp.CTD_Coupon_Rate * Percentage.PercentagePoint;
            bfb.CTD_Conversion_Factor       = bfmp.CTD_Conversion_Factor;
        }

        /// <inheritdoc />
        protected override void Validate(ErrorList errors, TDate baseDate, ICalendarData calendar, IStaticDataObjects staticData, Future futuresDeal, FuturesBasis targetPriceFactor, FuturesMarketPrice futuresMarketPrice)
        {
            base.Validate(errors, baseDate, calendar, staticData, futuresDeal, targetPriceFactor, futuresMarketPrice);

            var bfmp = CastMarketPrice<BondFuturesMarketPrice>(futuresMarketPrice);

            if (bfmp.Settlement_Date >= bfmp.CTD_Maturity_Date)
                errors.Add(ErrorLevel.Error, "Settlement date must be before cheapest-to-deliver maturity date");

            BondFuturesBasis.ValidateCTD(errors, bfmp.CTD_Conversion_Factor, bfmp.CTD_Issue_Date, bfmp.CTD_Maturity_Date, bfmp.CTD_First_Coupon_Date, bfmp.CTD_Penultimate_Coupon_Date);
        }
    }

    /// <summary>
    /// Basis bootstrapper for commodity futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class CommodityFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(CommodityFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var cf = CastDeal<CommodityFuture>(future);
            var cfmp = CastMarketPrice<CommodityFuturesMarketPrice>(fmp);

            cf.Commodity = cfmp.Commodity;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new CommodityFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for equity futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class EquityFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(EquityFuturesMarketPrice); } 
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var ef = CastDeal<EquityFuture>(future);
            var efmp = CastMarketPrice<EquityFuturesMarketPrice>(fmp);

            ef.Equity = efmp.Equity;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new EquityFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for explicit energy futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class ExplicitEnergyFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(ExplicitEnergyFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var eef = CastDeal<ExplicitEnergyFuture>(future);
            var eefmp = CastMarketPrice<ExplicitEnergyFuturesMarketPrice>(fmp);

            eef.Energy        = eefmp.Energy;
            eef.Sampling_Data = eefmp.Sampling_Data;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new ExplicitEnergyFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for FX basket futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class FXBasketFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(FXBasketFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var fxbf = CastDeal<FXBasketFuture>(future);
            var fxbfmp = CastMarketPrice<FXBasketFuturesMarketPrice>(fmp);

            fxbf.Basket            = fxbfmp.Basket;
            fxbf.Basket_Multiplier = fxbfmp.Basket_Multiplier;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new FXBasketFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for FX futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class FXFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(FXFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice futuresMarketPrice, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, futuresMarketPrice, futuresID);

            var fxf = CastDeal<FXFuture>(future);
            var fxfmp = CastMarketPrice<FXFuturesMarketPrice>(futuresMarketPrice);

            fxf.Underlying_Currency = fxfmp.Underlying_Currency;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new FXFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for volatility index futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class OneMonthEnergyFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(OneMonthEnergyFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            // Can't call CastDeal on a deal skin.
            var omef = future as OneMonthEnergyFuture;

            if (omef == null)
                throw new AnalyticsException("Future deal is not a " + typeof(OneMonthEnergyFuture));
            
            var omefmp = CastMarketPrice<OneMonthEnergyFuturesMarketPrice>(fmp);

            omef.Energy = omefmp.Energy;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new OneMonthEnergyFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for volatility index futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class EnergyFuturesBasisBootstrapper : OneMonthEnergyFuturesBasisBootstrapper
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(EnergyFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            // Can't call CastDeal on a deal skin.
            var ef = future as EnergyFuture;

            if (ef == null)
                throw new AnalyticsException("Future deal is not a " + typeof(EnergyFuture));
            
            var efmp = CastMarketPrice<EnergyFuturesMarketPrice>(fmp);

            ef.First_Delivery_Date           = efmp.First_Delivery_Date;
            ef.Last_Delivery_Date            = efmp.Last_Delivery_Date;
            ef.Realized_Energy_Average       = efmp.Realized_Energy_Average;
            ef.Realized_Energy_Average_Date  = efmp.Realized_Energy_Average_Date;
            ef.Delivery_Calendar             = efmp.Delivery_Calendar;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new EnergyFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper base class for swap futures, populates properties for swap future base class.
    /// </summary>
    [Serializable]
    public abstract class SwapFuturesBasisBootstrapperBase : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var sfb = CastDeal<SwapFutureBase>(future);
            var sfbmp = CastMarketPrice<SwapFuturesMarketPriceBase>(fmp);

            sfb.Day_Count       = sfbmp.Day_Count;
            sfb.Forecast_Rate   = sfbmp.Forecast_Rate;
            sfb.Tenor           = sfbmp.Tenor;
        }
    }

    /// <summary>
    /// Basis bootstrapper base class for IR futures, populates properties for IR future base class.
    /// </summary>
    [Serializable]
    public abstract class IRFuturesBasisBootstrapperBase : SwapFuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var irfb = CastDeal<IRFutureBase>(future);
            var irfmpb = CastMarketPrice<IRFuturesMarketPriceBase>(fmp);

            irfb.Forecast_Rate_Volatility = irfmpb.Forecast_Rate_Volatility;
        }
    }

    /// <summary>
    /// Basis bootstrapper for IR futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class IRFuturesBasisBootstrapper : IRFuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(IRFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var irf = CastDeal<IRFuture>(future);
            var irfmp = CastMarketPrice<IRFuturesMarketPrice>(fmp);

            irf.Calendars = irfmp.Calendars;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new IRFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for swap futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class SwapFuturesBasisBootstrapper : SwapFuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(SwapFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var sf = CastDeal<SwapFuture>(future);
            var sfmp = CastMarketPrice<SwapFuturesMarketPrice>(fmp);

            sf.Calendars = sfmp.Calendars;
            sf.Frequency = sfmp.Frequency;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new SwapFuture();
        }
    }

    /// <summary>
    /// Basis bootstrapper for volatility index futures, creates FuturesBasis price factors.
    /// </summary>
    [Serializable]
    public class VolatilityIndexFuturesBasisBootstrapper : FuturesBasisBootstrapperBase
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get { return typeof(VolatilityIndexFuturesMarketPrice); }
        }

        /// <inheritdoc />
        public override void PopulateFuturesProperties(IFuturesDeal future, FuturesMarketPrice fmp, FactorID futuresID)
        {
            base.PopulateFuturesProperties(future, fmp, futuresID);

            var vif = CastDeal<VolatilityIndexFuture>(future);
            var vifmp = CastMarketPrice<VolatilityIndexFuturesMarketPrice>(fmp);

            vif.Equity            = vifmp.Equity;
            vif.Equity_Volatility = vifmp.Equity_Volatility;
            vif.Maturity_Date     = vifmp.Maturity_Date;
        }

        /// <inheritdoc />
        protected override IFuturesDeal CreateDeal()
        {
            return new VolatilityIndexFuture();
        }
    }
}
