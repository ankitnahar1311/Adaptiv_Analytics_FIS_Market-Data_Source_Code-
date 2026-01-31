using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Benchmark deal surface object holding interest rate volatility prices.
    /// </summary>
    [DisplayName("Interest Rate Volatility Prices")]
    [Serializable]
    public class InterestRateVolPrices : BenchmarkDealSurface
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="InterestRateVolPrices" /> class.
        /// Parameter-less constructor, required to support creation from within the MDM.
        /// </summary>
        public InterestRateVolPrices()
        {
            Currency = "USD";
            Day_Count = DayCount.ACT_365;
            Holiday_Calendar = string.Empty;
            Spot_Offset = 2;
            Quote_Type = CapQuoteType.Implied_Volatility;
            Distribution_Type = ProbabilityDistribution.Lognormal;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="InterestRateVolPrices" /> class.
        /// Copy constructor.
        /// </summary>
        public InterestRateVolPrices(InterestRateVolPrices other)
            : base(other)
        {
            Currency = other.Currency;
            Discount_Rate = other.Discount_Rate;
            Forecast_Rate = other.Forecast_Rate;
            Holiday_Calendar = other.Holiday_Calendar;
            Day_Count = other.Day_Count;
            Spot_Offset = other.Spot_Offset;
            Quote_Type = other.Quote_Type;
            Distribution_Type = other.Distribution_Type;
        }

        /// <summary>
        /// Gets or sets the currency Id.
        /// </summary>
        public string Currency { get; set; }

        /// <summary>
        /// Gets or sets the discount rate.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate { get; set; }

        /// <summary>
        /// Gets or sets the forecast rate.
        /// </summary>
        [NonMandatory]
        public string Forecast_Rate { get; set; }

        /// <summary>
        /// Gets or sets the holiday calendar.
        /// </summary>
        [NonMandatory]
        public string Holiday_Calendar { get; set; }

        /// <summary>
        /// Gets or sets the day count convention.
        /// </summary>
        public DayCount Day_Count { get; set; }

        /// <summary>
        /// Gets or sets the spot settlement offset.
        /// </summary>
        public int Spot_Offset { get; set; }

        /// <summary>
        /// Gets or sets the default quote type of the underlying cap.
        /// </summary>
        public CapQuoteType Quote_Type { get; set; }

        /// <summary>
        /// Gets or sets the distribution type of the underlying interest rate.
        /// </summary>
        public ProbabilityDistribution Distribution_Type { get; set; }

        /// <inheritdoc />
        [Browsable(false)]
        [TimeSeriesData(HistoricalName = "InterestRateVolPrices")]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            return new InterestRateVolPrices(this);
        }

        /// <inheritdoc />
        public override bool TryResolve(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            Debug.Assert(errors != null, "Errors cannot be null.");

            return Validate("Cap", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        protected override bool Validate(string marketPriceName, ErrorList errors)
        {
            if (!base.Validate(marketPriceName, errors))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(Currency))
            {
                errors.Add(ErrorLevel.Error, String.Format("{0} market values require a currency.", marketPriceName));
                return false;
            }

            // For this iteration, we do not allow tenors to be mixed in a given set of market data.
            var tenors = new List<string>();
            foreach (var tenor in this.Select(point => ((CapPoint)point).Tenor.ToString()).Where(tenor => !tenors.Contains(tenor)))
            {
                tenors.Add(tenor);
            }

            if (tenors.Count > 1)
            {
                errors.Add(ErrorLevel.Error, marketPriceName + " market values contains more than one tenor: " + string.Join(", ", tenors));
                return false;
            }

            return true;
        }
    }
}