using System;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Implementation of <see cref="MarketPrice"/> that stores the risk premium.
    /// The ID is used to determine which vol surface to use.
    /// </summary>
    [DisplayName("GBM Term-Structure Model Prices")]
    [Serializable]
    public class GBMTSModelPrices : MarketPrice
    {
        /// <summary>
        /// ID of asset price volatility price factor.
        /// </summary>
        public string Asset_Price_Volatility
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var clone = new GBMTSModelPrices();
            this.CopyTo(clone);
            return clone;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);
            var obj                   = (GBMTSModelPrices)other;
            obj.Asset_Price_Volatility = this.Asset_Price_Volatility;
        }
    }
}
