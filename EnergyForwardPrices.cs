using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// The method for generating the tenors points.
    /// </summary>
    public enum EnergyTenorPointGeneration
    {
        /// <summary>
        /// Tenors are taken from the deal expiries.
        /// </summary>
        Deal_Expiries,

        /// <summary>
        /// Tenors are taken to be the last day of each month.
        /// </summary>
        Month_Ends,

        /// <summary>
        /// Tenors are taken to be the midpoint of each delivery period.
        /// </summary>
        /// <remarks>
        /// This was originally seen in a calculation by Bayer, who have requested an Energy bootstrapper as a funded change.
        /// </remarks>
        Delivery_Period_Mid_Points,

        /// <summary>
        /// Tenors are taken to be those directly specified by the user.
        /// </summary>
        User_Defined
    }

    /// <summary>
    /// Represents a series of quotes for constructing an Energy Forward Price curve.
    /// </summary>
    [Serializable]
    public class EnergyForwardPrices : CurveFittingDealCurve
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <remarks>
        /// Parameterless constructor required when creating instance from the factory using <see cref="Activator.CreateInstance(System.Type)"/> .
        /// </remarks>
        public EnergyForwardPrices()
        {
        }

        /// <summary>
        /// Intializes a new instance, as a copy of another instance.
        /// </summary>
        /// <param name="other">
        /// The energy curve that is to be copied.
        /// </param>
        public EnergyForwardPrices(EnergyForwardPrices other)
            : base(other)
        {
            Ensure.ArgumentNotNull(other, "other");

            Currency = other.Currency;
            Buy_Sell = other.Buy_Sell;
            Delivery_Calendar = other.Delivery_Calendar;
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
        /// The side of the underlying contracts (long or short).
        /// </summary>
        public BuySell Buy_Sell
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the delivery calendar (which specifies on what days the energy is delivered).
        /// </summary>
        /// <remarks>
        /// This might be all days (24/7) for a standard electricity contract,
        /// or working days (12/5) for a peak electricity contract.
        /// </remarks>
        public string Delivery_Calendar
        {
            get;
            set;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Pseudo property necessary to support archiving.
        /// </remarks>
        [TimeSeriesData(HistoricalName = "Energy Forward Prices")]
        [Browsable(false)]
        public override BenchmarkDealCurve ForArchive
        {
            get
            {
                return this;
            }
        }

        /// <inheritdoc />
        public override MarketPrice Clone()
        {
            return new EnergyForwardPrices(this);
        }

        /// <inheritdoc />
        public override void CopyTo(MarketPrice other)
        {
            Ensure.ArgumentNotNull(other, "other");

            base.CopyTo(other);
            var energyForwardPrices = (EnergyForwardPrices)other;
            energyForwardPrices.Currency = Currency;
            energyForwardPrices.Buy_Sell = Buy_Sell;
            energyForwardPrices.Delivery_Calendar = Delivery_Calendar;
        }
    }

    /// <summary>
    /// Defines a contract point for the energy curve.
    /// </summary>
    [Serializable]
    [BenchmarkDealCurvePointUsage(curveType: typeof(EnergyForwardPrices), dealType: typeof(EnergyFuture), descriptorType: PointDescriptorType.EnergyFutureQuote)]
    public class EnergyForwardContractPoint : CurveFittingPoint<EnergyFuture>
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public EnergyForwardContractPoint()
        {
            fBenchmarkDeal = new EnergyFuture();
        }

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="parentCurve">The parent energy curve of this point.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        public EnergyForwardContractPoint(IPointDescriptor descriptor, EnergyForwardPrices parentCurve)
            : base(descriptor, parentCurve)
        {
            fBenchmarkDeal = new EnergyFuture();
            fBenchmarkDeal.Delivery_Calendar = parentCurve.Delivery_Calendar;

            // If we recognize the quote string we initialize some relevant deal properties.
            TDate deliveryStartDate;
            TDate deliveryEndDate;
            string standardizedQuoteString;
            if (EnergyFutureQuoteStringUtilities.TryParseQuoteString(descriptor.Description, out standardizedQuoteString, out deliveryStartDate, out deliveryEndDate))
            {
                fBenchmarkDeal.First_Delivery_Date = deliveryStartDate;
                fBenchmarkDeal.Last_Delivery_Date = deliveryEndDate;
                fBenchmarkDeal.Expiry_Date = deliveryEndDate;
                fBenchmarkDeal.Settlement_Date = deliveryEndDate;
            }
        }

        /// <summary>
        /// Gets or sets the quoted market value associated with this point.  
        /// </summary>
        [TimeSeriesData]
        public override double Quoted_Market_Value
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override string QuoteType()
        {
            return "Energy Futures Contract";
        }

        /// <inheritdoc />
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}:{2} {3} {4}", QuoteType(), fBenchmarkDeal.Currency, fBenchmarkDeal.Energy, fBenchmarkDeal.First_Delivery_Date, fBenchmarkDeal.Last_Delivery_Date);
        }

        /// <inheritdoc />
        public override void SetInvariants(IBenchmarkDealCurve parentCurve)
        {
            Ensure.ArgumentNotNull(parentCurve, "parentCurve");

            var parentEnergyCurve = (EnergyForwardPrices)parentCurve;
            fBenchmarkDeal.Energy = parentEnergyCurve.ID.ID;
            fBenchmarkDeal.Currency = parentEnergyCurve.Currency;
            fBenchmarkDeal.Buy_Sell = parentEnergyCurve.Buy_Sell;
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="parentCurve">The parent curve of this point.</param>
        public override void SetDefaults(IBenchmarkDealCurve parentCurve)
        {
            Ensure.ArgumentNotNull(parentCurve, "parentCurve");

            fBenchmarkDeal.Units = 1.0;
            fBenchmarkDeal.Contract_Size = 1.0;
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            Ensure.ArgumentNotNull(propertyInfo, "propertyInfo");

            base.AddDealPropertiesInfo(propertyInfo);

            propertyInfo.Add(new CurvePointDealPropertyInfo("Currency", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Buy_Sell", false, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Units", false, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Contract", false, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Price", false, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Energy", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Delivery_Calendar", true, false, false));
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            // The only thing we might do is set the deal dates (settle/expiry/delivery), but these are editable by the user, and thus only initialized in the constructor.
            fBenchmarkDeal.Reference = Descriptor;
            return true;
        }
    }

    /// <summary>
    /// MDO bootstrapper implementation for Energy Futures Prices.
    /// </summary>
    public class EnergyForwardPriceBootstrapper : Bootstrapper
    {
        /// <summary>
        /// Type name for Energy Forward Price risk data.
        /// </summary>
        private readonly CurveFitter fCurveFitter = new CurveFitter();
        private ValuationList fValuationList;
        private ErrorList fErrors;
        
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public EnergyForwardPriceBootstrapper()
        {
            Parametric_Options               = new ParametricOptions();
            Piecewise_Linear_Options         = new EnergyPiecewiseLinearOptions();
            Curve_Type                       = FittedCurveType.Piecewise_Linear;
            Target_Curve_Tenor_Generation    = EnergyTenorPointGeneration.Month_Ends;
            User_Defined_Target_Curve_Tenors = string.Empty;
        }

        /// <inheritdoc />
        public override Type MarketDataType
        {
            get
            {
                return typeof(EnergyForwardPrices);
            }
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get
            {
                return typeof(ForwardPrice);
            }
        }

        /// <summary>
        /// Flag indicating whether we allow the user to specify how we specify the target tenors.
        /// </summary>
        public EnergyTenorPointGeneration Target_Curve_Tenor_Generation
        {
            get;
            set;
        }

        /// <summary>
        /// A collection of target tenors defined by the user (relative to the base date).
        /// </summary>
        public string User_Defined_Target_Curve_Tenors
        {
            get;
            set;
        }

        /// <summary>
        /// Flag indicating what kind of curve we wish to use (e.g. parametric or piece-wise linear).
        /// </summary>
        public FittedCurveType Curve_Type
        {
            get;
            set;
        }

        /// <summary>
        /// Collection of options for defining parametric behaviour.
        /// </summary>
        public ParametricOptions Parametric_Options
        {
            get;
            set;
        }

        /// <summary>
        /// Collection of options for defining piecewise linear behaviour.
        /// </summary>
        public EnergyPiecewiseLinearOptions Piecewise_Linear_Options
        {
            get;
            set;
        }

        /// <summary>
        /// Collection of curve fitting options.
        /// </summary>
        public CurvatureOptions Curvature_Options
        {
            get
            {
                return fCurveFitter.CurvatureOptions;
            }
            set
            {
                fCurveFitter.CurvatureOptions = value;
            }
        }

        /// <summary>
        /// Collection of curve fitting options.
        /// </summary>
        public OptimizationOptions Optimization_Options
        {
            get
            {
                return fCurveFitter.OptimizerOptions;
            }
            set
            {
                fCurveFitter.OptimizerOptions = value;
            }
        }

        /// <inheritdoc />
        public override void RegisterDependent(FactorID targetID, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            fErrors = new ErrorList();

            // Todo: This try-catch block is necessary because of an MDM bug (confirmed by Yingke) where the PriceFactorList end date is not being populated.
            // Once the MDM bug is fixed we can remove this try-catch.
            try
            {
                fValuationList = CreateValuationList((CurveFittingDealCurve)marketPrice, priceFactorList, bootstrappingData, fErrors);
                fValuationList.RegisterFactors(priceFactorList, fErrors);
            }
            catch (AnalyticsException e)
            {
                fErrors.Add(e);
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Performs a least-squares fit of market quotes, with an optional curvature penalty.
        /// </remarks>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            Ensure.ArgumentNotNull(targetPriceFactor, "targetPriceFactor");
            Ensure.ArgumentNotNull(marketPrice, "marketPrice");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(errors, "errors");

            // Include the errors that were encountered while constructing the valuation list in RegisterDependent.
            errors.Merge(fErrors);

            var energyPrices      = (EnergyForwardPrices)marketPrice;
            var forwardPrice      = priceFactors.Get<ForwardPrice>(targetPriceFactor.GetID());
            forwardPrice.Currency = energyPrices.Currency;

            // The x-coordinates on ForwardPrice are dates. We wish to convert these to times in years (relative to the base date)
            ITenorCoordinateMapper tenorMapper = new DateToTimeMapper(priceFactors.BaseDate);
            EnergyForwardContractPoint[] dealPoints = energyPrices.PointsThatAreFlaggedForUseAndValid(priceFactors.BaseDate, priceFactors.CalendarData, priceFactors.StaticData).Cast<EnergyForwardContractPoint>().ToArray();

            if (dealPoints.Length == 0)
            {
                errors.Add(ErrorLevel.Error, string.Format("Unable to bootstrap {0}. There are no valid deal points marked for use in {1}", targetPriceFactor.GetKey(), marketPrice.ID));
                return false;
            }

            // Set up the tenors on the target ForwardPrice curve.
            // Ensure we have at least one point on the target curve.
            TDate[] targetCurveTenors = CurveFittingUtilities.GetTenors(priceFactors.BaseDate, Target_Curve_Tenor_Generation, dealPoints, User_Defined_Target_Curve_Tenors);
            if (targetCurveTenors.Length == 0)
            {
                errors.Add(ErrorLevel.Error, "No tenors on the target curve");
                return false;
            }

            // Populate the target curve with the tenors.
            CurveFittingUtilities.InitializeTargetTenorsFromDateArray(targetCurveTenors, forwardPrice.Curve);

            // Issue a warning if the user has requested a curvature penalty but there aren't enough points on the target curve to perform the calculation.
            if (Curvature_Options.Apply_Curvature_Penalty == YesNo.Yes && !CurveFittingUtilities.CanCalculateCurvature(forwardPrice.Curve))
            {
                errors.Add(ErrorLevel.Warning, string.Format("Curvature penalty disabled when fitting the curve for {0}. " +
                                                             "Need at least 3 points on the curve to calculate curvature, but the curve only has {1} point(s).",
                                                             forwardPrice.GetKey(), forwardPrice.Curve.Count));
            }

            CurveUpdater curveUpdater;
            double[] initialParameterValues;
            switch (Curve_Type)
            {
                case FittedCurveType.Parametric:
                    // We expect invalid parametric representations to be quite common, so we use a try-get pattern.
                    ParameterizedCurveUpdater parameterizedCurveUpdater;
                    if (ParameterizedCurveUpdater.TryCreateParameterizedCurveUpdater(Parametric_Options, tenorMapper, forwardPrice.Curve, errors, out parameterizedCurveUpdater))
                    {
                        curveUpdater = parameterizedCurveUpdater;
                    }
                    else
                    {
                        return false;
                    }

                    initialParameterValues = CurveFittingUtilities.GetInitialParameterValues(Parametric_Options);
                    break;

                case FittedCurveType.Piecewise_Linear:
                    TDate[] anchorTenors = CurveFittingUtilities.GetTenors(priceFactors.BaseDate, Piecewise_Linear_Options.Anchor_Point_Generation, dealPoints, Piecewise_Linear_Options.User_Defined_Anchor_Points);

                    // Ensure we have at least one anchor point in the piecewise linear representation.
                    if (anchorTenors.Length == 0)
                    {
                        errors.Add(ErrorLevel.Error, "No anchor tenors specified for the piecewise linear representation.");
                        return false;
                    }

                    curveUpdater = new PiecewiseLinearCurveUpdater(anchorTenors, forwardPrice.Curve);
                    initialParameterValues = CurveFittingUtilities.GetInitialParameterValues(Piecewise_Linear_Options, anchorTenors, dealPoints);
                    break;

                default:
                    errors.Add(ErrorLevel.Error, string.Format("Unrecognized curve type '{0}'", Curve_Type));
                    return false;
            }

            // Construct the curve fitting problem.
            var curveFittingPoints = energyPrices.GetCurveFittingPoints(priceFactors.BaseDate, priceFactors.CalendarData, priceFactors.StaticData);
            var fxRate             = priceFactors.GetInterface<IFxRate>(energyPrices.Currency);
            var curveFitProblem    = new LeastSquaresCurveFittingProblem(fValuationList, initialParameterValues, tenorMapper, priceFactors, curveFittingPoints, curveUpdater, fCurveFitter.CurvatureOptions, fxRate);

            // Run the optimization.
            if (fCurveFitter.Calculate(curveFitProblem, forwardPrice, log, errors))
            {
                // Optimization was successful.
                forwardPrice.CopyTo(targetPriceFactor);
                return true;
            }
            else
            {
                // Optimization failed.
                return false;
            }
        }

        /// <summary>
        /// Creates a valuation list for all the deals which are to be used in bootstrapping and logs errors to the supplied <see cref="ErrorList"/>.
        /// </summary>
        private static ValuationList CreateValuationList(CurveFittingDealCurve dealCurve, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData, ErrorList errorList)
        {
            var dealSkinBuildParameters = new DealSkin.BuildParameters(errorList, bootstrappingData.IssueData, priceFactorList.CalendarData, priceFactorList.StaticData);

            // We check all the points that the user would like to use.
            // If there are problems with any of these points we need to inform the user.
            // We will ignore points with problems.
            foreach (var point in dealCurve.PointsThatAreFlaggedForUse())
            {
                if (!point.TryResolve(priceFactorList.BaseDate, priceFactorList.CalendarData, priceFactorList.StaticData, errorList))
                {
                    errorList.Add(ErrorLevel.Warning, string.Format("Ignoring point '{0}' on '{1}' because it is invalid/expired.", point.Descriptor, dealCurve.ID.ToString()));
                }
            }

            // For the valuation list we use only those points that the user would like to use, and which are also valid.
            var usedPointDeals = new DealList();
            foreach (var point in dealCurve.PointsThatAreFlaggedForUseAndValid(priceFactorList.BaseDate, priceFactorList.CalendarData, priceFactorList.StaticData))
            {
                // If the underlying deal is a DealSkin we build it, hiding child items to prevent double counting in the valuation results.
                var clonedDeal = point.Deal.Clone();
                var pointDealAsDealSkin = clonedDeal as DealSkin;
                if (pointDealAsDealSkin != null)
                    pointDealAsDealSkin.TryBuild(hideChildItems: true, buildParameters: dealSkinBuildParameters);

                usedPointDeals.Add(clonedDeal);
            }

            return new ValuationList(bootstrappingData.MarketData.ValuationConfig, usedPointDeals, errorList);
        }
    }

    /// <summary>
    /// Options for use with a piecewise linear curve.
    /// </summary>
    public class EnergyPiecewiseLinearOptions : NestedPresentableObject
    {
        private double fInitialValueAtAnchorPoints;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <remarks>
        /// We set some default values.
        /// </remarks>
        public EnergyPiecewiseLinearOptions()
        {
            Anchor_Point_Generation = EnergyTenorPointGeneration.Deal_Expiries;
            Starting_Point_Value_Method = StartingPointValueCalc.Use_Linear_Regression;
            User_Defined_Anchor_Points = string.Empty;
            Initial_Value_At_Anchor_Points = 10;
        }

        /// <summary>
        /// Enumeration of the possible methods for supplying the initial point to the optimizer.
        /// </summary>
        public enum StartingPointValueCalc
        {
            User_Defined,
            Use_First_Quote,
            Use_Average_Quote,
            Use_Linear_Regression
        }

        /// <summary>
        /// Specifies how the anchor points are generated.
        /// </summary>
        public EnergyTenorPointGeneration Anchor_Point_Generation
        {
            get;
            set;
        }

        /// <summary>
        /// The user-specified anchor points.
        /// </summary>
        public string User_Defined_Anchor_Points
        {
            get;
            set;
        }

        /// <summary>
        /// Specifies how the starting point for the optimizer is determined.
        /// </summary>
        public StartingPointValueCalc Starting_Point_Value_Method
        {
            get;
            set;
        }

        /// <summary>
        /// The initial value to use for all anchor points.
        /// </summary>
        public double Initial_Value_At_Anchor_Points
        {
            get
            {
                return fInitialValueAtAnchorPoints;
            }
            set
            {
                if (value < 0.0)
                    throw new ArgumentOutOfRangeException("value", value.ToString(CultureInfo.InvariantCulture), "The initial value at the anchor points cannot be negative.");

                fInitialValueAtAnchorPoints = value;
            }
        }

        /// <summary>
        /// Returns the initial values of the parameters.
        /// </summary>
        /// <remarks>
        /// We return the square root of the initial forward price value at the anchor points.
        /// The reason is that we take the square of these value in the curve updater to avoid placing negative values into the ForwardPrice curve.
        /// </remarks>
        public double GetInitialParameterValues()
        {
            return Math.Sqrt(Initial_Value_At_Anchor_Points);
        }
    }
}
