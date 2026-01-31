using System;
using System.ComponentModel;
using System.Drawing.Design;
using System.Globalization;
using System.Xml;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Represents an Commodity Futures curve.
    /// </summary>
    [Serializable]
    [DisplayName("Commodity Forward Prices")]
    public class CommodityForwardPrices : MarketPrice
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="CommodityForwardPrices"/> class.
        /// </summary>
        public CommodityForwardPrices()
        {
            this.Curve = new TermCurve();
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="CommodityForwardPrices"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The commodity curve that is to be copied.</param>
        public CommodityForwardPrices(CommodityForwardPrices other)
        {
            other.CopyTo(this);
        }

        /// <summary>
        /// The currency of the underlying contracts.
        /// </summary>
        public string Currency
        {
            get;
            set;
        }

        /// <summary>
        /// The commodity type e.g. GIN
        /// </summary>
        public string Commodity
        {
            get;
            set;
        }

        /// <summary>
        /// The discount rate used to calculate the convenience yields.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets prepayment rate curve.
        /// </summary>
        [DisplayProperties("Term, Value")]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        [TimeSeriesData(HistoricalName = "Commodity Forward Prices")]
        public TermCurve Curve { get; set; }

        /// <summary>
        /// Makes a clone of this commodity curve.
        /// </summary>
        /// <returns>A clone of this commodity curve.</returns>
        public override MarketPrice Clone()
        {
            return new CommodityForwardPrices(this);
        }

        /// <summary>
        /// Copy self to other.
        /// </summary>
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var commodityForwardPrices = (CommodityForwardPrices)other;

            commodityForwardPrices.Currency = this.Currency;
            commodityForwardPrices.Commodity = this.Commodity;
            commodityForwardPrices.Curve = new TermCurve(this.Curve);
            commodityForwardPrices.Discount_Rate = this.Discount_Rate;
        }
    }

    /// <summary>
    /// Bootstrapper implementation for convenience yields from commodity forward prices.
    /// </summary>
    [Serializable]
    public class ConvenienceYieldBootstrapper : Bootstrapper
    {
        /// <summary>
        /// Indicates the type of input MarketPrice-derived class that this bootstrapper can support.
        /// </summary>
        public override Type MarketDataType
        {
            get
            {
                return typeof(CommodityForwardPrices);
            }
        }

        /// <summary>
        /// Indicates the type of output PriceFactor-derived class that this bootstapper produces.
        /// </summary>
        public override Type PriceFactorType
        {
            get
            {
                return typeof(ConvenienceYield);
            }
        }

        /// <summary>
        /// Register dependencies on any other price factors.  
        /// </summary>
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");

            base.RegisterDependent(targetId, marketPrice, priceFactorList, bootstrappingData);

            var commodityForwardPrices = marketPrice as CommodityForwardPrices;
            if (commodityForwardPrices == null)
                throw new AnalyticsException(marketPrice.ID.ID + " is not a CommodityForwardPrices.");

            // Discount rate and commodity price.
            string currency = GetCurrency(commodityForwardPrices, bootstrappingData);
            string discount = InterestRateUtils.GetRateId(commodityForwardPrices.Discount_Rate, currency);
            DiscountRate.Register(priceFactorList, discount);
            priceFactorList.RegisterInterface<ICommodityPrice>(commodityForwardPrices.Commodity);
        }

        /// <summary>
        /// Calculate the convenience yield implied by the spot price plus the pips.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            Ensure.ArgumentNotNull(targetPriceFactor, "derivedPriceFactor");
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            var convenienceYieldPriceFactor = (ConvenienceYield)targetPriceFactor;
            var commodityForwardPrices = (CommodityForwardPrices)marketPrice;

            TDate baseDate = priceFactors.BaseDate;
            string forwardCcy = GetCurrency(commodityForwardPrices, bootstrappingData);

            ICommodityPrice commodityPrice = priceFactors.GetInterface<ICommodityPrice>(commodityForwardPrices.Commodity);
            
            string discount = InterestRateUtils.GetRateId(commodityForwardPrices.Discount_Rate, forwardCcy);
            IInterestRate discountRate = priceFactors.GetInterface<IInterestRate>(discount);

            string commodityId = commodityForwardPrices.Commodity;

            if (!ValidateCurrencies(errors, commodityId, forwardCcy, commodityPrice.GetCurrency(), discountRate.GetCurrency())) 
                return false;

            // Set the currency on the output price factor.
            convenienceYieldPriceFactor.Currency = forwardCcy;

            // Populate curve aliases.
            var pointAliases = convenienceYieldPriceFactor.Property_Aliases.AddPointAliases("Curve");

            // For each forward point, work out the convenience yield.
            for (int i = 0; i < commodityForwardPrices.Curve.Count; ++i)
            {
                string termString = commodityForwardPrices.Curve.X[i];
                double forwardPrice = commodityForwardPrices.Curve.Y[i];

                double forwardToSpotRatio = forwardPrice / commodityPrice.GetQuotedSpotPrice()[0];

                if (forwardToSpotRatio < 0.0)
                {
                    errors.Add(ErrorLevel.Warning, string.Format("The {0} forward price is negative." + 
                        " No {0} point will be generated for the {1} convenience yield.", termString, commodityId));
                    continue;
                }

                TDate forwardDate = DateAdjuster.Add(baseDate, new Term(termString), new HolidayCalendar());

                if (baseDate == forwardDate)
                {
                    errors.Add(ErrorLevel.Warning, string.Format("The {0} quote is not in the future." +
                        " No {0} point will be generated for the {1} convenience yield.", termString, commodityId));
                    continue;
                }

                double tMaturity = CalcUtils.DaysToYears(forwardDate - baseDate);
                VectorInter vi = discountRate.GetLogFactor(tMaturity) / tMaturity;
                double interestRate = vi.V[0];
                vi.Release();
                double convenienceYield = interestRate - Math.Log(forwardToSpotRatio) / tMaturity;

                convenienceYieldPriceFactor.Curve[tMaturity] = convenienceYield;
                pointAliases.AddCurvePointAlias(tMaturity, termString);
            }

            return true;
        }

        /// <summary>
        /// Gets the currency of the forward prices, defaulting to base currency.
        /// </summary>
        private static string GetCurrency(CommodityForwardPrices commodityForwardPrices, IBootstrappingData bootstrappingData)
        {
            string currency = commodityForwardPrices.Currency;

            if (string.IsNullOrWhiteSpace(currency))
            {
                currency = bootstrappingData.MarketData.Parameters.Base_Currency;
            }

            return currency;
        }

        /// <summary>
        /// Checks that the forward price currency, the spot currency and the discount rate currency are the same, adding errors if not.
        /// </summary>
        private static bool ValidateCurrencies(ErrorList errors, string commodityId, string forwardCcy, string commodityCcy, string discountCcy)
        {
            bool currenciesMatch = true;

            if (string.Compare(commodityCcy, forwardCcy, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase) != 0)
            {
                errors.Add(ErrorLevel.Error,
                           string.Format("The forward price currency ({0}) does not match the spot price currency ({1})." +
                                         " The convenience yield curve for {2} will not be generated.", forwardCcy, commodityCcy, commodityId));
                currenciesMatch = false;
            }

            if (string.Compare(discountCcy, forwardCcy, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase) != 0)
            {
                errors.Add(ErrorLevel.Error,
                           string.Format("The forward price currency ({0}) does not match the discount rate currency ({1})." +
                                         " The convenience yield curve for {2} will not be generated.", forwardCcy, discountCcy, commodityId));
                currenciesMatch = false;
            }

            return currenciesMatch;
        }
    }
}
