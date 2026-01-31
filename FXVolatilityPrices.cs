using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Design;
using System.Globalization;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Benchmark deal surface object holding FX volatility prices.
    /// </summary>
    [Serializable]
    [DisplayName("FX Volatility Prices")]
    public class FXVolatilityPrices : BenchmarkDealSurface
    {
        /// <summary>
        /// Default AA sampling points for moneyness in grid of calculated rates.
        /// </summary>
        public const string DefaultBootstrappingMoneynessGrid = "0.5 0.6 0.7 0.8 0.82 0.84 0.86 0.88 0.9 0.92 0.94 0.96 0.98 1.0 1.02 1.04 1.06 1.08 1.1 1.12 1.14 1.16 1.18 1.2 1.22 1.24 1.26 1.28 1.3 1.4 1.5 1.6 1.7 1.8 1.9 2.0";

        /// <summary>
        /// Delimiter for grid inputs.
        /// </summary>
        public const char GridDelimiter = ' ';

        /// <summary>
        /// Delimiter for cross currency strings e.g. GBP.USD
        /// </summary>
        private const char CrossCurrencyDelimiter = '.';

        // backing field for bootstrappingMoneynessGrid
        private string fBootstrappingMoneynessGrid  = DefaultBootstrappingMoneynessGrid;

        /// <summary>
        /// Constructor for FXVolatilityPrices.
        /// </summary>
        public FXVolatilityPrices()
        {
            First_Currency_Is_Domestic  = YesNo.Yes; // Default is Yes because USD comes first in most currency pairs, and U is near the end of the alphabet.
            Calendars                   = string.Empty;
            ATM_Strike_Type             = FXVolATMType.Delta_Neutral;
            Put_Call_Delta_Type         = FXVolDeltaType.Forward_Premium_Adjusted;
            ATM_Delta_Type              = Put_Call_Delta_Type;
            Remove_Arbitrages           = YesNo.No;
            Constant_Expiry_Tenors      = YesNo.No;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public FXVolatilityPrices(FXVolatilityPrices other) : base(other)
        {
            First_Currency_Is_Domestic      = other.First_Currency_Is_Domestic;
            Domestic_Currency               = other.Domestic_Currency;
            Foreign_Currency                = other.Foreign_Currency;
            Remove_Arbitrages               = other.Remove_Arbitrages;
            Constant_Expiry_Tenors          = other.Constant_Expiry_Tenors;
            ATM_Strike_Type                 = other.ATM_Strike_Type;
            ATM_Delta_Type                  = other.ATM_Delta_Type;
            Put_Call_Delta_Type             = other.Put_Call_Delta_Type;
            Bootstrap_Moneyness_Grid        = other.Bootstrap_Moneyness_Grid;
            Calendars                       = other.Calendars;
        }

        /// <summary>
        /// Delta types for quotes.
        /// </summary>
        public enum FXVolDeltaType
        {
            Spot,
            Forward,
            Spot_Premium_Adjusted,
            Forward_Premium_Adjusted
        }

        /// <summary>
        /// Delta types for quotes.
        /// </summary>
        public enum FXVolATMType
        {
            Spot,
            Forward,
            Value_Neutral,
            Delta_Neutral
        }

        /// <summary>
        /// Gets, sets flag to indicate whether the first currency alphabetically is the domestic currency.
        /// For example, the flag is Yes for JPY.USD and No for GBP.USD.
        /// </summary>
        public YesNo First_Currency_Is_Domestic
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the default underlying currency of surface points.
        /// </summary>
        public string Foreign_Currency { get; set; }

        /// <summary>
        /// Gets or sets the default currency of the deals for all points.
        /// </summary>
        public string Domestic_Currency { get; set; }

        /// <summary>
        /// Gets or sets the calendar names.
        /// </summary>
        [NonMandatory]
        [LocationStringsFormAttribute]
        [Editor(typeof(ModalEditor), typeof(UITypeEditor))]
        public string Calendars
        {
            get; set;
        }

        /// <summary>
        /// Gets, sets default ATM type for underlying FX option. 
        /// </summary>
        public FXVolATMType ATM_Strike_Type { get; set; }

        /// <summary>
        /// Gets, sets default delta type for underlying FX option ATM. 
        /// </summary>
        public FXVolDeltaType ATM_Delta_Type { get; set; }

        /// <summary>
        /// Gets, sets default delta type for underlying FX option RR. 
        /// </summary>
        public FXVolDeltaType Put_Call_Delta_Type { get; set; }

        /// <summary>
        /// Gets, sets method for setting remove arbitrages. 
        /// </summary>
        public YesNo Remove_Arbitrages
        {
            get;
            set;
        }

        /// <summary>
        /// Gets, sets if an expiry tenor is treated as a constant when expressed in years
        /// (eg., 1M = 1/12, 3M = 0.25, 1Y = 1).
        /// </summary>
        public YesNo Constant_Expiry_Tenors
        {
            get;
            set;
        }

        /// <summary>
        /// Defines the grid onto which the calculated factors will be sampled.
        /// </summary>
        public string Bootstrap_Moneyness_Grid
        {
            get
            {
                return fBootstrappingMoneynessGrid;
            }
            set
            {
                CheckGridIsValid("Bootstrap_Moneyness_Grid", value);
                fBootstrappingMoneynessGrid = value;
            }
        }

        /// <summary>
        /// Pseudo property necessary to support archiving.
        /// </summary>
        [TimeSeriesData(HistoricalName = "FXVolatilityPrices")]
        [Browsable(false)]
        public override BenchmarkDealSurface ForArchive
        {
            get { return this; }
        }

        /// <summary>
        /// Clones this object.
        /// </summary>
        public override MarketPrice Clone()
        {
            return new FXVolatilityPrices(this);
        }

        /// <summary>
        /// Attempt to resolve all points so that the contained AA Deals are configured for the given base date.
        /// Exactly what this will involve will vary from point type to point type.  It might involve fixing
        /// start and maturity dates to be a constant term relative to the base date, it might further involve
        /// generating cashflows.
        /// </summary>
        /// <param name="baseDate">The base market date for which we require the underlying AA deals to be resolved to.</param>
        /// <param name="calendarData">Holiday calendar info to use for date adjustments during the resolution.  If null, the default holiday calendar data will be used.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        public override bool TryResolve(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            return Validate("FX volatility", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        protected override bool Validate(string marketPriceName, ErrorList errors)
        {
            if (!base.Validate(marketPriceName, errors))
            {
                return false;
            }

            string[] currencyPair = ID.ID.Split(CrossCurrencyDelimiter);

            // Catch possible user errors.
            // Too many currencies.
            if (currencyPair.Count() != 2)
            {
                errors.Add(ErrorLevel.Error, "Too " + (currencyPair.Count() > 2 ? "many" : "few") + " currencies: FX Vol surfaces are specified by two currencies separated by delimiter, '" + CrossCurrencyDelimiter + "', e.g. FOR.DOM");
                return false;
            }

            // Not in canonical order.
            if (string.Compare(currencyPair[0], currencyPair[1], StringComparison.InvariantCultureIgnoreCase) == 1)
            {
                errors.Add(ErrorLevel.Error, "Currency pair " + ID.ID + " is not in canonical AA order. Please re-enter in alphabetical order and edit the Foreign and Domestic Currency fields in the prices object if required.");
                return false;
            }

            // Currencies are the same (!)
            if (currencyPair[0].Equals(currencyPair[1]))
            {
                errors.Add(ErrorLevel.Error, "Cannot have same currencies in currency pair " + ID.ID);
                return false;
            }

            // Assign foreign and domestic currencies.
            if (First_Currency_Is_Domestic == YesNo.Yes)
            {
                Foreign_Currency = currencyPair[1];
                Domestic_Currency = currencyPair[0];
            }
            else
            {
                Foreign_Currency = currencyPair[0];
                Domestic_Currency = currencyPair[1];
            }

            return true;
        }

        /// <summary>
        /// Check a grid string contains a set of strictly positive values with no duplicates.
        /// </summary>
        private void CheckGridIsValid(string gridId, string value)
        {
            // Detect duplicates by sorting and checking the adjacent values.
            string[] strings = value.Split(new[] { GridDelimiter }, StringSplitOptions.RemoveEmptyEntries);
            if (strings.Length == 0)
                throw new ArgumentOutOfRangeException("value", string.Format("Cannot set {0} to {1}. No valid fields were found. Empty or whitespace are not valid.", gridId, value));

            float[] values = new float[strings.Length];
            for (int i = 0; i < strings.Length; ++i)
            {
                values[i] = float.Parse(strings[i], CultureInfo.InvariantCulture);
            }

            Array.Sort(values);

            for (int i = 0; i < values.Length; ++i)
            {
                if (values[i] <= 0.0)
                    throw new ArgumentOutOfRangeException("value", string.Format("Cannot set {0} to {1} value {2} is {3}: values must be strictly positive", gridId, value, i, values[i]));

                if (i != 0 && values[i] <= values[i - 1])
                    throw new ArgumentOutOfRangeException("value", string.Format("Cannot set {0} to {1} value {2} {3} are: {4} {5} duplicate values are not allowed", gridId, value, i, i + 1,
                        values[i], values[i + 1]));   
            }
        }
    }

    /// <summary>
    /// A point on the FXOption volatility surface, determined by tenor, expiry and strike.
    /// </summary>
    [Serializable]
    public abstract class FXVolatilityQuote : BenchmarkSurfacePointBase
    {
        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        protected FXVolatilityQuote()
        {
        } 

        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        protected FXVolatilityQuote(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent,
                                    BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }

        /// <summary>
        /// Gets, sets type of underlying FX option. i.e. ATM, Risk Reversal, Butterfly (etc).
        /// </summary>
        public FXVolatilityPoint.FXVolQuoteType Quote_Type { get; set; }

        /// <summary>
        /// Get or set the quoted market value of the point in percentage points.
        /// </summary>
        public override double Quoted_Market_Value { get; set; }

        /// <summary>
        /// Gets or sets the expiry of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public GeneralizedInterestRateTerm Expiry { get; set; }

        /// <summary>
        /// Gets or sets the expiry date.
        /// </summary>
        public TDate Expiry_Date { get; set; }
        
        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>Less than zero if this point should come before the other point, greater than zero if this point should come after the other point, and zero if the two points are equal.</returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            var otherAsThisType = other as FXVolatilityQuote;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to FXVolatilityQuote");

            int result = Expiry.CompareTo(otherAsThisType.Expiry);
            if (result != 0)
                return result;

            return Quote_Type.CompareTo(otherAsThisType.Quote_Type);
        }

        /// <summary>
        /// Quote scalar f(to scale quote in market from value returned by valuation).
        /// </summary>
        public double QuoteScalar()
        {
            // premium is quoted in percentage points
            return Percentage.OverPercentagePoint;
        }

        /// <summary>
        /// Return parent FX volatility prices.
        /// </summary>
        public FXVolatilityPrices ParentAsFXVolatilityPrices()
        {
            var parentAsFXVolatilityPrices = Parent() as FXVolatilityPrices;
            if (parentAsFXVolatilityPrices == null)
                throw new InvalidCastException("Cannot cast parent curve as FXVolatilityPrices");

            return parentAsFXVolatilityPrices;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
        }

        /// <summary>
        /// Sets invariant values of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetInvariants(IBenchmarkDealSurface parentSurface)
        {
        }

        /// <summary>
        /// Add, to the given set, property information about those properties of the <see cref="Deal"/> type relevant to
        /// this <see cref="BenchmarkDealSurfacePoint{T}"/> that need to be treated differently when being used in a curve
        /// point context.
        /// </summary>
        /// <param name="propertyInfo">A set of property information to which to add any required property information about this
        /// point's deal type.</param>
        public override void AddDealPropertiesInfo(HashSet<SurfacePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            // Flag all point / deal properties that should not be altered by the user e.g. because they are set by default or in TryResolve.
            propertyInfo.Add(new SurfacePointDealPropertyInfo("Expiry_Date", true, true, false));
        }

        /// <summary>
        /// Return the type of quote associated with this point.  
        /// </summary>
        public override string QuoteType()
        {
            return Quote_Type.ToString();
        }

        /// <summary>
        /// Attempt to resolve the point so that the contained AA Deal is configured for the given base date.
        /// </summary>
        /// <param name="baseDate">The base date for which we require the underlying AA deal to be resolved to.</param>
        /// <param name="calendarData">Holiday calendar for date calculations.</param>
        /// <param name="staticData">Reference to Static Data to use during the resolution.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        /// <returns>True if the resolution process succeeded without error.</returns>
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            // if the system date is not set assume current time to match the assumptions of valuation
            if (baseDate == 0.0)
                baseDate = DateTime.Today.ToOADate();

            IHolidayCalendar calendar = GetHolidayCalendar(calendarData, errors);
            TDate spotDate = DateAdjuster.Add(baseDate, 0, calendar);
            Expiry_Date = Expiry.MaturityDate(spotDate, calendar);

            return true;
        }

        /// <summary>
        /// Return market data Id. Identifies the unknown of the bootstrap.
        /// </summary>
        protected string ParentMarketDataID()
        {
            return ParentAsFXVolatilityPrices().ID.ID;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="currentValue">The current value of the property to set.</param>
        /// <param name="targetName">The name of the property to set.</param>
        /// <param name="defaultValue">The default value for the property.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur setting up this default.</param>
        /// <param name="errorLevel">The errorLevel for errors added to errors.</param>
        protected string SetPropertyRespectingCurveDefault(string currentValue, string targetName,
                                                            string defaultValue, ErrorList errors,
                                                            ErrorLevel errorLevel = ErrorLevel.Info)
        {
            string target = currentValue;

            // Set an empty target property to the default value.
            if (string.IsNullOrWhiteSpace(currentValue))
            {
                target = string.IsNullOrWhiteSpace(defaultValue) ? ParentMarketDataID() : defaultValue;
            }

            // Warn if the curve has a default value and the property is set differently.
            if (!string.IsNullOrWhiteSpace(defaultValue) && target != defaultValue)
                errors.Add(errorLevel,
                                string.Format(
                                    "{0}.{1} {2}:{3} is set to {4} which differs from Parent Curve property {5}",
                                    ParentMarketDataID(), Descriptor, targetName, target,
                                    defaultValue));

            return target;
        }

        /// <summary>
        /// Returns the holiday calendar associated with FXVolatility market price. If there are no calendars, then return null.
        /// A Warning will be logged when calendars are specified on market price but calendar data is not supplied.
        /// </summary>
        /// <param name="calendarData">Calendar data from which required holiday calendars can be read.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur while getting holiday calendars.</param>
        /// <returns>Return the holiday calendar associated with FXVolatility market price.</returns>
        private IHolidayCalendar GetHolidayCalendar(ICalendarData calendarData, ErrorList errors)
        {
            var parent = ParentAsFXVolatilityPrices();

            if (!String.IsNullOrWhiteSpace(parent.Calendars))
            {
                if (calendarData != null)
                {
                    return calendarData.GetCalendarUnion(parent.Calendars);
                }

                errors.Add(ErrorLevel.Warning, "Calendar Data is not provided. Using no calendar for FXVolatilityQuote.");
            }

            return null;
        }
    }

    /// <summary>
    /// An ATM point on the FXOption volatility surface, determined by expiry and ATM vol.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsageAttribute(typeof(FXVolatilityPrices), typeof(FXVolatilityATMQuote), PointDescriptorType.FXVolatilityATMPoint)]
    [DisplayName("FX Volatility ATM Quote")]
    public class FXVolatilityATMQuote : FXVolatilityQuote
    {
        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public FXVolatilityATMQuote(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent,
                                    BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            var quoteParameters = new FXVolatilityATMPoint();
            quoteParameters.TrySetValue(DescriptorAsString(), errors);

            Expiry     = quoteParameters.Expiry;
            Quote_Type = quoteParameters.QuoteType;
        }

        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        public FXVolatilityATMQuote()
        {
        }

        /// <summary>
        /// Gets, sets default ATM type for underlying FX option. 
        /// </summary>
        public FXVolatilityPrices.FXVolATMType ATM_Strike_Type { get; set; }

        /// <summary>
        /// Gets, sets default delta type for underlying FX option ATM. 
        /// </summary>
        public FXVolatilityPrices.FXVolDeltaType ATM_Delta_Type { get; set; }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1} Volatility={2}",
                                    QuoteType(),
                                    Expiry,
                                    new Percentage(Quoted_Market_Value / QuoteScalar()));
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parent      = ParentAsFXVolatilityPrices();
            ATM_Strike_Type = parent.ATM_Strike_Type;
            ATM_Delta_Type  = parent.ATM_Delta_Type;
        }
    }

    /// <summary>
    /// An ATM point on the FXOption volatility surface, determined by expiry and ATM vol.
    /// </summary>
    [Serializable]
    public abstract class FXVolatilityWingsQuote : FXVolatilityQuote
    {
        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        protected FXVolatilityWingsQuote(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent,
                                    BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
        }

        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        protected FXVolatilityWingsQuote()
        {
        }

        /// <summary>
        /// Gets or sets the delta of this point.
        /// </summary>
        [ExcludeFromPartialClone]
        public double Delta { get; set; }

        /// <summary>
        /// Gets, sets default delta type for underlying FX option RR. 
        /// </summary>
        public FXVolatilityPrices.FXVolDeltaType Put_Call_Delta_Type { get; set; }

        /// <summary>
        /// Compare this point to the given one for the purposes of ordering the points
        /// within a surface composed of them.
        /// </summary>
        /// <param name="other">The point to be compared with this one.</param>
        /// <returns>Less than zero if this point should come before the other point, greater than zero if this point should come after the other point, and zero if the two points are equal.</returns>
        public override int ComparePointsInSurface(IBenchmarkSurfacePoint other)
        {
            int result = base.ComparePointsInSurface(other);
            if (result != 0)
                return result;

            var otherAsThisType = other as FXVolatilityWingsQuote;
            if (otherAsThisType == null)
                throw new InvalidCastException("Cannot cast other to FXVolatilityQuote");

            return Delta.CompareTo(otherAsThisType.Delta);
        }

        /// <summary>
        /// Return a friendly string to describe a quote and any parameters
        /// </summary>
        public override string QuoteDescription()
        {
            return string.Format("{0} {1} {2} Volatility={3}",
                                    QuoteType(),
                                    Expiry,
                                    Delta,
                                    new Percentage(Quoted_Market_Value / QuoteScalar()));
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent surface.
        /// </summary>
        /// <param name="parentSurface">The parent surface of this point.</param>
        public override void SetDefaults(IBenchmarkDealSurface parentSurface)
        {
            var parent = ParentAsFXVolatilityPrices();
            Put_Call_Delta_Type = parent.Put_Call_Delta_Type;
        }
    }

    /// <summary>
    /// An ATM point on the FXOption volatility surface, determined by expiry and ATM vol.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsageAttribute(typeof(FXVolatilityPrices), typeof(FXVolatilityRiskReversalQuote), PointDescriptorType.FXVolatilityRiskReversalPoint)]
    [DisplayName("FX Volatility Risk Reversal Quote")]
    public class FXVolatilityRiskReversalQuote : FXVolatilityWingsQuote
    {
        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public FXVolatilityRiskReversalQuote(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent,
                                    BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            var quoteParameters = new FXVolatilityRiskReversalPoint();
            quoteParameters.TrySetValue(DescriptorAsString(), errors);

            Expiry     = quoteParameters.Expiry;
            Quote_Type = quoteParameters.QuoteType;
            Delta      = quoteParameters.Delta;
        }

        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        public FXVolatilityRiskReversalQuote()
        {
        }
    }

    /// <summary>
    /// An ATM point on the FXOption volatility surface, determined by expiry and ATM vol.
    /// </summary>
    [Serializable]
    [BenchmarkDealSurfacePointUsageAttribute(typeof(FXVolatilityPrices), typeof(FXVolatilityButterflyQuote), PointDescriptorType.FXVolatilityButterflyPoint)]
    [DisplayName("FX Volatility Butterfly Quote")]
    public class FXVolatilityButterflyQuote : FXVolatilityWingsQuote
    {
        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        /// <param name="pointDescriptor">Description of this point.</param>
        /// <param name="parent">The parent curve of this point.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur during the point resolution process.</param>
        public FXVolatilityButterflyQuote(IPointDescriptor pointDescriptor, BenchmarkDealSurface parent,
                                    BenchmarkSurfacePointErrors errors)
            : base(pointDescriptor, parent, errors)
        {
            var quoteParameters = new FXVolatilityButterflyPoint();
            quoteParameters.TrySetValue(DescriptorAsString(), errors);

            Expiry     = quoteParameters.Expiry;
            Quote_Type = quoteParameters.QuoteType;
            Delta      = quoteParameters.Delta;
        }

        /// <summary>
        /// Constructs a new instance of <see cref="FXVolatilityQuote"/>.
        /// </summary>
        public FXVolatilityButterflyQuote()
        {
        }
    }

    /// <summary>
    /// MDO Bootstrapper implementation for FX volatility surface.
    /// </summary>
    [Serializable]
    [DisplayName("FXVolatility VannaVolga Bootstrapper")]
    public class FXVolatilityVannaVolgaBootstrapper : BenchmarkDealSurfaceBootstrapper, IBootstrapperParameters
    {
        /// <summary>
        /// Type name for FX volatility risk data.
        /// </summary>
        public const string FXSpreadVolatilityPriceFactorTypeName = "FX Volatility";

        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        public FXVolatilityVannaVolgaBootstrapper()
        {
            Lower_Bracket = CalcUtils.TINY;
            Upper_Bracket = 100.0;
            Tolerance = 1e-08;
        }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Lower_Bracket { get; set; }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Upper_Bracket { get; set; }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerance applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero.
        /// </summary>
        public double Tolerance { get; set; }

        /// <summary>
        /// Market Price sources for this bootstrapper.
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(FXVolatilityPrices); }
        }

        /// <summary>
        /// Price factor targets for this bootstrapper.
        /// </summary>
        public override Type PriceFactorType
        {
            get { return typeof(FXVol); }
        }

        /// <summary>
        /// Calculate the given market data, which we expect to be of a type derived from <see cref="BenchmarkDealCurve"/>, to produce
        /// a derived price factor.  This base class implementation ensures that a valuation list is built from the deals underlying
        /// the points that the <see cref="BenchmarkDealCurve"/> comprises.
        /// </summary>
        /// <param name="marketPrice">The market data that is to be bootstrapped, which we expect to be of a type derived from <see cref="BenchmarkDealCurve"/>.</param>
        /// <param name="priceFactors">A <see cref="PriceFactorList"/> containing price factors that the bootstrapper has reported as dependencies.</param>
        /// <param name="bootstrappingData">An <see cref="ICalibrationData"/> instance containing any additional info required by the bootstrapper.</param>
        /// <param name="log">May be null. If not, an output stream to write any intermediate data to.</param>
        /// <param name="errors">An error log with which to record any errors that may occur during the bootstrapping process.</param>
        /// <param name="targetPriceFactor">The <see cref="PriceFactor"/> that the bootstrapper calculates.</param>
        /// <returns>True if the bootstrapping process completed without error, false otherwise.</returns>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            if (!base.Calculate(targetPriceFactor, marketPrice, priceFactors, bootstrappingData, log, errors))
                return false;

            var fxVolatilityPrices = marketPrice as FXVolatilityPrices;

            if (fxVolatilityPrices == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market prices: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            try
            {
                // solve for FX volatility 
                var fxOptionVolatilityProblem = new FXVolatilityVannaVolgaProblem();
            
                var builtPriceFactors = fxOptionVolatilityProblem.CalculateUnknowns(fxVolatilityPrices,
                                                                                    bootstrappingData,
                                                                                    new BrentRootFinder(),
                                                                                    priceFactors, errors);

                if (builtPriceFactors == null || builtPriceFactors.Count == 0)
                    return false;

                PriceFactor priceFactor = builtPriceFactors.First();
                if (priceFactor == null)
                    return false;

                priceFactor.CopyTo(targetPriceFactor);
                return true;
            }
            catch (Exception e)
            {
                errors.Add(e);
            }

            errors.Add(ErrorLevel.Error, "Failed to calculate FX volatility surface for " + fxVolatilityPrices.ID.ID);
            return false;
        }

        /// <summary>
        /// Register the price factor dependencies of the valuation models assigned to the deals underlying the points of
        /// the <see cref="BenchmarkDealSurface"/> that is to be bootstrapped.
        /// </summary>
        /// <param name="marketPrice">The <see cref="BenchmarkDealSurface"/> that is to be bootstrapped.</param>
        /// <param name="priceFactorList">The <see cref="PriceFactorList"/> with which to register the dependencies.</param>
        /// <param name="bootstrappingData">The <see cref="ICalibrationData"/> instance that may be used during bootstrapping.</param>
        public override void RegisterDependent(FactorID targetID, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            base.RegisterDependent(targetID, marketPrice, priceFactorList, bootstrappingData);
            
            try
            {
                var fxVolatilityPrices = marketPrice as FXVolatilityPrices;
                if (fxVolatilityPrices == null)
                    throw new InvalidCastException("Cannot cast market price to FXVolatilityPrices");

                priceFactorList.RegisterInterface<IFxRate>(fxVolatilityPrices.Foreign_Currency);
                priceFactorList.RegisterInterface<IFxRate>(fxVolatilityPrices.Domestic_Currency);
            }
            catch (Exception e)
            {
                fErrors.Add(e);
            }
        }
    }
}
