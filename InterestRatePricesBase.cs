/// <summary>
/// Base class for interest rate prices.
/// </summary>
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices
{
    /// <summary>
    /// Represents a yield curve.
    /// </summary>
    [Serializable]
    public abstract class InterestRatePricesBase : BenchmarkDealCurveJacobianSupport
    {
        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRatePricesBase"/> class.
        /// </summary>
        protected InterestRatePricesBase()
        {
            Currency = "USD";
            Spot_Offset = 2;
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="InterestRatePricesBase"/> class, as a copy of another instance.
        /// </summary>
        /// <param name="other">The yield curve that is to be copied.</param>
        protected InterestRatePricesBase(InterestRatePricesBase other)
            : base(other)
        {
            Currency = other.Currency;
            Spot_Offset = other.Spot_Offset;
        }

        /// <summary>
        /// Gets or sets the currency of the curve.
        /// </summary>
        public string Currency { get; set; }

        /// <summary>
        /// Gets or sets the spot settlement offset of the curve.
        /// </summary>
        public int Spot_Offset { get; set; }

        /// <summary>
        /// Return the domestic discount rate ID if there is one, or otherwise the curve ID.
        /// </summary>
        public virtual string DiscountRateOrDefaultCurveID()
        {
            return ID.ID;
        }

        /// <summary>
        /// Return the domestic forecast rate ID if there is one, or otherwise the curve ID.
        /// </summary>
        public virtual string ForecastRateOrDefaultCurveID()
        {
            return ID.ID;
        }

        /// <inheritdoc />
        public override void ShiftForPriceFactor(DoubleCurve shiftCurve, int i, double perturbation)
        {
            if (i >= shiftCurve.Count)
                throw new AnalyticsException(string.Format("ShiftForPriceFactor. Index {0}. Out of range", i));

            if (i == 0)
                shiftCurve.Y[i] += perturbation * PriceFactorPerturbationScalar(shiftCurve.X[i]);

            shiftCurve.Y[i + 1] += perturbation * PriceFactorPerturbationScalar(shiftCurve.X[i + 1]);
        }

        /// <inheritdoc />
        public override bool TryResolve(double baseDate, ICalendarData calendarData, IStaticDataObjects staticData, ErrorList errors)
        {
            return Validate("Yield curve", errors) && base.TryResolve(baseDate, calendarData, staticData, errors);
        }

        /// <inheritdoc />
        public override void ChangePriceFactorReferences(Type factorType, string oldId, string newId)
        {
            if (factorType.Name == "InterestRate")
            {
                // Currently the points assume that their parent's ID will be the same as the ID of one of the InterestRate price factors they reference,
                // so treat it like a price factor reference.
                ID.ID = newId;
            }

            foreach (IBenchmarkPointJacobianSupport point in this)
            {
                point.ChangePriceFactorReferences(factorType, oldId, newId);
            }
        }

        /// <summary>
        /// Method to return a flag to enable / disable user customization of curve dependencies.
        /// </summary>
        public YesNo DisableCustomizationOfInterestRateDependencies()
        {
            return YesNo.No;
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
                errors.Add(ErrorLevel.Error, string.Format("{0} market prices {1} require a currency", marketPriceName, ID.ID));
                return false;
            }

            if (Spot_Offset < 0)
            {
                errors.Add(ErrorLevel.Error, string.Format("{0} market prices {1}. Spot_Offset must be non-negative", marketPriceName, ID.ID));
                return false;
            }

            if (Spot_Offset > 2)
                errors.Add(ErrorLevel.Info, string.Format("{0} market prices {1}. Spot_Offset usually in range 0 to 2", marketPriceName, ID.ID));

            return true;
        }
    }

    /// <summary>
    /// Defines a yield curve point for the yield curve.
    /// </summary>
    /// <typeparam name="TIRDeal">The type of benchmark yield curve deal held by the derived class.  Must be a class derived from IRDeal.</typeparam>
    /// <typeparam name="TIRPrice">The type of interest rate price that contains this point.  Must be a class derived from InterestRatePriceBase.</typeparam>
    [Serializable]
    public abstract class YieldCurvePointBase<TIRDeal, TIRPrice> : BenchmarkDealCurvePointJacobian<TIRDeal>
        where TIRDeal : Deal
        where TIRPrice : InterestRatePricesBase
    {
        /// <summary>
        /// Constructs a new instance of <see cref="YieldCurvePointBase{TIRDeal, IRPrice}"/>
        /// </summary>
        protected YieldCurvePointBase()
        {
        }

        /// <summary>
        /// Constructs a new instance of the <see cref="YieldCurvePointBase{TIRDeal, IRPrice}"/> class.
        /// </summary>
        /// <param name="parent">The parent yield curve of this class.</param>
        /// <param name="descriptor">The term point descriptor of the point.</param>
        protected YieldCurvePointBase(IPointDescriptor descriptor, TIRPrice parent)
            : base(descriptor, parent)
        {
        }

        /// <inheritdoc />
        public override double Quoted_Market_Value { get; set; }

        /// <inheritdoc />
        public override bool RequiresSecondaryValuation(IBenchmarkDealCurvePoint point)
        {
            return true;
        }

        /// <inheritdoc />
        public override string QuoteType()
        {
            return "ATM";
        }

        /// <inheritdoc />
        public override string QuoteDescription()
        {
            return string.Format("{0} {1}", QuoteType(), Quoted_Market_Value);
        }

        /// <inheritdoc />
        public override double QuoteScalar()
        {
            // atm quoted in pts
            return Percentage.OverPercentagePoint;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Sensitivity date of a swap is the later of the end date and if applicable the RateEndDate of the last floating flow.
        /// </remarks>
        public override TDate PriceFactorSensitivityDate()
        {
            TDate sensitivityDate = new TDate(0);

            // if discount rate is unknown use the instrument end date
            if (CheckSensitivityDateForDiscountRate())
                sensitivityDate = base.PriceFactorSensitivityDate();

            // If the floating rate is unknown the sensitivity date can be the RateEndDate of the last forecast flow.
            foreach (var item in fBenchmarkDeal.fItems)
            {
                var cfFloatingInterestListDeal = item as CFFloatingInterestListDeal;
                if (cfFloatingInterestListDeal != null && cfFloatingInterestListDeal.Forecast_Rate == ParentMarketDataID())
                {
                    var lastCashflow = cfFloatingInterestListDeal.Cashflows.LastOrDefault();
                    if (lastCashflow != null)
                    {
                        var lastReset = lastCashflow.Resets.LastOrDefault();
                        if (lastReset != null)
                            sensitivityDate = Math.Max(sensitivityDate, lastReset.Rate_End_Date);
                    }
                }
            }

            return sensitivityDate;
        }

        /// <summary>
        /// Return true if the discounting rate is the unknown curve and therefore contributes to the sensitivity date
        /// a <see cref="CFFloatingInterestListDeal"/>
        /// </summary>
        public virtual bool CheckSensitivityDateForDiscountRate()
        {
            return true;
        }

        /// <inheritdoc />
        public override void AddDealPropertiesInfo(HashSet<CurvePointDealPropertyInfo> propertyInfo)
        {
            base.AddDealPropertiesInfo(propertyInfo);

            // flag Effective_Date and Maturity_Date as read-only as these dates are recalculated from the
            // reference date and the point term when the point is resolved
            propertyInfo.Add(new CurvePointDealPropertyInfo("Effective_Date", true, true, false));
            propertyInfo.Add(new CurvePointDealPropertyInfo("Maturity_Date", true, true, false));
        }

        /// <summary>
        /// Validate the spot offset in conjunction with the descriptor.
        /// </summary>
        internal static void ValidateSpotOffset(string descriptor, int spotOffset, string parentId, string description, ErrorList errors)
        {
            // ON and TN usually require Spot_Offset greater than zero and one
            if (descriptor == IRTermIdentifiers.Overnight)
            {
                if (spotOffset <= 0)
                    errors.Add(ErrorLevel.Info,
                        string.Format("{0}.{1} with Spot_Offset zero", parentId, description));
            }

            if (descriptor == IRTermIdentifiers.TomNext)
            {
                if (spotOffset <= 1)
                    errors.Add(ErrorLevel.Info,
                        string.Format("{0}.{1} with Spot_Offset less than or equal to one", parentId, description));
            }
        }

        /// <inheritdoc />
        protected override bool TryResolveInitialize(double baseDate, ICalendarData calendar, IStaticDataObjects staticData, ErrorList errors)
        {
            // This function generates a throw if the yield curve market data is null or of the wrong sort.
            ParentYieldCurve();

            if (fBenchmarkDeal == null)
                throw new InvalidOperationException(string.Format("No valid deal attached to quote point {0}.{1}", Parent().ID.ID, Descriptor));

            return true;
        }

        /// <summary>
        /// Return Parent curve as a InterestRatePricesBase
        /// </summary>
        protected TIRPrice ParentYieldCurve()
        {
            if (Parent() == null)
                throw new InvalidOperationException(string.Format("Yield curve {0} has null benchmark curve", ID));

            var parentYieldCurve = Parent() as TIRPrice;
            if (parentYieldCurve == null)
                throw new InvalidOperationException(string.Format("Yield curve not defined correctly for the yield curve benchmark curve {0}", Parent().ID.ID));

            return parentYieldCurve;
        }

        /// <summary>
        /// Return market data Id. Identifies the unknown of the bootstrap.
        /// </summary>
        protected string ParentMarketDataID()
        {
            return ParentYieldCurve().ID.ID;
        }

        /// <summary>
        /// Validate that at least one of the Interest Rate fields depends on the parent curve.
        /// </summary>
        protected bool ValidateDependencyOnParentCurve(List<string> interestRateProperties, ErrorList errors)
        {
            bool found = interestRateProperties.Any(v => v == ParentMarketDataID());

            if (!found)
                errors.Add(ErrorLevel.Error, string.Format("{0}.{1} is not defined correctly. No dependency on the parent yield curve", Parent().ID.ID, Descriptor));

            return found;
        }

        /// <summary>
        /// Validate parent's Spot_Offset in the case of term being ON and TN.
        /// </summary>
        protected void ValidateSpotOffset(ErrorList errors, InterestRatePricesBase parentYieldCurve)
        {
            ValidateSpotOffset(Descriptor, parentYieldCurve.Spot_Offset, ParentMarketDataID(), Description, errors);
        }

        /// <summary>
        /// Sets default values of properties of a point, some of which may come from the parent curve.
        /// </summary>
        /// <param name="targetName">The name of the property to set.</param>
        /// <param name="defaultValue">The default value for the property.</param>
        /// <param name="errors">An error list with which to record any errors, warnings, or messages that may occur setting up this default.</param>
        /// <param name="errorLevel">The errorLevel for errors added to errors.</param>
        protected string SetPropertyRespectingCurveDefault(string currentValue, string targetName, string defaultValue, ErrorList errors, ErrorLevel errorLevel = ErrorLevel.Info)
        {
            string target = currentValue;

            // Set an empty target property to the default value.
            if (string.IsNullOrWhiteSpace(currentValue))
            {
                target = string.IsNullOrWhiteSpace(defaultValue) ? ParentMarketDataID() : defaultValue;
            }

            // Warn if the curve has a default value and the property is set differently.
            if (!string.IsNullOrWhiteSpace(defaultValue) && target != defaultValue)
                errors.Add(errorLevel, string.Format("{0}.{1} {2}:{3} is set to {4} which differs from Parent Curve property {5}", ParentMarketDataID(), Descriptor, fBenchmarkDeal.DisplayName(), targetName, target, defaultValue));

            return target;
        }
    }

    /// <summary>
    /// MDO bootstrapper implementation for zeros curve from swap and bond marks.
    /// 
    /// Accepts par and UF quotes
    /// </summary>
    [Serializable]
    public abstract class InterestRateBootstrapperBase : BenchmarkDealCurveBootstrapper, IBootstrapperParameters
    {
        /// <summary>
        /// Setting the lower limit of the search for spread and all in curves respectively.
        /// </summary>
        protected double fDefaultLowerBracketSpreadCurve = -20.0;

        protected double fDefaultLowerBracketAllInCurve = 0.0;

        protected double fLowerBracket = 0.0;

        protected bool fLowerBracketHasBeenSetExplicitly = false;

        /// <summary>
        /// Default values to pass to bootstrapper.
        /// </summary>
        protected InterestRateBootstrapperBase()
        {
            Lower_Bracket = fDefaultLowerBracketAllInCurve;
            Upper_Bracket = 100.0;
            fLowerBracketHasBeenSetExplicitly = false;
            Tolerance = 1e-08;
        }

        /// <summary>
        /// The base date to use for calculating the value of deals in the spread bootstrapper.
        /// </summary>
        public TDate Base_Date { get; set; }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Lower_Bracket
        {
            get
            {
                return fLowerBracket;
            }
            set
            {
                fLowerBracket = value;
                fLowerBracketHasBeenSetExplicitly = true;
            }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Upper_Bracket { get; set; }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero.
        /// </summary>
        public double Tolerance { get; set; }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get
            {
                return typeof(InterestRate);
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// We need to register the parent curve
        /// </remarks>
        public override void RegisterDependent(FactorID targetId, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            base.RegisterDependent(targetId, marketPrice, priceFactorList, bootstrappingData);

            var yieldCurveMktData = marketPrice as InterestRatePricesBase;

            if (yieldCurveMktData == null)
                return;

            var factorId = new FactorID(yieldCurveMktData.ID.ID);

            if (factorId.GetParentID() != null)
                priceFactorList.Register<InterestRate>(factorId.GetParentID().ToString());
        }

        /// <inheritdoc />
        public override void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            var ir = priceFactor as InterestRate;
            var irMarketData = marketPrice as InterestRatePricesBase;

            if (ir == null || irMarketData == null)
                return;

            ir.Currency = irMarketData.Currency;
        }

        /// <summary>
        /// Convert the yield curve market price into a zero rate price factor containing the curve points.
        /// This will use a solver to perform the bootstrapping.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            // call BenchmarkDealCurveBootstrapper.Calculate() to ensure fValuationList is set-up from the
            // curve points' deals.
            if (!base.Calculate(targetPriceFactor, marketPrice, priceFactors, bootstrappingData, log, errors))
                return false;

            var yieldCurveMktData = marketPrice as InterestRatePricesBase;

            if (yieldCurveMktData == null)
            {
                errors.Add(ErrorLevel.Error, "Unexpected type of market data: " + marketPrice.DisplayName() + " passed to " + GetType().Name);
                return false;
            }

            try
            {
                var zeroCurve = priceFactors.Get<InterestRate>(yieldCurveMktData.ID.ID);

                // if the lower bracket for the search has not been set explicitly then select the appropriate default for
                // the curve type
                if (!fLowerBracketHasBeenSetExplicitly)
                    Lower_Bracket = zeroCurve.IsSpread() ? fDefaultLowerBracketSpreadCurve : fDefaultLowerBracketAllInCurve;

                var zeroCurveProblem = new ZeroCurveProblem { Settings = this };

                // solve for zero rates
                var builtPriceFactors = zeroCurveProblem.CalculateUnknowns(yieldCurveMktData, bootstrappingData, new BrentRootFinder(), priceFactors, errors);

                if (builtPriceFactors == null || builtPriceFactors.Count == 0)
                    return false;

                PriceFactor priceFactor = builtPriceFactors.First();

                if (priceFactor == null)
                    return false;

                priceFactor.CopyTo(targetPriceFactor);
            }
            catch (AnalyticsException e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Failed to calculate Yield Curve " + yieldCurveMktData.ID.ID);
                return false;
            }
            catch (Exception e)
            {
                errors.Add(e);
                errors.Add(ErrorLevel.Error, "Exception in calculate Yield Curve " + yieldCurveMktData.ID.ID);
                return false;
            }

            return true;
        }
    }
}