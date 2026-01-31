using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Define an interface for the calculation of inflation seasonality factors.  
    /// </summary>
    public interface IInflationSeasonalityCalculator
    {
        /// <summary>
        /// The Calculate method takes a price index as input and produces a seasonal factor as output based on an analysis of 
        /// the published price index history contained within the price index.  Drift and volatility are also calculated based
        /// on the given series of published price index values.
        /// </summary>
        bool Calculate(IPriceIndex priceIndex, ErrorList errors, out SeasonalFactor seasonalFactor, out double drift, out double volatility);
    }

    /// <summary>
    /// An implementation of an inflation seasonality calculator based on the spreadsheet provided as part
    /// of the specification for TSK01545.
    /// </summary>
    [System.ComponentModel.DisplayName("Hist5Y")]
    public class InflationSeasonalityCalculatorHist5y : IInflationSeasonalityCalculator
    {
        const int numLookbackYears = 5; // obtain price index values for five years from the last available period

        public bool Calculate(IPriceIndex priceIndex, ErrorList errors, out SeasonalFactor seasonalFactor, out double drift, out double volatility)
        {
            drift = 0;
            volatility = 0;

            seasonalFactor = new SeasonalFactor();
            seasonalFactor.Publication_Period = priceIndex.GetPublicationPeriod();

            // check there's some historical price index data from which to derive seasonality factors
            if (priceIndex.GetIndex() == null || priceIndex.GetIndex().Count <= 0)
            {
                errors.Add(ErrorLevel.Error, "No valid historical price index data found in price index " + priceIndex.GetID() + ".");
                return false;
            }

            int publicationMonths = priceIndex.PublicationMonths();
            int numPublicationPeriods = 12 / publicationMonths;

            DateTime firstPeriod = DateTime.FromOADate(priceIndex.GetIndex().X.First());
            DateTime lastPeriodStart = DateTime.FromOADate(priceIndex.GetLastPeriodStart());

            // check we have 5y + 1 period's worth of months of index values available, and warn the user if not
            int numIndexMonths = 12 * (lastPeriodStart.Year - firstPeriod.Year) + lastPeriodStart.Month - firstPeriod.Month + 1;
            if (numIndexMonths < (numLookbackYears * 12 + publicationMonths))
                errors.Add(ErrorLevel.Warning, "There are fewer than " + numLookbackYears + " years and one publication period of historical price index values available for " + priceIndex.GetID() + " the seasonality calculator may produce distorted results.");

            int periodIndex = (int)((lastPeriodStart.Month - 1) / publicationMonths);

            DisplayableDouble[] seasonalityFactors = new DisplayableDouble[numPublicationPeriods];
            double[] averageReturns = new double[numPublicationPeriods];
            List<double> returns = new List<double>(numPublicationPeriods * numLookbackYears);

            for (int i = 0; i < numPublicationPeriods; ++i)
            {
                DateTime period = lastPeriodStart.AddMonths(-i * publicationMonths);
                DateTime prevPeriod = period.AddMonths(-publicationMonths);

                for (int j = 0; j < numLookbackYears; ++j)
                {
                    double prevPriceIndexVal = priceIndex.GetIndex()[prevPeriod.ToOADate()];

                    // abort the seasonality calculation if we come across a value of zero for the index
                    if (prevPriceIndexVal == 0.0)
                    {
                        errors.Add(ErrorLevel.Error, "Zero value for price index " + priceIndex.GetID() + " on " + prevPeriod.ToShortDateString() + " seasonality factors cannot be calculated.");
                        return false;
                    }

                    double indexReturn = priceIndex.GetIndex()[period.ToOADate()] / prevPriceIndexVal - 1.0;

                    averageReturns[i] += indexReturn;
                    returns.Add(indexReturn);

                    period = period.AddYears(-1);
                    prevPeriod = prevPeriod.AddYears(-1);
                }

                averageReturns[i] /= numLookbackYears;
                seasonalityFactors[periodIndex] = new DisplayableDouble();
                seasonalityFactors[periodIndex].Value = averageReturns[i];

                drift += averageReturns[i];

                --periodIndex;
                if (periodIndex < 0)
                    periodIndex = numPublicationPeriods - 1;
            }

            drift /= numPublicationPeriods;

            seasonalFactor.Rates = new DisplayableList<DisplayableDouble>();
            for (int i = 0; i < seasonalityFactors.Length; ++i)
            {
                seasonalityFactors[i].Value = (seasonalityFactors[i].Value - drift) * numPublicationPeriods;
                seasonalFactor.Rates.Add(seasonalityFactors[i]);
            }

            volatility = CalcUtils.Variance(returns);

            return true;
        }
    }

    /// <summary>
    /// Inflation market data class where inflation is modelled using market-quoted inflation swap or bond
    /// breakeven rates, together with a history of published price index values and an optional series
    /// of seasonal factors.  This is a simple wrapper around the existing InflationRate PriceFactor 
    /// </summary>
    [Serializable]
    public class InflationMarketData : MarketPrice
    {
        // the wrapped inflation rate price factor
        private InflationRate inflationRate = new InflationRate();

        /// <summary>
        /// Parameterless constructor.  This is required to support creation from within the MDM.
        /// </summary>
        public InflationMarketData()
            : base()
        {
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public InflationMarketData(InflationMarketData other)
            : base(other)
        {
            other.CopyTo(this);
        }

        // determines the source of the inflation market data - currently we only support breakeven
        // rates
        public enum DataSourceEnum
        {
            BreakevenRates
        }

        // These properties are edited and serialized by the MDM
        public override MarketPriceID ID
        {
            get { return base.ID; } set { base.ID = value; inflationRate.fID.Assign(new string[] {value.ID}); }
        }

        public string Currency
        {
            get { return inflationRate.Currency; } set { inflationRate.Currency = value; }
        }

        public DataSourceEnum DataSource
        {
            get; set;
        }

        public string InterpolationMethod
        {
            get { return inflationRate.Reference_Name; } set { inflationRate.Reference_Name = value; }
        }

        public string PriceIndexID
        {
            get { return inflationRate.Price_Index; } set { inflationRate.Price_Index = value; }
        }

        public string SeasonalityFactorsID
        {
            get { return inflationRate.Seasonal_Adjustment; } set { inflationRate.Seasonal_Adjustment = value; }
        }

        public string RiskFactorGridID
        {
            get; set;
        }

        [TimeSeriesData(HistoricalName = "InflationBreakevenRate")]
        [TypeProcessor("SunGard.Panorama.MarketData.AAObjectFramework.InflationBreakevenRatesTypeProcessor")]
        public RateCurve BreakevenRates
        {
            get { return (RateCurve)inflationRate.Curve; } set { inflationRate.Curve = value; }
        }

        /// <summary>
        /// Produce a new copy of self.
        /// </summary>
        public override MarketPrice Clone()
        {
            return new InflationMarketData(this);
        }

        /// <summary>
        /// Copy self to the given MarketPrice instance, which is expected to be of type InflationMarketData.
        /// </summary>
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            InflationMarketData otherInflation = other as InflationMarketData;

            if (otherInflation == null)
                return;

            otherInflation.DataSource = DataSource;
            otherInflation.inflationRate = (InflationRate)inflationRate.Clone();
            otherInflation.RiskFactorGridID = RiskFactorGridID;
        }

        /// <summary>
        /// Provide access to the wrapped inflation rate price factor.
        /// </summary>
        public InflationRate GetInflationRate()
        {
            return inflationRate;
        }
    }

    /// <summary>
    /// Trivial bootstrapper implementation for inflation.
    /// 
    /// The interesting work required to transform breakeven rates to forecast price 
    /// index values is carried out within the inflation seasonality factor calculator and
    /// the inflation rate price factor classes.
    /// </summary>
    [Serializable]
    public class InflationMarketDataBootstrapper : Bootstrapper
    {
        /// <summary>
        /// Indicates the type of input MarketPrice-derived class that this bootstrapper can support.
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(InflationMarketData); }
        }

        /// <summary>
        /// Indicates the type of output PriceFactor-derived class that this bootstapper produces.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(InflationRate); }
        }

        /// <summary>
        /// Register dependencies on any other price factors.  In the case of inflation market data
        /// we have a dependency on an underlying inflation price index and, optionally, a dependency
        /// on a seasonal factor price factor.
        /// </summary>
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            InflationMarketData inflationMarketData = (InflationMarketData)marketPrice;

            if (!string.IsNullOrEmpty(inflationMarketData.PriceIndexID))
                priceFactorList.RegisterInterface<IPriceIndex>(inflationMarketData.PriceIndexID);

            if (!string.IsNullOrEmpty(inflationMarketData.SeasonalityFactorsID))
                priceFactorList.Register<SeasonalFactor>(inflationMarketData.SeasonalityFactorsID);
        }

        /// <summary>
        /// Populate some properties of the given inflation rate price factor that is to be
        /// calculated by the bootstrapper.
        /// </summary>
        /// <param name="marketPrice">The market data that will ultimately be passed to the bootstrapper.
        /// Note that the framework will call this method with a null marketPrice parameter in the event that a
        /// Bootstrapper for the given price factor has been configured, but the required market price is unavailable.</param>
        /// <param name="priceFactor">The price factor to be calculated.</param>
        public override void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            InflationRate inflationRate = (InflationRate)priceFactor;
            InflationMarketData inflationMarketData = (InflationMarketData)marketPrice;

            if (inflationRate == null || marketPrice == null)
                return;

            inflationRate.Currency = inflationMarketData.Currency;
            inflationRate.Price_Index = inflationMarketData.PriceIndexID;
            inflationRate.Seasonal_Adjustment = inflationMarketData.SeasonalityFactorsID;
        }

        /// <summary>
        /// This simplistic case of a bootstrapping routine just copies the input InflationRate price factor
        /// held by the inflation market data to the derived price factor.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            InflationMarketData inflationMarketData = marketPrice as InflationMarketData;

            if (inflationMarketData == null || string.IsNullOrEmpty(inflationMarketData.ID.ID))
            {
                // FIXME: Write to errors, or throw an exception
                return false;
            }

            inflationMarketData.GetInflationRate().CopyTo(targetPriceFactor);

            targetPriceFactor.RegisterDependent(priceFactors);

            return true;
        }
    }
}