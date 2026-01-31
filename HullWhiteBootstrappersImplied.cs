using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// First types of calibration instruments.
    /// </summary>
    public enum CalibrationInstrumentType1
    {
        Cap, Caplet, Swaption
    }

    /// <summary>
    /// Second types of calibration instruments.
    /// </summary>
    public enum CalibrationInstrumentType2
    {
        Caplet, Swaption
    }

    /// <summary>
    /// Static class providing methods to handle quanto adjustment for the Implied Hull White 1-Factor calibration.
    /// </summary>
    [Serializable]
    public static class HullWhiteImpliedVolatilityQuantoAdjuster
    {
        /// <summary>
        /// Provides quanto adjustment on calibrated values.
        /// </summary>
        /// <remarks>
        /// Required to calculate quanto parameters when the interest rate currency is different to the base currency.
        /// </remarks>
        public static void PerformQuantoCorrectionIfNecessary(PriceFactorList priceFactorList, InterestRate interestRateToEvolve, IHullWhiteModelParameters hullWhiteParameters)
        {
            var quantoCorrectionHelper = new QuantoCorrectionHelper(interestRateToEvolve.GetCurrency(), priceFactorList.BaseCcyCode);
            if (quantoCorrectionHelper.IsCorrectionNecessary)
            {
                IFXVol fxVol;
                CorrelationHelper correlationHelper;
                GetFactorsForQuantoCorrection(priceFactorList, quantoCorrectionHelper.Currency, quantoCorrectionHelper.BaseCurrency, out fxVol, out correlationHelper);
                PerformQuantoCorrection(fxVol, correlationHelper, hullWhiteParameters);
            }
        }

        /// <summary>
        /// Registers any pricefactors necessary for Quanto correction (if needed).
        /// </summary>
        public static void RegisterQuantoDependenciesIfNecessary(PriceFactorList priceFactorList, IInterestRate interestRateToEvolve)
        {
            var quantoCorrectionHelper = new QuantoCorrectionHelper(interestRateToEvolve.GetCurrency(), priceFactorList.BaseCcyCode);
            if (quantoCorrectionHelper.IsCorrectionNecessary)
            {
                RegisterFactorsForQuantoCorrection(priceFactorList, quantoCorrectionHelper.Currency, quantoCorrectionHelper.BaseCurrency);
            }
        }

        /// <summary>
        /// Registers the pricefators necessary for a quanto correction.
        /// </summary>
        private static void RegisterFactorsForQuantoCorrection(PriceFactorList priceFactorList, string currency, string baseCurrency)
        {
            FXVolHelper.Register(priceFactorList, currency, baseCurrency);
            CorrelationHelper.Register(priceFactorList, typeof(IInterestRate), currency, null, typeof(IFxRate), currency, baseCurrency);
        }

        /// <summary>
        /// Gets the pricefactors necessary for a quanto correction (if needed).
        /// </summary>
        private static void GetFactorsForQuantoCorrection(PriceFactorList priceFactorList, string currency, string baseCurrency, out IFXVol fxVol, out CorrelationHelper correlationHelper)
        {
            fxVol = FXVolHelper.Get(priceFactorList, currency, baseCurrency).fFXVol;
            correlationHelper = CorrelationHelper.Get(priceFactorList, typeof(IInterestRate), currency, null, typeof(IFxRate), currency, baseCurrency);
        }

        /// <summary>
        /// Performs the quanto correction.
        /// </summary>
        private static void PerformQuantoCorrection(IFXVol fxVol, CorrelationHelper correlationHelper, IHullWhiteModelParameters hullWhiteParameters)
        {
            var atmVol = new RateCurve();
            GBMAssetPriceTSCalibrationHelper.GetATMVolCurve(fxVol, atmVol);
            hullWhiteParameters.SetQuantoProperties(atmVol, CurveType.Integrated, correlationHelper);
        }

        /// <summary>
        /// Helper struct for performing a quanto correction.
        /// </summary>
        private struct QuantoCorrectionHelper
        {
            private readonly bool fIsCorrectionNecessary;
            private readonly string fCurrency;
            private readonly string fBaseCurrency;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            public QuantoCorrectionHelper(string currency, string baseCurrency)
            {
                fIsCorrectionNecessary = currency != baseCurrency;
                fCurrency = currency;
                fBaseCurrency = baseCurrency;
            }

            /// <summary>
            /// Flag indicating whether a quanto correction is necessary.
            /// </summary>
            public bool IsCorrectionNecessary
            {
                get
                {
                    return fIsCorrectionNecessary;
                }
            }

            /// <summary>
            /// Currency as a string.
            /// </summary>
            public string Currency
            {
                get
                {
                    return fCurrency;
                }
            }

            /// <summary>
            /// Base currency as a string.
            /// </summary>
            public string BaseCurrency
            {
                get
                {
                    return fBaseCurrency;
                }
            }
        }
    }

    /// <summary>
    /// Collection of helper methods for classes that perform Hull-White implied volatility calibration.
    /// </summary>
    public static class HullWhiteImpliedVolatilityCalibrationHelper
    {
        /// <summary>
        /// Ensures that the pricefactor that is being evolved is suitable for this bootstrapper.
        /// </summary>
        public static bool IsPriceFactorValidInterestRate(string calibratorName, string calibrationTarget, IPriceFactor priceFactorToEvolve, ErrorList errorList, out InterestRate interestRate)
        {
            if (priceFactorToEvolve.GetType() != typeof(InterestRate) || priceFactorToEvolve.GetID().Count > 1)
            {
                errorList.Add(ErrorLevel.Error, string.Format("{0} cannot be used to calculate {1} for {2}. Only non-spread interest rates are supported.",
                                                              calibratorName, calibrationTarget, priceFactorToEvolve));
                interestRate = null;
                return false;
            }
            else
            {
                interestRate = (InterestRate)priceFactorToEvolve;
                return true;
            }
        }
    }

    /// <summary>
    /// Base for instrument definitions.
    /// </summary>
    [Serializable]
    public abstract class CalibrationInstrumentDefinitionBase : IStringConverter
    {
        protected CalibrationInstrumentType1 fInstrumentType = CalibrationInstrumentType1.Swaption;
        private Period fFixedFrequency;
        private Period fFloatingFrequency;
        private double fMarketVolatility = 0.0;
        private double fWeight = 1.0;
        private int fIndexOffset;

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinitionBase"/> class.
        /// </summary>
        protected CalibrationInstrumentDefinitionBase()
        {
            Market_Volatility_Type = ProbabilityDistribution.Lognormal;
            Holiday_Calendar = string.Empty;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinitionBase"/> class.
        /// </summary>
        protected CalibrationInstrumentDefinitionBase(CalibrationInstrumentType1 instrumentType, Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, double weight, Percentage marketVolatility, ProbabilityDistribution volType, DayCount dayCount, int indexOffset, string holidayCalendar)
        {
            Initialise(instrumentType, start, tenor, fixedFrequency, floatingFrequency, weight, marketVolatility, volType, dayCount, indexOffset, holidayCalendar);
        }

        /// <summary>
        /// Time to start of instrument.
        /// </summary>
        public Period Start { get; set; }

        /// <summary>
        /// Length of instrument.
        /// </summary>
        public Period Tenor { get; set; }

        /// <summary>
        /// Frequency of fixed cashflows in instrument.
        /// </summary>
        public Period Fixed_Frequency
        {
            get
            {
                return fFixedFrequency;
            }

            set
            {
                if (value < 0.0)
                {
                    throw new AnalyticsException("Fixed frequency must not be negative.");
                }

                fFixedFrequency = value;
            }
        }

        /// <summary>
        /// Frequency of fixed cashflows in instrument.
        /// </summary>
        public Period Floating_Frequency
        {
            get
            {
                return fFloatingFrequency;
            }

            set
            {
                if (0.0 < value)
                    fFloatingFrequency = value;
                else
                    throw new AnalyticsException(string.Format("Invalid {0}: floating frequency must be strictly greater than zero.", fInstrumentType));
            }
        }

        /// <summary>
        /// The day count convention for the cap or the fixed leg of the swaption. (The day count of the swaption floating leg has no influence on valuation.)
        /// </summary>
        public DayCount Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// The rate reset offset.
        /// </summary>
        public int Index_Offset
        {
            get
            {
                return fIndexOffset;
            }

            set
            {
                if (value < 6 && value >= 0)
                    fIndexOffset = value;
                else
                    throw new AnalyticsException("Index offset for calibration instruments cannot be negative or more than 5 days.");
            }
        }

        /// <summary>
        /// The holiday calendar.
        /// </summary>
        public string Holiday_Calendar
        {
            get;
            set;
        }

        /// <summary>
        /// Weighting factor used in calibration calculations.
        /// </summary>
        /// <remarks>
        /// By convention zero weight instruments will be ignored.
        /// </remarks>
        public double Weight
        {
            get
            {
                return fWeight;
            }

            set
            {
                if (CalcUtils.TINY <= value)
                    fWeight = value;
                else if (0.0 <= value && value < CalcUtils.TINY)
                    fWeight = 0.0;
                else
                    throw new AnalyticsException(string.Format("Calibration instrument Weight value {0} must be non-negative.", value));
            }
        }

        /// <summary>
        /// Specified market value. If zero, then the market volatility will be implied from appropriate volatility price factors.
        /// </summary>
        public Percentage Market_Volatility
        {
            get
            {
                return fMarketVolatility;
            }

            set
            {
                if (value >= CalcUtils.MinVolatility)
                    fMarketVolatility = value;
                else if (value >= 0.0)
                    fMarketVolatility = 0.0;
                else
                    throw new AnalyticsException(string.Format("Calibration instrument Market Volatility value {0} must be non-negative.", value));
            }
        }

        /// <summary>
        /// The distribution type in which Market_Volatility is quoted.
        /// </summary>
        public ProbabilityDistribution Market_Volatility_Type { get; set; }

        /// <summary>
        /// Initialise the fields and properties of this class.
        /// </summary>
        public void Initialise(CalibrationInstrumentType1 instrumentType, Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, double weight, Percentage marketVolatility, ProbabilityDistribution volType, DayCount dayCount, int indexOffset, string holidayCalendar)
        {
            fInstrumentType = instrumentType;
            Start = start;
            Tenor = tenor;
            Fixed_Frequency = fixedFrequency;
            Floating_Frequency = floatingFrequency;
            Weight = weight;
            Market_Volatility = marketVolatility;
            Market_Volatility_Type = volType;
            Day_Count = dayCount;
            Index_Offset = indexOffset;
            Holiday_Calendar = holidayCalendar;
        }

        /// <summary>
        /// Gets the type of the instrument.
        /// </summary>
        public CalibrationInstrumentType1 GetInstrumentType()
        {
            return fInstrumentType;
        }

        /// <summary>
        /// Validate instrument properties.
        /// </summary>
        public void Validate(ErrorList errorList)
        {
            DoValidate(errorList);
        }

        /// <summary>
        /// Registers the pricefactors required to value the instrument.
        /// </summary>
        public void RegisterDependent(PriceFactorList priceFactorList, string currency, string capVolatility, string swaptionVolatility)
        {
            // No dependencies if the user has set an explicit market volatility.
            if (Market_Volatility > 0.0)
                return;

            if (fInstrumentType == CalibrationInstrumentType1.Cap || fInstrumentType == CalibrationInstrumentType1.Caplet)
            {
                // Register the dependency for caps and caplets.
                InterestVolBase.Register<IInterestRateVol>(priceFactorList, capVolatility, currency);
            }
            else if (fInstrumentType == CalibrationInstrumentType1.Swaption)
            {
                // Register the dependency for swaptions.
                InterestVolBase.Register<IInterestYieldVol>(priceFactorList, swaptionVolatility, currency);
            }
        }

        /// <inheritdoc />
        public void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        /// <summary>
        /// Clone the instance.
        /// </summary>
        public abstract CalibrationInstrumentDefinitionBase Clone();

        /// <summary>
        /// Creates a new instance of CalibrationInstrumentBase.
        /// </summary>
        public abstract CalibrationInstrumentBase CreateInstrument(VectorScopedCache.Scope cache);

        /// <summary>
        /// Copy the properties on this instance to the supplied instance.
        /// </summary>
        protected virtual void CopyTo(CalibrationInstrumentDefinitionBase target)
        {
            Ensure.ArgumentNotNull(target, "target");

            target.Start = Start;
            target.Tenor = Tenor;
            target.Fixed_Frequency = Fixed_Frequency;
            target.Floating_Frequency = Floating_Frequency;
            target.Weight = Weight;
            target.Market_Volatility = Market_Volatility;
            target.Market_Volatility_Type = Market_Volatility_Type;
            target.Day_Count = Day_Count;
            target.Index_Offset = Index_Offset;
            target.Holiday_Calendar = Holiday_Calendar;
        }

        /// <summary>
        /// Validate instrument properties.
        /// </summary>
        protected virtual void DoValidate(ErrorList errorList)
        {
            if (Tenor < Fixed_Frequency)
            {
                errorList.Add(ErrorLevel.Error, string.Format("Invalid {0}: tenor must be greater than or equal to fixed frequency.", fInstrumentType));
            }

            if (Tenor < Floating_Frequency)
            {
                errorList.Add(ErrorLevel.Error, string.Format("Invalid {0}: tenor must be greater than or equal to floating frequency.", fInstrumentType));
            }

            if (fInstrumentType != CalibrationInstrumentType1.Cap && Start <= 0.0)
            {
                errorList.Add(ErrorLevel.Error, string.Format("Invalid {0}: start must be strictly greater than zero.", fInstrumentType));
            }
        }
    }

    /// <summary>
    /// Instrument definition for Cap, Caplet and Swaption instruments.
    /// </summary>
    [Serializable]
    public class CalibrationInstrumentDefinition1 : CalibrationInstrumentDefinitionBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition1"/> class.
        /// </summary>
        public CalibrationInstrumentDefinition1()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition1"/> class.
        /// </summary>
        /// <remarks> Used in A360 by AnalyticCalibrationMethod class.</remarks>
        public CalibrationInstrumentDefinition1(CalibrationInstrumentDefinition1 source)
            : base(source.Instrument_Type, source.Start, source.Tenor, source.Fixed_Frequency, source.Floating_Frequency, source.Weight, source.Market_Volatility, source.Market_Volatility_Type, source.Day_Count, source.Index_Offset, source.Holiday_Calendar)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition1"/> class.
        /// </summary>
        /// <remarks> Used in A360 by AnalyticCalibrationMethod class.</remarks>
        public CalibrationInstrumentDefinition1(CalibrationInstrumentType1 instrumentType, Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, double weight, Percentage marketVolatility)
            : base(instrumentType, start, tenor, fixedFrequency, floatingFrequency, weight, marketVolatility, ProbabilityDistribution.Lognormal, DayCount.ACT_365, 0, string.Empty)
        {
        }

        /// <summary>
        /// Instrument type.
        /// </summary>
        public CalibrationInstrumentType1 Instrument_Type
        {
            get
            {
                return fInstrumentType;
            }
            set
            {
                fInstrumentType = value;
            }
        }

        /// <inheritdoc />
        public override CalibrationInstrumentDefinitionBase Clone()
        {
            return new CalibrationInstrumentDefinition1(this);
        }

        /// <inheritdoc />
        public override CalibrationInstrumentBase CreateInstrument(VectorScopedCache.Scope cache)
        {
            var volatility = cache.Get(Market_Volatility);

            switch (Instrument_Type)
            {
                case CalibrationInstrumentType1.Caplet:
                    return new CalibrationCaplet(Start, Tenor, 0.0, Floating_Frequency, volatility, Market_Volatility_Type, Weight, Day_Count, Index_Offset, Holiday_Calendar, cache);
                case CalibrationInstrumentType1.Cap:
                    return new CalibrationCap(Start, Tenor, 0.0, Floating_Frequency, volatility, Market_Volatility_Type, Weight, Day_Count, Index_Offset, Holiday_Calendar, cache);
                case CalibrationInstrumentType1.Swaption:
                    return new CalibrationSwaption(Start, Tenor, Fixed_Frequency, Floating_Frequency, volatility, Market_Volatility_Type, Day_Count, Index_Offset, Holiday_Calendar, cache, Weight);
                default:
                    throw new NotImplementedException();
            }
        }

        /// <inheritdoc />
        protected override void CopyTo(CalibrationInstrumentDefinitionBase target)
        {
            Ensure.ArgumentNotNull(target, "target");

            base.CopyTo(target);

            Debug.Assert(target as CalibrationInstrumentDefinition1 != null);
            var obj = (CalibrationInstrumentDefinition1)target;
            obj.Instrument_Type = Instrument_Type;
        }
    }

    /// <summary>
    /// Instrument definition for Caplet and Swaption instruments.
    /// </summary>
    [Serializable]
    public class CalibrationInstrumentDefinition2 : CalibrationInstrumentDefinitionBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition2"/> class.
        /// </summary>
        public CalibrationInstrumentDefinition2()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition2"/> class.
        /// </summary>
        public CalibrationInstrumentDefinition2(CalibrationInstrumentDefinition2 source)
            : this(source.Instrument_Type, source.Start, source.Tenor, source.Fixed_Frequency, source.Floating_Frequency, source.Weight, source.Market_Volatility, source.Market_Volatility_Type, source.Day_Count, source.Index_Offset, source.Holiday_Calendar)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CalibrationInstrumentDefinition2"/> class.
        /// </summary>
        public CalibrationInstrumentDefinition2(CalibrationInstrumentType2 instrumentType, Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, double weight, Percentage marketVolatility, ProbabilityDistribution volType, DayCount dayCount, int indexOffset, string holidayCalendar)
            : base(instrumentType == CalibrationInstrumentType2.Caplet ? CalibrationInstrumentType1.Caplet : CalibrationInstrumentType1.Swaption, start, tenor, fixedFrequency, floatingFrequency, weight, marketVolatility, volType, dayCount, indexOffset, holidayCalendar)
        {
        }

        /// <summary>
        /// Instrument type.
        /// </summary>
        public CalibrationInstrumentType2 Instrument_Type
        {
            get
            {
                return fInstrumentType == CalibrationInstrumentType1.Caplet ? CalibrationInstrumentType2.Caplet : CalibrationInstrumentType2.Swaption;
            }
            set
            {
                fInstrumentType = value == CalibrationInstrumentType2.Caplet ? CalibrationInstrumentType1.Caplet : CalibrationInstrumentType1.Swaption;
            }
        }

        /// <inheritdoc />
        public override CalibrationInstrumentDefinitionBase Clone()
        {
            return new CalibrationInstrumentDefinition2(this);
        }

        /// <inheritdoc />
        public override CalibrationInstrumentBase CreateInstrument(VectorScopedCache.Scope cache)
        {
            var volatility = cache.Get(Market_Volatility);
            if (Instrument_Type == CalibrationInstrumentType2.Caplet)
                return new CalibrationCaplet(Start, Tenor, 0.0, Floating_Frequency, volatility, Market_Volatility_Type, Weight, Day_Count, 
                    Index_Offset, Holiday_Calendar, cache);

            return new CalibrationSwaption(Start, Tenor, Fixed_Frequency, Floating_Frequency, volatility, Market_Volatility_Type, Day_Count, 
                Index_Offset, Holiday_Calendar, cache, Weight);
        }

        /// <inheritdoc />
        protected override void CopyTo(CalibrationInstrumentDefinitionBase target)
        {
            Ensure.ArgumentNotNull(target, "target");

            base.CopyTo(target);

            Debug.Assert(target as CalibrationInstrumentDefinition2 != null);
            var obj = (CalibrationInstrumentDefinition2)target;
            obj.Instrument_Type = Instrument_Type;
        }
    }

    /// <summary>
    /// Instrument definition for Swaption instruments only. Used in the HW 2F model which is calibrated only to swaptions.
    /// </summary>
    [Serializable]
    public class CalibrationSwaptionInstrumentDefinition : CalibrationInstrumentDefinitionBase
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public CalibrationSwaptionInstrumentDefinition()
        {
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public CalibrationSwaptionInstrumentDefinition(CalibrationSwaptionInstrumentDefinition source)
            : base(CalibrationInstrumentType1.Swaption, source.Start, source.Tenor, source.Fixed_Frequency, source.Floating_Frequency, source.Weight, source.Market_Volatility, source.Market_Volatility_Type, source.Day_Count, source.Index_Offset, source.Holiday_Calendar)
        {
        }

        /// <inheritdoc />
        public override CalibrationInstrumentDefinitionBase Clone()
        {
            return new CalibrationSwaptionInstrumentDefinition(this);
        }
        
        /// <inheritdoc />
        public override CalibrationInstrumentBase CreateInstrument(VectorScopedCache.Scope cache)
        {
            var volatility = cache.Get(Market_Volatility);
            return new CalibrationSwaptionG2PlusPlus(Start, Tenor, Fixed_Frequency, Floating_Frequency, volatility, Market_Volatility_Type, Weight, true, cache);
        }
    }

    /// <summary>
    /// Downhill Simplex optimizer parameters.
    /// </summary>
    [Serializable]
    public class DownhillSimplexParameters : NestedPresentableObject
    {
        private int fDownhillSimplexMaxIterations;
        private double fDownhillSimplexTolerance;
        private double fDownhillSimplexScale;

        /// <summary>
        /// Initialise downhill simplex parameters.
        /// </summary>
        public DownhillSimplexParameters()
        {
            fDownhillSimplexMaxIterations   = 10000;
            fDownhillSimplexTolerance       = CalcUtils.SQRT_DOUBLE_PREC;
            fDownhillSimplexScale           = 0.01;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public DownhillSimplexParameters(DownhillSimplexParameters other)
        {
            fDownhillSimplexMaxIterations   = other.fDownhillSimplexMaxIterations;
            fDownhillSimplexTolerance       = other.fDownhillSimplexTolerance;
            fDownhillSimplexScale           = other.fDownhillSimplexScale;
        }

        /// <summary>
        /// Stopping condition for optimiser.
        /// </summary>
        /// <remarks> Optimization stops once the relative improvement in the objective value is less than this.</remarks>
        public double Downhill_Simplex_Tolerance
        {
            get
            {
                return fDownhillSimplexTolerance;
            }
            set
            {
                if (0.0 < value)
                    fDownhillSimplexTolerance = value;
                else
                    throw new AnalyticsException("Downhill_Simplex_Tolerance must be strictly positive.");
            }
        }

        /// <summary>
        /// Maximum number of iterations for optimiser.
        /// </summary>
        public int Downhill_Simplex_Max_Iterations
        {
            get
            {
                return fDownhillSimplexMaxIterations;
            }
            set
            {
                if (0 < value)
                    fDownhillSimplexMaxIterations = value;
                else
                    throw new AnalyticsException("Downhill_Simplex_Max_Iterations must be strictly positive.");
            }
        }

        /// <summary>
        /// Initial simplex.
        /// </summary>
        public double Downhill_Simplex_Scale
        {
            get
            {
                return fDownhillSimplexScale;
            }
            set
            {
                if (0.0 < value)
                    fDownhillSimplexScale = value;
                else
                    throw new AnalyticsException("Downhill_Simplex_Scale must be strictly positive.");
            }
        }
    }

    /// <summary>
    /// Downhill Simplex and simulated annealing parameters.
    /// </summary>
    [Serializable]
    public class DownhillSimplexSimulatedAnnealingParameters : DownhillSimplexParameters
    {
        private int fNumberOfIntegrationPoints;
        private int fSimulatedAnnealingIterations;
        private double fSimulatedAnnealingCoolingRate;

        /// <summary>
        /// Initializes a new instance of the <see cref="DownhillSimplexSimulatedAnnealingParameters"/> class.
        /// </summary>
        public DownhillSimplexSimulatedAnnealingParameters()
        {
            Use_Simulated_Annealing_Initial_Estimate    = YesNo.No;
            Simulated_Annealing_Delta                   = 0.01;
            Number_Of_Integration_Points                = 20;
            Simulated_Annealing_Iterations              = 10000;
            Simulated_Annealing_Cooling_Rate            = 0.995;
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        public DownhillSimplexSimulatedAnnealingParameters(DownhillSimplexSimulatedAnnealingParameters other)
        {
            Use_Simulated_Annealing_Initial_Estimate    = other.Use_Simulated_Annealing_Initial_Estimate;
            Simulated_Annealing_Delta                   = other.Simulated_Annealing_Delta;
            Number_Of_Integration_Points                = other.Number_Of_Integration_Points;
            Simulated_Annealing_Iterations              = other.Simulated_Annealing_Iterations;
            Simulated_Annealing_Cooling_Rate            = other.Simulated_Annealing_Cooling_Rate;
        }

        /// <summary>
        /// Number of integration points.
        /// </summary>
        public int Number_Of_Integration_Points
        {
            get
            {
                return fNumberOfIntegrationPoints;
            }
            set
            {
                if (0 < value)
                    fNumberOfIntegrationPoints = value;
                else
                    throw new AnalyticsException("Number_Of_Integration_Points must be strictly positive.");
            }
        }

        /// <summary>
        /// Use SA to generate a first rough estimate.
        /// </summary>
        public YesNo Use_Simulated_Annealing_Initial_Estimate { get; set; }

        /// <summary>
        /// Parameter for simulated annealing.
        /// </summary>
        public double Simulated_Annealing_Delta { get; set; }

        /// <summary>
        /// Number of iterations in simulated annealing.
        /// </summary>
        public int Simulated_Annealing_Iterations
        {
            get
            {
                return fSimulatedAnnealingIterations;
            }
            set
            {
                if (0 < value)
                    fSimulatedAnnealingIterations = value;
                else
                    throw new AnalyticsException("Simulated_Annealing_Iterations must be strictly positive.");
            }
        }

        /// <summary>
        /// SA Cooling Rate.
        /// </summary>
        public double Simulated_Annealing_Cooling_Rate
        {
            get
            {
                return fSimulatedAnnealingCoolingRate;
            }
            set
            {
                if (0.0 < value && value < 1.0)
                    fSimulatedAnnealingCoolingRate = value;
                else
                    throw new AnalyticsException("Simulated_Annealing_Cooling_Rate must be in ]0;1[.");
            }
        }
    }

    /// <summary>
    /// Bootstrapping parameters for the Hull White 1 Factor model.
    /// </summary>
    /// <typeparam name="TOptimizationParameters">The type of optimization parameters.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedBootstrappingParameters<TOptimizationParameters>
         where TOptimizationParameters : DownhillSimplexParameters, new()
    {
        /// <summary>
        /// Initialize a new instance of the class.
        /// </summary>
        protected HullWhiteImpliedBootstrappingParameters()
        {
            Use_Last_Parameters_As_Initial_Guesses = YesNo.Yes;
            Optimization_Parameters = new TOptimizationParameters();
        }

        /// <summary>
        /// Optimization parameters.
        /// </summary>
        public TOptimizationParameters Optimization_Parameters { get; set; }

        /// <summary>
        /// If Yes, the model parameters (if any) will be used as starting point in the optimization program.
        /// </summary>
        public YesNo Use_Last_Parameters_As_Initial_Guesses { get;  set; }
    }

    /// <summary>
    /// Bootstrapping parameters for the Hull White 1 Factor model.
    /// </summary>
    [Serializable]
    public class HullWhite1FactorImpliedBootstrappingParameters : HullWhiteImpliedBootstrappingParameters<DownhillSimplexParameters>
    {
        private DoubleNull fInitialEstimateSigma;

        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite1FactorImpliedBootstrappingParameters"/> class.
        /// </summary>
        public HullWhite1FactorImpliedBootstrappingParameters()
        {
            Initial_Estimate_Alpha = 0.6;
            Alpha_Is_Constant = YesNo.No;
        }

        /// <summary>
        /// Short rate mean reversion speed.
        /// This is either the constant value used when Alpha_Is_Constant == true or the initial guess value when Alpha_Is_Constant == false.
        /// </summary>
        public double Initial_Estimate_Alpha { get; set; }

        /// <summary>
        /// Scalar volatility.
        /// </summary>
        public DoubleNull Initial_Estimate_Sigma
        {
            get
            {
                return fInitialEstimateSigma;
            }
            set
            {
                if (value.Exists && value.Value <= 0.0)
                {
                    throw new AnalyticsException("Initial_Estimate_Sigma must be strictly positive.");
                }
                else
                {
                    fInitialEstimateSigma = value;
                }
            }
        }

        /// <summary>
        /// Hold Alpha constant during calibration.
        /// </summary>
        public YesNo Alpha_Is_Constant { get; set; }
    }

    /// <summary>
    /// Bootstrapping parameters for the Hull White 2 Factor model.
    /// </summary>
    [Serializable]
    public class HullWhite2FactorImpliedBootstrappingParameters : HullWhiteImpliedBootstrappingParameters<DownhillSimplexSimulatedAnnealingParameters>
    {
        private double fInitialEstimateSigma1 = 0.02;
        private double fInitialEstimateSigma2 = 0.01;
        private double fInitialEstimateCorrelation;

        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite2FactorImpliedBootstrappingParameters"/> class.
        /// </summary>
        public HullWhite2FactorImpliedBootstrappingParameters()
        {
            Initial_Estimate_Alpha_1 = 0.6;
            Initial_Estimate_Alpha_2 = 0.05;
        }

        /// <summary>
        /// Short rate mean reversion speed for Factor 1.
        /// </summary>
        public double Initial_Estimate_Alpha_1 { get; set; }

        /// <summary>
        /// Scalar volatility for Factor 1.
        /// </summary>
        public double Initial_Estimate_Sigma_1
        {
            get
            {
                return fInitialEstimateSigma1;
            }
            set
            {
                if (value <= 0.0)
                {
                    throw new AnalyticsException("Initial_Estimate_Sigma_1 must be strictly positive.");
                }
                else
                {
                    fInitialEstimateSigma1 = value;
                }
            }
        }

        /// <summary>
        /// Short rate mean reversion speed for Factor 2.
        /// </summary>
        public double Initial_Estimate_Alpha_2 { get; set; }

        /// <summary>
        /// Scalar volatility for Factor 2.
        /// </summary>
        public double Initial_Estimate_Sigma_2
        {
            get
            {
                return fInitialEstimateSigma2;
            }
            set
            {
                if (value <= 0.0)
                {
                    throw new AnalyticsException("Initial_Estimate_Sigma_2 must be strictly positive.");
                }
                else
                {
                    fInitialEstimateSigma2 = value;
                }
            }
        }

        /// <summary>
        /// Correlation between the two OU processes.
        /// </summary>
        public double Initial_Estimate_Correlation
        {
            get
            {
                return fInitialEstimateCorrelation;
            }
            set
            {
                if (value < -1.0 || value > 1.0)
                {
                    throw new AnalyticsException("Initial_Estimate_Correlation must be in [-1;1].");
                }
                else
                {
                    fInitialEstimateCorrelation = value;
                }
            }
        }
    }

    /// <summary>
    /// Parameters used to construct a set of calibration instrument definitions.
    /// </summary>
    [Serializable]
    public abstract class InstrumentGenerationParametersBase : NestedPresentableObject
    {
        public static string fLastStartFirstStartMsg = "Last start must be greater than or equal to first start.";
        public static string fLastTenorFirstTenorMsg = "Last tenor must be greater than or equal to first tenor.";
        public static string fLastMaturityFirstMaturityMsg = "Last maturity must be greater than or equal to first maturity.";
        public static string fFirstTenorFixedFrequencyMsg = "First tenor must be greater than or equal to Fixed_Frequency.";
        public static string fFirstTenorFloatingFrequencyMsg = "First tenor must be greater than or equal to Floating_Frequency.";

        protected CalibrationInstrumentType1 fInstrumentType = CalibrationInstrumentType1.Swaption;
        protected bool fIsDefaultProperties = true;
        private Period fFixedFrequency;
        private Period fFloatingFrequency;
        private Period fFirstStart;
        private Period fLastStart;
        private Period fFirstTenor;
        private Period fLastTenor;
        private Period fFirstMaturity;
        private Period fLastMaturity;

        /// <summary>
        /// Set default parameters.
        /// </summary>
        protected InstrumentGenerationParametersBase()
        {
            fInstrumentType = CalibrationInstrumentType1.Swaption;
            Holiday_Calendar = string.Empty;
            SetDefaultProperties();
        }

        /// <summary>
        /// Fixed Cashflow frequency of instruments.
        /// </summary>
        public Period Fixed_Frequency
        {
            get
            {
                return fFixedFrequency;
            }
            set
            {
                if (value < 0.0)
                {
                    throw new AnalyticsException("Fixed frequency must not be negative.");
                }

                fIsDefaultProperties = false;
                fFixedFrequency      = value;
            }
        }

        /// <summary>
        /// Fixed Cashflow frequency of instruments.
        /// </summary>
        public Period Floating_Frequency
        {
            get
            {
                return fFloatingFrequency;
            }
            set
            {
                if (value <= 0.0)
                {
                    throw new AnalyticsException("Floating frequency must be strictly greater than zero.");
                }

                fIsDefaultProperties = false;
                fFloatingFrequency      = value;
            }
        }

        /// <summary>
        /// Lower bound on time to instrument start.
        /// </summary>
        public Period First_Start
        {
            get
            {
                return fFirstStart;
            }
            set
            {
                if (fInstrumentType != CalibrationInstrumentType1.Cap && First_Start <= 0.0)
                {
                    throw new AnalyticsException("First start must be strictly greater than zero.");
                }

                fIsDefaultProperties = false;
                fFirstStart          = value;
            }
        }

        /// <summary>
        /// Upper bound on time to instrument start.
        /// </summary>
        public Period Last_Start
        {
            get
            {
                return fLastStart;
            }
            set
            {
                fIsDefaultProperties = false;
                fLastStart = value;
            }
        }

        /// <summary>
        /// Lower bound on length of instrument.
        /// </summary>
        public Period First_Tenor
        {
            get
            {
                return fFirstTenor;
            }
            set
            {
                fIsDefaultProperties = false;
                fFirstTenor = value;
            }
        }

        /// <summary>
        /// Upper bound on length of instrument.
        /// </summary>
        public Period Last_Tenor
        {
            get
            {
                return fLastTenor;
            }
            set
            {
                fIsDefaultProperties = false;
                fLastTenor = value;
            }
        }

        /// <summary>
        /// Lower bound on time to instrument maturity.
        /// </summary>
        public Period First_Maturity
        {
            get
            {
                return fFirstMaturity;
            }
            set
            {
                fIsDefaultProperties = false;
                fFirstMaturity = value;
            }
        }

        /// <summary>
        /// Upper bound on time to instrument maturity.
        /// </summary>
        public Period Last_Maturity
        {
            get
            {
                return fLastMaturity;
            }
            set
            {
                fIsDefaultProperties = false;
                fLastMaturity = value;
            }
        }

        /// <summary>
        /// The day count convention for the cap or the fixed leg of the swaption. (The day count of the swaption floating leg has no influence on valuation.)
        /// </summary>
        public DayCount Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// The rate reset offset.
        /// </summary>
        public int Index_Offset
        {
            get;
            set;
        }

        /// <summary>
        /// The holiday calendar.
        /// </summary>
        public string Holiday_Calendar
        {
            get;
            set;
        }

        /// <summary>
        /// Gets the type of instrument.
        /// </summary>
        public CalibrationInstrumentType1 GetInstrumentType()
        {
            return fInstrumentType;
        }

        /// <summary>
        /// Validate the instrument generation parameters.
        /// </summary>
        public void Validate(ErrorList errorList)
        {
            if (Last_Start < First_Start)
            {
                errorList.Add(ErrorLevel.Error, fLastStartFirstStartMsg);
            }

            if (Last_Tenor < First_Tenor)
            {
                errorList.Add(ErrorLevel.Error, fLastTenorFirstTenorMsg);
            }

            if (Last_Maturity < First_Maturity)
            {
                errorList.Add(ErrorLevel.Error, fLastMaturityFirstMaturityMsg);
            }

            if (First_Tenor < Fixed_Frequency)
            {
                errorList.Add(ErrorLevel.Error, fFirstTenorFixedFrequencyMsg);
            }

            if (First_Tenor < Floating_Frequency)
            {
                errorList.Add(ErrorLevel.Error, fFirstTenorFloatingFrequencyMsg);
            }
        }

        /// <summary>
        /// Copy the properties on this instance to the supplied instance.
        /// </summary>
        public virtual void CopyTo(InstrumentGenerationParametersBase target)
        {
            Ensure.ArgumentNotNull(target, "target");

            target.Fixed_Frequency         = this.Fixed_Frequency;
            target.Floating_Frequency      = this.Floating_Frequency;
            target.First_Start             = this.First_Start;
            target.Last_Start              = this.Last_Start;
            target.First_Maturity          = this.First_Maturity;
            target.Last_Maturity           = this.Last_Maturity;
            target.First_Tenor             = this.First_Tenor;
            target.Last_Tenor              = this.Last_Tenor;

           target.Day_Count                = this.Day_Count;
           target.Index_Offset             = this.Index_Offset;
           target.Holiday_Calendar         = this.Holiday_Calendar;
        }

        /// <summary>
        /// Registers the pricefactors necessary to value the instruments.
        /// </summary>
        public void RegisterDependent(PriceFactorList priceFactorList, string currency, string capVolatility, string swaptionVolatility)
        {
            if (fInstrumentType == CalibrationInstrumentType1.Cap || fInstrumentType == CalibrationInstrumentType1.Caplet)
            {
                InterestVolBase.Register<IInterestRateVol>(priceFactorList, capVolatility, currency);
            }
            else if (fInstrumentType == CalibrationInstrumentType1.Swaption)
            {
                InterestVolBase.Register<IInterestYieldVol>(priceFactorList, swaptionVolatility, currency);
            }
        }

        /// <summary>
        /// Set default properties, depending on instrument type.
        /// </summary>
        protected void SetDefaultProperties()
        {
            fFloatingFrequency = new Period(0.5);

            if (fInstrumentType == CalibrationInstrumentType1.Cap)
            {
                fFixedFrequency = new Period(0.0);
                fFirstStart     = new Period(0.0);
                fLastStart      = new Period(0.0);
                fFirstTenor     = new Period(1.0);
                fLastTenor      = new Period(10.0);
                fFirstMaturity  = new Period(1.0);
                fLastMaturity   = new Period(10.0);
            }
            else if (fInstrumentType == CalibrationInstrumentType1.Caplet)
            {
                fFixedFrequency = new Period(0.0);
                fFirstStart     = new Period(0.5);
                fLastStart      = new Period(9.5);
                fFirstTenor     = new Period(0.5);
                fLastTenor      = new Period(0.5);
                fFirstMaturity  = new Period(1.0);
                fLastMaturity   = new Period(10.0);
            }
            else if (fInstrumentType == CalibrationInstrumentType1.Swaption)
            {
                fFixedFrequency = new Period(0.5);
                fFirstStart     = new Period(1.0);
                fLastStart      = new Period(9.0);
                fFirstTenor     = new Period(1.0);
                fLastTenor      = new Period(9.0);
                fFirstMaturity  = new Period(10.0);
                fLastMaturity   = new Period(10.0);
            }

            fIsDefaultProperties = true;
        }
    }

    /// <summary>
    /// Parameters used to construct a set of calibration instruments for the Hull White 1 Factor model.
    /// </summary>
    [Serializable]
    public class HullWhite1FactorInstrumentGenerationParameters : InstrumentGenerationParametersBase
    {
        /// <summary>
        /// Type of calibration instrument.
        /// </summary>
        public CalibrationInstrumentType1 Instrument_Type
        {
            get
            {
                return fInstrumentType;
            }
            set
            {
                SetInstrumentType(value);
            }
        }

        /// <summary>
        /// Copy the properties on this instance to the supplied instance.
        /// </summary>
        public override void CopyTo(InstrumentGenerationParametersBase target)
        {
            Ensure.ArgumentNotNull(target, "target");

            var other = (HullWhite1FactorInstrumentGenerationParameters)target;
            other.Instrument_Type = this.Instrument_Type;
            base.CopyTo(other);
        }

        /// <summary>
        /// Set the instrument type.
        /// Set default properties on change of instrument type.
        /// </summary>
        private void SetInstrumentType(CalibrationInstrumentType1 value)
        {
            if (value == fInstrumentType)
                return;

            fInstrumentType = value;

            // Set default properties on change of type
            if (fIsDefaultProperties)
                SetDefaultProperties();
        }
    }

    /// <summary>
    /// Parameters used to construct a set of calibration instruments for the Hull White 2 Factor model.
    /// </summary>
    [Serializable]
    public class HullWhite2FactorInstrumentGenerationParameters : InstrumentGenerationParametersBase
    {
    }

    /// <summary>
    /// Base class for Hull White market prices.
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of the calibration instrument definition.</typeparam>
    /// <typeparam name="TInstrumentGenerationParameters">The type of the instrument generation parameters.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters> : MarketPrice
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
        where TInstrumentGenerationParameters : InstrumentGenerationParametersBase, new()
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        protected HullWhiteImpliedVolatilityMarketPriceBase()
        {
            Generation_Parameters = new TInstrumentGenerationParameters();
            Instrument_Definitions = new DisplayableList<TCalibrationInstrumentDefinition>();
            Swaption_Volatility = string.Empty;
            Generate_Instruments = YesNo.Yes;
        }

        /// <summary>
        /// Instrument generation parameters.
        /// </summary>
        public TInstrumentGenerationParameters Generation_Parameters { get; set; }

        /// <summary>
        /// List of instrument definitions.
        /// </summary>
        public DisplayableList<TCalibrationInstrumentDefinition> Instrument_Definitions { get; set; }

        /// <summary>
        /// Set to Yes to generate instruments in addition to those defined in <see cref="Instrument_Definitions"/> Instruments.
        /// </summary>
        public YesNo Generate_Instruments { get; set; }

        /// <summary>
        /// Get and set Swaption Volatility Surface override.
        /// </summary>
        [NonMandatory]
        public string Swaption_Volatility { get; set; }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            Debug.Assert(other as HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters> != null);
            var target = (HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters>)other;

            // Instrument_Definitions
            target.Generate_Instruments = this.Generate_Instruments;
            target.Swaption_Volatility  = this.Swaption_Volatility;

            this.Generation_Parameters.CopyTo(target.Generation_Parameters);

            // Deep-copy the list of instruments.
            target.Instrument_Definitions = new DisplayableList<TCalibrationInstrumentDefinition>();
            foreach (TCalibrationInstrumentDefinition instrumentDefinition in Instrument_Definitions)
                target.Instrument_Definitions.Add(instrumentDefinition.Clone() as TCalibrationInstrumentDefinition);
        }

        /// <summary>
        /// Ensure the properties are valid.
        /// </summary>
        public void Validate(ErrorList errorList)
        {
            DoValidate(errorList);
        }

        /// <summary>
        /// Return the cap volatility surface used as a string.
        /// </summary>
        public abstract string GetCapVolatility();

        /// <summary>
        /// Get the discount rate ID.
        /// </summary>
        public abstract string GetDiscountRateId();

        /// <summary>
        /// Get the forecast rate ID.
        /// </summary>
        public abstract string GetForecastRateId();

        /// <summary>
        /// Implement the validation
        /// </summary>
        protected virtual void DoValidate(ErrorList errorList)
        {
            if (Generate_Instruments == YesNo.No && Instrument_Definitions.Count == 0)
            {
                errorList.Add(ErrorLevel.Error, string.Format("{0} has no specified instruments and is not generating instruments either.", GetType().Name));
            }

            foreach (TCalibrationInstrumentDefinition instrument in Instrument_Definitions)
            {
                instrument.Validate(errorList);
            }

            if (Generate_Instruments == YesNo.Yes)
            {
                Generation_Parameters.Validate(errorList);
            }
        }
    }

    /// <summary>
    /// Base class for the market price for Hull White 1 Factor.
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of the calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class HullWhite1FactorInterestRateModelPricesBase<TCalibrationInstrumentDefinition> 
        : HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, HullWhite1FactorInstrumentGenerationParameters>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite1FactorInterestRateModelPricesBase"/> class.
        /// </summary>
        protected HullWhite1FactorInterestRateModelPricesBase()
        {
            Cap_Volatility  = string.Empty;
            Discount_Rate   = string.Empty;
            Forecast_Rate   = string.Empty;
        }

        /// <summary>
        /// Get and set Cap Volatility Surface override.
        /// </summary>
        [NonMandatory]
        public string Cap_Volatility { get; set; }

        /// <summary>
        /// The discount rate ID. If this is not set, the market price ID will be used.
        /// </summary>
        [NonMandatory]
        public string Discount_Rate { get; set; }

        /// <summary>
        /// The forecast rate ID. If this is not set, the market price ID will be used.
        /// </summary>
        [NonMandatory]
        public string Forecast_Rate { get; set; }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            Debug.Assert(other as HullWhite1FactorInterestRateModelPricesBase<TCalibrationInstrumentDefinition> != null);
            var target = (HullWhite1FactorInterestRateModelPricesBase<TCalibrationInstrumentDefinition>)other;

            base.CopyTo(target);

            target.Cap_Volatility   = Cap_Volatility;
            target.Discount_Rate    = Discount_Rate;
            target.Forecast_Rate    = Forecast_Rate;
        }

        /// <summary>
        /// Return the cap volatility surface used as a string.
        /// </summary>
        public override string GetCapVolatility()
        {
            return Cap_Volatility;
        }

        /// <inheritdoc />
        public override string GetDiscountRateId()
        {
            return string.IsNullOrEmpty(Discount_Rate) ? ID.ID : Discount_Rate;
        }

        /// <inheritdoc />
        public override string GetForecastRateId()
        {
            return string.IsNullOrEmpty(Forecast_Rate) ? ID.ID : Forecast_Rate;
        }
    }

    /// <summary>
    /// Market price for Hull White 1 Factor.
    /// </summary>
    [Serializable]
    [DisplayName("Hull-White 1-Factor Interest Rate Model Prices")]
    public class HullWhite1FactorInterestRateModelPrices :
        HullWhite1FactorInterestRateModelPricesBase<CalibrationInstrumentDefinition1>
    {
        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var clone = new HullWhite1FactorInterestRateModelPrices();
            CopyTo(clone);
            return clone;
        }
    }

    /// <summary>
    /// Market price for Hull White 2 Factor.
    /// </summary>
    [Serializable]
    [DisplayName("Hull-White 2-Factor Interest Rate Model Prices")]
    public class HullWhite2FactorInterestRateModelPrices : HullWhiteImpliedVolatilityMarketPriceBase<CalibrationSwaptionInstrumentDefinition, HullWhite2FactorInstrumentGenerationParameters>
    {
        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            var clone = new HullWhite2FactorInterestRateModelPrices();
            this.CopyTo(clone);
            return clone;
        }

        /// <summary>
        /// Return the cap volatility surface used as a string.
        /// </summary>
        /// <remarks> Only a swaption volatility surface is available for HW 2F.</remarks>
        public override string GetCapVolatility()
        {
            return null;
        }

        /// <summary>
        /// Get the discount rate ID. For the two-factor Hull-White model, dual curve pricing is not yet implemented, so the forecast rate is used for discounting.
        /// </summary>
        public override string GetDiscountRateId()
        {
            return ID.ID;
        }

        /// <summary>
        /// Get the forecast rate ID.
        /// </summary>
        public override string GetForecastRateId()
        {
            return ID.ID;
        }
    }

    /// <summary>
    /// Base bootstrapper class for Hull White implied volatility models.
    /// </summary>
    /// <typeparam name="TOptimizationParameters">The type of optimization parameters.</typeparam>
    /// <typeparam name="TBootstrappingParameters">The type of bootstrapping parameters.</typeparam>
    /// <typeparam name="TModelParameters">The type of model parameters.</typeparam>
    /// <typeparam name="TCalibrator">The type of calibrator.</typeparam>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    /// <typeparam name="TInstrumentGenerationParameters">The type of instrument generation parameters.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedVolatilityBootstrapperBase<TOptimizationParameters, TBootstrappingParameters, TModelParameters, TCalibrator, TCalibrationInstrumentDefinition, TInstrumentGenerationParameters> : Bootstrapper
        where TOptimizationParameters : DownhillSimplexParameters, new()
        where TBootstrappingParameters : HullWhiteImpliedBootstrappingParameters<TOptimizationParameters>, new()
        where TModelParameters : PriceFactor, IHullWhiteModelParameters, new()
        where TCalibrator : HullWhiteImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters, TOptimizationParameters>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
        where TInstrumentGenerationParameters : InstrumentGenerationParametersBase, new()
    {
        protected readonly TBootstrappingParameters fBootstrappingParameters = new TBootstrappingParameters();

        /// <summary>
        /// If Yes, the model parameters (if any) will be used as starting point in the optimization program.
        /// </summary>
        public YesNo Use_Last_Parameters_As_Initial_Guesses
        {
            get
            {
                return fBootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses;
            }
            set
            {
                fBootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses = value;
            }
        }

        /// <summary>
        /// Optimization parameters.
        /// </summary>
        public TOptimizationParameters Optimization_Parameters
        {
            get
            {
                return fBootstrappingParameters.Optimization_Parameters;
            }
            set
            {
                fBootstrappingParameters.Optimization_Parameters = value;
            }
        }

        /// <summary>
        /// Indicate the type of PriceFactor class that this Bootstrapper is capable of calculating.
        /// </summary>
        public override Type PriceFactorType
        {
            get
            {
                return typeof(TModelParameters);
            }
        }

        /// <inheritdoc />
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            var preErrorCount = errors.ErrorCount;
            var hullWhiteMarketPrice = (HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters>)marketPrice;

            var hullWhiteParameters = (TModelParameters)targetPriceFactor;
            var interestRateId = hullWhiteMarketPrice.GetDiscountRateId();
            var proxyParameters = hullWhiteParameters;
            if (!string.IsNullOrWhiteSpace(interestRateId))
            {
                // proxy HW model parameters to be used for interest rate validation.
                proxyParameters = (TModelParameters)hullWhiteParameters.Clone();
                proxyParameters.fID.FromCode(interestRateId);
            }

            // Validate the pricefactor that is being evolved.
            InterestRate interestRateToEvolve;
            if (!HullWhiteImpliedVolatilityCalibrationHelper.IsPriceFactorValidInterestRate(this.GetType().Name, hullWhiteMarketPrice.ToString(),
                proxyParameters.GetPriceFactorToEvolve(priceFactors), errors, out interestRateToEvolve))
            {
                return false;
            }

            // Ensure the market price is valid.
            hullWhiteMarketPrice.Validate(errors);

            var postErrorCount = errors.ErrorCount;
            if (postErrorCount > preErrorCount)
                return false;

            string calibrationTarget = hullWhiteParameters.Description();
            var calibrator = CreateCalibrator(bootstrappingData.MarketData.ValuationConfig);

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                // Constructs the list of instruments from the user definitions.
                if (!calibrator.Initialise(hullWhiteParameters, fBootstrappingParameters, hullWhiteMarketPrice.GetCapVolatility(), hullWhiteMarketPrice.Swaption_Volatility,
                    hullWhiteMarketPrice.Instrument_Definitions, hullWhiteMarketPrice.Generate_Instruments, hullWhiteMarketPrice.Generation_Parameters, errors, cache))
                {
                    errors.Add(ErrorLevel.Error, string.Format("Calibration of {0} to an empty set of instruments. Check instrument generation parameters.", calibrationTarget));
                    return false;
                }

                // Calculates the market values of the instruments generated (if any) and performs the calibration.
                if (!calibrator.Calibrate(priceFactors, hullWhiteParameters.fID,
                        hullWhiteMarketPrice.GetForecastRateId(), hullWhiteMarketPrice.GetDiscountRateId(), cache, log))
                {
                    errors.Add(ErrorLevel.Error, string.Format("Calibration of {0} failed.", calibrationTarget));
                    return false;
                }

                // Assigns the calibrated values back to the model parameters. 
                AssignHullWhiteParameters(hullWhiteParameters, calibrator);

                // Performs any other operations altering the parameters (e.g. quanto corrections).
                AdjustCalibratedValues(priceFactors, interestRateToEvolve, hullWhiteParameters);

                var hullwhitePriceFactor = (IHullWhiteModelParameters)priceFactors.Get(targetPriceFactor.GetType(), targetPriceFactor.GetID());

                var sigmaCurves = hullwhitePriceFactor.GetSigmas();
                Debug.Assert(sigmaCurves != null && sigmaCurves.Any());

                var valueMethod = sigmaCurves.First().GetValueMethod;

                if (valueMethod != null)
                    targetPriceFactor.SetGetValueMethod(valueMethod.GetType().Name, errors);
            }

            return true;
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            var hullWhiteMarketPrice = (HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters>)marketPrice;
            HullWhiteImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters, TOptimizationParameters>.RegisterDependent(hullWhiteMarketPrice, priceFactorList);
            DoRegisterDependent(marketPrice, priceFactorList, bootstrappingData);
        }

        /// <summary>
        /// Assigns the Hull White parameters.
        /// </summary>
        protected abstract void AssignHullWhiteParameters(TModelParameters hullWhiteParameters, TCalibrator calibrator1);

        /// <summary>
        /// Additional registration that can be done in derived classes.
        /// </summary>
        protected virtual void DoRegisterDependent(MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // Default implementation does nothing.
        }

        /// <summary>
        /// Create the appropriate calibrator object.
        /// </summary>
        protected abstract TCalibrator CreateCalibrator(ValuationSelector valuationConfig);

        /// <summary>
        /// Performs Quanto correction.
        /// </summary>
        private void AdjustCalibratedValues(PriceFactorList priceFactors, InterestRate interestRateToEvolve, IHullWhiteModelParameters hullWhiteParameters)
        {
            HullWhiteImpliedVolatilityQuantoAdjuster.PerformQuantoCorrectionIfNecessary(priceFactors, interestRateToEvolve, hullWhiteParameters);
        }
    }

    /// <summary>
    /// Base bootstrapper class for Hull White 1 Factor implied volatility models.
    /// </summary>
    /// <typeparam name="TCalibrator">The type of calibrator.</typeparam>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    /// <typeparam name="TModelPrices">The type of model market price.</typeparam>
    [Serializable]
    public abstract class HullWhite1FactorImpliedVolatilityBootstrapperBase<TCalibrator, TCalibrationInstrumentDefinition, TModelPrices> :
        HullWhiteImpliedVolatilityBootstrapperBase<DownhillSimplexParameters, HullWhite1FactorImpliedBootstrappingParameters, 
           HullWhite1FactorModelParameters, TCalibrator, TCalibrationInstrumentDefinition, HullWhite1FactorInstrumentGenerationParameters>
        where TCalibrator : HullWhiteImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition, HullWhite1FactorInstrumentGenerationParameters, DownhillSimplexParameters>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
        where TModelPrices : HullWhite1FactorInterestRateModelPricesBase<TCalibrationInstrumentDefinition>
    {
        /// <summary>
        /// Short rate mean reversion speed.
        /// This is either the constant value used when Alpha_Is_Constant == true or the initial guess value when Alpha_Is_Constant == false.
        /// </summary>
        public double Initial_Estimate_Alpha
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Alpha;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Alpha = value;
            }
        }

        /// <summary>
        /// Scalar volatility.
        /// </summary>
        public DoubleNull Initial_Estimate_Sigma
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Sigma;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Sigma = value;
            }
        }

        /// <summary>
        /// Hold Alpha constant during calibration.
        /// </summary>
        public YesNo Alpha_Is_Constant
        {
            get
            {
                return fBootstrappingParameters.Alpha_Is_Constant;
            }
            set
            {
                fBootstrappingParameters.Alpha_Is_Constant = value;
            }
        }

        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(TModelPrices);
            }
        }

        /// <inheritdoc />
        protected override void DoRegisterDependent(MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // We can only register the quanto dependencies if we know the interest rate being evolved.
            InterestRate interestRate = priceFactorList.Register<InterestRate>(((TModelPrices)marketPrice).GetForecastRateId());
            if (interestRate != null)
            {
                HullWhiteImpliedVolatilityQuantoAdjuster.RegisterQuantoDependenciesIfNecessary(priceFactorList, interestRate);
            }
        }
    }

    /// <summary>
    /// Calculation of <see cref="HullWhite1FactorModelParameters" /> from market implied volatilities with quanto correction.
    /// </summary>
    [Serializable]
    [DisplayName("Hull-White 1-Factor Interest Rate Implied Volatility Bootstrapper with Quanto Correction")]
    public class HullWhiteImpliedVolatilityBootstrapper : HullWhite1FactorImpliedVolatilityBootstrapperBase<HullWhite1FactorImpliedVolatilityCalibrator, CalibrationInstrumentDefinition1, HullWhite1FactorInterestRateModelPrices>
    {
        /// <inheritdoc />
        protected override HullWhite1FactorImpliedVolatilityCalibrator CreateCalibrator(ValuationSelector valuationConfig)
        {
            return new HullWhite1FactorImpliedVolatilityCalibrator();
        }

        /// <inheritdoc />
        protected override void AssignHullWhiteParameters(HullWhite1FactorModelParameters hullWhiteParameters, HullWhite1FactorImpliedVolatilityCalibrator calibrator)
        {
            hullWhiteParameters.Alpha = calibrator.Alpha;
            hullWhiteParameters.Sigma = new RateCurve();
            hullWhiteParameters.Sigma[0.0] = calibrator.Sigma;
        }
    }

    /// <summary>
    /// Calibration of a price factor model.
    /// </summary>
    [Serializable]
    [DisplayName("Hull-White 2-Factor Interest Rate Implied Volatility Bootstrapper with Quanto Correction")]
    public class HullWhite2FactorImpliedVolatilityBootstrapper :
        HullWhiteImpliedVolatilityBootstrapperBase<DownhillSimplexSimulatedAnnealingParameters, HullWhite2FactorImpliedBootstrappingParameters, HullWhite2FactorModelParameters, HullWhite2FactorImpliedVolatilityCalibrator, CalibrationSwaptionInstrumentDefinition, HullWhite2FactorInstrumentGenerationParameters>
    {
        /// <summary>
        /// Short rate mean reversion speed for Factor 1.
        /// </summary>
        public double Initial_Estimate_Alpha_1
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Alpha_1;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Alpha_1 = value;
            }
        }

        /// <summary>
        /// Scalar volatility for Factor 1.
        /// </summary>
        public double Initial_Estimate_Sigma_1
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Sigma_1;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Sigma_1 = value;
            }
        }

        /// <summary>
        /// Short rate mean reversion speed for Factor 2.
        /// </summary>
        public double Initial_Estimate_Alpha_2
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Alpha_2;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Alpha_2 = value;
            }
        }

        /// <summary>
        /// Scalar volatility for Factor 2.
        /// </summary>
        public double Initial_Estimate_Sigma_2
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Sigma_2;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Sigma_2 = value;
            }
        }

        /// <summary>
        /// Correlation between the two OU processes.
        /// </summary>
        public double Initial_Estimate_Correlation
        {
            get
            {
                return fBootstrappingParameters.Initial_Estimate_Correlation;
            }
            set
            {
                fBootstrappingParameters.Initial_Estimate_Correlation = value;
            }
        }

        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(HullWhite2FactorInterestRateModelPrices);
            }
        }

        /// <inheritdoc />
        protected override void DoRegisterDependent(MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            // We can only register the quanto dependencies if we know the interest rate being evolved.
            InterestRate interestRate = priceFactorList.Register<InterestRate>(((HullWhite2FactorInterestRateModelPrices)marketPrice).GetForecastRateId());
            if (interestRate != null)
            {
                HullWhiteImpliedVolatilityQuantoAdjuster.RegisterQuantoDependenciesIfNecessary(priceFactorList, interestRate);
            }
        }
        
        /// <inheritdoc />
        protected override void AssignHullWhiteParameters(HullWhite2FactorModelParameters hullWhiteParameters, HullWhite2FactorImpliedVolatilityCalibrator calibrator)
        {
            hullWhiteParameters.Alpha_1 = calibrator.Alpha1;
            hullWhiteParameters.Sigma_1 = new RateCurve();
            hullWhiteParameters.Sigma_1[0.0f] = calibrator.Sigma1;

            hullWhiteParameters.Alpha_2 = calibrator.Alpha2;
            hullWhiteParameters.Sigma_2 = new RateCurve();
            hullWhiteParameters.Sigma_2[0.0f] = calibrator.Sigma2;

            hullWhiteParameters.Correlation = calibrator.Correl;
        }

        /// <inheritdoc />
        protected override HullWhite2FactorImpliedVolatilityCalibrator CreateCalibrator(ValuationSelector valuationConfig)
        {
            return new HullWhite2FactorImpliedVolatilityCalibrator();
        }
    }

    /// <summary>
    /// Calculator object for calibrations of the Hull-White interest rate models to implied volatility (market caplet or swaption volatility).
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    /// <typeparam name="TInstrumentGenerationParameters">The type of instrument generation parameters.</typeparam>
    /// <typeparam name="TOptimizationParameters">The type of optimization parameters.</typeparam>
    [Serializable]
    public abstract class HullWhiteImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters, TOptimizationParameters>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
        where TInstrumentGenerationParameters : InstrumentGenerationParametersBase, new()
        where TOptimizationParameters : DownhillSimplexParameters, new()
    {
        protected ErrorList fErrors; // Can be null.
        protected PriceFactor fModelParameters;
        
        protected string fInterestRateId    = null; // Used in graph labels and exception messages.
        private string fCapVolatility       = string.Empty; // override specification for the cap volatility.
        private string fSwaptionVolatility  = string.Empty; // override specification for the swaption volatility.
        private int fDimensionStartingPoint = 0;

        /// <summary>
        /// Model is calibrated to this list of instruments.
        /// </summary>
        public List<CalibrationInstrumentBase> Instruments { get; set; }

        /// <summary>
        /// Gets or sets the bootstrapping parameters.
        /// </summary>
        protected HullWhiteImpliedBootstrappingParameters<TOptimizationParameters> Bootstrapping_Parameters { get; set; }

        /// <summary>
        /// Registers the relevant price factors required for the calibration.
        /// </summary>
        public static void RegisterDependent(HullWhiteImpliedVolatilityMarketPriceBase<TCalibrationInstrumentDefinition, TInstrumentGenerationParameters> hullWhiteMarketPrice, PriceFactorList priceFactorList)
        {
            // Register the forecast rate
            var forecastRate = priceFactorList.RegisterInterface<IInterestRate>(hullWhiteMarketPrice.GetForecastRateId());

            // Register the discount rate
            priceFactorList.Register<DiscountRate>(hullWhiteMarketPrice.GetDiscountRateId());

            string currency           = forecastRate.GetCurrency();
            string capVolatility      = hullWhiteMarketPrice.GetCapVolatility();
            string swaptionVolatility = hullWhiteMarketPrice.Swaption_Volatility;

            // Register the FX Rates of the interest rates.
            priceFactorList.RegisterInterface<IFxRate>(currency);
            
            // Register/get any necessary vol pricefactors for generated instruments.
            if (hullWhiteMarketPrice.Generate_Instruments == YesNo.Yes)
            {
                hullWhiteMarketPrice.Generation_Parameters.RegisterDependent(priceFactorList, currency, capVolatility, swaptionVolatility);
            }

            // Register/get any necessary vol pricefactors for user-defined instruments.
            foreach (TCalibrationInstrumentDefinition instrument in hullWhiteMarketPrice.Instrument_Definitions)
            {
                instrument.RegisterDependent(priceFactorList, currency, capVolatility, swaptionVolatility);
            }
        }

        /// <summary>
        /// Initialise the calibrator from instrument definition list and instrument generation parameters.
        /// </summary>
        /// <param name="cache">A cache to allocate vectors from during calibration. Rebootstrapping needs vectors that live until the calibration is finished
        /// for quantities such as ATM strike.</param>
        public virtual bool Initialise(PriceFactor modelParameters, HullWhiteImpliedBootstrappingParameters<TOptimizationParameters> optimizationParameters,
            string capVolatility, string swaptionVolatility, List<TCalibrationInstrumentDefinition> instrumentDefinitions, YesNo generateInstruments, 
            TInstrumentGenerationParameters generationParameters, ErrorList errors, VectorScopedCache.Scope cache)
        {
            fDimensionStartingPoint  = GetNumberOfDimensions();
            fErrors                  = errors;
            fModelParameters         = modelParameters;
            Bootstrapping_Parameters = optimizationParameters;
            fCapVolatility           = capVolatility;
            fSwaptionVolatility      = swaptionVolatility;
            Instruments              = new List<CalibrationInstrumentBase>();

            // Creates instruments by copying the explicit list specified by the user.
            CreateInstruments(instrumentDefinitions, cache);

            // Creates a list of instruments using the instrument definitions.
            if (generateInstruments == YesNo.Yes && generationParameters.Floating_Frequency > 0.0)
            {
                // The distribution type on generated instrument definitions does not matter, as the type of the volatility price factor will be used.
                // Arbitrarily pick Lognormal to populate this property.
                const ProbabilityDistribution DefaultDistribution = ProbabilityDistribution.Lognormal;

                var generatedInstrumentDefinitions = new DisplayableList<TCalibrationInstrumentDefinition>();

                double interval = generationParameters.GetInstrumentType() == CalibrationInstrumentType1.Caplet ? (double)generationParameters.Floating_Frequency : 1.0;

                double start = generationParameters.First_Start;
                while (start <= generationParameters.Last_Start)
                {
                    double tenor = generationParameters.First_Tenor;
                    while (tenor <= generationParameters.Last_Tenor)
                    {
                        double maturity = start + tenor;
                        if (generationParameters.First_Maturity <= maturity && maturity <= generationParameters.Last_Maturity &&
                            (start > 0.0 || generationParameters.GetInstrumentType() == CalibrationInstrumentType1.Cap) &&
                            generationParameters.Fixed_Frequency <= tenor && generationParameters.Floating_Frequency <= tenor)
                        {
                            var calibrationInstrumentDefinition = new TCalibrationInstrumentDefinition();
                            calibrationInstrumentDefinition.Initialise(generationParameters.GetInstrumentType(), start, tenor, generationParameters.Fixed_Frequency, generationParameters.Floating_Frequency, 1.0, 0.0, DefaultDistribution, generationParameters.Day_Count, generationParameters.Index_Offset, generationParameters.Holiday_Calendar);
                            generatedInstrumentDefinitions.Add(calibrationInstrumentDefinition);
                        }
                        
                        tenor += interval;
                    }

                    start += interval;
                }

                CreateInstruments(generatedInstrumentDefinitions, cache);
            }

            return Instruments.Count > 0;
        }

        /// <summary>
        /// Calibrate the Hull-White model from market implied volatilities.
        /// </summary>
        /// <remarks>
        /// This constant alpha and sigma calibration is not vectorised.
        /// </remarks>
        /// <param name="cache">A cache to allocate vectors from during calibration. Rebootstrapping needs vectors that live until the calibration is finished
        /// for quantities such as ATM strike.</param>
        public bool Calibrate(PriceFactorList priceFactors, FactorID factorId, string forecastRateIdStr, string discountRateIdStr, VectorScopedCache.Scope cache, XmlWriter log)
        {
            CalculateMarketValues(priceFactors, factorId, forecastRateIdStr, discountRateIdStr, cache);

            for (int scenarioIndex = 0; scenarioIndex < priceFactors.NumScenarios; scenarioIndex++)
            {
                foreach (CalibrationInstrumentBase instrument in Instruments)
                    instrument.ScenarioIndex = scenarioIndex;

                if (!TryFitHullWhiteParameters(log))
                    return false;
            }

            // Last scenario is used for diagnostics.
            foreach (var instrument in Instruments)
                instrument.ModelValueForDiagnostics = instrument.Model_Value[0];

            return true;
        }

        /// <summary>
        /// Calibrate the Hull-White model from market implied volatilities.
        /// </summary>
        /// <remarks>This is required for A360 compatibility.</remarks>
        public bool Calibrate(PriceFactorList priceFactors, FactorID factorId, VectorScopedCache.Scope cache)
        {
            return Calibrate(priceFactors, factorId, factorId.ToString(), factorId.ToString(), cache, null);
        }

        /// <summary>
        /// Update the graphs of market/model values.
        /// </summary>
        public void GetCurves(ResultSeriesList graphData, bool needUpdating)
        {
            var marketCurves = new Dictionary<string, Curve>();
            var modelCurves = new Dictionary<string, Curve>();
            var forwardCurves = new Dictionary<string, Curve>();

            foreach (var instrument in Instruments)
            {
                if (needUpdating)
                    instrument.Model_Value.Assign(instrument.HWCalculateModelValue(fModelParameters, 0));

                double expiry = instrument.Expiry;
                string label = instrument.Label;

                if (!marketCurves.ContainsKey(label))
                {
                    marketCurves.Add(label, new Curve());
                    modelCurves.Add(label, new Curve());
                    forwardCurves.Add(label, new Curve());
                }

                marketCurves[label][expiry] = instrument.MarketValueForDiagnostics;
                modelCurves[label][expiry] = instrument.ModelValueForDiagnostics;
                forwardCurves[label][expiry] = instrument.AtmStrikeValueForDiagnostics;
            }

            // Add curves to graph data and set axis titles
            graphData.fXAxis.fLabel = "Time (Years)";
            graphData.fYAxis.fLabel = "Value";
            foreach (string label in marketCurves.Select(kvp => kvp.Key))
            {
                graphData.Add(new ResultSeries(string.Format("{0} {1} Market Price", fInterestRateId, label), LineStyle.Solid, marketCurves[label]));
                graphData.Add(new ResultSeries(string.Format("{0} {1} Model Price", fInterestRateId, label), LineStyle.Dashed, modelCurves[label]));
                graphData.Add(new ResultSeries(string.Format("{0} {1} ATM Strike", fInterestRateId, label), LineStyle.Solid, forwardCurves[label]));
            }
        }

        /// <summary>
        /// Reports to the user the calibrated parameters.
        /// </summary>
        protected abstract string ReportParameters();

        /// <summary>
        /// Gets the number of dimensions of the model parameter search space.
        /// </summary>
        protected abstract int GetNumberOfDimensions();

        /// <summary>
        /// Assigns estimates to parameters.
        /// </summary>
        protected abstract void AssignEstimatesToParameters(double[] estimate);
        
        /// <summary>
        /// Initialises the initial point used in the minimization program.
        /// </summary>
        protected abstract void InitialiseInitialPoint(double[] initialEstimate, bool[] isParameterFixed);

        /// <summary>
        /// Calculate distance between ModelValues and MarketValues. Return true if successful.
        /// </summary>
        protected bool TryCalculateDistance(double[] modelParametersArray, List<CalibrationInstrumentBase> instrumentsParameters, out double distance)
        {
            distance = 0.0;

            var modelParameters = instrumentsParameters[0].CreateModelValidation((double[])modelParametersArray.Clone());

            if (!modelParameters.Validate(CalcUtils.SMALL))
            {
                distance = double.MaxValue;
                return true;
            }

            foreach (var instrument in instrumentsParameters)
            {
                Debug.Assert(instrument.ScenarioIndex.HasValue);

                double marketValue = instrument.GetMarketValueAtScenario();

                if (CalcUtils.IsTiny(marketValue))
                    continue;

                instrument.HWCalculateModelValue(modelParameters);

                double modelValue = instrument.GetModelValueAtScenario();

                Debug.Assert(!double.IsNaN(modelValue), "The model value of the instrument cannot be NaN.");

                double error = marketValue - modelValue;
                distance += Math.Abs(instrument.Weight) * error * error;
            }

            return true;
        }

        /// <summary>
        /// Reports information on the number of instruments used in the calibration and what these instruments are.
        /// </summary>
        protected abstract string ReportInstrumentsInfo();

        /// <summary>
        /// Creates a simplex for the Downhill Simplex Optimisation algorithm given a starting point.
        /// </summary>
        private static void CreateSimplex(double[] initialPoint, bool[] isParameterFixed, double scale, out double[,] simplex)
        {
            int dimension = initialPoint.Length;
            int vertexLength = dimension + 1;
            simplex = new double[dimension + 1, dimension];

            // Populate each vertex
            for (int vertexIndex = 0; vertexIndex < vertexLength; ++vertexIndex)
            {
                // Populate each dimension of the current vertex
                for (int dimensionIndex = 0; dimensionIndex < dimension; ++dimensionIndex)
                {
                    simplex[vertexIndex, dimensionIndex] = initialPoint[dimensionIndex];
                }

                // All vertices except one are offset from x by scale in one dimension
                if (vertexIndex < dimension && !isParameterFixed[vertexIndex])
                    simplex[vertexIndex, vertexIndex] += scale;
            }
        }

        /// <summary>
        /// Calculates sigma and alpha values that minimize the distance between the ModelValues and MarketValues.
        /// Return true if successful.
        /// </summary>
        private bool TryFitHullWhiteParameters(XmlWriter log)
        {
            Debug.Assert(Instruments.Count > 0, "The list of instruments must not be empty.");

            var initialEstimate     = new double[fDimensionStartingPoint];
            var isParameterFixed    = new bool[fDimensionStartingPoint];

            InitialiseInitialPoint(initialEstimate, isParameterFixed);

            // Create initial simplex
            double[,] simplex;
            CreateSimplex(initialEstimate, isParameterFixed, Bootstrapping_Parameters.Optimization_Parameters.Downhill_Simplex_Scale, out simplex);

            // Optimise function.
            int valuationCount;
            double minDistance;
            double[] estimate;
            Minimizer<List<CalibrationInstrumentBase>>.MinimizeDownhillSimplex(TryCalculateDistance, Instruments, simplex,
                Bootstrapping_Parameters.Optimization_Parameters.Downhill_Simplex_Max_Iterations, Bootstrapping_Parameters.Optimization_Parameters.Downhill_Simplex_Tolerance, out estimate, out minDistance, out valuationCount);

            AssignEstimatesToParameters(estimate);

            if (log != null)
            {
                var output = new StringBuilder();
                output.AppendLine(string.Format(CultureInfo.InvariantCulture, fModelParameters.GetKey() + ", " + ReportInstrumentsInfo() + " Results: " + ReportParameters()));
                output.Append("Calibration error = ");
                output.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00e00}", minDistance);
                output.Append(" ([Expiry x Tenor, Market Value, Model Value, Error as % of Premium]:");
                output.AppendLine();
                for (int instrumentIndex = 0; instrumentIndex < Instruments.Count; ++instrumentIndex)
                {
                    var instrument  = Instruments[instrumentIndex];
                    var marketValue = instrument.GetMarketValueAtScenario();
                    var modelValue  = instrument.GetModelValueAtScenario();

                    double error = (marketValue - modelValue) / marketValue;
                    error = (int)(error * 100.0);
                    output.AppendFormat(CultureInfo.InvariantCulture, "[{0}x{1} Market Value:{2}, Model Value:{3}, error:{4}%]", instrument.Expiry, instrument.Tenor, marketValue, modelValue, error);
                    if (instrumentIndex != Instruments.Count - 1)
                        output.Append(",");

                    output.AppendLine();
                }

                output.Append(").");

                log.WriteStartElement("Diagnostics");
                log.WriteCData(output.ToString());
                log.WriteEndElement();
            }

            return true;
        }

        /// <summary>
        /// Add instruments created from list of instrument definitions.
        /// </summary>
        private void CreateInstruments(IEnumerable<TCalibrationInstrumentDefinition> instrumentDefinitions, VectorScopedCache.Scope cache)
        {
            if (instrumentDefinitions == null)
                return;

            foreach (var instrumentDefinition in instrumentDefinitions)
            {
                Instruments.Add(instrumentDefinition.CreateInstrument(cache));
            }
        }

        /// <summary>
        /// Calculate the market values of the instruments. 
        /// </summary>
        private void CalculateMarketValues(PriceFactorList priceFactors, FactorID factorId, string forecastRateIdStr, string discountRateIdStr, VectorScopedCache.Scope cache)
        {
            const double TimeZero = 0.0;

            // Clone price factor list for valuation. Add discount rate price factors, which are required for the valuation but may be missing.
            var priceFactorsCopy = new PriceFactorList(priceFactors, RiskFactorCopyOptions.DeepCopy)
            {
                new DiscountRate { fID = new FactorID(discountRateIdStr) }
            };

            // Get discount and forecast rates from the price factor list
            var forecastRate = priceFactors.GetInterface<IInterestRate>(forecastRateIdStr);
            var discountRate = DiscountRate.Get(priceFactorsCopy, discountRateIdStr);

            HullWhite1FactorModelParameters hwParameters;

            // Doing an LGM factor, there won't be one of these in place.
            if (!priceFactorsCopy.TryGet(factorId, out hwParameters))
            {
                hwParameters = new HullWhite1FactorModelParameters
                {
                    fID = factorId,
                    fParent = priceFactorsCopy
                };

                priceFactorsCopy.Add(hwParameters);
            }

            fInterestRateId = forecastRateIdStr;

            foreach (CalibrationInstrumentBase instrument in Instruments)
            {
                // Calculate the market price and volatility
                var volatility = instrument is CalibrationCap || instrument is CalibrationCaplet ? fCapVolatility : fSwaptionVolatility;

                // Prepare instrument for market valuation.
                instrument.PrepareForMarketValuation(forecastRate, discountRate, TimeZero, priceFactorsCopy, volatility, cache);
                instrument.AtmStrikeValueForDiagnostics = instrument.Atm_Strike[0];

                using (var localCache = Vector.Cache(priceFactors.NumScenarios))
                {
                    var vout = localCache.GetClear();
                    instrument.CalculateMarketValue(vout, forecastRate, discountRate, volatility, priceFactorsCopy, TimeZero);
                    instrument.Market_Value.Assign(vout);
                }

                instrument.MarketValueForDiagnostics = instrument.Market_Value[0];

                // Prepare instrument for model valuation.
                instrument.PrepareForModelValuation(hwParameters, priceFactorsCopy);
            }
        }
    }

    /// <summary>
    /// Base class for calibrations of the Hull-White 1 Factor interest rate model to implied volatility (market caplet or swaption volatility).
    /// </summary>
    /// <typeparam name="TCalibrationInstrumentDefinition">The type of calibration instrument definition.</typeparam>
    [Serializable]
    public abstract class HullWhite1FactorImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition> :
        HullWhiteImpliedVolatilityCalibratorBase<TCalibrationInstrumentDefinition, HullWhite1FactorInstrumentGenerationParameters, DownhillSimplexParameters>
        where TCalibrationInstrumentDefinition : CalibrationInstrumentDefinitionBase, new()
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite1FactorImpliedVolatilityCalibratorBase"/> class.
        /// </summary>
        /// <remarks>This constructor is necessary for A360 compatibility.</remarks>
        protected HullWhite1FactorImpliedVolatilityCalibratorBase()
        {
            Sigma_Is_Constant = YesNo.No;
        }

        /// <summary>
        /// Short rate volatility.
        /// </summary>
        public double Sigma { get; set; }

        /// <summary>
        /// Short rate mean reversion speed.
        /// </summary>
        public double Alpha { get; set; }

        /// <summary>
        /// Holds Sigma constant during calibration.
        /// </summary>
        /// <remarks> Used by the AnalyticCalibrationMethod class in A360.</remarks>
        public YesNo Sigma_Is_Constant { get; set; }

        /// <summary>
        /// Initialises the initial point used in the minimization program.
        /// </summary>
        /// <remarks> The first estimate is either the previous value of the parameter, or the estimate explicitly entered by the user or a sensible default value. </remarks>
        protected override void InitialiseInitialPoint(double[] initialEstimate, bool[] isParameterFixed)
        {
            Debug.Assert(fModelParameters != null, "fModelParameters should not be null.");

            double guessSigma = Instruments.Sum(instrument => instrument.GetMarketValueAtScenario() * instrument.GetAtmStrikeAtScenario()) / Instruments.Count;

            var bootstrappingParameters = (HullWhite1FactorImpliedBootstrappingParameters)Bootstrapping_Parameters;
            var modelParameters = (HullWhite1FactorModelParameters)fModelParameters;

            initialEstimate[0] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && fModelParameters != null && modelParameters.Alpha > CalcUtils.SMALL) ?
                modelParameters.Alpha : bootstrappingParameters.Initial_Estimate_Alpha;
            isParameterFixed[0] = bootstrappingParameters.Alpha_Is_Constant == YesNo.Yes;

            initialEstimate[1] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && modelParameters.Sigma != null && modelParameters.Sigma[0] > CalcUtils.SMALL) ?
                modelParameters.Sigma[0] : (bootstrappingParameters.Initial_Estimate_Sigma.Exists ? bootstrappingParameters.Initial_Estimate_Sigma.Value : 2.0 * guessSigma / 3.0); // make midpoint of fSigma and 2 * fSigma at guessSigma
            isParameterFixed[1] = Sigma_Is_Constant == YesNo.Yes;
        }

        /// <summary>
        /// Gets the dimension of the parameter search space.
        /// </summary>
        /// <remarks> Alpha and Sigma.</remarks>
        protected override int GetNumberOfDimensions()
        {
            return 2;
        }

        /// <summary>
        /// Reports the parameters to the user.
        /// </summary>
        protected override string ReportParameters()
        {
            return string.Format(CultureInfo.InvariantCulture, "[Alpha = {0:0.00000}, Sigma = {1:0.00000}].", Alpha, Sigma);
        }

        /// <summary>
        /// Assigns estimates to parameters.
        /// </summary>
        protected override void AssignEstimatesToParameters(double[] estimate)
        {
            Alpha = estimate[0];
            Sigma = estimate[1];
        }
    }

    /// <summary>
    /// Calculator object for calibrations of the Hull-White 1 Factor interest rate model to implied volatility (market caplet or swaption volatility).
    /// </summary>
    [Serializable]
    public class HullWhite1FactorImpliedVolatilityCalibrator : HullWhite1FactorImpliedVolatilityCalibratorBase<CalibrationInstrumentDefinition1>
    {
        /// <inheritdoc />
        protected override string ReportInstrumentsInfo()
        {
            Debug.Assert(Instruments.Count > 0, "When calling this method, at least one instrument must have been registered.");

            int nCaps = 0;
            int nCaplets = 0;
            int nSwaptions = 0;

            foreach (CalibrationInstrumentBase instrument in Instruments)
            {
                if (instrument.GetType() == typeof(CalibrationCap))
                    nCaps += 1;
                else if (instrument.GetType() == typeof(CalibrationCaplet))
                    nCaplets += 1;
                else if (instrument.GetType() == typeof(CalibrationSwaption))
                    nSwaptions += 1;
            }

            return string.Format(CultureInfo.InvariantCulture, "Calibrating to {0} instruments: {1} Caplet(s), {2} Cap(s) and {3} Swaption(s).",
                Instruments.Count.ToString(), nCaplets.ToString(), nCaps.ToString(), nSwaptions.ToString());
        }
    }

    /// <summary>
    /// Calculator object for calibrations of the Hull-White 2-Factor Interest Rate Model to implied volatility (market caplet or swaption volatility).
    /// </summary>
    [Serializable]
    public class HullWhite2FactorImpliedVolatilityCalibrator :
        HullWhiteImpliedVolatilityCalibratorBase<CalibrationSwaptionInstrumentDefinition, HullWhite2FactorInstrumentGenerationParameters, DownhillSimplexSimulatedAnnealingParameters>
    {
        /// <summary>
        /// Scalar volatility for Factor 1.
        /// </summary>
        public double Sigma1 { get; set; }

        /// <summary>
        /// Scalar volatility for Factor 2.
        /// </summary>
        public double Sigma2 { get; set; }

        /// <summary>
        /// Short rate mean reversion speed for Factor 1.
        /// </summary>
        public double Alpha1 { get; set; }

        /// <summary>
        /// Short rate mean reversion speed for Factor 2.
        /// </summary>
        public double Alpha2 { get; set; }

        /// <summary>
        /// Correlation between the two OU processes.
        /// </summary>
        public double Correl { get; set; }

        /// <summary>
        /// Construct calibrator from instrument definition list and instrument generation parameters.
        /// </summary>
        public override bool Initialise(PriceFactor modelParameters, HullWhiteImpliedBootstrappingParameters<DownhillSimplexSimulatedAnnealingParameters> optimizationParameters,
            string capVolatility, string swaptionVolatility, List<CalibrationSwaptionInstrumentDefinition> instrumentDefinitions, YesNo generateInstruments, 
            HullWhite2FactorInstrumentGenerationParameters generationParameters, ErrorList errors, VectorScopedCache.Scope cache)
        {
            if (!base.Initialise(modelParameters, optimizationParameters, capVolatility, swaptionVolatility, instrumentDefinitions, generateInstruments, generationParameters, errors, cache))
                return false;

            foreach (CalibrationSwaptionG2PlusPlus instrument in Instruments)
            {
                instrument.SetQuadratureCalculator(Bootstrapping_Parameters.Optimization_Parameters.Number_Of_Integration_Points);
            }

            return true;
        }

        /// <summary>
        /// Gets the dimension of the parameter search space.
        /// </summary>
        /// <remarks> 2 Alphas, 2 Sigmas and Rho.</remarks>
        protected override int GetNumberOfDimensions()
        {
            return 5;
        }

        /// <summary>
        /// Reports the parameters to the user.
        /// </summary>
        protected override string ReportParameters()
        {
            return string.Format(CultureInfo.InvariantCulture, "[Alpha1 = {0:0.00000}, Alpha2 = {1:0.00000}, Sigma1 = {2:0.00000}, Sigma2 = {3:0.00000}, Correl = {4:0.00000}].", 
                Alpha1, Alpha2, Sigma1, Sigma2, Correl);
        }

        /// <summary>
        /// Assigns estimates to parameters.
        /// </summary>
        protected override void AssignEstimatesToParameters(double[] estimate)
        {
            Alpha1 = estimate[0];
            Alpha2 = estimate[1];
            Sigma1 = estimate[2];
            Sigma2 = estimate[3];
            Correl = estimate[4];
        }

        /// <summary>
        /// Initialises the initial point used in the minimization program.
        /// </summary>
        /// <remarks> The first estimate is either the previous value of the parameter, or the estimate explicitly entered by the user or a sensible default value. </remarks>
        protected override void InitialiseInitialPoint(double[] initialEstimate, bool[] isParameterFixed)
        {
            Debug.Assert(fModelParameters != null, "fModelParameters should not be null.");

            var bootstrappingParameters = (HullWhite2FactorImpliedBootstrappingParameters)Bootstrapping_Parameters;
            var modelParameters = (HullWhite2FactorModelParameters)fModelParameters;

            initialEstimate[0] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && fModelParameters != null && modelParameters.Alpha_1 > CalcUtils.SMALL) ?
                modelParameters.Alpha_1 : bootstrappingParameters.Initial_Estimate_Alpha_1;
            isParameterFixed[0] = false;

            initialEstimate[1] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && fModelParameters != null && modelParameters.Alpha_2 > CalcUtils.SMALL) ?
                modelParameters.Alpha_2 : bootstrappingParameters.Initial_Estimate_Alpha_2;
            isParameterFixed[1] = false;

            initialEstimate[2] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && modelParameters.Sigma_1 != null && modelParameters.Sigma_1[0] > CalcUtils.SMALL) ?
                modelParameters.Sigma_1[0] : bootstrappingParameters.Initial_Estimate_Sigma_1;
            isParameterFixed[2] = false;

            initialEstimate[3] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && modelParameters.Sigma_2 != null && modelParameters.Sigma_2[0] > CalcUtils.SMALL) ?
                modelParameters.Sigma_2[0] : bootstrappingParameters.Initial_Estimate_Sigma_2;
            isParameterFixed[3] = false;

            initialEstimate[4] = (bootstrappingParameters.Use_Last_Parameters_As_Initial_Guesses == YesNo.Yes && fModelParameters != null && modelParameters.Correlation >= CalcUtils.MinCorrelation && modelParameters.Correlation <= CalcUtils.MaxCorrelation) ?
                modelParameters.Correlation : bootstrappingParameters.Initial_Estimate_Correlation;
            isParameterFixed[4] = false;
            
            if (bootstrappingParameters.Optimization_Parameters.Use_Simulated_Annealing_Initial_Estimate == YesNo.Yes)
            {
                var simulatedAnnealingOptimizer = new SimulatedAnnealingOptimiser<List<CalibrationInstrumentBase>>(bootstrappingParameters);
                const int RandomSimAnnealingSeed = 12345;
                double[] bestState = simulatedAnnealingOptimizer.Optimise(TryCalculateDistance, Instruments, RandomSimAnnealingSeed, initialEstimate);
                Array.Copy(bestState, initialEstimate, bestState.Length);
            }
        }

        /// <inheritdoc />
        protected override string ReportInstrumentsInfo()
        {
            return string.Format(CultureInfo.InvariantCulture, "Calibrating to {0} swaptions.", Instruments.Count);
        }

        /// <summary>
        /// Simulated Annealing (SA) optimisation.
        /// </summary>
        /// <typeparam name="T"> Type parameter corresponding to the class of the parameters object.</typeparam>
        private class SimulatedAnnealingOptimiser<T>
        {
            private readonly HullWhite2FactorImpliedBootstrappingParameters fOptimisationParameters;
            private Random fRandom;

            /// <summary>
            /// Constructor for the SA optimiser.
            /// </summary>
            public SimulatedAnnealingOptimiser(HullWhite2FactorImpliedBootstrappingParameters optimisationParameters)
            {
                fOptimisationParameters = optimisationParameters;
            }

            /// <summary>
            /// Optimise using SA.
            /// </summary>
            public double[] Optimise(FunctionDoubleArrayToDouble<T> function, T parameters, int randomSeed, double[] initialState)
            {
                fRandom = randomSeed == 0 ? new Random() : new Random(randomSeed);

                // Set up problem data.

                // Create random state from current best state.
                return RunSimulateAnnealing(function, parameters, fOptimisationParameters.Optimization_Parameters.Simulated_Annealing_Iterations, fOptimisationParameters.Optimization_Parameters.Simulated_Annealing_Delta, initialState);
            }

            /// <summary>
            /// Returns a state corresponding to the best energy found during simulated annealing.
            /// </summary>
            private double[] RunSimulateAnnealing(FunctionDoubleArrayToDouble<T> function, T parameters, int maxIterations, double delta, double[] initialState)
            {
                // Set up SA variables for temperature and cooling rate.
                double[] currentState = (double[])initialState.Clone();
                double[] bestState = (double[])initialState.Clone();
                double[] adjacentState = new double[initialState.Length];
                double currentEnergy = Energy(initialState, function, parameters);
                double bestEnergy = currentEnergy;

                var instruments = parameters as List<CalibrationSwaptionG2PlusPlus>;

                double minAcceptableEnergy = 0.0;
                if (instruments != null)
                    minAcceptableEnergy += instruments.Sum(instrument => 0.02 * 0.02 * instrument.Weight);

                // Check if an already good initial estimate is available - roughly based on a 2% error for each instrument.
                if (bestEnergy < minAcceptableEnergy)
                    return bestState;

                int iteration = 0;
                double currentTemp = 10000000.0;
                while (iteration < maxIterations && currentTemp > CalcUtils.SQRT_DOUBLE_PREC)
                {
                    // Compute adjacent state by taking a random step.
                    GetAdjacentState(currentState, delta, adjacentState);
                    double adjacentEnergy = Energy(adjacentState, function, parameters);

                    // Check if adjacent state is new best.
                    if (adjacentEnergy < bestEnergy)
                    {
                        // New best state found.
                        Array.Copy(adjacentState, bestState, adjacentState.Length);
                        bestEnergy = adjacentEnergy;

                        // Check if a good initial estimate has been found - roughly based on a 2% error for each instrument.
                        if (bestEnergy < minAcceptableEnergy)
                        {
                            break;
                        }
                    }

                    // If adjacent state better then always accept.
                    // If adjacent state worse accept state with varying probability (dependent on temperature).
                    if (adjacentEnergy <= currentEnergy || fRandom.NextDouble() < AcceptanceProb(currentEnergy, adjacentEnergy, currentTemp))
                    {
                        Array.Copy(adjacentState, currentState, adjacentState.Length);
                        currentEnergy = adjacentEnergy;
                    }

                    // Decrease temperature and increase iteration counter.
                    currentTemp *= fOptimisationParameters.Optimization_Parameters.Simulated_Annealing_Cooling_Rate;
                    ++iteration;
                }

                return bestState;
            }

            /// <summary>
            /// Compute an adjacent state based on a random relative and a small absolute change.
            /// </summary>
            private void GetAdjacentState(double[] currState, double delta, double[] adjacentState)
            {
                for (int i = 0; i < currState.Length; i++)
                    adjacentState[i] = (1 + (2 * fRandom.NextDouble() - 1) * delta) * currState[i] + (2 * fRandom.NextDouble() - 1) * 0.001;

                adjacentState[0] = Math.Min(1.0, Math.Max(CalcUtils.SMALL, adjacentState[0]));
                adjacentState[1] = Math.Min(1.0, Math.Max(CalcUtils.SMALL, adjacentState[1]));
                adjacentState[2] = Math.Min(0.1, Math.Max(CalcUtils.SMALL, adjacentState[2]));
                adjacentState[3] = Math.Min(0.1, Math.Max(CalcUtils.SMALL, adjacentState[3]));
                adjacentState[4] = Math.Min(1.0, Math.Max(-1.0, adjacentState[4]));
            }

            /// <summary>
            /// Compute the percentage error between the model value and the market value.
            /// </summary>
            private double Energy(double[] state, FunctionDoubleArrayToDouble<T> function, T parameters)
            {
                double energy;
                function(state, parameters, out energy);
                return energy;
            }

            /// <summary>
            /// If the energy of the adjacent state is less than the energy of the current state, 
            /// the method returns 1.0, so the current state will always transition to the new, better adjacent state. 
            /// 
            /// But if the energy of the adjacent state is the same as or worse than the current state, the method 
            /// returns a value less than 1.0, which depends on the current temperature.
            /// </summary>
            private double AcceptanceProb(double energy, double adjEnergy, double currTemp)
            {
                if (adjEnergy < energy)
                    return 1.0;

                return Math.Exp((energy - adjEnergy) / currTemp);
            }
        }
    }

    /// <summary>
    /// Base class for instruments that the model is calibrated to. 
    /// </summary>
    [Serializable]
    public abstract class CalibrationInstrumentBase
    {
        protected int fNumberOfCoupons;
        protected double[] fTimes;
        protected Vector[] fDiscountFactors;
        protected TDate fValuationDate;
        protected TDate fExpiryDate;
        protected TDate fMaturityDate;
        [NonSerialized]
        protected PriceFactor fHwModelParameters;
        [NonSerialized]
        protected BaseTimeGrid fBaseTimes;
        [NonSerialized]
        protected StandardRequiredResults fRequiredResults;
        [NonSerialized]
        protected PriceFactorList fPriceFactorList;
        [NonSerialized]
        protected ValuationList fHwValuationList;

        private double fWeight = 1.0;

        /// <summary>
        /// Construct cashflows from start, tenor and frequency. 
        /// </summary>
        protected CalibrationInstrumentBase(Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, double weight, DayCount dayCount, int indexOffset, string holidayCalendar, VectorScopedCache.Scope cache)
        {
            if (start < 0.0 || floatingFrequency <= 0.0 || tenor < floatingFrequency)
                throw new AnalyticsException(string.Format("Invalid calibration instrument: start = {0}, tenor = {1}, fixed frequency = {2}, floating frequency = {3}.", start, tenor, fixedFrequency, floatingFrequency));

            Atm_Strike = cache.GetClear();
            Market_Value = cache.GetClear();
            Model_Value = cache.GetClear();
            Market_Implied_Volatility = cache.Get();
            Market_Implied_Volatility.Assign(marketVolatility);

            Expiry = start;
            Tenor = tenor;
            Fixed_Frequency = fixedFrequency;
            Floating_Frequency = floatingFrequency;
            Day_Count = dayCount;
            Index_Offset = indexOffset;
            Holiday_Calendar = holidayCalendar;
            Market_Implied_Volatility_Type = volType;
            Weight = weight;
            Label = new Period(tenor).ToString();

            Max_Iteration_Newton_Raphson_Method = 10;
            Threshold_Newton_Raphson_Method = CalcUtils.SQRT_DOUBLE_PREC;
        }

        /// <summary>
        /// Interface used for validation.
        /// </summary>
        public interface IValidate
        {
            /// <summary>
            /// Validates the models parameters based on a specified threshold.
            /// </summary>
            /// <returns> Returns true if the models parameters are valid. </returns>
            bool Validate(double threshold = 0.0);
        }

        /// <summary>
        /// Market value or volatility of instrument.
        /// </summary>
        public Vector Market_Value { get; set; }

        /// <summary>
        /// Value or volatility of instrument calculated under the model.
        /// </summary>
        public Vector Model_Value { get; set; }

        /// <summary>
        /// Scenario index when doing a non-vectorised calibration.
        /// </summary>
        public int? ScenarioIndex { get; set; }

        /// <summary>
        /// Scalar value for plotting output.
        /// </summary>
        public double MarketValueForDiagnostics { get; set; }

        /// <summary>
        /// Scalar value for plotting output.
        /// </summary>
        public double ModelValueForDiagnostics { get; set; }

        /// <summary>
        /// Scalar value for plotting output.
        /// </summary>
        public double AtmStrikeValueForDiagnostics { get; set; }

        /// <summary>
        /// Weighting factor used in calibration calculations.
        /// </summary>
        /// <remarks>
        /// By convention zero weight instruments will be ignored.
        /// </remarks>
        public double Weight
        {
            get
            {
                return fWeight;
            }

            set
            {
                if (CalcUtils.TINY <= value)
                    fWeight = value;
                else if (0.0 <= value && value < CalcUtils.TINY)
                    fWeight = 0.0;
                else
                    throw new AnalyticsException(string.Format("Calibration instrument Weight value {0} must be non-negative.", value));
            }
        }

        /// <summary>
        /// The day count convention for the cap or the fixed leg of the swaption. (The day count of the swaption floating leg has no influence on valuation.)
        /// </summary>
        public DayCount Day_Count
        {
            get;
            set;
        }

        /// <summary>
        /// The rate reset offset.
        /// </summary>
        public int Index_Offset
        {
            get;
            set;
        }

        /// <summary>
        /// The holiday calendar.
        /// </summary>
        public string Holiday_Calendar
        {
            get;
            set;
        }

        /// <summary>
        /// The market implied volatility to which we are calibrating to.
        /// </summary>
        public Vector Market_Implied_Volatility { get; set; }

        /// <summary>
        /// The distribution type in which Market_Implied_Volatility is quoted.
        /// </summary>
        public ProbabilityDistribution Market_Implied_Volatility_Type { get; set; }

        /// <summary>
        /// The maximum number of iterations for the Newton-Raphson Method.
        /// </summary>
        public int Max_Iteration_Newton_Raphson_Method { get; set; }

        /// <summary>
        /// Stopping condition for the Newton-Raphson method.
        /// </summary>
        public double Threshold_Newton_Raphson_Method { get; set; }

        /// <summary>
        /// At-the-money strike.
        /// </summary>
        public Vector Atm_Strike { get; set; }

        /// <summary>
        /// Expiry of option or maturity of cap.
        /// </summary>
        public Period Expiry { get; set; }

        /// <summary>
        /// Length of instrument.
        /// </summary>
        public Period Tenor { get; set; }

        /// <summary>
        /// Payment frequency of instrument
        /// </summary>
        public Period Floating_Frequency { get; set; }

        /// <summary>
        /// Payment frequency of instrument
        /// </summary>
        public Period Fixed_Frequency { get; set; }

        /// <summary>
        /// Series label for graph.
        /// </summary>
        public string Label { get; set; }

        /// <summary>
        /// Standardized deal for calibration instrument.
        /// </summary>
        protected IRBaseDealSkin CalibrationDeal { get; private set; }

        /// <summary>
        /// Get current volatility from interest rate/yield volatility price factor.
        /// </summary>
        /// <remarks>
        /// Return zero when expiry is zero (not CalcUtils.MinVolatility).
        /// </remarks>
        public static void GetVolatility(Vector vout, IInterestVol interestVol, Vector forwardRate, Vector strikeRate, double expiry, double tenor, double t)
        {
            if (expiry <= 0.0)
            {
                vout.Clear();
                return;
            }
            
            interestVol.GetValue(vout, t, forwardRate, strikeRate, t + expiry, tenor);
        }

        /// <summary>
        /// Return the market value at current scenario index.
        /// </summary>
        public double GetMarketValueAtScenario()
        {
            return ScenarioIndex.HasValue ? Market_Value[ScenarioIndex.Value] : double.NaN;
        }

        /// <summary>
        /// Return the model value at current scenario index.
        /// </summary>
        public double GetModelValueAtScenario()
        {
            return ScenarioIndex.HasValue ? Model_Value[ScenarioIndex.Value] : double.NaN;
        }

        /// <summary>
        /// Return the ATM strike at current scenario index.
        /// </summary>
        public double GetAtmStrikeAtScenario()
        {
            return ScenarioIndex.HasValue ? Atm_Strike[ScenarioIndex.Value] : double.NaN;
        }

        /// <summary>
        /// Return the market implied volatility at current scenario index.
        /// </summary>
        public double GetMarketImpliedVolAtScenario()
        {
            return ScenarioIndex.HasValue ? Market_Implied_Volatility[ScenarioIndex.Value] : double.NaN;
        }

        /// <summary>
        /// Calculate the price of the instrument under the LGM model.
        /// </summary>
        public virtual void LGMCalculateModelValue(Vector zeta, Vector alpha)
        {
            Model_Value.Clear();

            using (var cache = Vector.CacheLike(zeta))
            {
                var sigma = cache.Get(2.0 * alpha * Expiry);
                sigma.AssignExp(sigma);
                sigma.Assign(2.0 * alpha * zeta / (sigma - 1.0));

                var sigmaSmallAlpha = cache.Get(zeta / Expiry);

                sigma.AssignConditional(alpha, sigma, sigmaSmallAlpha);
                sigma.AssignSqrt(sigma);

                CalculateModelValue(sigma, alpha);

                Model_Value.AssignConditional(zeta, Model_Value, 0.0);
            }
        }

        /// <summary>
        /// Calculate the price of the instrument under the HW model.
        /// </summary>
        public void CalculateModelValue(Vector sigma, Vector alpha)
        {
            Ensure.ArgumentNotNull(sigma, nameof(sigma));
            Ensure.ArgumentNotNull(alpha, nameof(alpha));

            using (var cache = Vector.Cache(fPriceFactorList.NumScenarios))
            {
                Vector flooredSigma = cache.Get();
                flooredSigma.Assign(VectorMath.Max(sigma, 0.0));
                if (flooredSigma.Sum() == 0.0)
                {
                    Model_Value.Assign(0.0);
                    return;
                }

                HullWhite1FactorModelParameters factor = (HullWhite1FactorModelParameters)fHwModelParameters;

                factor.Sigma.Clear();
                factor.Alpha = alpha[0];
                factor.Prepare();
                factor.Sigma[0.0] = sigma[0];

                var model = (CalibrationHullWhite1FactorModelParameters)factor.GetPriceModel();
                if (model == null)
                {
                    Debug.Assert(ScenarioIndex.HasValue && ScenarioIndex.Value == 0, "Bootstrapping must be single-scenario.");
                }
                else
                {
                    model.SetAlpha(alpha);
                    model.SetSigma(sigma);
                }

                // Set rebootstrapping swap rate before model valuation if t > 0 (fBaseTime[0] is days after base date).
                if (fBaseTimes[0] > 0)
                {
                    // The valuation model stores a reference to the swap rate vector and so the valuation model
                    // must not use it after the cache scope has ended.
                    var swapRate = cache.Get();
                    GetStrike(swapRate);
                    SetSwapRate(swapRate, fHwValuationList[0]);
                }

                var valuationResults = new ValuationResults(fRequiredResults);
                using (ValuationResults.ReturnToCacheOnDispose(valuationResults))
                {
                    fHwValuationList[0].AggregateValue(valuationResults, fPriceFactorList, fBaseTimes, AggregationMode.Auto, false);

                    var pvInBaseCurrency = valuationResults.Profile.LastY();
                    double tValue = CalcUtils.DaysToYears(fValuationDate - fPriceFactorList.BaseDate);

                    Vector fx = cache.Get(fPriceFactorList.GetInterface<IFxRate>(CalibrationDeal.DealCurrency()).Get(tValue));
                    Model_Value.AssignQuotient(pvInBaseCurrency, fx);
                    Model_Value.AssignConditional(sigma > 0.0, Model_Value, 0.0);
                }
            }
        }

        /// <summary>
        /// Try to solve for the variance (returned as zeta) that gives the market value of the instrument.
        /// </summary>
        public virtual void SolveForZeta(Vector zeta, DoubleCurveGeneral b, Vector alpha, Vector highBracket, Vector highBracketSet, double tolerance, int maxIterations, Vector successScenario, ErrorList errors)
        {
            zeta.Clear();
            var parameters = new LGMCalibrationErrorParameters(this, b, alpha);

            Debug.Assert(Market_Value.MinElement() >= 0.0, "Cannot bracket root since market value is negative.");

            using (var cache = Vector.CacheLike(alpha))
            {
                // Low bracket is always zero, since the calibration error at zero should be negative.
                var lowBracket = cache.GetClear();
                var lowValue = cache.Get();
                LGMCalibrationError(lowValue, lowBracket, parameters);

#if DEBUG
                double singleValue;
                Debug.Assert(Model_Value.AllElementsTheSame(out singleValue) && singleValue == 0.0, "Model value of instrument at zeta = 0 should be 0.");
#endif
                // Set high bracket.
                for (int scenarioIndex = 0; scenarioIndex < alpha.Count; scenarioIndex++)
                {
                    if (highBracketSet[scenarioIndex] == 0.0)
                        highBracket[scenarioIndex] = GetZetaHighBracketEstimate(b, alpha[scenarioIndex], scenarioIndex);

                    ValidateZetaHighBracket(highBracket[scenarioIndex]);
                }

                highBracket.PostLoop();

                // Increase highBracket until we enclose a root.
                BracketZetaRoot(highBracket, parameters, lowValue);

                // Find the root of LGMCalibrationError.
                Vector errorScenarios = cache.Get();
                BisectionRootFinder.FindRoot(zeta, (value, x) => LGMCalibrationError(value, x, parameters), lowBracket, highBracket, tolerance, maxIterations, errorScenarios, errors);

                successScenario.Assign(1 - errorScenarios);

                ModelValueForDiagnostics = Model_Value[0];
            }
        }

        /// <summary>
        /// Calculate the instrument market PV under the Hull-White model.
        /// </summary>
        public virtual double HWCalculateModelValue(object modelParameters, int scenarioIndex)
        {
            var parameters = CastToHw1FactorParameters(modelParameters);

            if (parameters.Sigma <= 0.0)
                return 0.0;

            using (var cache = Vector.CacheLike(Model_Value))
            {
                var sigma = cache.Get(parameters.Sigma);
                var alpha = cache.Get(parameters.Alpha);
                CalculateModelValue(sigma, alpha);
            }

            return Model_Value[scenarioIndex];
        }
        
        /// <summary>
        /// Calculate the model value as a vector.
        /// </summary>
        public virtual void HWCalculateModelValue(object modelParameters)
        {
            var parameters = CastToHw1FactorParameters(modelParameters);

            using (var cache = Vector.CacheLike(Model_Value))
            {
                var sigma = cache.Get(parameters.Sigma);
                var alpha = cache.Get(parameters.Alpha);
                CalculateModelValue(sigma, alpha);

                Model_Value.AssignConditional(sigma, Model_Value, 0.0);
            }
        }

        /// <summary>
        /// Calculate the instrument market price and volatility.
        /// </summary>
        public virtual void CalculateMarketValue(Vector marketValue, IInterestRate forecastRate, IInterestRate discountRate, string volatilityID,
            PriceFactorList priceFactorsCopy, double t)
        {
            if (CalibrationDeal == null)
                throw new InvalidOperationException("There is no calibration deal.");

            PrepareMarketVolForValuation(forecastRate, t, priceFactorsCopy, volatilityID);

            // Value it.
            PerformValuation(marketValue, priceFactorsCopy, t, CalibrationDeal);
        }

        /// <summary>
        /// Create the model parameters from an array of doubles.
        /// </summary>
        public abstract IValidate CreateModelValidation(double[] modelParametersArray);

        /// <summary>
        /// Prepare the instrument for model valuation.
        /// </summary>
        public virtual void PrepareForModelValuation(PriceFactor priceFactor, PriceFactorList priceFactorList)
        {
            Ensure.ArgumentNotNull(priceFactor, nameof(priceFactor));
            Ensure.ArgumentNotNull(priceFactorList, nameof(priceFactorList));

            if (CalibrationDeal == null)
                throw new InvalidOperationException("There is no calibration deal.");

            fHwModelParameters = priceFactor;

            // Set up valuation model for model valuations
            fPriceFactorList = priceFactorList;
            var hwErrors = new ErrorList();

            var dealFactory = new ObjectFactory<Deal>(false) { typeof(CapDeal), typeof(SwaptionDeal), typeof(CFFixedInterestListDeal), typeof(CFFloatingInterestListDeal) };

            var modelValuationFactory = new ObjectFactory<Valuation>(false) { typeof(DealSkinValuation), typeof(SwaptionHullWhiteValuation), typeof(CapHullWhiteValuation), typeof(CFFixedInterestListValuation) };
            var modelValuationSelector = new ValuationSelector(dealFactory, modelValuationFactory);

            foreach (FactorModelRule type in modelValuationSelector.CurrentAssignments)
            {
                if (type.Model.ModelType == typeof(SwaptionHullWhiteValuation) || type.Model.ModelType == typeof(CapHullWhiteValuation))
                    type.Model.Parameters = "Model_Parameters=" + fHwModelParameters.fID.ToCode();
            }

            fHwValuationList = new ValuationList(modelValuationSelector, new DealList { CalibrationDeal }, hwErrors);
            fHwValuationList.RegisterFactors(fPriceFactorList, hwErrors);

            if (hwErrors.MaxLevel() > ErrorLevel.Info)
                throw new AnalyticsException(string.Format("Model value calculation of calibration instrument '{0}' failed.  {1}", InstrumentIdentifier(), hwErrors.ToString()));

            fHwValuationList.FullInitialize(fPriceFactorList, fBaseTimes, fRequiredResults);
        }

        /// <summary>
        /// Prepare the instrument for market valuation:
        /// - Calculate valuation, expiry and maturity dates
        /// - Calculate discount factors
        /// - Calculate ATM strike
        /// - Calculate spreads (for swaptions)
        /// - Calculate discounted coupons (for swaptions)
        /// - Calculate forward rates (for caps)
        /// </summary>
        public virtual IRBaseDealSkin PrepareForMarketValuation(IInterestRate forecastRate, IInterestRate discountRate, double t, PriceFactorList pfl, string volatilityID, VectorScopedCache.Scope cache)
        {
            fValuationDate = forecastRate.GetParent().BaseDate + CalcUtils.YearsToDays(t);

            IHolidayCalendar calendar = pfl.CalendarData != null ? pfl.CalendarData.GetCalendarUnion(Holiday_Calendar ?? string.Empty) : null;

            // Fix deal dates relative to valuation date.
            SetDates(calendar);

            // Build a deal to get the date schedule. Because the ATM strike has not been determined at this point, 
            // use some arbitrary strike rate of 1% to ensure the deal will be valid.
            CalibrationDeal = CreateDeal(discountRate, forecastRate, volatilityID, 1.0);
            
            var errors = new ErrorList();
            CalibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, pfl.CalendarData, pfl.StaticData));

            var dates = GetDealCashflowDates(CalibrationDeal);

            int numberOfDates = dates.Count;

            // Number of coupons = number of dates excluding the expiry date.
            fNumberOfCoupons = numberOfDates - 1;

            fTimes = new double[numberOfDates];
            fDiscountFactors = new Vector[numberOfDates];

            // Calculate times and discount factors
            for (int i = 0; i < numberOfDates; i++)
            {
                fTimes[i] = CalcUtils.DaysToYears(dates[i] - fValuationDate);
                fDiscountFactors[i] = cache.Get();
                discountRate.GetValue(fDiscountFactors[i], t, t + fTimes[i]);
            }

            var fixedLeg = GetDealLeg<CFFixedInterestListDeal>(CalibrationDeal);
            var floatingLeg = GetDealLeg<CFFloatingInterestListDeal>(CalibrationDeal);

            CalculateATMStrike(Atm_Strike, forecastRate, t, dates, fixedLeg, floatingLeg);

            return CalibrationDeal;
        }

        /// <summary>
        /// Vectorised version.
        /// </summary>
        public void GetStrike(Vector vout)
        {
            DoGetStrike(vout);
        }

        /// <summary>
        /// Depending on whether the market implied volatility is provided directly on the instrument definitions or via a volatility price factor,
        /// prepare the supplied price factor list accordingly for calculation of the market values.
        /// </summary>
        public abstract void PrepareMarketVolForValuation(IInterestRate forecastRate, double t, PriceFactorList pfl, string volatilityID);

        /// <summary>
        /// Validate that the high bracket is suitable for use in the root finder.
        /// </summary>
        internal static void ValidateZetaHighBracket(double highBracket)
        {
            if (highBracket <= 0.0 || double.IsNaN(highBracket) || double.IsPositiveInfinity(highBracket))
            {
                throw new CalibrationException(string.Format(CultureInfo.InvariantCulture, "The upper bracket when solving zeta should be positive. It is {0}", highBracket));
            }
        }

        /// <summary>
        /// Get the Libor rate fixing
        /// </summary>
        protected static void GetLiborRate(Vector liborRate, IInterestRate forecastRate, double tEff, double tMat, double t)
        {
            InterestRateUtils.LiborRate(liborRate, forecastRate, t, tEff, tEff, tMat, tMat - tEff);
        }

        /// <summary>
        /// B function: (1.0 - Exp(-alpha * tau)) / alpha.
        /// </summary>
        protected static double B(double tau, double alpha)
        {
            if (CalcUtils.IsTiny(alpha))
            {
                return tau;
            }

            return (1.0 - Math.Exp(-alpha * tau)) / alpha;
        }

        /// <summary>
        /// Returns the ATM strike for the instrument.
        /// </summary>
        protected virtual void CalculateATMStrike(Vector vout, IInterestRate forecastRate, double t, DateList dates, CFFixedInterestListDeal fixedList, CFFloatingInterestListDeal floatingList)
        {
            vout.Assign(0.0);
        }

        /// <summary>
        /// Sets a vector of swap rates if the valuation model can use it.
        /// </summary>
        /// <remarks>
        /// During rebootstrapping the swap rate depends on the scenario.
        /// </remarks>
        protected virtual void SetSwapRate(Vector swapRates, Valuation val)
        {
        }

        /// <summary>
        /// Return vectorised strike.
        /// </summary>
        protected virtual void DoGetStrike(Vector vout)
        {
            // Defaults to ATM instruments.
            vout.Assign(Atm_Strike);
        }

        /// <summary>
        /// Create a deal
        /// </summary>
        protected abstract IRBaseDealSkin CreateDeal(IInterestRate discountRate, IInterestRate forecastRate, string volatilityID, double strikeRate);

        /// <summary>
        /// Return the first instance of a leg of type T of the deal.
        /// </summary>
        /// <typeparam name="T">The type of the leg</typeparam>
        protected T GetDealLeg<T>(Deal deal) where T : Deal
        {
            if (deal.fItems == null)
                return null;

            T dealLeg = null;
            foreach (var leg in deal.fItems)
            {
                dealLeg = leg as T;
                
                if (dealLeg != null)
                    break;

                dealLeg = GetDealLeg<T>(leg);

                if (dealLeg != null)
                    break;
            }

            return dealLeg;
        }

        /// <summary>
        /// Returns a list of all the deals fixed and floating cashflow payment dates.
        /// </summary>
        /// <remarks>The expiry date is always included in the list.</remarks>
        protected DateList GetDealCashflowDates(Deal deal)
        {
            var fixedLeg = GetDealLeg<CFFixedInterestListDeal>(deal);
            var floatingLeg = GetDealLeg<CFFloatingInterestListDeal>(deal);
            var dates = new DateList();
            dates.Add(fExpiryDate);

            // Get a list of all the relevant dates for the deal.
            if (fixedLeg != null)
                dates.AddRange(fixedLeg.Cashflows.Select(cashFlow => (double)cashFlow.Payment_Date));

            if (floatingLeg != null)
                dates.AddRange(floatingLeg.Cashflows.Select(cashFlow => (double)cashFlow.Payment_Date));

            return dates;
        }

        /// <summary>
        /// Create a string to identify this calibration instrument in the list of calibration instruments (mainly for diagnostics/debugging purposes).
        /// </summary>
        protected string InstrumentIdentifier()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2}-{3}-{4}", GetType().Name, Expiry, Tenor, Fixed_Frequency, Floating_Frequency);
        }

        /// <summary>
        /// Create a volatility price factor from the market implied volatility for calculating the market price and add it to the price factor list.
        /// </summary>
        /// <typeparam name="TVol">Either InterestRateVol or InterestYieldVol.</typeparam>
        /// <typeparam name="TVolModel">Either ScenarioInterestRateVolModel or ScenarioInterestYieldVolModel.</typeparam>
        protected void AddVolPriceFactorToList<TVol, TVolModel>(double t, PriceFactorList priceFactorsCopy) 
            where TVol : InterestVol, new()
            where TVolModel : PriceModel, IDeterministicModel, new()
        {
            TVol vol;
            var fid = new FactorID(InstrumentIdentifier());
            if (!priceFactorsCopy.TryGet(fid, out vol))
                vol = new TVol { fID = fid };
            else
                vol.SetPriceModel(null);

            priceFactorsCopy.Add(vol);
            vol.SetParent(priceFactorsCopy);

            vol.Surface.Clear();
            vol.Distribution_Type = Market_Implied_Volatility_Type;
            vol.Surface.SetValue(new[] { 0.0, 0.0, 0.0 }, Market_Implied_Volatility[0]);

            var interestYieldVol = new TVolModel
            {
                fUseFirstScenarioForAll = false
            };
            interestYieldVol.Prepare(priceFactorsCopy);
            interestYieldVol.Initialize(Market_Implied_Volatility.Count, 1);
            vol.SetPriceModel(interestYieldVol);
            interestYieldVol.SetPointValue(t, "0.0, 0.0, 0.0", Market_Implied_Volatility);
        }

        /// <summary>
        /// Calculate the instrument market price in the deal currency.
        /// </summary>
        protected void PerformValuation(Vector vout, PriceFactorList priceFactorsCopy, double t, IRBaseDealSkin calibrationDeal)
        {
            var errors = new ErrorList();
            calibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, priceFactorsCopy.CalendarData, priceFactorsCopy.StaticData));
            fBaseTimes = new BaseTimeGrid(new List<int> { (int)CalcUtils.YearsToDays(t) }, false, false);
            fRequiredResults = new StandardRequiredResults(priceFactorsCopy.NumScenarios, fBaseTimes, false);

            var dealFactory = new ObjectFactory<Deal>(false) { typeof(CapDeal), typeof(SwaptionDeal), typeof(CFFixedInterestListDeal), typeof(CFFloatingInterestListDeal) };
            
            // Set up valuation model for market valuation
            var marketValuationFactory = new ObjectFactory<Valuation>(false) { typeof(DealSkinValuation), typeof(SwaptionValuation), typeof(CFFixedInterestListValuation), typeof(CFFloatingInterestListValuation) };
            var marketValuationSelector = new ValuationSelector(dealFactory, marketValuationFactory);

            foreach (FactorModelRule type in marketValuationSelector.CurrentAssignments)
            {
                if (type.Model.ModelType == typeof(SwaptionValuation))
                    type.Model.Parameters = "Forward_Start=No";

                if (type.Model.ModelType == typeof(CFFloatingInterestListValuation))
                    type.Model.Parameters = "Convexity_Correction=No,Quanto_Correction=No,Faster_Averaging_Valuation=No,Use_Survival_Probability=No,Respect_Default=No,OIS_Cashflow_Group_Size=0";
            }

            ValuationList val = new ValuationList(marketValuationSelector, new DealList { calibrationDeal }, errors);
            val.RegisterFactors(priceFactorsCopy, errors);
            
            if (errors.MaxLevel() > ErrorLevel.Info)
                throw new AnalyticsException(string.Format("Market value calculation of calibration instrument '{0}' failed.", InstrumentIdentifier()));

            val.FullInitialize(priceFactorsCopy, fBaseTimes, fRequiredResults);

            using (var cache = Vector.CacheLike(vout))
            {
                // Set rebootstrapping swap rate before market valuation.
                if (!CalcUtils.IsTiny(t))
                {
                    var strike = cache.Get();
                    GetStrike(strike);
                    SetSwapRate(strike, val[0]);
                }

                // Find the market value.
                var valuationResults = new ValuationResults(fRequiredResults);
                using (ValuationResults.ReturnToCacheOnDispose(valuationResults))
                {
                    val[0].AggregateValue(valuationResults, priceFactorsCopy, fBaseTimes, AggregationMode.Auto, false);

                    Vector fx = cache.Get(priceFactorsCopy.GetInterface<IFxRate>(calibrationDeal.DealCurrency()).Get(t));
                    vout.AssignQuotient(valuationResults.Profile.LastY(), fx);
                }
            }
        }

        /// <summary>
        /// Set expiry, maturity and any other dates required before creating the deal.
        /// </summary>
        protected abstract void SetDates(IHolidayCalendar calendar);

        /// <summary>
        /// Get the upper bracket estimate.
        /// </summary>
        protected abstract double DoGetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex);

        /// <summary>
        /// Cast the model parameters object to a HW1FactorParameters from either a HW1FactorParameters or a HullWhite1FactorModelParameters.
        /// </summary>
        /// <exception cref="ArgumentException">Throws ArgumentException if the object is neither a HW1FactorParameters or a HullWhite1FactorModelParameters.</exception>
        private static HW1FactorParameters CastToHw1FactorParameters(object modelParameters)
        {
            HW1FactorParameters parameters = modelParameters as HW1FactorParameters;

            if (parameters != null)
                return parameters;

            var hullWhite1FactorModelParameters = modelParameters as HullWhite1FactorModelParameters;

            if (hullWhite1FactorModelParameters != null)
                return new HW1FactorParameters(hullWhite1FactorModelParameters);

            throw new ArgumentException("modelParameters must be of type HW1FactorParameters or HullWhite1FactorModelParameters.", nameof(modelParameters));
        }

        /// <summary>
        /// Calculates distance between the market volatility and model-implied volatility.
        /// </summary>
        private static void LGMCalibrationError(Vector error, Vector zeta, LGMCalibrationErrorParameters parameters)
        {
            parameters.fInstrument.LGMCalculateModelValue(zeta, parameters.fAlpha);
            error.Assign(parameters.fInstrument.Model_Value - parameters.fInstrument.Market_Value);
        }

        /// <summary>
        /// Bracket a root by trying 10 times larger values of highBracket (tries ten times). 
        /// Returns a high bracket value where the function has the opposite sign to lowValue 
        /// or is zero or returns the initial highBracket if unsucessful.
        /// </summary>
        private static void BracketZetaRoot(Vector highBracket, LGMCalibrationErrorParameters parameters, Vector lowValue)
        {
            // Maximum zeta value corresponding to sigma = 1000% and alpha = 0
            var maxZeta = 100.0 * parameters.fInstrument.Expiry;

            using (var cache = Vector.CacheLike(highBracket))
            {
                var highValue = cache.Get();
                var continueLoop = cache.Get();
                var continueLoopNegative = cache.Get();

                do
                {
                    LGMCalibrationError(highValue, highBracket, parameters);

                    // Continue loop if highValue and lowValue have the same sign.
                    continueLoop.Assign(lowValue > 0.0);
                    continueLoop.Assign(continueLoop.And(highValue > 0.0));
                    continueLoopNegative.Assign(lowValue < 0.0);
                    continueLoopNegative.Assign(continueLoopNegative.And(highValue < 0.0));
                    continueLoop.Assign(continueLoop.Or(continueLoopNegative));
                    continueLoop.AssignConditional(highBracket > maxZeta, 0.0, continueLoop);
                    highBracket.AssignConditional(continueLoop, highBracket * 10.0, highBracket);
                }
                while (continueLoop.Sum() > 0.0);
            }
        }

        /// <summary>
        /// Gets an estimate for the high bracket.
        /// </summary>
        private double GetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex)
        {
            return DoGetZetaHighBracketEstimate(b, alpha, scenarioIndex);
        }

        /// <summary>
        /// Parameters for LGMCalibrationError: instrument and constant model parameters.
        /// </summary>
        protected struct LGMCalibrationErrorParameters
        {
            public readonly CalibrationInstrumentBase fInstrument;
            public readonly DoubleCurveGeneral fB;
            public readonly Vector fAlpha;

            /// <summary>
            /// Initializes a new instance of the <see cref="LGMCalibrationErrorParameters"/> struct.
            /// </summary>
            public LGMCalibrationErrorParameters(CalibrationInstrumentBase instrument, DoubleCurveGeneral b, Vector alpha)
            {
                fInstrument = instrument;
                fB          = b;
                fAlpha      = alpha;
            }
        }

        /// <summary>
        /// Hull White 1 Factor Parameters.
        /// </summary>
        [Serializable]
        protected class HW1FactorParameters : IValidate
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="HW1FactorParameters"/> class.
            /// </summary>
            public HW1FactorParameters(double[] modelParametersArray)
            {
                Alpha = modelParametersArray[0];
                Sigma = modelParametersArray[1];
            }

            /// <summary>
            /// Initializes a new instance of the <see cref="HW1FactorParameters"/> class from a HW 1-factor parameters price factor.
            /// </summary>
            public HW1FactorParameters(HullWhite1FactorModelParameters parameters)
            {
                Alpha = parameters.Alpha;
                Sigma = parameters.Sigma.Y[0];
            }

            /// <summary>
            /// Gets the Mean reversion speed.
            /// </summary>
            public double Alpha { get; private set; }

            /// <summary>
            /// Gets the Volatility.
            /// </summary>
            public double Sigma { get; private set; }

            /// <inheritdoc />
            public bool Validate(double threshold = 0.0)
            {
                return Alpha > threshold && Sigma > threshold;
            }
        }
    }

    /// <summary>
    /// Caplet instrument for calibration.
    /// </summary>
    [Serializable]
    public class CalibrationCaplet : CalibrationInstrumentBase
    {
        /// <summary>
        /// Construct caplet from start and tenor. 
        /// </summary>
        public CalibrationCaplet(Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, double weight, DayCount dayCount, int indexOffset, string holidayCalendar, VectorScopedCache.Scope cache)
            : base(start, tenor, fixedFrequency, floatingFrequency, marketVolatility, volType, weight, dayCount, indexOffset, holidayCalendar, cache)
        {
            if (tenor > floatingFrequency)
                throw new AnalyticsException(string.Format("Invalid calibration instrument: start = {0}, tenor = {1}, fixed frequency = {2}, floating frequency = {3}. The Tenor and Floating_Frequency must be equal for a caplet.", start, tenor, fixedFrequency, floatingFrequency));
        }

        /// <inheritdoc />
        public override IValidate CreateModelValidation(double[] modelParametersArray)
        {
            return new HW1FactorParameters(modelParametersArray);
        }

        /// <inheritdoc />
        public override void HWCalculateModelValue(object modelParameters)
        {
            if (!ScenarioIndex.HasValue)
                throw new AnalyticsException("Scenario index cannot be null.");

            if (Expiry <= 0.0 || Tenor <= 0.0)
            {
                Model_Value[ScenarioIndex.Value] = 0.0;
                return;
            }
            
            base.HWCalculateModelValue(modelParameters);     
        }

        /// <inheritdoc />
        public override void PrepareMarketVolForValuation(IInterestRate forecastRate, double t, PriceFactorList pfl, string volatilityID)
        {
            // Set the market implied volatility from the price factor list if market implied vol is not specified on the instrument.
            if (t > 0.0 || t <= 0.0 && CalcUtils.IsTiny(Market_Implied_Volatility[0]))
            {
                var vol = InterestVolBase.Get<IInterestRateVol>(pfl, volatilityID, forecastRate.GetCurrency());

                using (var cache = Vector.Cache(pfl.NumScenarios))
                {
                    var strike = cache.Get();
                    GetStrike(strike);
                    GetVolatility(Market_Implied_Volatility, vol, Atm_Strike, strike, Expiry, Tenor, t);
                }

                Market_Implied_Volatility_Type = vol.GetDistributionType();
            }

            // Put the market implied vol into the price factor list and register it
            AddVolPriceFactorToList<InterestRateVol, ScenarioInterestRateVol>(t, pfl);
            AddVolPriceFactorToList<InterestYieldVol, ScenarioInterestYieldVol>(t, pfl);
        }

        /// <inheritdoc />
        public override IRBaseDealSkin PrepareForMarketValuation(IInterestRate forecastRate, IInterestRate discountRate, double t, PriceFactorList pfl, string volatilityID, VectorScopedCache.Scope cache)
        {
            var deal = base.PrepareForMarketValuation(forecastRate, discountRate, t, pfl, volatilityID, cache);

            Vector strike = cache.Get();
            GetStrike(strike);

            // Rebuilding to set the swap rate.
            ((CapDeal)CalibrationDeal).Cap_Rate = strike[0] * Percentage.OverPercentagePoint;

            var errors = new ErrorList();
            CalibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, pfl.CalendarData, pfl.StaticData));

            return deal;
        }

        /// <summary>
        /// Returns the ATM strike for the caplet.
        /// </summary>
        protected override void CalculateATMStrike(Vector vout, IInterestRate forecastRate, double t, DateList dates, CFFixedInterestListDeal fixedList, CFFloatingInterestListDeal floatingList)
        {
            var cf = floatingList.Cashflows[0];
            var reset = cf.Resets[0];

            double tObs = CalcUtils.DaysToYears(reset.Reset_Date - fValuationDate);
            double tStart = CalcUtils.DaysToYears(reset.Rate_Start_Date - fValuationDate);
            double tEnd = CalcUtils.DaysToYears(reset.Rate_End_Date - fValuationDate);

            var yearFraction = reset.Rate_Year_Fraction;

            InterestRateUtils.LiborRate(vout, forecastRate, t, tObs, tStart, tEnd, yearFraction);
        }

        /// <summary>
        /// Create Caplet
        /// </summary>
        protected override IRBaseDealSkin CreateDeal(IInterestRate discountRate, IInterestRate forecastRate, string volatilityID, double capRate)
        {
            // Make the deal
            return new CapDeal
            {
                Reference = InstrumentIdentifier(),
                Currency = discountRate.GetCurrency(),
                Effective_Date = fExpiryDate,
                Maturity_Date = fMaturityDate,
                Payment_Interval = Floating_Frequency,
                Discount_Rate = discountRate.GetID().ToString(),
                Forecast_Rate = forecastRate.GetID().ToString(),
                Principal = 1.0,
                Cap_Rate = capRate,
                Discount_Rate_Volatility = InstrumentIdentifier(),
                Forecast_Rate_Volatility = InstrumentIdentifier(),
                Index_Offset = Index_Offset,
                Accrual_Day_Count = Day_Count,
                Index_Day_Count = Day_Count,
                Accrual_Calendars = Holiday_Calendar,
                Payment_Calendars = Holiday_Calendar,
                Index_Calendars = Holiday_Calendar,
                Index_Publication_Calendars = Holiday_Calendar
            };
        }

        /// <inheritdoc />
        protected override void SetDates(IHolidayCalendar calendar)
        {
            fExpiryDate = DateAdjuster.Add(fValuationDate, Period.ValueToTerm(Expiry));
            fMaturityDate = DateAdjuster.Add(fExpiryDate, Period.ValueToTerm(Tenor));
        }

        /// <summary>
        /// Get the upper bracket estimate using zeta for the ATM caplet.
        /// </summary>
        protected override double DoGetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex)
        {
            double bDiff = LGMModelParameters.GetB(fTimes[fNumberOfCoupons], b, alpha) - LGMModelParameters.GetB(fTimes[0], b, alpha);
            if (bDiff < CalcUtils.TINY)
                return 0.0;

            double stdDev = 2.0 * CalcUtils.N_inv(Market_Value[scenarioIndex] / (2.0 * fDiscountFactors[1][scenarioIndex] * (1.0 + (fTimes[fNumberOfCoupons] - fTimes[0]) * Atm_Strike[scenarioIndex])) + 0.5);
            return CalcUtils.Sqr(stdDev / bDiff);
        }
    }

    /// <summary>
    /// Cap instrument for calibration.
    /// </summary>
    [Serializable]
    public class CalibrationCap : CalibrationInstrumentBase
    {
        /// <summary>
        /// Construct cap from start, tenor and frequency. 
        /// </summary>
        public CalibrationCap(double start, double tenor, double fixedFrequency, double floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, double weight, DayCount dayCount, int indexOffset, string holidayCalendar, VectorScopedCache.Scope cache)
            : base(start, tenor, fixedFrequency, floatingFrequency, marketVolatility, volType, weight, dayCount, indexOffset, holidayCalendar, cache)
        {
            Expiry += Tenor; // maturity of cap
            Label = "Cap";
        }

        /// <inheritdoc />
        public override IValidate CreateModelValidation(double[] modelParametersArray)
        {
            return new HW1FactorParameters(modelParametersArray);
        }

        /// <inheritdoc />
        public override void LGMCalculateModelValue(Vector zeta, Vector alpha)
        {
            throw new NotImplementedException("Not currently implemented.");
        }

        /// <inheritdoc />
        public override void SolveForZeta(Vector zeta, DoubleCurveGeneral b, Vector alpha, Vector highBracket, Vector highBracketSet, double tolerance, int maxIterations, Vector successScenario, ErrorList errors)
        {
            throw new NotImplementedException("Not currently implemented.");
        }

        /// <inheritdoc />
        public override void PrepareMarketVolForValuation(IInterestRate forecastRate, double t, PriceFactorList pfl, string volatilityID)
        {
            // Else-branch (nothing to do): if the implied volatility is unset, leave it unset. The cap will use the user-supplied volatility price factor directly.
            if (t > 0.0 || t <= 0.0 && Market_Implied_Volatility[0] > 0.0)
            {
                // Put the market implied vol into the price factor list and register it
                AddVolPriceFactorToList<InterestRateVol, ScenarioInterestRateVol>(t, pfl);
                AddVolPriceFactorToList<InterestYieldVol, ScenarioInterestYieldVol>(t, pfl);
            }
        }

        /// <inheritdoc />
        public override IRBaseDealSkin PrepareForMarketValuation(IInterestRate forecastRate, IInterestRate discountRate, double t, PriceFactorList pfl, string volatilityID, VectorScopedCache.Scope cache)
        {
            var deal = base.PrepareForMarketValuation(forecastRate, discountRate, t, pfl, volatilityID, cache);

            Vector strike = cache.Get();
            GetStrike(strike);

            // Rebuilding to set the swap rate.
            ((CapDeal)CalibrationDeal).Cap_Rate = strike[0] * Percentage.OverPercentagePoint;

            var errors = new ErrorList();
            CalibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, pfl.CalendarData, pfl.StaticData));

            return deal;
        }

        /// <summary>
        /// Returns the ATM strike for the cap.
        /// </summary>
        protected override void CalculateATMStrike(Vector vout, IInterestRate forecastRate, double t, DateList dates, CFFixedInterestListDeal fixedList, CFFloatingInterestListDeal floatingList)
        {
            using (var cache = Vector.Cache(forecastRate.GetParent().NumScenarios))
            {
                var atmStrikeNumerator = cache.GetClear();
                var atmStrikeDenominator = cache.GetClear();

                int count = floatingList.Cashflows.Count();
                for (int i = 0; i < count; i++)
                {
                    var cf = floatingList.Cashflows[i];
                    var reset = cf.Resets[0];

                    double tObs = CalcUtils.DaysToYears(reset.Reset_Date - fValuationDate);
                    double tStart = CalcUtils.DaysToYears(reset.Rate_Start_Date - fValuationDate);
                    double tEnd = CalcUtils.DaysToYears(reset.Rate_End_Date - fValuationDate);

                    var yearFraction = reset.Rate_Year_Fraction;

                    Vector liborRate = cache.Get();
                    InterestRateUtils.LiborRate(liborRate, forecastRate, t, tObs, tStart, tEnd, yearFraction);

                    int discountIndex = dates.FindLastIndex(date => date == cf.Payment_Date);
                    atmStrikeNumerator.Add(cf.Accrual_Year_Fraction * fDiscountFactors[discountIndex] * liborRate);
                    atmStrikeDenominator.Add(cf.Accrual_Year_Fraction * fDiscountFactors[discountIndex]);
                }

                vout.AssignQuotient(atmStrikeNumerator, atmStrikeDenominator);
            }
        }

        /// <summary>
        /// Create Cap.
        /// </summary>
        protected override IRBaseDealSkin CreateDeal(IInterestRate discountRate, IInterestRate forecastRate, string volatilityID, double capRate)
        {
            string volID = ScenarioIndex.HasValue && GetMarketImpliedVolAtScenario() > 0.0
                ? InstrumentIdentifier()
                : (string.IsNullOrEmpty(volatilityID) ? forecastRate.GetCurrency() : volatilityID);
            
            // Make the deal
            return new CapDeal
            {
                Reference = InstrumentIdentifier(),
                Currency = discountRate.GetCurrency(),
                Effective_Date = fExpiryDate,
                Maturity_Date = fMaturityDate,
                Payment_Interval = Floating_Frequency,
                Discount_Rate = discountRate.GetID().ToString(),
                Forecast_Rate = forecastRate.GetID().ToString(),
                Principal = 1.0,
                Cap_Rate = capRate,
                Discount_Rate_Volatility = volID,
                Forecast_Rate_Volatility = volID,
                Index_Offset = Index_Offset,
                Accrual_Day_Count = Day_Count,
                Index_Day_Count = Day_Count,
                Accrual_Calendars = Holiday_Calendar,
                Payment_Calendars = Holiday_Calendar,
                Index_Calendars = Holiday_Calendar,
                Index_Publication_Calendars = Holiday_Calendar
            };
        }

        /// <inheritdoc />
        protected override void SetDates(IHolidayCalendar calendar)
        {
            // We have to overwrite these because 'Expiry' is set to 'Expiry (user-supplied) + Tenor' for caps
            fExpiryDate = DateAdjuster.Add(fValuationDate, Period.ValueToTerm(Expiry - Tenor));
            fMaturityDate = DateAdjuster.Add(fValuationDate, Period.ValueToTerm(Expiry));
        }

        /// <inheritdoc />
        protected override double DoGetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex)
        {
            throw new NotImplementedException("Not currently implemented.");
        }
    }

    /// <summary>
    /// Swaption instrument for calibration.
    /// </summary>
    [Serializable]
    public abstract class CalibrationSwaptionBase : CalibrationInstrumentBase
    {
        protected Vector[] fCashflows; // cashflow amounts
        protected double fStartDate;

        /// <summary>
        /// Construct swaption from start, tenor and frequency. 
        /// </summary>
        protected CalibrationSwaptionBase(Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, double weight, bool isPayer, DayCount dayCount, int indexOffset, string holidayCalendar, VectorScopedCache.Scope cache)
            : base(start, tenor, fixedFrequency, floatingFrequency, marketVolatility, volType, weight, dayCount, indexOffset, holidayCalendar, cache)
        {
            if (fixedFrequency <= 0.0 || tenor < fixedFrequency)
                throw new AnalyticsException(string.Format("Invalid calibration instrument: start = {0}, tenor = {1}, fixed frequency = {2}, floating frequency = {3}.", start, tenor, fixedFrequency, floatingFrequency));

            PayerReceiverSign = isPayer ? 1 : -1;
        }

        /// <summary>
        /// Sign that is +1 for a payer swaption or -1 for receiver swaption.
        /// </summary>
        protected int PayerReceiverSign { get; }

        /// <inheritdoc />
        public override IRBaseDealSkin PrepareForMarketValuation(IInterestRate forecastRate, IInterestRate discountRate, double t, PriceFactorList pfl, string volatilityID, VectorScopedCache.Scope cache)
        {
            var deal = base.PrepareForMarketValuation(forecastRate, discountRate, t, pfl, volatilityID, cache);

            // Set the swap rate.
            Vector swapRate = cache.Get();
            GetStrike(swapRate);
            ((SwaptionDeal)CalibrationDeal).Swap_Rate = swapRate[0] * Percentage.OverPercentagePoint;

            var errors = new ErrorList();
            CalibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, pfl.CalendarData, pfl.StaticData));

            // Calculate cashflows
            fCashflows = new Vector[fNumberOfCoupons];

            for (int i = 0; i < fNumberOfCoupons; i++)
            {
                fCashflows[i] = cache.Get();
                fCashflows[i].Assign(swapRate * (fTimes[i + 1] - fTimes[i]));
            }

            fCashflows[fNumberOfCoupons - 1].Add(1.0);

            return deal;
        }

        /// <inheritdoc />
        public override void PrepareMarketVolForValuation(IInterestRate forecastRate, double t, PriceFactorList pfl, string volatilityID)
        {
            // Set the market implied volatility from the price factor list if market implied vol is not specified on the instrument
            if (Market_Implied_Volatility.Sum() <= CalcUtils.TINY)
            {
                using (var cache = Vector.CacheLike(Market_Implied_Volatility))
                {
                    var vol = InterestVolBase.Get<IInterestYieldVol>(pfl, volatilityID, forecastRate.GetCurrency());
                    
                    var strikeRate = cache.Get();
                    GetStrike(strikeRate);
                    GetVolatility(Market_Implied_Volatility, vol, Atm_Strike, strikeRate, Expiry, Tenor, t);

                    Market_Implied_Volatility_Type = vol.GetDistributionType();
                }
            }

            // Put the market implied volatility value into its own price factor with a scenario model attached.
            AddVolPriceFactorToList<InterestYieldVol, ScenarioInterestYieldVol>(t, pfl);
        }

        /// <summary>
        /// Create swaption.
        /// </summary>
        protected override IRBaseDealSkin CreateDeal(IInterestRate discountRate, IInterestRate forecastRate, string volatilityID, double strikeRate)
        {
            // Make the deal
            return new SwaptionDeal
            {
                Reference = InstrumentIdentifier(),
                Currency = discountRate.GetCurrency(),
                Discount_Rate = discountRate.GetID().ToString(),
                Forecast_Rate = forecastRate.GetID().ToString(),
                Forecast_Rate_Volatility = InstrumentIdentifier(),
                Principal = 1.0,
                Option_Expiry_Date = fExpiryDate,
                Settlement_Date = fExpiryDate,
                Swap_Effective_Date = fStartDate,
                Swap_Maturity_Date = fMaturityDate,
                Pay_Frequency = Fixed_Frequency,
                Receive_Frequency = Floating_Frequency,
                Swap_Rate = strikeRate,
                Pay_Day_Count = Day_Count,
                Receive_Day_Count = Day_Count,
                Index_Day_Count = Day_Count,
                Index_Offset = Index_Offset,
                Pay_Calendars = Holiday_Calendar,
                Pay_Payment_Calendars = Holiday_Calendar,
                Receive_Calendars = Holiday_Calendar,
                Receive_Payment_Calendars = Holiday_Calendar,
                Index_Calendars = Holiday_Calendar,
                Index_Publication_Calendars = Holiday_Calendar
            };
        }
    }

    /// <summary>
    /// Swaption instrument for calibration.
    /// </summary>
    [Serializable]
    public class CalibrationSwaption : CalibrationSwaptionBase
    {
        /// <summary>
        /// Construct swaption from start, tenor and frequency. 
        /// </summary>
        public CalibrationSwaption(Period start, Period tenor, Period fixedFrequency, Period floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, DayCount dayCount, int indexOffset, string holidayCalendar, VectorScopedCache.Scope cache, double weight = 1.0, bool isPayer = true)
            : base(start, tenor, fixedFrequency, floatingFrequency, marketVolatility, volType, weight, isPayer, dayCount, indexOffset, holidayCalendar, cache)
        {
        }

        /// <inheritdoc />
        public override IValidate CreateModelValidation(double[] modelParametersArray)
        {
            return new HW1FactorParameters(modelParametersArray);
        }

        /// <summary>
        /// Calculate the PVBP value from fixed cashflows.
        /// </summary>
        internal static void CalculatePVBP(Vector vout, CFFixedInterestList cashflows, DateList dates, Vector[] discountFactors)
        {
            Ensure.ArgumentNotNull(vout, nameof(vout));
            Ensure.ArgumentNotNull(cashflows, nameof(cashflows));
            Ensure.ArgumentNotNull(dates, nameof(dates));
            Ensure.ArgumentNotNull(discountFactors, nameof(discountFactors));

            if (dates.Count != discountFactors.Length)
                throw new ArgumentException("There should be exactly one discount factor corresponding to each date.");

            vout.Clear();

            foreach (var cf in cashflows)
            {
                int dateIndex = dates.FindLastIndex(date => date == cf.Payment_Date);
                if (dateIndex == -1)
                    throw new AnalyticsException($"Discount factor is not provided for payment date {cf.Payment_Date}");

                vout.AddProduct(cf.Accrual_Year_Fraction, discountFactors[dateIndex]);
            }
        }

        /// <summary>
        /// Calculate the floating leg PV from floating cashflows.
        /// </summary>
        internal static void CalculateFloatingLegPV(Vector vout, CFFloatingInterestList cashflows, IInterestRate forecastRate, double t, 
            DateList dates, Vector[] discountFactors, TDate valuationDate)
        {
            Ensure.ArgumentNotNull(vout, nameof(vout));
            Ensure.ArgumentNotNull(cashflows, nameof(cashflows));
            Ensure.ArgumentNotNull(forecastRate, nameof(forecastRate));
            Ensure.ArgumentNotNull(dates, nameof(dates));
            Ensure.ArgumentNotNull(discountFactors, nameof(discountFactors));

            if (dates.Count != discountFactors.Length)
                throw new ArgumentException("There should be exactly one discount factor corresponding to each date.");

            vout.Clear();

            foreach (var cf in cashflows)
            {
                if (cf.Resets == null)
                    throw new AnalyticsException("Resets of cashflow cannot be null.");

                if (cf.Resets.Count != 1)
                    throw new AnalyticsException($"Cash flow with exactly one reset is expected. But encountered {cf.Resets.Count} resets.");

                var reset = cf.Resets[0];
                if (reset == null)
                    throw new AnalyticsException("Reset on cashflow cannot be null.");

                double tObs = CalcUtils.DaysToYears(reset.Reset_Date - valuationDate);
                double tStart = CalcUtils.DaysToYears(reset.Rate_Start_Date - valuationDate);
                double tEnd = CalcUtils.DaysToYears(reset.Rate_End_Date - valuationDate);
                var yearFraction = reset.Rate_Year_Fraction;

                using (var cache = Vector.Cache(forecastRate.GetParent().NumScenarios))
                {
                    Vector liborRate = cache.Get();
                    InterestRateUtils.LiborRate(liborRate, forecastRate, t, tObs, tStart, tEnd, yearFraction);
                    int discountFactorIndex = dates.FindLastIndex(date => date == cf.Payment_Date);
                    if (discountFactorIndex == -1)
                        throw new AnalyticsException($"Discount factor is not provided for payment date {cf.Payment_Date}");

                    vout.Add(cf.Accrual_Year_Fraction * discountFactors[discountFactorIndex] * liborRate);
                }
            }
        }

        /// <summary>
        /// Returns the ATM strike for the swaption.
        /// </summary>
        protected override void CalculateATMStrike(Vector vout, IInterestRate forecastRate, double t, DateList dates, CFFixedInterestListDeal fixedList, CFFloatingInterestListDeal floatingList)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                var atmStrikeNumerator = cache.GetClear();
                var atmStrikeDenominator = cache.GetClear();

                // Calculate the ATM strike numerator using floating cashflows
                CalculateFloatingLegPV(atmStrikeNumerator, floatingList.Cashflows, forecastRate, t, dates, fDiscountFactors, fValuationDate);

                // Calculate the ATM strike denominator using fixed cashflows
                CalculatePVBP(atmStrikeDenominator, fixedList.Cashflows, dates, fDiscountFactors);

                vout.AssignQuotient(atmStrikeNumerator, atmStrikeDenominator);
            }
        }

        /// <inheritdoc />
        protected override void SetSwapRate(Vector swapRate, Valuation val)
        {
            var swaptionValuation = val as SwaptionValuation;

            if (swaptionValuation != null)
            {
                swaptionValuation.SetSwapRate(swapRate);
                return;
            }

            var hwSwaptionValuation = val as SwaptionHullWhiteValuation;

            if (hwSwaptionValuation != null)
            {
                hwSwaptionValuation.SetSwapRate(swapRate);
                return;
            }

            throw new ArgumentException("The valuation must be a SwaptionValuation or a SwaptionHullWhiteValuation.", nameof(val));
        }

        /// <inheritdoc />
        protected override void SetDates(IHolidayCalendar calendar)
        {
            fExpiryDate = DateAdjuster.Add(fValuationDate, Period.ValueToTerm(Expiry));
            fStartDate = DateAdjuster.Add(fExpiryDate, new Term(Index_Offset), calendar);
            fMaturityDate = DateAdjuster.Add(fStartDate, Period.ValueToTerm(Tenor));
        }

        /// <summary>
        /// Get the upper bracket estimate using Hagan's approximation for zeta for an ATM swaption.
        /// </summary>
        protected override double DoGetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex)
        {
            double factor1 = 0.0;
            double factor2 = 0.0;
            double b0 = LGMModelParameters.GetB(fTimes[0], b, alpha);
            for (int i = 0; i < fNumberOfCoupons; ++i)
            {
                factor1 += (fTimes[i + 1] - fTimes[i]) * fDiscountFactors[i + 1][scenarioIndex];
                factor2 += fCashflows[i][scenarioIndex] * (LGMModelParameters.GetB(fTimes[i + 1], b, alpha) - b0) * fDiscountFactors[i + 1][scenarioIndex];
            }

            double absoluteVol = Market_Implied_Volatility[scenarioIndex];
            if (Market_Implied_Volatility_Type == ProbabilityDistribution.Lognormal)
                absoluteVol *= Atm_Strike[scenarioIndex];

            return CalcUtils.Sqr(absoluteVol * factor1 / factor2) * Expiry;
        }
    }

    /// <summary>
    /// Swaption instrument for calibration.
    /// </summary>
    [Serializable]
    public class CalibrationSwaptionG2PlusPlus : CalibrationSwaptionBase
    {
        public const DayCount DefaultDayCount = DayCount.ACT_365;
        public const int DefaultIndexOffset = 0;
        public const string DefaultCalendar = "";

        private GaussHermiteNormalQuadrature fQuadrature;
        private double fGuess;

        /// <summary>
        /// Construct swaption from start, tenor and frequency. 
        /// </summary>
        /// <param name="start">Time to start and expiry of swaption.</param>
        /// <param name="tenor">Length of underlying swap.</param>
        /// <param name="fixedFrequency">Fixed side frequency of swap.</param>
        /// <param name="floatingFrequency">Floating side frequency of swap.</param>
        /// <param name="weight">Weight associated with swaption.</param>
        /// <param name="isPayer">Flag for payer swaption.</param>
        /// <param name="marketVolatility">Implied market volatility.</param>
        public CalibrationSwaptionG2PlusPlus(double start, double tenor, double fixedFrequency, double floatingFrequency, Vector marketVolatility, ProbabilityDistribution volType, double weight, bool isPayer, VectorScopedCache.Scope cache)
            : base(start, tenor, fixedFrequency, floatingFrequency, marketVolatility, volType, weight, isPayer, DefaultDayCount, DefaultIndexOffset, DefaultCalendar, cache)
        {
        }

        /// <summary>
        /// Prepare the instrument for valuation.
        /// </summary>
        /// <remarks>
        /// TO DO: this method repeats the work done in base.PrepareForValuation in a slightly different way.
        /// </remarks>
        public override IRBaseDealSkin PrepareForMarketValuation(IInterestRate forecastRate, IInterestRate discountRate, double t, PriceFactorList pfl, string volatilityID, VectorScopedCache.Scope cache)
        {
            var deal = base.PrepareForMarketValuation(forecastRate, discountRate, t, pfl, volatilityID, cache);

            fTimes = new double[fNumberOfCoupons + 1];
            for (int i = 0; i <= fNumberOfCoupons; ++i)
            {
                fTimes[i] = Expiry + Fixed_Frequency * i;
            }

            fDiscountFactors = new Vector[fNumberOfCoupons + 1];
            Vector discountRateVector = cache.Get();

            for (int i = 0; i < fNumberOfCoupons + 1; i++)
            {
                discountRate.GetValue(discountRateVector, t, t + fTimes[i]);
                fDiscountFactors[i] = cache.Get();
                fDiscountFactors[i].Assign(discountRateVector);
            }

            using (var localCache = Vector.CacheLike(Atm_Strike))
            {
                // Calculate the ATM Strike
                Vector atmStrikeNumerator = localCache.GetClear();
                Vector atmStrikeDenominator = localCache.GetClear();

                for (int i = 0; i < fNumberOfCoupons; i++)
                {
                    double tenor = fTimes[i + 1] - fTimes[i];

                    Vector fwdRate = localCache.Get();
                    GetLiborRate(fwdRate, forecastRate, fTimes[i], fTimes[i + 1], t);

                    atmStrikeNumerator.Add(tenor * fDiscountFactors[i + 1] * fwdRate);
                    atmStrikeDenominator.Add(tenor * fDiscountFactors[i + 1]);
                }

                Atm_Strike.AssignQuotient(atmStrikeNumerator, atmStrikeDenominator);

                // Set swap rate for the deal.
                Vector strike = cache.Get();
                GetStrike(strike);
                ((SwaptionDeal)CalibrationDeal).Swap_Rate = strike[0] * Percentage.OverPercentagePoint;

                var errors = new ErrorList();
                CalibrationDeal.BuildIfValid(new DealSkin.BuildParameters(errors, pfl.CalendarData, pfl.StaticData));

                // Pre-compute c[i]
                for (int i = 0; i < fNumberOfCoupons; ++i)
                    fCashflows[i].Assign(strike * (fTimes[i + 1] - fTimes[i]));

                fCashflows[fNumberOfCoupons - 1].Add(1.0);
            }

            return deal;
        }

        /// <summary>
        /// Setup the quadrature.
        /// </summary>
        public void SetQuadratureCalculator(int numIntegrationPoints)
        {
            fQuadrature = new GaussHermiteNormalQuadrature(Math.Max(numIntegrationPoints, 3));
        }

        /// <summary>
        /// Calculate the value of the instrument under the LGM model.
        /// </summary>
        public override void LGMCalculateModelValue(Vector zeta, Vector alpha)
        {
            throw new NotImplementedException("LGM model cannot currently be used in conjunction with G2++");
        }

        /// <inheritdoc />
        public override void SolveForZeta(Vector zeta, DoubleCurveGeneral b, Vector alpha, Vector highBracket, Vector highBracketSet, double tolerance, int maxIterations, Vector successScenario, ErrorList errors)
        {
            throw new NotImplementedException("LGM model cannot currently be used in conjunction with G2++");
        }

        /// <summary>
        /// Create an object containing the models parameters.
        /// </summary>
        public override IValidate CreateModelValidation(double[] modelParametersArray)
        {
            return new HW2FactorParameters(modelParametersArray);
        }

        /// <summary>
        /// Calculate the value of the instrument under the Hull-White 2-Factor model.
        /// </summary>
        public override void HWCalculateModelValue(object modelParameters)
        {
            if (!ScenarioIndex.HasValue)
                throw new AnalyticsException("Scenario index cannot be null.");

            var parameters = modelParameters as HW2FactorParameters ?? new HW2FactorParameters((HullWhite2FactorModelParameters)modelParameters);

            if (!parameters.Validate() || fTimes[0] <= 0.0)
            {
                Model_Value.Clear();
                return;
            }

            // Since T = t_0
            const int IndexT = 0;
            double timeT = fTimes[IndexT];
            double expMinusAlpha1T = Math.Exp(-parameters.Alpha1 * timeT);
            double expMinusAlpha2T = Math.Exp(-parameters.Alpha2 * timeT);

            double vol1 = parameters.Sigma1 * Math.Sqrt((1 - expMinusAlpha1T * expMinusAlpha1T) / (2 * parameters.Alpha1));
            double vol2 = parameters.Sigma2 * Math.Sqrt((1 - expMinusAlpha2T * expMinusAlpha2T) / (2 * parameters.Alpha2));
            double correl = (1 - expMinusAlpha1T * expMinusAlpha2T) * parameters.Rho * parameters.Sigma1 * parameters.Sigma2 / ((parameters.Alpha1 + parameters.Alpha2) * vol1 * vol2);

            var integrandParameters = new IntegrandParameters
            {
                Sign = PayerReceiverSign,
                Alpha1 = parameters.Alpha1,
                Alpha2 = parameters.Alpha2,
                Sigma1 = parameters.Sigma1,
                Sigma2 = parameters.Sigma2,
                Vol1 = vol1,
                Vol2 = vol2,
                Correl = correl,
                Cashflows = fCashflows,
                Times = fTimes,
                DiscountFactors = fDiscountFactors,
                Guess = fGuess,
                NumberOfCoupons = fNumberOfCoupons,
                MaxIterationsNewtonRaphson = Max_Iteration_Newton_Raphson_Method,
                ThresholdNewtonRaphson = Threshold_Newton_Raphson_Method,
                ScenarioIndex = ScenarioIndex.Value
            };

            // Compute integral using Gauss-Hermite method.
            integrandParameters.Guess = 0.0;
            Vector integralQuadrature = Vector.Create(1);
            CalcUtils.GaussianQuadratureIntegral(integralQuadrature, ComputeIntegrandG2PlusPlus, integrandParameters, fQuadrature);

            // Initial estimate for Newton-Raphson calculation.
            fGuess = integrandParameters.Guess;

            Model_Value[ScenarioIndex.Value] = PayerReceiverSign * fDiscountFactors[IndexT][ScenarioIndex.Value] * integralQuadrature[0];
        }

        /// <inheritdoc />
        protected override void SetDates(IHolidayCalendar calendar)
        {
            fExpiryDate = DateAdjuster.Add(fValuationDate, Period.ValueToTerm(Expiry));
            fStartDate = fExpiryDate;
            fMaturityDate = DateAdjuster.Add(fExpiryDate, Period.ValueToTerm(Tenor));
        }

        /// <inheritdoc />
        protected override double DoGetZetaHighBracketEstimate(DoubleCurveGeneral b, double alpha, int scenarioIndex)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Compute the integrand to be used in the integration.
        /// </summary>
        private static void ComputeIntegrandG2PlusPlus(Vector integrand, double z, IntegrandParameters integrandParameters)
        {
            double rho = integrandParameters.Correl;
            double kappa = Math.Sqrt(1.0 - rho * rho);
            double overDf = 1.0 / integrandParameters.DiscountFactors[0][integrandParameters.ScenarioIndex]; 

            double[] czdf = new double[integrandParameters.NumberOfCoupons];
            double[] kappaV2 = new double[integrandParameters.NumberOfCoupons];
            for (int i = 0; i < integrandParameters.NumberOfCoupons; ++i)
            {
                double period = integrandParameters.Times[i + 1] - integrandParameters.Times[0];
                double v1 = integrandParameters.Vol1 * B(period, integrandParameters.Alpha1);
                double v2 = integrandParameters.Vol2 * B(period, integrandParameters.Alpha2);
                double v = v1 + rho * v2;
                czdf[i] = integrandParameters.Cashflows[i][integrandParameters.ScenarioIndex] * Math.Exp(-v * (0.5 * v + z)) * integrandParameters.DiscountFactors[i + 1][integrandParameters.ScenarioIndex] * overDf;
                kappaV2[i] = kappa * v2;
            }

            double ystar = SolveForKG2PlusPlusSwaptionPricing(czdf, kappaV2, integrandParameters);
            double sum = CalcUtils.N(-integrandParameters.Sign * ystar);
            for (int i = 0; i < integrandParameters.NumberOfCoupons; ++i)
                sum -= czdf[i] * CalcUtils.N(-integrandParameters.Sign * (ystar + kappaV2[i]));

            integrand.Assign(sum);
        }

        /// <summary>
        /// Calculate a solution using Newton-Raphson of:
        /// Sum_over{i}(c[i] * exp(-0.5 * v[i] * v[i] - v[i] * y)) = 1.
        /// </summary>
        private static double SolveForKG2PlusPlusSwaptionPricing(double[] c, double[] v, IntegrandParameters parameters)
        {
            int count = 0;
            double yEstimate = parameters.Guess;

            while (count < parameters.MaxIterationsNewtonRaphson)
            {
                ++count;

                double value = -1.0;
                double deriv = 0.0;
                for (int i = 0; i < parameters.NumberOfCoupons; ++i)
                {
                    double factor = c[i] * Math.Exp(-v[i] * (0.5 * v[i] + yEstimate));
                    value += factor;
                    deriv -= v[i] * factor;
                }

                if (CalcUtils.IsTiny(value))
                    break;

                double previousEstimate = yEstimate;
                if (!CalcUtils.IsTiny(deriv))
                {
                    yEstimate -= value / deriv;
                }
                else
                {
                    // A stationary point has been reached.
                    return yEstimate;
                }

                if (Math.Abs(yEstimate - previousEstimate) < parameters.ThresholdNewtonRaphson)
                    break;
            }

            parameters.Guess = yEstimate;
            return yEstimate;
        }

        /// <summary>
        /// Parameters required for computing integrand.
        /// </summary>
        private class IntegrandParameters
        {
            public int Sign { get; set; }

            public double Vol1 { get; set; }

            public double Vol2 { get; set; }

            public double Correl { get; set; }

            public double Alpha1 { get; set; }

            public double Alpha2 { get; set; }

            public double Sigma1 { get; set; }

            public double Sigma2 { get; set; }

            public double Guess { get; set; }

            public Vector[] Cashflows { get; set; }

            public double[] Times { get; set; }

            public Vector[] DiscountFactors { get; set; }

            public int NumberOfCoupons { get; set; }

            public int MaxIterationsNewtonRaphson { get; set; }

            public double ThresholdNewtonRaphson { get; set; }

            public int ScenarioIndex { get; set; }
        }

        /// <summary>
        /// Hull-White 2 Factor Parameters class.
        /// </summary>
        /// <remarks> Simply stores the (scalar) parameters in order to be used in the optimization program.</remarks>
        [Serializable]
        private class HW2FactorParameters : IValidate
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="HW2FactorParameters"/> class.
            /// </summary>
            public HW2FactorParameters(double[] modelParametersArray)
            {
                Alpha1 = modelParametersArray[0];
                Alpha2 = modelParametersArray[1];
                Sigma1 = modelParametersArray[2];
                Sigma2 = modelParametersArray[3];
                Rho = modelParametersArray[4];
            }

            /// <summary>
            /// Initializes a new instance of the <see cref="HW2FactorParameters"/> class.
            /// </summary>
            public HW2FactorParameters(HullWhite2FactorModelParameters parameters)
            {
                Alpha1 = parameters.Alpha_1;
                Alpha2 = parameters.Alpha_2;
                Sigma1 = parameters.Sigma_1.Y[0];
                Sigma2 = parameters.Sigma_2.Y[0];
                Rho = parameters.Correlation;
            }

            public double Alpha1 { get; set; }

            public double Sigma1 { get; set; }

            public double Alpha2 { get; set; }

            public double Sigma2 { get; set; }

            public double Rho { get; set; }

            /// <summary>
            /// Validates the models parameters based on the specified threshold for zero.
            /// </summary>
            public bool Validate(double threshold = 0.0)
            {
                return Sigma1 > threshold && Alpha1 >= threshold && Sigma2 > threshold && Alpha2 >= threshold && Rho <= 1.0 && Rho >= -1.0;
            }
        }
    }
}