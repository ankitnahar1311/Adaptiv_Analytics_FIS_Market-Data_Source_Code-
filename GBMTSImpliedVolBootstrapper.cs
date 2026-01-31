using System;
using System.ComponentModel;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Bootstrapper for calculating Vol, Quanto_FX_Volatility, and Quanto_FX_Correlation for implied GBMTS and MultiGBMTS models.
    /// </summary>
    [Serializable,
    DisplayName("Single and Multi Factor GBM TS Implied Model Bootstrapper")]
    public class GBMTSImpliedBootstrapper : Bootstrapper
    {
        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(GBMTSModelPrices);
            }
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get
            {
                return typeof(GBMTSImpliedParameters);
            }
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // Ensure the marketprice is of the correct type.
            var impliedVolMarketPrice = marketPrice as GBMTSModelPrices;
            if (impliedVolMarketPrice == null)
            {
                throw new ArgumentException(string.Format("Unexpected market price. Expected {0} but received {1}", typeof(GBMTSModelPrices).Name, marketPrice.GetType().Name), "marketPrice");
            }

            var impliedVolParameters = new GBMTSImpliedParameters { fID = new FactorID(marketPrice.ID.ID) };
            FactorID  explicitVolSurfaceID = GetExplicitVolSurfaceID(impliedVolMarketPrice);
            IAssetPrice priceFactorToEvolve = impliedVolParameters.GetPriceFactorToEvolve(priceFactorList);
            priceFactorToEvolve.GetPriceModel();
            GBMAssetPriceTSCalibrationHelper.RegisterVolatilityPriceFactor(GBMAssetPriceTSCalibrationHelper.ValidateAssetPrice(priceFactorToEvolve, GetType().Name), priceFactorList,
                                                                           bootstrappingData.PriceFactors, YesNo.Yes, explicitVolSurfaceID);
        }

        /// <inheritdoc />
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            // Ensure the marketprice is of the correct type.
            var impliedVolMarketPrice = marketPrice as GBMTSModelPrices;
            if (impliedVolMarketPrice == null)
            {
                // FIXME: throw and exception or write to errors
                return false;
            }

            // Construct the model parameters and calibrate them.
            var impliedVolParameters      = (GBMTSImpliedParameters)targetPriceFactor;
            FactorID explicitVolSurfaceID = GetExplicitVolSurfaceID(impliedVolMarketPrice);
            IAssetPrice priceFactorToEvolve = impliedVolParameters.GetPriceFactorToEvolve(priceFactors);
            GBMAssetPriceTSCalibrationHelper.VolCalibrationFromPriceFactor(GBMAssetPriceTSCalibrationHelper.ValidateAssetPrice(priceFactorToEvolve, GetType().Name), priceFactors,
                                                                           YesNo.Yes, impliedVolParameters, explicitVolSurfaceID);

            // Success.
            targetPriceFactor = impliedVolParameters;
            return true;
        }

        private static FactorID GetExplicitVolSurfaceID(GBMTSModelPrices impliedVolMarketPrice)
        {
            return string.IsNullOrEmpty(impliedVolMarketPrice.Asset_Price_Volatility) ? null : new FactorID(impliedVolMarketPrice.Asset_Price_Volatility);
        }
    }
}
