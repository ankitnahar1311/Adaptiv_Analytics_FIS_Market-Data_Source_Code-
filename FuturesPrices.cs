using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Design;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Base class for all future market price classes, manages properties defined between Deal and Future.
    /// </summary>
    [Serializable]
    public abstract class FuturesMarketPrice : MarketPrice
    {
        /// <summary>
        /// List of holiday calendar names.
        /// /// </summary>
        private readonly List<string> fCalendarNames = new List<string>();

        /// <summary>
        /// Currency that the quote is in.
        /// </summary>
        public string Currency { get; set; }

        /// <summary>
        /// Expiry date of the future contract.
        /// </summary>
        public TDate Expiry_Date { get; set; }

        /// <summary>
        /// Settlement date of the future contract.
        /// </summary>
        public TDate Settlement_Date { get; set; }

        /// <summary>
        /// Market quoted price of the future contract.
        /// </summary>
        public double Price { get; set; }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (FuturesMarketPrice)other;
            
            target.Currency         = this.Currency;
            target.Expiry_Date      = this.Expiry_Date;
            target.Settlement_Date  = this.Settlement_Date;
            target.Price            = this.Price;
        }

        /// <summary>
        /// Return the calendar names for the specified calendar type, ensuring that we have sufficient space.
        /// </summary>
        protected string GetCalendarNames(int calTypeIndex)
        {
            return DealCalendarUtilityMethods.GetCalendarNames(fCalendarNames, calTypeIndex);
        }

        /// <summary>
        /// Set the given calendar names for the specified calendar type, ensuring that we have sufficient space.
        /// </summary>
        protected void SetCalendarNames(int calTypeIndex, string names)
        {
            DealCalendarUtilityMethods.SetCalendarNames(fCalendarNames, calTypeIndex, names);
        }

        /// <summary>
        /// Ensure that we have sufficient space to store the given number of calendar names.
        /// </summary>
        private void EnsureNumCalendarNames(int numNames)
        {
            // List<> doesn't have a resize method, so we need to call Add repeatedly.
            while (fCalendarNames.Count < numNames)
                fCalendarNames.Add(string.Empty);
        }
    }

    /// <summary>
    /// Market price class for future contracts using the average interest rate future (explicit) deal.
    /// </summary>
    [Serializable]
    [DisplayName("Average Interest Rate (Explicit) Futures Market Price")]
    public class AverageIRExplicitFuturesMarketPrice : IRFuturesMarketPriceBase
    {
        protected const int IndexCalendarIndex = 0;
        protected const int IndexPublicationCalendarIndex = 1;

        /// <summary>
        /// Initialises a new instance of <see cref="AverageIRExplicitFuturesMarketPrice"/>.
        /// </summary>
        public AverageIRExplicitFuturesMarketPrice()
        {
            Tenor         = AverageIRFutureExplicit.fDefaultTenor;
            Day_Count     = AverageIRFutureExplicit.fDefaultDayCount;
            Sampling_Data = new SamplingEntryList<SamplingEntryRate>();
        }

        /// <summary>
        /// Gets or sets the holiday calenders of the index.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Index_Calendars
        {
            get { return GetCalendarNames(IndexCalendarIndex); }
            set { SetCalendarNames(IndexCalendarIndex, value); }
        }

        /// <summary>
        /// Gets or sets the index publication holiday calendars.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Index_Publication_Calendars
        {
            get { return GetCalendarNames(IndexPublicationCalendarIndex); }
            set { SetCalendarNames(IndexPublicationCalendarIndex, value); }
        }

        /// <summary>
        /// Gets or sets the sampling data.
        /// </summary>
        public SamplingEntryList<SamplingEntryRate> Sampling_Data { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new AverageIRExplicitFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (AverageIRExplicitFuturesMarketPrice)other;
            
            target.Index_Calendars             = this.Index_Calendars;
            target.Index_Publication_Calendars = this.Index_Publication_Calendars;
            target.Sampling_Data               = this.Sampling_Data;
        }
    }

    /// <summary>
    /// Market price class for average interest rate futures contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Average Interest Rate Futures Market Price")]
    public class AverageIRFuturesMarketPrice : FuturesMarketPrice
    {
        protected const int IndexCalendarIndex = 0;
        protected const int IndexPublicationCalendarIndex = 1;

        /// <summary>
        /// Initialises a new instance of <see cref="AverageIRFuturesMarketPrice"/>.
        /// </summary>
        public AverageIRFuturesMarketPrice()
        {
            Tenor     = AverageIRFuture.fDefaultTenor;
            Day_Count = AverageIRFuture.fDefaultDayCount;
        }

        /// <summary>
        /// Gets or sets the forecast rate.
        /// </summary>
        public string Forecast_Rate
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the forecast rate volatility.
        /// </summary>
        public string Forecast_Rate_Volatility
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the tenor.
        /// </summary>
        public Period Tenor
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the day count.
        /// </summary>
        public DayCount Day_Count
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets whether to use a weighted average.
        /// </summary>
        /// <remarks>If set to yes, the dealskin will add weights to the generated sampling dates 
        /// so that the weight of any dates skipped when generating the next next sample date (owing 
        /// to a weekend or holiday) will be added to the previous sample date.</remarks>
        public YesNo Weighted_Average
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the holiday calenders of the index.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Index_Calendars
        {
            get { return GetCalendarNames(IndexCalendarIndex); }
            set { SetCalendarNames(IndexCalendarIndex, value); }
        }

        /// <summary>
        /// Gets or sets the index publication holiday calendars.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Index_Publication_Calendars
        {
            get { return GetCalendarNames(IndexPublicationCalendarIndex); }
            set { SetCalendarNames(IndexPublicationCalendarIndex, value); }
        }

        /// <summary>
        /// Gets or sets the first sample date.
        /// </summary>
        public TDate First_Sample_Date
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the last sample date.
        /// </summary>
        public TDate Last_Sample_Date
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the sampling frequency.
        /// </summary>
        public Period Sampling_Frequency
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the realised average rate.
        /// </summary>
        public Percentage Average_Rate
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the date of the realised average rate.
        /// </summary>
        public TDate Average_Date
        {
            get; set;
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new AverageIRFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (AverageIRFuturesMarketPrice)other;
            
            target.Forecast_Rate                 = this.Forecast_Rate;
            target.Forecast_Rate_Volatility      = this.Forecast_Rate_Volatility;
            target.Tenor                         = this.Tenor;
            target.Day_Count                     = this.Day_Count;
            target.Weighted_Average              = this.Weighted_Average;
            target.Index_Calendars               = this.Index_Calendars;
            target.Index_Publication_Calendars   = this.Index_Publication_Calendars;
            target.First_Sample_Date             = this.First_Sample_Date;
            target.Last_Sample_Date              = this.Last_Sample_Date;
            target.Sampling_Frequency            = this.Sampling_Frequency;
            target.Average_Rate                  = this.Average_Rate;
            target.Average_Date                  = this.Average_Date;
        }
    }

    /// <summary>
    /// Market price class for bond future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Bond Futures Market Price")]
    public class BondFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Calendars for the futures contract.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Calendars
        {
            get { return GetCalendarNames(0); }
            set { SetCalendarNames(0, value); }
        }

        /// <summary>
        /// Discount rate for the future contract.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate { get; set; }

        /// <summary>
        /// Gets or sets the futures issuer.
        /// </summary>
        [NonMandatory]
        public string Issuer { get; set; }

        /// <summary>
        /// Gets or sets the recovery rate.
        /// </summary>
        [NonMandatory]
        public string Recovery_Rate { get; set; }

        /// <summary>
        /// Issue date of the cheapest to deliver bond.
        /// </summary>
        public TDate CTD_Issue_Date { get; set; }

        /// <summary>
        /// Maturity date of the cheapest to deliver bond.
        /// </summary>
        public TDate CTD_Maturity_Date { get; set; }

        /// <summary>
        /// Copuon rate of the cheapest to deliver bond.
        /// </summary>
        public double CTD_Coupon_Rate { get; set; }

        /// <summary>
        /// Coupon interval of the cheapest to deliver bond.
        /// </summary>
        public Period CTD_Coupon_Interval { get; set; }

        /// <summary>
        /// Day count convention of the cheapest to deliver bond.
        /// </summary>
        public DayCount CTD_Day_Count { get; set; }

        /// <summary>
        /// Conversion factor of the cheapest to deliver bond.
        /// </summary>
        public double CTD_Conversion_Factor { get; set; }

        /// <summary>
        /// First coupon date of the cheapest to deliver bond.
        /// </summary>
        [NonMandatory]
        public TDate CTD_First_Coupon_Date { get; set; }

        /// <summary>
        /// Penultimate coupon date of the cheapest to deliver bond.
        /// </summary>
        [NonMandatory]
        public TDate CTD_Penultimate_Coupon_Date { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new BondFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (BondFuturesMarketPrice)other;

            target.Calendars                    = this.Calendars;
            target.Discount_Rate                = this.Discount_Rate;
            target.Issuer                       = this.Issuer;
            target.Recovery_Rate                = this.Recovery_Rate;
            target.CTD_Issue_Date               = this.CTD_Issue_Date;
            target.CTD_Maturity_Date            = this.CTD_Maturity_Date;
            target.CTD_Coupon_Rate              = this.CTD_Coupon_Rate;
            target.CTD_Coupon_Interval          = this.CTD_Coupon_Interval;
            target.CTD_Day_Count                = this.CTD_Day_Count;
            target.CTD_Conversion_Factor        = this.CTD_Conversion_Factor;
            target.CTD_First_Coupon_Date        = this.CTD_First_Coupon_Date;
            target.CTD_Penultimate_Coupon_Date  = this.CTD_Penultimate_Coupon_Date;
        }
    }

    /// <summary>
    /// Market price class for commodity future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Commodity Futures Market Price")]
    public class CommodityFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Commodity specified on the futures contract.
        /// </summary>
        public string Commodity { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new CommodityFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (CommodityFuturesMarketPrice)other;

            target.Commodity = this.Commodity;
        }
    }

    /// <summary>
    /// Market price class for one month energy futures contracts.
    /// </summary>
    [Serializable]
    [DisplayName("One Month Energy Futures Market Price")]
    public class OneMonthEnergyFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Energy specified on the futures contract.
        /// </summary>
        public string Energy { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new OneMonthEnergyFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (OneMonthEnergyFuturesMarketPrice)other;

            target.Energy = this.Energy;
        }
    }
    
    /// <summary>
    /// Market price class for energy futures contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Energy Futures Market Price")]
    public class EnergyFuturesMarketPrice : OneMonthEnergyFuturesMarketPrice
    {
        private const int DeliveryCalendarIndex = 0;

        /// <summary>
        /// The first day of delivery.
        /// </summary>
        public TDate First_Delivery_Date { get; set; }

        /// <summary>
        /// The last day of delivery.
        /// </summary>
        public TDate Last_Delivery_Date { get; set; }

        /// <summary>
        /// The realized historical average.
        /// </summary>
        public double Realized_Energy_Average { get; set; }

        /// <summary>
        /// The last date of the realized average.
        /// </summary>
        public TDate Realized_Energy_Average_Date { get; set; }

        /// <summary>
        /// The delivery calendar (which specifies on what days the energy is delivered).
        /// </summary>
        /// <remarks>
        /// This might be all days (24/7) for a standard electricity contract,
        /// or working days (12/5) for a peak electricity contract.
        /// </remarks>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Delivery_Calendar
        {
            get { return GetCalendarNames(DeliveryCalendarIndex); }
            set { SetCalendarNames(DeliveryCalendarIndex, value); }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new EnergyFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (EnergyFuturesMarketPrice)other;

            target.First_Delivery_Date           = this.First_Delivery_Date;
            target.Last_Delivery_Date            = this.Last_Delivery_Date;
            target.Realized_Energy_Average       = this.Realized_Energy_Average;
            target.Realized_Energy_Average_Date  = this.Realized_Energy_Average_Date;
            target.Delivery_Calendar             = this.Delivery_Calendar;
        }
    }

    /// <summary>
    /// Market price class for equity future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Equity Futures Market Price")]
    public class EquityFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Equity specified on the futures contract.
        /// </summary>
        public string Equity { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new EquityFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (EquityFuturesMarketPrice)other;

            target.Equity = this.Equity;
        }
    }

    /// <summary>
    /// Market price class for future contracts using the energy future (explicit) deal.
    /// </summary>
    [Serializable]
    [DisplayName("Energy (Explicit) Futures Market Price")]
    public class ExplicitEnergyFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Initialises a new instance of <see cref="ExplicitEnergyFuturesMarketPrice"/>.
        /// </summary>
        public ExplicitEnergyFuturesMarketPrice()
        {
            Sampling_Data = new SamplingEntryList<SamplingEntryAsset>();
        }

        /// <summary>
        /// Underlying Energy on the futures contract.
        /// </summary>
        public string Energy { get; set; }

        /// <summary>
        /// The sampling data for the future contract.
        /// </summary>
        public SamplingEntryList<SamplingEntryAsset> Sampling_Data { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new ExplicitEnergyFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (ExplicitEnergyFuturesMarketPrice)other;

            target.Energy = this.Energy;

            // Shallow Copy
            target.Sampling_Data = this.Sampling_Data;
        }
    }

    /// <summary>
    /// Market price class for FX basket future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("FX Basket Futures Market Price")]
    public class FXBasketFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Initialises a new instance of <see cref="FXBasketFuturesMarketPrice"/>.
        /// </summary>
        public FXBasketFuturesMarketPrice()
        {
            Basket_Multiplier = FXBasketFuture.fDefaultBasketMultiplier;
            Basket            = new CurrencyBasket();
        }

        /// <summary>
        /// The basket multiplier for the future contract.
        /// </summary>
        public double Basket_Multiplier { get; set; }

        /// <summary>
        /// The underlying basket of the future contract.
        /// </summary>
        public CurrencyBasket Basket { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new FXBasketFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (FXBasketFuturesMarketPrice)other;

            target.Basket_Multiplier = this.Basket_Multiplier;

            // Shallow copy should be ok for bootstrapping
            target.Basket = this.Basket;
        }
    }

    /// <summary>
    /// Market price class for FX future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("FX Futures Market Price")]
    public class FXFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Foreign currency specified on the futures contract.
        /// </summary>
        public string Underlying_Currency { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new FXFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (FXFuturesMarketPrice)other;

            target.Underlying_Currency = this.Underlying_Currency;
        }
    }

    /// <summary>
    /// Base market price class for futures derived from SwapFutureBase.
    /// </summary>
    [Serializable]
    public abstract class SwapFuturesMarketPriceBase : FuturesMarketPrice
    {
        protected string fForecast = string.Empty;

        /// <summary>
        /// Gets or sets the forecast rate.
        /// </summary>
        public string Forecast_Rate
        {
            get { return fForecast; }
            set { fForecast = value; }
        }

        /// <summary>
        /// Gets or sets the tenor.
        /// </summary>
        public Period Tenor { get; set; }

        /// <summary>
        /// Gets or sets the day count.
        /// </summary>
        public DayCount Day_Count { get; set; }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (SwapFuturesMarketPriceBase)other;

            target.Tenor         = this.Tenor;
            target.Day_Count     = this.Day_Count;
            target.Forecast_Rate = this.Forecast_Rate;
        }
    }

    /// <summary>
    /// Base market price class for futures derived from IRFutureBase.
    /// </summary>
    [Serializable]
    public abstract class IRFuturesMarketPriceBase : SwapFuturesMarketPriceBase
    {
        protected string fForecastVolatility = string.Empty;

        /// <summary>
        /// Gets or sets the forecast rate volatility.
        /// </summary>
        public string Forecast_Rate_Volatility
        {
            get { return fForecastVolatility; }
            set { fForecastVolatility = value; }
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (IRFuturesMarketPriceBase)other;

            target.Forecast_Rate_Volatility = this.Forecast_Rate_Volatility;
        }
    }

    /// <summary>
    /// Market price class for interest rate future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Interest Rate Futures Market Price")]
    public class IRFuturesMarketPrice : IRFuturesMarketPriceBase
    {
        /// <summary>
        /// Initialises a new instance of <see cref="IRFuturesMarketPrice"/>.
        /// </summary>
        public IRFuturesMarketPrice()
        {
            Tenor     = IRFuture.fDefaultTenor;
            Day_Count = IRFuture.fDefaultDayCount;
        }

        /// <summary>
        /// Calendars for the futures contract.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Calendars
        {
            get { return GetCalendarNames(0); }
            set { SetCalendarNames(0, value); }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new IRFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (IRFuturesMarketPrice)other;

            target.Calendars = this.Calendars;
        }
    }

    /// <summary>
    /// Market price class for swap future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Swap Futures Market Price")]
    public class SwapFuturesMarketPrice : SwapFuturesMarketPriceBase
    {
        /// <summary>
        /// Initialises a new instance of <see cref="SwapFuturesMarketPrice"/>.
        /// </summary>
        public SwapFuturesMarketPrice()
        {
            Tenor     = SwapFuture.fDefaultTenor;
            Frequency = SwapFuture.fDefaultFrequency;
            Day_Count = SwapFuture.fDefaultDayCount;
        }

        /// <summary>
        /// Gets or sets the swap frequency.
        /// </summary>
        public Period Frequency { get; set; }

        /// <summary>
        /// Gets or sets the holiday calendars.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Calendars
        {
            get { return GetCalendarNames(0); }
            set { SetCalendarNames(0, value); }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new SwapFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (SwapFuturesMarketPrice)other;

            target.Calendars = this.Calendars;
            target.Frequency = this.Frequency;
        }
    }

    /// <summary>
    /// Market price class for volatility index future contracts.
    /// </summary>
    [Serializable]
    [DisplayName("Volatility Index Futures Market Price")]
    public class VolatilityIndexFuturesMarketPrice : FuturesMarketPrice
    {
        /// <summary>
        /// Equity specified on the futures contract.
        /// </summary>
        public string Equity { get; set; }

        /// <summary>
        /// Gets or sets the equity volatility ID.
        /// </summary>
        public string Equity_Volatility { get; set; }

        /// <summary>
        /// Expiry date of options on underlying stock.
        /// </summary>
        public TDate Maturity_Date { get; set; }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var result = new VolatilityIndexFuturesMarketPrice();
            this.CopyTo(result);
            return result;
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var target = (VolatilityIndexFuturesMarketPrice)other;

            target.Equity            = this.Equity;
            target.Equity_Volatility = this.Equity_Volatility;
            target.Maturity_Date     = this.Maturity_Date;
        }
    }
}
