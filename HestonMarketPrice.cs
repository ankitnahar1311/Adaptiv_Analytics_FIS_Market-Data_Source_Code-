using System;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// This <see cref="MarketPrice"/> holds values that correspond to those on <see cref="HestonAssetPriceModel"/> except for <see cref="HestonAssetPriceModel.Risk_Neutral_Drift"/>.
    /// These values can be used in <see cref="HestonImpliedVolatilityBootstrapper"/> as part of the distance function.
    /// </summary>
    /// <remarks>
    /// Basically, these values correspond to our initial guess for the various model parameters, which may 
    /// then be refined by <see cref="HestonImpliedVolatilityBootstrapper"/>.
    /// </remarks>
    [Serializable,
    DisplayName("Heston 1 Factor Model Prices")]
    public class Heston1FactorModelPrices : MarketPrice
    {
        /// <summary>
        /// Mean reversion speed for instantaneous variance.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Variance_Reversion_Speed"/>
        /// </remarks>
        public double Variance_Reversion_Speed
        {
            get;
            set;
        }

        /// <summary>
        /// Mean reversion level for instantaneous variance.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Variance_Reversion_Level"/>
        /// </remarks>
        public double Variance_Reversion_Level
        {
            get;
            set;
        }

        /// <summary>
        /// Volatility for instantaneous variance.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Variance_Vol"/>
        /// </remarks>
        public double Variance_Vol
        {
            get;
            set;
        }

        /// <summary>
        /// Risk premium for instantaneous variance.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Variance_Risk_Premium"/>
        /// </remarks>
        public double Variance_Risk_Premium
        {
            get;
            set;
        }

        /// <summary>
        /// Correlation between the asset price and variance processes.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Spot_Variance_Correlation"/>
        /// </remarks>
        public double Spot_Variance_Correlation
        {
            get;
            set;
        }

        /// <summary>
        /// Initial Variance.
        /// </summary>
        /// <remarks>
        /// Corresponds to <see cref="HestonAssetPriceModelParameters.Initial_Variance"/>
        /// </remarks>
        public double Initial_Variance
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new Heston1FactorModelPrices();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var otherMarketDataObject = other as Heston1FactorModelPrices;
            if (otherMarketDataObject == null)
                return;

            otherMarketDataObject.Variance_Reversion_Speed  = this.Variance_Reversion_Speed;
            otherMarketDataObject.Variance_Reversion_Level  = this.Variance_Reversion_Level;
            otherMarketDataObject.Variance_Vol              = this.Variance_Vol;
            otherMarketDataObject.Variance_Risk_Premium     = this.Variance_Risk_Premium;
            otherMarketDataObject.Spot_Variance_Correlation = this.Spot_Variance_Correlation;
            otherMarketDataObject.Initial_Variance          = this.Initial_Variance;
        }
    }
}
