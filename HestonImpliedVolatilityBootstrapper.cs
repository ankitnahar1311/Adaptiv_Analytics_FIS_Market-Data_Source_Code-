// <summary>
// Implementation of Heston calibration for Equity and FxRate.
// The calibration routine fits the model parameters to a subset of the 
// observed implied volatility surface by a downhill simplex algorithm.
// The optimisation is done on a transformed space to avoid applying 
// linear constraints on the model parameters. 
// </summary>

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Heston calibration to implied volatilities.
    /// </summary>
    [Serializable,
    DisplayName("Heston Implied Volatility Bootstrapper")]
    public class HestonImpliedVolatilityBootstrapper : HestonImpliedVolatilityCalibrationBase<HestonAssetPriceModelParameters>, IBootstrapper
    {
        /// <inheritdoc />
        [Browsable(false)]
        public Type MarketDataType
        {
            get
            {
                return typeof(Heston1FactorModelPrices);
            }
        }

        /// <inheritdoc />
        public Type PriceFactorType
        {
            get
            {
                return typeof(HestonAssetPriceModelParameters);
            }
        }

        /// <inheritdoc />
        public void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // Create temporary model paremeters so we can determine which spot price is being evolved.
            var modelParameters = new HestonAssetPriceModelParameters { fID = new FactorID(marketPrice.ID.ID) };
            IAssetPrice assetPrice = modelParameters.GetPriceFactorToEvolve(priceFactorList);

            // We register the built spot price and volatility price factor.
            RegisterAssetAndVolatilityPriceFactor(priceFactorList, assetPrice);
        }

        /// <inheritdoc />
        public void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            // Do nothing
        }

        /// <summary>
        /// Calibrate the Heston model to implied volatilities.
        /// </summary>
        public bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errorList)
        {
            var hestonMarketPrice = marketPrice as Heston1FactorModelPrices;
            if (hestonMarketPrice == null)
            {
                // The market price is of the wrong type.
                errorList.Add(ErrorLevel.Error, "Unexpected type of market data: " + marketPrice.GetType().Name + " passed to " + this.GetType().Name);
                return false;
            }

            var hestonParameters = (HestonAssetPriceModelParameters)targetPriceFactor;

            var spotPrice = hestonParameters.GetPriceFactorToEvolve(priceFactors);
            if (spotPrice == null)
            {
                errorList.Add(ErrorLevel.Error, string.Format("{0} was unable to calculate {1} because the associated spot price to be evolved could not be found.", GetType().Name, hestonParameters.GetKey()));
                return false;
            }

            // Run the main calculation routine.
            if (!TryCalculate(priceFactors, new CalibrationFromBootstrapping(bootstrappingData), spotPrice, GetModelForCalibration(hestonMarketPrice), hestonParameters, errorList))
            {
                return false;
            }

            return true;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Shallow copy of members.
        /// </remarks>
        public IBootstrapper Clone()
        {
            var result = new HestonImpliedVolatilityBootstrapper
                            {
                                Fix_Initial_Variance                   = this.Fix_Initial_Variance,
                                Initial_Variance_Lower_Bound           = this.Initial_Variance_Lower_Bound,
                                Initial_Variance_Upper_Bound           = this.Initial_Variance_Upper_Bound,
                                Lower_Moneyness                        = this.Lower_Moneyness,
                                Lower_Time_To_Expiry                   = this.Lower_Time_To_Expiry,
                                Optimiser_Fractional_Tolerance         = this.Optimiser_Fractional_Tolerance,
                                Spot_Variance_Correlation_Lower_Bound  = this.Spot_Variance_Correlation_Lower_Bound,
                                Spot_Variance_Correlation_Upper_Bound  = this.Spot_Variance_Correlation_Upper_Bound,
                                Upper_Moneyness                        = this.Upper_Moneyness,
                                Upper_Time_To_Expiry                   = this.Upper_Time_To_Expiry,
                                Use_Last_Parameters_As_Initial_Guesses = this.Use_Last_Parameters_As_Initial_Guesses,
                                Use_Penalty                            = this.Use_Penalty,
                                Variance_Reversion_Level_Lower_Bound   = this.Variance_Reversion_Level_Lower_Bound,
                                Variance_Reversion_Level_Upper_Bound   = this.Variance_Reversion_Level_Upper_Bound,
                                Variance_Reversion_Speed_Lower_Bound   = this.Variance_Reversion_Speed_Lower_Bound,
                                Variance_Reversion_Speed_Upper_Bound   = this.Variance_Reversion_Speed_Upper_Bound,
                                Variance_Vol_Lower_Bound               = this.Variance_Vol_Lower_Bound,
                                Variance_Vol_Upper_Bound               = this.Variance_Vol_Upper_Bound,
                            };

            return result;
        }

        /// <inheritdoc />
        protected override void SetDrift(ICalibrationData calibrationData, HestonAssetPriceModel model, ErrorList errorList)
        {
            // Do nothing - the implied version of the Heston model assumes Risk_Neutral_Drift = Yes
            model.Drift.Clear();
        }

        /// <summary>
        /// Return a temporary model to be used for calibration.
        /// </summary>
        private HestonAssetPriceModel GetModelForCalibration(Heston1FactorModelPrices hestonMarketPrice)
        {
            var temporaryModel = new HestonAssetPriceModel
                                    {
                                        fID = new FactorID(hestonMarketPrice.ID.ID),
                                        Risk_Neutral_Drift = YesNo.Yes
                                    };

            temporaryModel.Variance_Reversion_Speed = hestonMarketPrice.Variance_Reversion_Speed;
            temporaryModel.Variance_Reversion_Level = hestonMarketPrice.Variance_Reversion_Level;
            temporaryModel.Variance_Vol = hestonMarketPrice.Variance_Vol;
            temporaryModel.Variance_Risk_Premium = hestonMarketPrice.Variance_Risk_Premium;
            temporaryModel.Spot_Variance_Correlation = hestonMarketPrice.Spot_Variance_Correlation;
            temporaryModel.Initial_Variance = hestonMarketPrice.Initial_Variance;

            // We assume the Implied model has Risk_Neutral_Drift = Yes.
            temporaryModel.Risk_Neutral_Drift = YesNo.Yes;
            return temporaryModel;
        }

        /// <summary>
        /// Creates an ICalibrationData from an IBootstrappingData.
        /// </summary>
        /// <remarks>
        /// Allows calling helper methods designed for calibrations from bootstrappers, provided
        /// the helper uses only the ICalibrationData methods that IBootstrappingData has as well.
        /// Avoid using this if possible as it removes the type safety and clarity that the separation 
        /// of IBootstrappingData from ICalibrationData was intended to provide.
        /// </remarks>
        private class CalibrationFromBootstrapping : ICalibrationData
        {
            private IBootstrappingData fBootstrappingData;

            public CalibrationFromBootstrapping(IBootstrappingData bootstrappingData)
            {
                fBootstrappingData = bootstrappingData;
            }

            public PriceFactorList PriceFactors
            {
                get { return fBootstrappingData.PriceFactors; }
            }

            public MarketDataContainer MarketData
            {
                get { return fBootstrappingData.MarketData; }
            }

            public IPriceFactorGrouping Grouping
            {
                get { throw new NotImplementedException(); }
            }

            public IStatistics Statistics
            {
                get { throw new NotImplementedException(); }
            }

            public ICalendarData CalendarData
            {
                get { throw new NotImplementedException(); }
            }

            public IStaticDataObjects StaticData
            {
                get { throw new NotImplementedException(); }
            }

            public IHistoricalArchive RateFixingsArchive
            {
                get { throw new NotImplementedException(); }
            }

            public DateTime ArchiveStartDate
            {
                get { throw new NotImplementedException(); }
            }

            public DateTime ArchiveEndDate
            {
                get { throw new NotImplementedException(); }
            }

            public DateTime[] ArchiveDates
            {
                get { throw new NotImplementedException(); }
            }

            public IEnumerable<FactorTypeAndID> ListAvailableFactors(string factorType)
            {
                throw new NotImplementedException();
            }

            public IHistoricalArchive GetHistoricalMarketRates(IEnumerable<FactorTypeAndID> factors, DateTime startDate, DateTime endDate)
            {
                throw new NotImplementedException();
            }

            public IHolidayCalendar GetArchiveCalendar()
            {
                throw new NotImplementedException();
            }
        }
    }
}