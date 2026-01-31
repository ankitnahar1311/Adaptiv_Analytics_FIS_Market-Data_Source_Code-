/// <author>
/// Andy Briant 
/// </author>
/// <owner>
/// Andy Briant 
/// </owner>
/// <summary>
/// Bootstrappers to calibrate price factors to match given market values. This may be used for any price factor type.
/// 
/// When debugging these bootstrappers, it is often useful to save the market price points as a portfolio; the portfolio
/// can then be valued with the bootstrapped price factors to check that the market quotes are recovered. To do this,
/// add a line like:
/// 
///     fDeals.SaveToFile("c:/Adaptiv/PointDeals" + marketData.ID.ID + ".aap");
///     
/// To the end of CalibrateUnknowns.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Contracts;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Analytics.Models.YieldCurve.MarketPrices;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// An enumeration for the mark to market solver - All Deals or Specified Deals.
    /// </summary>
    public enum CalibrationMode
    {
        All_Deals,
        Specified_Deals
    }

    /// <summary>
    /// An interface that may optionally be implemented by classes derived from <see cref="Deal"/> to
    /// control how the MtM solver determines the factor ID for the given target property of the deal.
    /// </summary>
    public interface IMtMSolverFactorIDSource
    {
        /// <summary>
        /// Returns the factor ID relevant for the given <paramref name="targetPropertyName"/>.
        /// </summary>
        /// <param name="targetPropertyName">The name of the target property for the deal as configured in the bootstrapper configuration.</param>
        /// <returns>The factor ID relevant for the given <paramref name="targetPropertyName"/>.</returns>
        string GetFactorID(string targetPropertyName);
    }

    /// <summary>
    /// Interface to encapsulate what is needed for setting a numerical property.
    /// </summary>
    internal interface INumericalProperty
    {
        /// <summary>
        /// Puts the value x into the appropriate place in readiness for valuation.
        /// </summary>
        void SetValue(double x);
    }

    /// <summary>
    /// The PriceFactorReferencePair class is used to specify which price factors are to be calibrated using which deals.
    /// </summary>
    [Serializable]
    public class PriceFactorReferencePair : IStringConverter
    {
        /// <summary>
        /// The price factor which will be calibrated using the accompanying deal.
        /// </summary>
        public string Price_Factor
        {
            get; set;
        }

        /// <summary>
        /// The reference of the deal to use when calibrating the accompanying price factor.
        /// </summary>
        public string Reference
        {
            get; set;
        }

        /// <summary>
        /// Construct pair from string.
        /// </summary>
        /// <remarks>IStringConverter implementation.</remarks>
        public void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        /// <summary>
        /// Return string representation of pair.
        /// </summary>
        /// <returns>IStringConverter implementation.</returns>
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }
    }

    /// <summary>
    /// The ReferenceValuePair class is used to supply the Mark-to-Market value of a deal.
    /// </summary>
    [Serializable]
    public class ReferenceValuePair : IStringConverter
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ReferenceValuePair" /> class. Defaults Quoted_Clean to No.
        /// </summary>
        public ReferenceValuePair()
        {
            Quoted_Clean = YesNo.No;
        }

        /// <summary>
        /// The deal reference.
        /// </summary>
        public string Reference
        {
            get; set;
        }

        /// <summary>
        /// The mark-to-market value of the deal.
        /// </summary>
        public double MtM_Value
        {
            get; set;
        }

        /// <summary>
        /// Is the supplied market value dirty or clean.
        /// </summary>
        public YesNo Quoted_Clean
        {
            get; set;
        }

        /// <summary>
        /// Construct pair from string.
        /// </summary>
        /// <remarks>IStringConverter implementation.</remarks>
        public void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        /// <summary>
        /// Return string representation of pair.
        /// </summary>
        /// <returns>IStringConverter implementation.</returns>
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }
    }

    /// <summary>
    /// The MarkToMarketData class is the market data class used with the MarkToMarketSolver classes.
    /// </summary>
    [DisplayName("MtM Values")]
    [Serializable]
    public class MarkToMarketData : MarketPrice
    {
        private DisplayableList<ReferenceValuePair> fMtMValues = new DisplayableList<ReferenceValuePair>();

        /// <summary>
        /// Initializes a new instance of the <see cref="MarkToMarketData" /> class. Parameterless constructor.  This is 
        /// required to support creation from within the MDM.
        /// </summary>
        public MarkToMarketData()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="MarkToMarketData" /> class. Copy constructor.
        /// </summary>
        public MarkToMarketData(MarkToMarketData other)
            : base(other)
        {
        }

        // These properties are edited and serialized by the MDM

        /// <summary>
        /// List of (Reference, Market Value) pairs to use with the bootstrapper.
        /// </summary>
        [TimeSeriesData(HistoricalName = "Bond Market Price")]
        [StoreAsBinary]
        public DisplayableList<ReferenceValuePair> MtM_Values
        {
            get { return fMtMValues; }
            set { fMtMValues = value; }
        }

        /// <summary>
        /// Produce a new copy of self.
        /// </summary>
        public override MarketPrice Clone()
        {
            return new MarkToMarketData(this);
        }

        /// <summary>
        /// Copy self to the given MarketPrice instance, which is expected to be of type MarkToMarketData.
        /// </summary>
        public override void CopyTo(MarketPrice other)
        {
            base.CopyTo(other);

            var otherMarketDataObject = other as MarkToMarketData;

            if (otherMarketDataObject == null)
                return;

            // Shallow copy the pricePairs - a deep copy is not required and uses too much memory in large cases since
            // the list of N elements gets copied N times per thread (a feature of the bootstrapping framework as it stands).
            // If the price pairs need to be edited then a deep copy may be required and the framework may need to be changed.
            otherMarketDataObject.MtM_Values = MtM_Values;
        }
    }

    /// <summary>
    /// Standard calculation of risk factor correlations from price factor correlations in correlations file.
    /// </summary>
    [Serializable]
    public abstract class MarkToMarketSolver : Bootstrapper, IBootstrapperSpecifyTargets
    {
        protected double fLowerBracket;
        protected double fUpperBracket;

        private DisplayableList<PriceFactorReferencePair> fPriceFactorDealList = new DisplayableList<PriceFactorReferencePair>();

        private Dictionary<FactorID, TargetPriceFactorDetail> fTargetPriceFactorsDetails;

        /// <summary>
        /// Initializes a new instance of the <see cref="MarkToMarketSolver" /> class. Parameterless constructor which
        /// sets Tolerance to 1e-8 as a default value.
        /// </summary>
        protected MarkToMarketSolver()
        {
            Tolerance = 1e-8;
            Exclude_Paid_Today = YesNo.No;
        }

        /// <summary>
        /// The calibration mode to run the bootstrapper in - All Deals or Specified Deals.
        /// </summary>
        public CalibrationMode Calibration_Mode
        {
            get; set;
        }

        /// <summary>
        /// The name of a deal property which contains the price factor to calibrate. For example, "Discount_Rate"
        /// means that the price factor in a deal's Discount_Rate field will be calibrated to realise the supplied 
        /// mark-to-market value of the deal.
        /// </summary>
        public string Target_Deal_Property
        {
            get; set;
        }

        /// <summary>
        /// The base date to use for calculating the value of deals in the bootstrapper.
        /// </summary>
        public TDate Base_Date
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets a value indicating whether to value at the start or end of each valuation date.
        /// </summary>
        public YesNo Exclude_Paid_Today 
        {
            get; set;
        }
        
        /// <summary>
        /// A list of (Price_Factor, Deal Reference) pairs used in bootstrapping if the calibration mode 
        /// is set to specified deals.
        /// </summary>
        public DisplayableList<PriceFactorReferencePair> Price_Factor_Deal_List
        {
            get { return fPriceFactorDealList; }
            set { fPriceFactorDealList = value; }
        }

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
                ValidateLowerBracket(value);
                fLowerBracket = value;
            }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points.
        /// </summary>
        public double Upper_Bracket
        {
            get
            {
                return fUpperBracket;
            }
            set
            {
                ValidateUpperBracket(value);
                fUpperBracket = value;
            }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerance applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero.
        /// </summary>
        public double Tolerance
        {
            get; set;
        }

        /// <summary>
        /// Indicates the type of input MarketPrice-derived class that this bootstrapper can support.
        /// </summary>
        public override Type MarketDataType
        {
            get { return typeof(MarkToMarketData); }
        }

        /// <summary>
        /// The name of a price factor property which will be adjusted in the calibration. For example, "Curve"
        /// means that the price factor in a deal's Discount_Rate field will be calibrated to realise the supplied 
        /// mark-to-market value of the deal.
        /// </summary>
        public abstract string Target_Price_Factor_Property
        {
            get;
        }

        /// <summary>
        /// Take a look at the market data and the deal list and declare which price factors are going to be bootstrapped.
        /// </summary>
        public IEnumerable<FactorID> PriceFactorsToBeCalculated(
            MarketPrice marketPrice,
            IBootstrappingData bootstrappingData)
        {
            // Check we have required data before doing anything
            if (bootstrappingData == null)
                throw new AnalyticsException("Could not determine price factors to be calculated as the bootstrapping data was missing.");
            
            if (marketPrice == null)
                throw new AnalyticsException("Could not determine price factors to be calculated as the market price was missing.");
            
            var markToMarketData = marketPrice as MarkToMarketData;

            if (markToMarketData == null)
                throw new AnalyticsException("Could not determine price factors to be calculated as the market price was not a MarkToMarketData object.");

            // Store the target price factor details in a shared dictionary (We could be retrieving tens of thousands of deals and price factors)
            fTargetPriceFactorsDetails = GetTargetPriceFactorDetails(marketPrice, bootstrappingData);

            DealList deals = bootstrappingData.Deals;
            if (deals == null)
                return new List<FactorID>();

            // Return empty list if allDeals but target deal property is empty.
            if (Calibration_Mode == CalibrationMode.All_Deals && string.IsNullOrWhiteSpace(Target_Deal_Property))
                return new List<FactorID>();

            return this.fTargetPriceFactorsDetails.Keys;
        }

        /// <summary>
        /// Produce a PriceFactor containing derived market data produced by calculating (or bootstrapping) the
        /// market-quoted market data held by the given market price class.  The PriceFactorList will contain
        /// derived market data upon which this Bootstrapper has reported it has dependencies.
        /// </summary>
        public override bool Calculate(IPriceFactor targetPriceFactor, MarketPrice marketPrice, PriceFactorList priceFactors, IBootstrappingData bootstrappingData, XmlWriter log, ErrorList errors)
        {
            // Check we have required data before doing anything
            if (targetPriceFactor == null)
                throw new AnalyticsException("Could not calculate price factors because the target price factor was missing.");

            if (bootstrappingData == null)
                throw new AnalyticsException("Could not calculate price factors because the bootstrapping data was missing.");
            
            if (marketPrice == null) 
                throw new AnalyticsException("Could not calculate price factors because the market price was missing.");
            
            if (priceFactors == null)
                throw new AnalyticsException("Could not calculate price factors because the price factor list was missing.");
            
            if (errors == null)
                throw new AnalyticsException("Could not calculate price factors because the error list was missing.");
            
            var markToMarketData = marketPrice as MarkToMarketData;

            if (markToMarketData == null)
                throw new AnalyticsException("Could not calculate price factors as the market price was not a MarkToMarketData object.");

            if (bootstrappingData.Deals == null)
                return false;
            
            var problem = new MarkToMarketProblem { Settings = this };

            TargetPriceFactorDetail details;
            if (!fTargetPriceFactorsDetails.TryGetValue(targetPriceFactor.GetID(), out details))
            {
                errors.Add(ErrorLevel.Error, "Could not find the bootstrap details associated with the target price factor " + targetPriceFactor.GetKey());
                return false;
            }

            // Send only the needed data to the MarkToMarketProblem to avoid slow O(n) searches
            var toCalculate = new DisplayableList<PriceFactorReferencePair>();
            toCalculate.Add(new PriceFactorReferencePair() { Price_Factor = targetPriceFactor.GetID().ToCode(), Reference = details.DealReferenceAndValue.Reference });

            var deals = new DealList { Tag_Titles = bootstrappingData.Deals.Tag_Titles };
            deals.Add(details.TheDeal.Clone()); // Clone the deal as it needs to be initialised, using PreCloneInitialize (not thread-safe). This happens across multiple threads in MarketSensitivity.

            var mtmd = new MarkToMarketData();
            mtmd.MtM_Values.Add(details.DealReferenceAndValue);

            var derivedPriceFactors = problem.CalculatePriceFactors(mtmd, bootstrappingData, deals, toCalculate, new BrentRootFinder(), priceFactors, log, errors);
            if (derivedPriceFactors.Count != 1)
                return false;
            derivedPriceFactors[0].CopyTo(targetPriceFactor);
            return true;
        }

        /// <summary>
        /// Register dependencies on any other price factors for the target price factor we will be calculating.  
        /// We depend on all the price factors that the valuation models depend on except the factors to be calculated.
        /// </summary>
        public override void RegisterDependent(FactorID factor, MarketPrice marketPrice, PriceFactorList priceFactorList, IBootstrappingData bootstrappingData)
        {
            base.RegisterDependent(factor, marketPrice, priceFactorList, bootstrappingData);

            // Check we have required data before doing anything
            if (marketPrice == null)
                throw new ArgumentException("Could not register dependencies as the market data was missing.", "marketPrice");

            if (bootstrappingData == null)
                throw new ArgumentException("Could not register dependencies as the bootstrapping data was missing.", "bootstrappingData");

            if (priceFactorList == null)
                throw new ArgumentException("Could not register dependencies as the price factor list was missing.", "priceFactorList");

            if (factor == null)
                throw new ArgumentException("Could not register dependencies as the factor was missing.", "factor");

            var markToMarketData = marketPrice as MarkToMarketData;
            if (markToMarketData == null)
                throw new AnalyticsException("Could not get target price factors as the market data was not a MarkToMarketData object.");

            // Store the target price factor details in a shared dictionary (We could be retrieving tens of thousands of deals and price factors)
            fTargetPriceFactorsDetails = GetTargetPriceFactorDetails(marketPrice, bootstrappingData);

            TargetPriceFactorDetail detail;
            if (!fTargetPriceFactorsDetails.TryGetValue(factor, out detail))
                return; // Message will be output when Calculate is called

            Deal deal = detail.TheDeal;

            TDate baseDate = Base_Date;
            if (baseDate == 0.0)
            {
                // No Base_Date was supplied - get it off the calibration data
                baseDate = bootstrappingData.MarketData.Parameters.Base_Date;
            }

            // save the current price factor list base date
            double savedBaseDate = priceFactorList.BaseDate;

            try
            {
                // switch the price factor list base date to that of the mark to market bootstrapper, this
                // is necessary as otherwise deal price factor dependencies may be skipped as the deals have expired
                // relative to the price factor list base date
                priceFactorList.BaseDate = baseDate;

                var errors = new ErrorList();

                var dealsToUse = new DealList();
                dealsToUse.Add(deal);

                var valuationList = new ValuationList(bootstrappingData.MarketData.ValuationConfig, dealsToUse, errors);
                valuationList.RegisterFactors(priceFactorList, errors);
            }
            finally
            {
                // restore the original price factor list base date
                priceFactorList.BaseDate = savedBaseDate;
            }
        }

        /// <summary>
        /// Allow each solver to adjust the price factor before solver (e.g. set the currency).
        /// </summary>
        public virtual void InitialisePriceFactor(PriceFactor priceFactor, PriceFactorList priceFactorList, Deal deal)
        {
            // Nothing in base class.
        }

        /// <summary>
        /// Return an enumerable list of objects containing details of the bootstrappers target price factors along with the associated deals and market price
        /// </summary>
        protected Dictionary<FactorID, TargetPriceFactorDetail> GetTargetPriceFactorDetails(MarketPrice marketPrice, IBootstrappingData bootstrappingData)
        {
            return (Dictionary<FactorID, TargetPriceFactorDetail>)bootstrappingData.GetSharedData(
                "TargetPriceFactorDetails for " + marketPrice.ID.ID,
                () => TargetPriceFactorDetails(marketPrice, bootstrappingData));
        }

        /// <summary>
        /// Return an enumerable list of objects containing details of the bootstrappers target price factors along with the associated deals and market price
        /// </summary>
        protected Dictionary<FactorID, TargetPriceFactorDetail> TargetPriceFactorDetails(MarketPrice marketPrice, IBootstrappingData bootstrappingData)
        {
            var markToMarketData = marketPrice as MarkToMarketData;
            
            if (markToMarketData == null)
                throw new AnalyticsException("Could not get target price factors as the market data was not a MarkToMarketData object.");

            return DealsWithAPrice(bootstrappingData.Deals, markToMarketData.MtM_Values,
                                                        (d, factorId, p) =>
                                                        {
                                                            FactorID factor = new FactorID(factorId);
                                                            return new TargetPriceFactorDetail()
                                                                {
                                                                    TargetFactor = factor,
                                                                    DealReferenceAndValue = p,
                                                                    TheDeal = d
                                                                };
                                                        }).ToDictionary(detail => detail.TargetFactor, detail => detail);
        }

        /// <summary>
        /// Validates the lower bracket.
        /// </summary>
        protected abstract void ValidateLowerBracket(double value);

        /// <summary>
        /// Validates the upper bracket.
        /// </summary>
        protected abstract void ValidateUpperBracket(double value);

        /// <summary>
        /// Gets the factor ID in target on deal d or null if that property doesn't exist.
        /// </summary>
        /// <remarks> 
        /// In the case of structured deal, this function look into all deals until it finds 
        /// the target property, or falls back to the StructuredDeal's FactorID if it's not 
        /// found, which would be null if structured deal doesn't have the named property.
        /// 
        /// A class derived from <see cref="Deal"/> that wishes to override the way the factor
        /// ID is returned to a <see cref="MarkToMarketSolver"/> can implement the
        /// <see cref="IMtMSolverFactorIDSource"/> interface.
        /// </remarks>
        private string GetFactorID(Deal d, string target)
        {
            // check whether the given deal implements the IMtMSolverFactorIDSource interface, if so
            // delegate to that to determine the factor ID of the given target property
            var dealAsMtMSolverFactorIDSource = d as IMtMSolverFactorIDSource;
            if (dealAsMtMSolverFactorIDSource != null)
                return dealAsMtMSolverFactorIDSource.GetFactorID(target);

            if (d is StructuredDeal)
            {
                foreach (var innerDeal in d.fItems)
                {
                    string factorId = GetFactorID(innerDeal, target);

                    if (!string.IsNullOrEmpty(factorId))
                        return factorId;
                }
            }

            string result;
            Property.TryGetPropAsStr(d, target, out result);

            return result;
        }

        /// <summary>
        /// Gets a enumerable list of items (specified by the delegate) which are calculated from all
        /// the deals which have a valid price pair associated with them.
        /// </summary>
        /// <remarks>
        /// The query selects an IEnumerable of T for each deal which has a supplied price
        /// and a non-null-or-empty factor held in the property named in the Target_Deal_Property string of
        /// the first non-structured deal.
        /// </remarks>
        /// <typeparam name="T">The type returned by the delegate.</typeparam>
        /// <returns>Returns an IEnumerable of the return type of the delegate passed in.</returns>
        private IEnumerable<T> DealsWithAPrice<T>(DealList deals, DisplayableList<ReferenceValuePair> pricePairs, Func<Deal, string, ReferenceValuePair, T> func)
        {
            if (Calibration_Mode == CalibrationMode.All_Deals)
            {
                return from d in deals
                       join p in pricePairs
                           on d.Reference equals p.Reference
                       let factorId = GetFactorID(d, Target_Deal_Property)
                       where !string.IsNullOrEmpty(factorId)
                       select func(d, factorId, p);
            }
            else
            {
                return from d in deals
                       join p in pricePairs
                           on d.Reference equals p.Reference
                       join f in Price_Factor_Deal_List
                            on p.Reference equals f.Reference
                       where !string.IsNullOrEmpty(f.Price_Factor)
                       select func(d, f.Price_Factor, p);
            }
        }

        /// <summary>
        /// The class is used to store information about the individual target price factors that this bootstrapper will be attempting to calibrate.
        /// </summary>
        [Serializable]
        protected class TargetPriceFactorDetail
        {
            /// <summary>
            /// A target price factor factorId for the market price's bootstrapper
            /// </summary>
            public FactorID TargetFactor { get; set; }

            /// <summary>
            /// The target price of the deal
            /// </summary>
            public ReferenceValuePair DealReferenceAndValue { get; set; }

            /// <summary>
            /// The deal associated with the target price factor
            /// </summary>
            public Deal TheDeal { get; set; }
        }
    }

    /// <summary>
    /// The MarkToMarketProblem class which encapsulates calibrating a set of price factors to a set of 
    /// mark to market values. The CalculatePriceFactors method calibrates the full set of price factors using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    public class MarkToMarketProblem : IRootFindingProblem1D
    {
        private Valuation fValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private DealList fDeals;
        private ValuationList fModels;
        private PriceFactorList fFactors;
        private ErrorList fErrors;
        private RequiredResults fResultsRequired;
        private IFxRate fFxRate;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private double fMarketValue;
        private bool fUseAccrualAdjustment; 
        private PriceFactor fPriceFactor;
        private AccruedInterest fAccrualResult;
        private DisplayableList<PriceFactorReferencePair> fPriceFactorReferencePairs;

        private INumericalProperty fProperty;

        /// <summary>
        /// An MarkToMarketSolver instance used to supply settings to the x tuning problem. The properties from the 
        /// MarkToMarketSolver instance used are: Lower_Bracket, Upper_Bracket, Tolerance, Calibration_Mode, Target_Deal_Property
        /// and Base_Date.
        /// </summary>
        public MarkToMarketSolver Settings
        {
            get; set;
        }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. This is read from the LowerBound property on the Settings object.
        /// </summary>
        double IRootFindingProblem1D.LowerBracket
        {
            get { return Settings.Lower_Bracket; }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. This is read from the UpperBound property on the Settings object.
        /// </summary>
        double IRootFindingProblem1D.UpperBracket
        {
            get { return Settings.Upper_Bracket; }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerance applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. This is read from the Tolerance property on the Settings object.
        /// </summary>
        double IRootFindingProblem1D.Tolerance
        {
            get { return Settings.Tolerance; }
        }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since a x tuning problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double x)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// This is the function to find the zero of.
        /// </summary>
        double IRootFindingProblem1D.Function(double x)
        {
            // Set the x value at which we are evaluating F.
            fProperty.SetValue(x);

            // Clear results prior to valuation
            fResults.Clear();
         
            try
            {
                // Value the deal
                fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
            }
            catch (ArithmeticException)
            {
                return double.NaN;
            }

            // fMarketValue (and accrued interest) are in the deal currency so we need FX rate conversion.
            if (fUseAccrualAdjustment && fAccrualResult.Y[0] != null)
            {
                // Delta = Calculated Value - (Clean Value + Accrued Interest)
                return fResults.Profile.Y[0][0] - fFxRate.BaseCurrencySpotPrice() * (fMarketValue + fAccrualResult.Y[0][0]);
            }

            // Delta = Calculated Value - Market Value
            return fResults.Profile.Y[0][0] - fFxRate.BaseCurrencySpotPrice() * fMarketValue;
        }

        /// <summary>
        /// Calibrates the flat price factors for the supplied deals.
        /// </summary>
        public List<PriceFactor> CalculatePriceFactors(
            MarkToMarketData markToMarketData,
            IBootstrappingData bootstrappingData,
            DealList deals,
            DisplayableList<PriceFactorReferencePair> list,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            XmlWriter log,
            ErrorList errors)
        {
            if (markToMarketData == null)
                throw new AnalyticsException("Could not calculate price factors as the market data was missing.");

            if (bootstrappingData == null)
                throw new AnalyticsException("Could not calculate price factors as the bootstrapping data was missing.");

            if (list == null)
                throw new AnalyticsException("Could not calculate price factors as the list of (Price Factor, Reference) pairs data was missing.");

            if (rootFinder == null)
                throw new AnalyticsException("Could not calculate price factors as the root finder was missing.");

            if (priceFactors == null)
                throw new AnalyticsException("Could not calculate price factors as the price factor list was missing.");

            if (errors == null)
                throw new AnalyticsException("Could not calculate price factors as the error list was missing.");

            double savedBaseDate = priceFactors.BaseDate;

            try
            {
                InitialiseProblem(bootstrappingData, deals, list, priceFactors, errors);
                return CalibratePriceFactors(markToMarketData, rootFinder, log);
            }
            finally
            {
                priceFactors.BaseDate = savedBaseDate;
            }
        }

        /// <summary>
        /// Gets the first deal in the deallist with a currency.
        /// </summary>
        /// <param name="deal">The deal we wish to get the first deal currency of.</param>
        /// <returns>The deal containing the first deal currency.</returns>
        private static Deal GetFirstSubDealWithCurrency(Deal deal)
        {
            if (!string.IsNullOrEmpty(deal.DealCurrency()))
                return deal;

            if (deal is StructuredDeal)
            {
                return GetFirstSubDealWithCurrency(deal.fItems.First());
            }

            return deal;
        }

        /// <summary>
        /// Performs the actual calibration of the price factors.
        /// </summary>
        private List<PriceFactor> CalibratePriceFactors(MarkToMarketData markToMarketPrices, IRootFinder1D rootFinder, XmlWriter log)
        {
            var results = new List<PriceFactor>();

            // Loop over all (PriceFactor, Reference) pairs
            foreach (PriceFactorReferencePair pair in fPriceFactorReferencePairs)
            {
                try
                {
                    ReferenceValuePair referenceValuePair = markToMarketPrices.MtM_Values.Find(pricePair => pricePair.Reference == pair.Reference);

                    fMarketValue = referenceValuePair.MtM_Value;
                    fUseAccrualAdjustment = referenceValuePair.Quoted_Clean == YesNo.Yes;

                    // We know that the price factor will exist by this point
                    fPriceFactor = (PriceFactor)fFactors.Get(Settings.PriceFactorType, new FactorID(pair.Price_Factor));

                    // we want to make sure that after we're done with experimenting, we put
                    // the original (unaltered) price factor back.
                    var original = (IPriceFactor)fPriceFactor.Clone();
                    using (new ActionDisposable(() => fFactors.Replace(original)))
                    {
                        InitialiseProperty();

                        // Prepare the calculation
                        fValuation = fModels.Find(o => o.Deal.Reference == pair.Reference);

                        if (fValuation != null)
                        {
                            Deal deal = fValuation.Deal;

                            var errors = new ErrorList();
                            deal.Validate(fFactors.CalendarData, fFactors.StaticData, errors);

                            if (errors.Count > 0 && errors.MaxLevel() > ErrorLevel.Warning)
                            {
                                AddError(pair.Price_Factor, pair.Reference, string.Format("Deal was not valid. {0}", errors));
                            }
                            else
                            {
                                fValuation.FullInitialize(fFactors, fBaseTimeGrid, fResultsRequired);
                                Settings.InitialisePriceFactor(fPriceFactor, fFactors, deal);

                                // fMarketValue and the accrued interest are in the deal currency so need the fx rate.
                                fFxRate = fFactors.RegisterInterface<IFxRate>(GetFirstSubDealWithCurrency(fValuation.Deal).DealCurrency());

                                if (fAccrualResult.Y[0] != null)
                                    fAccrualResult.Y[0][0] = 0.0;

                                // Call the solver for this deal
                                rootFinder.FindRoot(this);

                                if (!double.IsNaN(rootFinder.ValueAtRoot))
                                {
                                    AddDiagnostics(rootFinder, pair, log);
                                    fProperty.SetValue(rootFinder.RootValue);

                                    // Store the calculated x
                                    var clone = (PriceFactor)fPriceFactor.Clone();
                                    fPriceFactor = null;
                                    results.Add(clone);
                                }
                                else
                                {
                                    AddError(pair.Price_Factor, pair.Reference, "Calibrated deal value was NaN.");
                                }
                            }
                        }
                        else
                        {
                            AddError(pair.Price_Factor, pair.Reference, "There was a problem finding the valuation model for the deal.");
                        }
                    }
                }
                catch (Exception e)
                {
                    AddError(pair.Price_Factor, pair.Reference, e.Message);
                }
            }

            return results;
        }

        /// <summary>
        /// Adds the error message to the error list prefixed with "Could not calibrate (factorName) using deal (dealReference)".
        /// </summary>
        private void AddError(string factorName, string dealReference, string message)
        {
            fErrors.Add(ErrorLevel.Error, string.Format("Could not calibrate {0} using deal {1}. {2}", factorName, dealReference, message));
        }
        
        /// <summary>
        /// Checks the property type we are using for the bootstrapper and initialises anything required by Function.
        /// Assigns fPropertyDescriptor for all types, fOrigin and fSurface for surfaces and fCurve for curves.
        /// </summary>
        private void InitialiseProperty()
        {
            PropertyDescriptorCollection props = TypeDescriptor.GetProperties(fPriceFactor);
            PropertyDescriptor propertyDescriptor = props.Find(Settings.Target_Price_Factor_Property, false);

            if (propertyDescriptor.PropertyType == typeof(Surface))
            {
                fProperty = new SurfaceProperty(propertyDescriptor, fPriceFactor);
            }
            else if (propertyDescriptor.PropertyType == typeof(DoubleCurve))
            {
                fProperty = new CurveProperty(propertyDescriptor, fPriceFactor);
            }
            else
            {
                fProperty = new ScalarProperty(propertyDescriptor, fPriceFactor);
            }
        }

        /// <summary>
        /// Add a diagnostic message. If the problem was solved successfully the severity if Info with unsuccessful results 
        /// giving warning messages. Being more than 1% away from the target value or not having IsSolved set on the root
        /// finder constitutes unsuccessful.
        /// </summary>
        private void AddDiagnostics(IRootFinder1D rootFinder, PriceFactorReferencePair pair, XmlWriter log)
        {
            // marketValue is in deal currency and will be clean or dirty as necessary.
            double marketValue = fMarketValue;
            bool useAccrual = fUseAccrualAdjustment && fAccrualResult.Y[0] != null && fAccrualResult.Y[0][0] != 0.0;

            if (useAccrual)
                marketValue += fAccrualResult.Y[0][0];

            // cacluatedValue is in deal currency.
            double calculatedValue = marketValue + rootFinder.ValueAtRoot / fFxRate.BaseCurrencySpotPrice();

            ErrorLevel errorLevel;
            string str;

            if (rootFinder.IsSolved)
            {
                if (Math.Abs(calculatedValue - marketValue) < 0.01 * Math.Abs(marketValue) || marketValue == 0.0 && calculatedValue == 0.0)
                {
                    errorLevel = ErrorLevel.Info;
                    str = string.Format(CultureInfo.InvariantCulture, "Success - Calibrated {0}.{1} using deal {2}.",
                        Settings.PriceFactorType.Name, pair.Price_Factor, pair.Reference);
                }
                else
                {
                    errorLevel = ErrorLevel.Warning;
                    str = string.Format(CultureInfo.InvariantCulture, "Calibrated {0}.{1} using deal {2} with discrepancy. Calibrated deal value outside 1% of market value.",
                        Settings.PriceFactorType.Name, pair.Price_Factor, pair.Reference);
                }
            }
            else
            {
                errorLevel = ErrorLevel.Warning;
                str = string.Format(CultureInfo.InvariantCulture, "Calibrated {0}.{1} using deal {2} with discrepancy. Out of iterations in Brent solver.",
                    Settings.PriceFactorType.Name, pair.Price_Factor, pair.Reference);
            }

            string message = string.Format(CultureInfo.InvariantCulture, "{0} MtM value{1}: {2:f3}, calibrated value{3}: {4:f3}.",
                                str, useAccrual ? " (dirty)" : string.Empty, marketValue, useAccrual ? " (dirty)" : string.Empty, calculatedValue);

            if (errorLevel >= ErrorLevel.Warning)
                fErrors.Add(errorLevel, message);

            if (log != null)
                log.WriteElementString("Outcome", message);
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibratePriceFactors method.
        /// </summary>
        private void InitialiseProblem(
            IBootstrappingData bootstrappingData,
            DealList deals,
            DisplayableList<PriceFactorReferencePair> priceFactorReferencePairs,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            fErrors = errors;
            fFactors = priceFactors;

            // Override priceFactors base date if a date is supplied in Settings.
            if (Settings.Base_Date != 0.0)
                fFactors.BaseDate = Settings.Base_Date;

            fFactors.InitializeForSingleScenario();

            fDeals = deals;

            bool excludePaidToday = Settings.Exclude_Paid_Today == YesNo.Yes;

            fModels = new ValuationList(bootstrappingData.MarketData.ValuationConfig, fDeals, fErrors);
            fBaseTimeGrid = new BaseTimeGrid(0, false);
            fResultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, excludePaidToday);
            fResults = new ValuationResults(fResultsRequired);
            fAccrualResult = fResults.Results<AccruedInterest>();

            fPriceFactorReferencePairs = priceFactorReferencePairs;
            fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
            fValuationOptions = new ValuationOptions(fDealResultAssociations, false) { ExcludePaidToday = excludePaidToday };
            fValuationResults = new MultipleValuationResults(fResults);
        }
    }

    /// <summary>
    /// The SurvivalProbabilityProblem class which encapsulates calibrating a set of survival probabilities to a set of 
    /// cds market quotes. The method CalculateUnknowns calibrates the full set of survival probabilities using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    public class SurvivalProbabilityProblem : BootstrapperProblem<SurvivalProbBootstrapper>
    {
        private Valuation fValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private DealList fDeals;
        private ValuationList fModels;
        private PriceFactorList fFactors;
        private ErrorList fErrors;
        private RequiredResults fResultsRequired;
        private FxRate fFxRate;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private double fUpfrontSettlement;
        private SurvivalProb fSurvivalProb;
        private InterestRate fInterestRate;
        private int fBootstrapPoint; // index of the survival curve point being bootstrapped

        /// <summary>
        /// Apply the value to the bootstrap.
        /// </summary>
        public override void PreparePoint(double value)
        {
            if (fBootstrapPoint >= fSurvivalProb.Curve.Count)
                throw new AnalyticsException("Bootstrapping point out of curve range.");

            fSurvivalProb.Curve[fSurvivalProb.Curve.X[fBootstrapPoint]] = value;
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override string DescribePoint()
        {
            return fBootstrapPoint.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override double TargetValue()
        {
            return fUpfrontSettlement;
        }

        /// <summary>
        /// Calibrates the survival probabilities for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(
            CreditPrices marketPrices,
            IBootstrappingData bootstrappingData,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;
            var lowerLimitForSearch = Settings.Lower_Bracket;
            try
            {
                InitialiseProblem(bootstrappingData, marketPrices, priceFactors, errors);
                return CalibrateUnknowns(marketPrices, rootFinder);
            }
            finally
            {
                Settings.Lower_Bracket = lowerLimitForSearch;
                priceFactors.BaseDate = savedBaseDate;
            }
        }

        /// <summary>
        /// Value the underlying deal
        /// </summary>
        public override double Value()
        {
            // Value the deal
            fResults.Clear();
            fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);

            // return value yield curve instrument plus settlement amount
            return fResults.Profile.Y[0][0];
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(CreditPrices creditPrices, IRootFinder1D rootFinder)
        {
            var results = new List<PriceFactor>();
            int iValuationModel = -1;
            fBootstrapPoint = 0;
            var holidayCalendars = fFactors.CalendarData;
            var staticData = fFactors.StaticData;

            try
            {
                // We know that the price factor will exist by this point
                fSurvivalProb = fFactors.Get<SurvivalProb>(creditPrices.ID.ID);
                fSurvivalProb.Recovery_Rate = creditPrices.Recovery_Rate;

                // we want to make sure that after we're done with experimenting, we put
                // the original (unaltered) price factor back.
                var original = (IPriceFactor)fSurvivalProb.Clone();

                // isda yields need a 2 point ("flat") curve
                var isdaSurvivalCurve = new DoubleCurve(new DoubleCurveGeneral());
                isdaSurvivalCurve[0] = 0;
                isdaSurvivalCurve[1] = 0.0;
    
                using (new ActionDisposable(() => fFactors.Replace(original)))
                {
                    var priceModel = fSurvivalProb.GetPriceModel();
                    try
                    {
                        fSurvivalProb.SetPriceModel(null);
                        fSurvivalProb.Curve.Clear();
                        fSurvivalProb.Curve[0] = 0;

                        // Loop over all points in market data
                        foreach (var point in creditPrices as CreditPrices)
                        {
                            // Only use active resolved points 
                            if (!UsePointInBootstrapper(point, fFactors.BaseDate, holidayCalendars, staticData, fErrors))
                                continue;

                            // next acceptable quote
                            ++iValuationModel;

                            // Prepare for the calculation
                            Term pointTerm;
                            if (!Term.TryParse(point.Descriptor, out pointTerm))
                            {
                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1}: quote tenor expired. Point is rejected.", creditPrices.ID.ID, point.Description));
                                continue;
                            }

                            var dealTermYears = CalcUtils.DaysToYears(point.PriceFactorSensitivityDate() - fFactors.BaseDate);

                            if (dealTermYears <= 0.0)
                            {
                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1}: deal expired. Point is rejected.", creditPrices.ID.ID, point.Description));
                                continue;
                            }

                            // check no coincident points
                            if (CalcUtils.IsTiny(dealTermYears - fSurvivalProb.Curve.LastX()))
                            {
                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Coincident curve points {0} deal {1} ", creditPrices.ID.ID, point.Description));
                                continue;
                            }

                            // check points presented in correct order of maturity
                            if (dealTermYears <= fSurvivalProb.Curve.LastX())
                            {
                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve points in incorrect order {0} deal {1} ", creditPrices.ID.ID, point.Description));
                                return results;
                            }

                            // get next valuation model
                            fValuation = fModels[iValuationModel];

                            if (fValuation == null)
                            {
                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "There was a problem finding the valuation model for curve {0} deal {1} ", creditPrices.ID.ID, point.Description));
                                return results;
                            }

                            // ensure valuation respects survival probability
                            var canUseSurvivalProb = (fValuation as ICanUseSurvivalProbability); 
                            if (canUseSurvivalProb != null)
                                 canUseSurvivalProb.Use_Survival_Probability = YesNo.Yes;

                            if (fValuation.fItems != null)
                            {
                                foreach (var f in fValuation.fItems)
                                {
                                    canUseSurvivalProb = f as ICanUseSurvivalProbability;
                                    if (canUseSurvivalProb != null)
                                         canUseSurvivalProb.Use_Survival_Probability = YesNo.Yes;
                                }
                            }

                            // add point to survival probability
                            fSurvivalProb.Curve[dealTermYears] =  0;
                            fBootstrapPoint = fSurvivalProb.Curve.Count - 1;
                            fUpfrontSettlement = 0.0;

                            fValuation.FullInitialize(fFactors, fBaseTimeGrid, fResultsRequired);

                            // Precalculate some values for cds quotes with quotes as upfront or isda yield.
                            // Upfront quotes require accrued to be calculated and Isda Yield requires conversion to a dirty upfront value.
                            // Note that bonds require no precalculation because they have settlement amount in bond ccy within their definition 
                            // all that is required to match a quote is to get the net value including market value settlement and accrued to zero. 
                            var cdsPoint = point as ICDSInterface;
                            if (cdsPoint != null)
                            {
                                // ICDSInterface is only implemented by CreditIndexDefaultSwapPoint and CreditDefaultSwapPoint, implying that point.Deal must derive from DealDefaultSwapBase
                                var cdsDealSkin = (DealDefaultSwapBase)point.Deal;

                                // Deal skins must have been built by this stage by the TryResolveFinalize (of 'point')
                                Debug.Assert(cdsDealSkin.IsBuilt());
                                Debug.Assert(cdsDealSkin.fItems.First() is DealDefaultSwapExplicit);
                                Debug.Assert(cdsDealSkin.fItems.Count == 1);

                                var cdsDeal = (DealDefaultSwapExplicit)cdsDealSkin.fItems.First();

                                if (!cdsDeal.Coupon_Schedule.Any())
                                {
                                    fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Default swap quote {0} deal {1} has generated an empty coupon schedule.", creditPrices.ID.ID, point.Description));
                                    return results;
                                }

                                // cds accrued interest in deal currency
                                double accruedInterest = 0.0;

                                if (fFactors.BaseDate > cdsDeal.Coupon_Schedule[0].Accrual_Start)
                                {
                                    int currentCouponIdx = cdsDeal.Coupon_Schedule.FindAccrualPeriod(fFactors.BaseDate);

                                    if (currentCouponIdx >= 0)
                                    {
                                        var coupon = cdsDeal.Coupon_Schedule[currentCouponIdx];
                                        accruedInterest = cdsDeal.Pay_Rate * Percentage.OverPercentagePoint * CalcUtils.DayCountFraction(coupon.Accrual_Start, fFactors.BaseDate, coupon.Accrual_Day_Count, cdsDeal.GetHolidayCalendar(), cdsDealSkin.Pay_Frequency);
                                    }
                                }

                                if (point.QuoteType() == "Isda_Yield")
                                {
                                    // for an isda yield quote we need to calculate the upfront value for the isda yield and isda_quote_recovery
                                    var storedCurve = new DoubleCurve(fSurvivalProb.Curve);

                                    try
                                    {
                                        // Calculate an estimate of the upfront settlement corresponding to the Quoted_Market_Value and Isda_Quote_Recovery.
                                        // This is an estimate of the CDS Upfront conversion at http://www.cdsmodel.com/cdsmodel.
                                        // Here the upfront is calculated by AA CDS valuation assuming a flat intensity estimated by Quoted_Market_Value / (1 - isda_quote_recovery) 
                                        // rather than running a one point CDS calibration.
                                        var isdaQuote = (BaseCreditCurveDefaultSwapPoint)point;

                                        isdaSurvivalCurve.X[1] = dealTermYears;
                                            isdaSurvivalCurve.Y[1] = dealTermYears * BasisPoint.BasisPointValue * point.Quoted_Market_Value / (1.0 - isdaQuote.GetISDARecovery());
                                        fSurvivalProb.Curve = isdaSurvivalCurve;
                                            fSurvivalProb.Recovery_Rate = isdaQuote.GetISDARecovery();

                                        // TODO: once Upfront_Amount feature exists, "fUpfrontSettlement" should be replaced by "point.Upfront_Amount" and converted to CDS currency and undiscounted
                                        fUpfrontSettlement = Value();
                                    }
                                    finally
                                    {
                                        // restore the system recovery and survival probability curve
                                        fSurvivalProb.Recovery_Rate = creditPrices.Recovery_Rate;
                                        fSurvivalProb.Curve = storedCurve;
                                    }
                                }
                                else if (!CalcUtils.IsTiny(accruedInterest) || !CalcUtils.IsTiny(cdsPoint.MTM()))
                                {
                                    // calculate dirty upfront settlement (uf quote less accrued). Deal is valued as protection - coupon 
                                    // so clean value whould be UF * DF(settlement)
                                    // dirty value should be  (UF-accrued) *  DF(settlement)

                                    // need to discount the uf from 3BD and convert from deal to valuation currency
                                    var dealCcy = GetFirstSubDealWithCurrency(fValuation.Deal).DealCurrency();
                                    fFactors.TryGet(dealCcy, out fFxRate);
                                    fFactors.TryGet(dealCcy, out fInterestRate);

                                    // UF settlement plus accrued at 3BD converted to USD for valuation
                                    TDate settlementDate = DateAdjuster.Add(fFactors.BaseDate, 3, cdsDealSkin.GetHolidayCalendar());
                                    double settlementDf = fInterestRate.GetValue(0, CalcUtils.DaysToYears(settlementDate - fFactors.BaseDate));
                                    fUpfrontSettlement = Percentage.PercentagePoint * (cdsPoint.MTM() - accruedInterest) * settlementDf * fFxRate.BaseCurrencySpotPrice();
                                }
                            }

                            // root search
                            // success will only be set if the Brent search finds a solution and no exceptions are throw.
                            bool success;
                            try
                            {
                                // solve the fBootstrapPoint'th survival probability for this deal
                                rootFinder.FindRoot(this);
                                success = rootFinder.IsSolved && !double.IsNaN(fSurvivalProb.Curve.Y[fBootstrapPoint]);
                                if (success)
                                    PreparePoint(rootFinder.RootValue);
                            }
                            catch (Exception)
                            {
                                success = false;
                            }

                            if (!success)
                            {
                                try
                                {
                                    // If we have already adjusted the brackets or there is no NaN at either bracket then use the best proxy for a root
                                    double dLow, dHigh;
                                    PreparePoint(ProxyRoot(creditPrices.ID.ID, point.Description, out dLow, out dHigh, fErrors));
                                }
                                catch (Exception e)
                                {
                                    fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, 
                                                    "Curve {0} quote {1} cannot be calibrated. Error is {2}", creditPrices.ID.ID, point.Description, e.Message));
                                    return results;
                                }
                            }

                            // set lower limit to default probabilty measure of this point
                            Settings.Lower_Bracket = fSurvivalProb.Curve.Y[fBootstrapPoint];
                        }
                    }
                    finally
                    {
                        fSurvivalProb.SetPriceModel(priceModel);
                    }

                    // Store the calculated survival probabilities
                    var clone = (PriceFactor)fSurvivalProb.Clone();
                    fSurvivalProb = null;
                    results.Add(clone);
                }
            }
            catch (Exception e)
            {
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1} out of {2}. Error: {3}", creditPrices.ID.ID, iValuationModel, creditPrices.Count(), e.Message));
            }

            return results;
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(
            IBootstrappingData bootstrappingData,
            IEnumerable<IBenchmarkDealCurvePoint> marketData, 
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            fErrors = errors;
            fFactors = priceFactors;

            fFactors.InitializeForSingleScenario();
            fDeals = new DealList();
            var holidayCalendars = fFactors.CalendarData;
            var staticData = fFactors.StaticData;

            foreach (var point in marketData)
            {
                // Only use active resolved points 
                if (UsePointInBootstrapper(point, fFactors.BaseDate, holidayCalendars, staticData, errors))
                    fDeals.Add(point.Deal);
            }

            fModels = new ValuationList(bootstrappingData.MarketData.ValuationConfig, fDeals, fErrors);
            fBaseTimeGrid = new BaseTimeGrid(0, false);
            fResultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);
            fResults = new ValuationResults(fResultsRequired);

            fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
            fValuationOptions = new ValuationOptions(fDealResultAssociations, false);
            fValuationResults = new MultipleValuationResults(fResults);
        }
    }

    /// <summary>
    /// Abstract class for bootstrappers which target surfaces.
    /// </summary>
    [Serializable]
    public abstract class SurfaceSolver : MarkToMarketSolver
    {
        /// <summary>
        /// Initialises a new instance of <see cref="SurfaceSolver"/>.
        /// </summary>
        protected SurfaceSolver()
        {
            fLowerBracket = 0.0;
            fUpperBracket = 0.5;
        }

        /// <inheritdoc />
        public override string Target_Price_Factor_Property
        {
            get { return "Surface"; }
        }

        /// <summary>
        /// Validates the lower bracket.
        /// </summary>
        protected override void ValidateLowerBracket(double value)
        {
            if (value < 0.0)
                throw new AnalyticsException("The lower bracket for the volatility must be positive.");
        }

        /// <summary>
        /// Validates the upper bracket.
        /// </summary>
        protected override void ValidateUpperBracket(double value)
        {
            if (value < 0.0)
                throw new AnalyticsException("The upper bracket for the volatility must be positive.");
        }
    }

    /// <summary>
    /// Bootstrapper for CDS Spread Vol.
    /// </summary>
    [Serializable]
    public class CDSSpreadVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(CDSSpreadVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for Commodity Price Vol.
    /// </summary>
    [Serializable]
    public class CommodityPriceVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(CommodityPriceVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for equity prices.
    /// </summary>
    [Serializable]
    public class EquityPriceSolver : MarkToMarketSolver
    {
        /// <inheritdoc />
        public EquityPriceSolver()
        {
            Lower_Bracket = CalcUtils.MinAssetPrice;
            Upper_Bracket = CalcUtils.LargeAssetPrice;
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(EquityPrice); }
        }

        /// <inheritdoc />
        public override string Target_Price_Factor_Property
        {
            get { return "Spot"; }
        }

        /// <summary>
        /// For equity prices, we set the Currency to the deal currency.
        /// </summary>
        public override void InitialisePriceFactor(PriceFactor priceFactor, PriceFactorList priceFactorList, Deal deal)
        {
            base.InitialisePriceFactor(priceFactor, priceFactorList, deal);

            EquityPrice equityPrice = priceFactor as EquityPrice;

            if (equityPrice == null)
                throw new AnalyticsException("The price factor was not an equity price.");

            equityPrice.Currency = deal.DealCurrency();

            // Call RegisterDependent to reset the private field fDomesticIsBase.
            equityPrice.RegisterDependent(priceFactorList);
        }

        /// <summary>
        /// Validates the lower bracket.
        /// </summary>
        protected override void ValidateLowerBracket(double value)
        {
            if (value < CalcUtils.MinAssetPrice)
                throw new AnalyticsException(string.Format("The lower bracket for the equity price cannot be less than {0}.", CalcUtils.MinAssetPrice));
        }

        /// <summary>
        /// Validates the upper bracket.
        /// </summary>
        protected override void ValidateUpperBracket(double value)
        {
            if (value < CalcUtils.MinAssetPrice)
                throw new AnalyticsException(string.Format("The upper bracket for the equity price cannot be less than {0}.", CalcUtils.MinAssetPrice));
        }
    }
    
    /// <summary>
    /// Bootstrapper for Equity Price Vol.
    /// </summary>
    [Serializable]
    public class EquityPriceVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(EquityPriceVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for Forward Price Vol.
    /// </summary>
    [Serializable]
    public class ForwardPriceVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(ForwardPriceVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for FX Vol.
    /// </summary>
    [Serializable]
    public class FXVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(FXVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for interest rates.
    /// </summary>
    /// <remarks>
    /// The most frequent use of this class is expected to be in finding Option Adjusted Spreads (OAS's)
    /// but may also be used to get bond yields and idiosyncratic spreads over
    /// other interest rates. There is no assumption that the underlying interest rate is a risk-free rate (as 
    /// it for OAS's)
    /// </remarks>
    [Serializable]
    public class InterestRateSolver : MarkToMarketSolver
    {
        private const double MinInterestRate = -10.0; // AA valuation models become very unstable for very low IRs. Smaller IRs (even spreads) should not exist in practice.
        private const double MaxInterestRate = 5.0; // IR greater than 500% can result in unstable valuations.

        /// <summary>
        /// Initialises a new instance of <see cref="InterestRateSolver"/>.
        /// </summary>
        public InterestRateSolver()
        {
            // These are reasonable defaults in the context of Option Adjusted Spreads.
            fLowerBracket = -0.2;
            fUpperBracket = 0.2;
            Target_Deal_Property = "Discount_Rate";
        }

        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(InterestRate); }
        }

        /// <inheritdoc />
        public override string Target_Price_Factor_Property
        {
            get { return "Curve"; }
        }

        /// <summary>
        /// Sets the interest rate subtype to "FlatSpread" before calibrating the price factor so that the
        /// framework picks the correct factor model (otherwise it will pick up the model for CreditSpread).
        /// </summary>
        /// <param name="marketPrice">The market price that will ultimately be passed to the bootstrapper.
        /// Note that the framework will call this method with a null marketPrice parameter in the event that a
        /// Bootstrapper for the given price factor has been configured, but the required market price is unavailable.</param>
        /// <param name="priceFactor">The price factor to be calculated.</param>
        public override void PreCalculatePopulate(IPriceFactor priceFactor, MarketPrice marketPrice)
        {
            if (priceFactor != null)
            {
                InterestRate rate = priceFactor as InterestRate;

                if (rate != null && rate.IsSpread())
                {
                    rate.Sub_Type = PriceFactor.FlatSpread;
                }
            }
        }

        /// <summary>
        /// For Spread interest rates, we need to make sure that the Currency is set to that of the parent (if possible).
        /// </summary>
        public override void InitialisePriceFactor(PriceFactor priceFactor, PriceFactorList priceFactorList, Deal deal)
        {
            base.InitialisePriceFactor(priceFactor, priceFactorList, deal);

            InterestRate rate = priceFactor as InterestRate;

            if (rate == null)
                throw new AnalyticsException("The price factor was not an interest rate.");

            int len = rate.fID.Count;

            // Get nearest parent with a currency
            InterestRate parentCurve = null;

            for (int i = len - 1; i > 0; i--)
            {
                string parentID = priceFactor.fID.ToCode(0, i);
                parentCurve = priceFactorList.Get<InterestRate>(parentID);

                if (!string.IsNullOrEmpty(parentCurve.Currency))
                    break;
            }

            if (parentCurve != null)
                rate.Currency = parentCurve.Currency;
        }

        /// <summary>
        /// Validates the lower bracket.
        /// </summary>
        protected override void ValidateLowerBracket(double value)
        {
            if (value < MinInterestRate)
                throw new AnalyticsException("The lower bracket for the Interest Rate must be greater than " + MinInterestRate);
            if (value > MaxInterestRate)
                throw new AnalyticsException("The lower bracket for the Interest Rate must not be greater than " + MaxInterestRate);
        }

        /// <summary>
        /// Validates the upper bracket.
        /// </summary>
        protected override void ValidateUpperBracket(double value)
        {
            if (value < MinInterestRate)
                throw new AnalyticsException("The upper bracket for the Interest Rate must be greater than " + MinInterestRate);
            if (value > MaxInterestRate)
                throw new AnalyticsException("The upper bracket for the Interest Rate must not be greater than " + MaxInterestRate);
        }
    }

    /// <summary>
    /// Bootstrapper for Interest Rate Vol.
    /// </summary>
    [Serializable]
    public class InterestRateVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(InterestRateVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for Interest Yield Vol.
    /// </summary>
    [Serializable]
    public class InterestYieldVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(InterestYieldVol); }
        }
    }

    /// <summary>
    /// Bootstrapper for Price Index Vol.
    /// </summary>
    [Serializable]
    public class PriceIndexVolSolver : SurfaceSolver
    {
        /// <inheritdoc />
        public override Type PriceFactorType
        {
            get { return typeof(PriceIndexVolatility); }
        }
    }

    /// <summary>
    /// Class for common aspects of bootstrapper classes.
    /// </summary>
    /// <typeparam name="T">The type of object contained in the BootstrapperProblem.</typeparam>
    public abstract class BootstrapperProblem<T> : IRootFindingProblem1D where T : IBootstrapperParameters
    {
        /// <summary>
        /// Gets or sets the settings for the bootstrapper.
        /// </summary>
        public T Settings { get; set; }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. This is read from the LowerBound property on the Settings object.
        /// </summary>
        double IRootFindingProblem1D.LowerBracket
        {
            get { return Settings.Lower_Bracket; }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. This is read from the UpperBound property on the Settings object.
        /// </summary>
        double IRootFindingProblem1D.UpperBracket
        {
            get { return Settings.Upper_Bracket; }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. This is read from the Tolerence property on teh Settings object.
        /// </summary>
        double IRootFindingProblem1D.Tolerance
        {
            get { return Settings.Tolerance; }
        }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Gets the first deal in the deallist with a currency.
        /// </summary>
        /// <param name="deal">The deal we wish to get the first deal currency of.</param>
        /// <returns>The deal containing the first deal currency.</returns>
        public static Deal GetFirstSubDealWithCurrency(Deal deal)
        {
            if (!string.IsNullOrEmpty(deal.DealCurrency()))
                return deal;

            if (deal is StructuredDeal)
            {
                return GetFirstSubDealWithCurrency(deal.fItems.First());
            }

            return deal;
        }

        /// <summary>
        /// Use point in bootstrapper.
        /// </summary>
        public static bool UsePointInBootstrapper(IBenchmarkDealPoint point, TDate baseDate, ICalendarData calendars, IStaticDataObjects staticData, ErrorList errors)
        {
            // Only use active resolved points 
            return point.Use == YesNo.Yes && point.TryResolve(baseDate, calendars, staticData, errors);
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since the zero curve problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double zero)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Apply value to the point to be bootstrapped.
        /// </summary>
        public abstract void PreparePoint(double value);

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public abstract string DescribePoint();

        /// <summary>
        /// This is the function of the root search.
        /// At t = 0 zero curve is 0.0 and its log is zero
        /// </summary>
        public abstract double Value();

        /// <summary>
        /// Target value for root search.
        /// </summary>
        public virtual double TargetValue()
        {
            return 0.0;
        }

        /// <summary>
        /// This is the function of the root search.
        /// At t = 0 zero curve is 0.0 and its log is zero
        /// </summary>
        double IRootFindingProblem1D.Function(double value)
        {
            PreparePoint(value);

            // Value underlying deal 
            var v = Value();
            if (double.IsNaN(v))
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture, "NaN value in bootstrap for point {0} value {1:0.00}", DescribePoint(), v));

            return v - TargetValue();
        }

        /// <summary>
        /// Call Function and catch any exceptions returning NaN in that case
        /// </summary>
        public double FunctionCaller(double zero, ErrorList errors)
        {
            try
            {
                return ((IRootFindingProblem1D)this).Function(zero);
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Warning, e.Message);
            }

            return double.NaN;
        }

        /// <summary>
        /// Select a proxy root after failure to root find by Brent. 
        /// </summary>
        /// <param name="marketDataId">Market data ID</param>
        /// <param name="pointId">Point descriptor</param>
        /// <param name="lowerBracketValue">Value at lower bracket</param>
        /// <param name="upperBracketValue">Value at Upper bracket</param>
        /// <param name="errors">ErrorList to add error message</param>
        /// <returns>Returns value to use as a proxy Brent solution.</returns>
        public double ProxyRoot(string marketDataId, string pointId, out double lowerBracketValue, out double upperBracketValue, ErrorList errors)
        {
            lowerBracketValue = FunctionCaller(Settings.Lower_Bracket, errors);
            upperBracketValue = FunctionCaller(Settings.Upper_Bracket, errors);

            bool useLowerLimit;
            string typeOfIssue;
            if (double.IsNaN(lowerBracketValue) && double.IsNaN(upperBracketValue))
            {
                useLowerLimit = true;
                typeOfIssue = "Both brackets are NAN";
            }
            else if (double.IsNaN(lowerBracketValue))
            {
                useLowerLimit = false;
                typeOfIssue = "Lower bracket is NAN";
            }
            else if (double.IsNaN(upperBracketValue))
            {
                useLowerLimit = true;
                typeOfIssue = "Upper bracket is NAN";
            }
            else if (CalcUtils.IsTiny(lowerBracketValue - upperBracketValue))
            {
                useLowerLimit = true;
                typeOfIssue = "No variation across brackets";
            }
            else if (lowerBracketValue * upperBracketValue > 0)
            {
                useLowerLimit = Math.Abs(lowerBracketValue) < Math.Abs(upperBracketValue);
                typeOfIssue = useLowerLimit ? "solution below lower bracket" : "solution above upper bracket";
            }
            else
            {
                useLowerLimit = Math.Abs(lowerBracketValue) < Math.Abs(upperBracketValue);
                typeOfIssue = "Unknown issue";
            }

            var limitToUse = useLowerLimit ? Settings.Lower_Bracket : Settings.Upper_Bracket;

            errors.Add(ErrorLevel.Warning, string.Format(
                    CultureInfo.InvariantCulture, "Curve {0} quote {1} cannot be calibrated. Solution is {2}. Target/Low/High deal values are {3}/{4}/{5}. Assuming {6}: {7}",
                            marketDataId,
                            pointId,
                            typeOfIssue,
                            double.IsNaN(TargetValue())
                                ? "NaN"
                                : (Percentage.OverPercentagePoint * TargetValue()).ToString("0:00%", CultureInfo.InvariantCulture),
                            double.IsNaN(lowerBracketValue + TargetValue())
                                ? "NaN"
                                : (Percentage.OverPercentagePoint * (lowerBracketValue + TargetValue())).ToString("0:00%", CultureInfo.InvariantCulture),
                            double.IsNaN(upperBracketValue + TargetValue())
                                ? "NaN"
                                : (Percentage.OverPercentagePoint * (upperBracketValue + TargetValue())).ToString("0:00%", CultureInfo.InvariantCulture),
                            useLowerLimit
                                ? "Lower Limit"
                                : "Upper Limit",
                            (Percentage.OverPercentagePoint * limitToUse).ToString("0:00%", CultureInfo.InvariantCulture)));

            return limitToUse;
        }
    }

    /// <summary>
    /// Implementation of INumericalProperty for scalar values (i.e. value not kept in an array).
    /// </summary>
    internal class ScalarProperty : INumericalProperty
    {
        private PropertyDescriptor fPropertyDescriptor;
        private PriceFactor fPriceFactor;

        /// <inheritdoc />
        public ScalarProperty(PropertyDescriptor descriptor, PriceFactor priceFactor)
        {
            fPriceFactor = priceFactor;
            fPropertyDescriptor = descriptor;
        }

        /// <summary>
        /// Puts the value x into the appropriate place for scalars in readiness for valuation.
        /// </summary>
        void INumericalProperty.SetValue(double x)
        {
            fPropertyDescriptor.SetValue(fPriceFactor, x);
        }
    }

    /// <summary>
    /// Implementation of INumericalProperty for curve values (i.e. value stored in a 1D array).
    /// </summary>
    internal class CurveProperty : INumericalProperty
    {
        private DoubleCurve fCurve;

        /// <inheritdoc />
        public CurveProperty(PropertyDescriptor descriptor, PriceFactor priceFactor)
        {
            fCurve = (DoubleCurve)descriptor.GetValue(priceFactor);

            if (fCurve == null)
                throw new AnalyticsException("The nominated property was not a curve.");

            fCurve.Clear();
        }

        /// <summary>
        /// Puts the value x into the appropriate place for curves in readiness for valuation.
        /// </summary>
        void INumericalProperty.SetValue(double x)
        {
            fCurve[0.0] = x;
        }
    }

    /// <summary>
    /// Implementation of INumericalProperty for surface values (i.e. value stored in a many-D array).
    /// </summary>
    internal class SurfaceProperty : INumericalProperty
    {
        private Surface fSurface;
        private double[] fOrigin;

        /// <inheritdoc />
        public SurfaceProperty(PropertyDescriptor descriptor, PriceFactor priceFactor)
        {
            fSurface = (Surface)descriptor.GetValue(priceFactor);

            if (fSurface == null)
                throw new AnalyticsException("The nominated property was not a surface.");

            fOrigin = Enumerable.Repeat(0.0, fSurface.Dimension).ToArray();
            fSurface.Clear();
        }

        /// <summary>
        /// Puts the value x into the appropriate place for surfaces in readiness for valuation.
        /// </summary>
        void INumericalProperty.SetValue(double x)
        {
            fSurface.SetValue(fOrigin, x);
        }
    }

    /// <summary>
    /// The ZeroCurveProblem class which encapsulates calibrating a set of zero curve points to a set of 
    /// interest rate and bond quotes. The method CalculateUnknowns calibrates the full set of zero curve points using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    internal class ZeroCurveProblem : BootstrapperProblem<InterestRateBootstrapperBase> 
    {
        private const bool ConstrainSpreadByAllInForwards = true;

        private Valuation fValuation;
        private Valuation fHedgeValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private DealList fDeals;
        private ValuationList fModels;
        private PriceFactorList fFactors;
        private ErrorList fErrors;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private InterestRate fZeroCurve;
        private int fBootstrapPoint; // index of the zero curve point being bootstrapped
        private ValuationSelector fValuationSelector;

        /// <summary>
        /// Apply the value to the bootstrap.
        /// </summary>
        public override void PreparePoint(double zero)
        {
            if (fBootstrapPoint >= fZeroCurve.Curve.Count)
                throw new AnalyticsException("Bootstrapping point out of curve range.");

            if (fBootstrapPoint == 1)
                fZeroCurve.Curve[fZeroCurve.Curve.X[0]] = zero;
            fZeroCurve.Curve[fZeroCurve.Curve.X[fBootstrapPoint]] = zero;
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override string DescribePoint()
        {
            return fBootstrapPoint.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Calibrates the zero points for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(
            InterestRatePricesBase marketPrices,
            IBootstrappingData bootstrappingData,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;
            double lowerLimitForSearch = Settings.Lower_Bracket;
            Evolution storedEvolution = priceFactors.NoModelEvolution;
            priceFactors.NoModelEvolution = Evolution.RiskNeutral;

            try
            {
                InitialiseProblem(bootstrappingData, marketPrices, priceFactors, errors);
                return CalibrateUnknowns(marketPrices, rootFinder);
            }
            finally
            {
                Settings.Lower_Bracket = lowerLimitForSearch;
                priceFactors.BaseDate = savedBaseDate;
                priceFactors.NoModelEvolution = storedEvolution;
            }
        }

        /// <summary>
        /// Value the underlying deal
        /// </summary>
        public override double Value()
        {
            fResults.Clear();
            fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
            var pv = fResults.Profile.Y[0][0];   // NB: dirty value

            if (fHedgeValuation != null)
            {
                fResults.Clear();
                fHedgeValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                pv += fResults.Profile.Y[0][0];
            }

            return pv;
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(
            IBootstrappingData bootstrappingData,
            IEnumerable<IBenchmarkDealCurvePoint> marketData,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            fErrors = errors;
            fFactors = priceFactors;

            // Override priceFactors base date if a date is supplied in Settings.
            if (Settings.Base_Date != 0.0)
                fFactors.BaseDate = Settings.Base_Date;

            fFactors.InitializeForSingleScenario();
            fDeals = new DealList();

            foreach (var point in marketData)
            {
                // Only use active resolved points 
                if (UsePointInBootstrapper(point, fFactors.BaseDate, priceFactors.CalendarData, priceFactors.StaticData, errors))
                    fDeals.Add(point.Deal);
            }

            fModels = new ValuationList(bootstrappingData.MarketData.ValuationConfig, fDeals, fErrors);
            fValuationSelector = bootstrappingData.MarketData.ValuationConfig;
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(MarketPrice marketPrice, IRootFinder1D rootFinder)
        {
            var results = new List<PriceFactor>();
            int iValuationModel = -1;
            fBootstrapPoint = 0;
            var interestRatePrices = marketPrice as InterestRatePricesBase;
            if (interestRatePrices == null)
                return results;

            try
            {
                // We know that the price factor will exist by this point
                fZeroCurve = fFactors.Get<InterestRate>(interestRatePrices.ID.ID);

                bool isSpreadCurve = fZeroCurve.IsSpread();
                var parentCurve = isSpreadCurve 
                    ? fFactors.Get<InterestRate>(fZeroCurve.fID[0]) 
                    : new InterestRate();

                double lowerLimitForSearch = Settings.Lower_Bracket;

                // we want to make sure that after we're done with experimenting, we put
                // the original (unaltered) price factor back.
                var original = (IPriceFactor)fZeroCurve.Clone();

                double minusLogDfPrevPoint = 0.0;

                using (new ActionDisposable(() => fFactors.Replace(original)))
                {
                    var priceModel = fZeroCurve.GetPriceModel();
                    try
                    {
                        fZeroCurve.SetPriceModel(null);
                        fZeroCurve.Curve.Clear();
                        fZeroCurve.Curve[0] = 0;

                        // store log allin df to set lower limit for next point
                        using (var cache = Vector.Cache(1))
                        {
                            var df = cache.Get();

                            // Loop over all points in zero market data
                            foreach (var point in interestRatePrices)
                            {
                                // Only use active resolved points 
                                if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, fErrors))
                                    continue;

                                // Index of the valuation model for this point (active resolved).
                                ++iValuationModel;

                                // time in years to this point's sensitivity point on the price factor 
                                double dealTermYears = CalcUtils.DaysToYears(point.PriceFactorSensitivityDate() - fFactors.BaseDate);

                                // A point must affect a forward point.
                                if (dealTermYears <= 0.0)
                                {
                                    fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1}: deal expired. Point is rejected.", interestRatePrices.ID.ID, point.Description));
                                    continue;
                                }

                                // Warn that coincident points are ignored except first one
                                if (CalcUtils.IsTiny(dealTermYears - fZeroCurve.Curve.LastX()))
                                {
                                    fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Coincident curve points {0} ignoring deal {1} ", interestRatePrices.ID.ID, point.Description));
                                    continue;
                                }

                                // Error if points are presented in wrong maturity order
                                if (dealTermYears <= fZeroCurve.Curve.LastX())
                                {
                                    fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve points in incorrect order {0} deal {1} ", interestRatePrices.ID.ID, point.Description));
                                    return results;
                                }

                                // Add the new point to the zero curve.
                                fZeroCurve.Curve[dealTermYears] = 0;
                                fBootstrapPoint = fZeroCurve.Curve.Count - 1;

                                // Before we resolve the point set the notionals of a cross currency swap to be spot par.
                                double spotFx = 1.0;
                                string payCcy = string.Empty;
                                string recCcy = string.Empty;
                                var crossCcySwap = point.Deal as SwapCurrencyDeal;
                                var oisBasisSwap = point.Deal as OvernightIndexCurrencySwapDeal;
                                var fxForward = point.Deal as FXForwardDeal;
                                var fxPoint = point as ForwardFXPoint;
                                if (crossCcySwap != null)
                                {
                                    payCcy = crossCcySwap.Pay_Currency;
                                    recCcy = crossCcySwap.Receive_Currency;
                                }
                                else if (oisBasisSwap != null)
                                {
                                    payCcy = oisBasisSwap.Pay_Currency;
                                    recCcy = oisBasisSwap.Receive_Currency;
                                }
                                else if (fxForward != null)
                                {
                                    payCcy = fxForward.Sell_Currency;
                                    recCcy = fxForward.Buy_Currency;
                                }

                                // For the duration of bootstrapping each point, set the FX rate price models to null and store their original models
                                FxRate payFx = null;
                                FxRate receiveFx = null;
                                PriceModel payCcyModel = null;
                                PriceModel recCcyModel = null;
                                try
                                {
                                    // get next valuation model
                                    fValuation = fModels[iValuationModel];

                                    if (fValuation == null)
                                    {
                                        fErrors.Add(ErrorLevel.Error,
                                                    string.Format(CultureInfo.InvariantCulture,
                                                        "There was a problem finding the valuation model for curve {0} deal {1} ",
                                                        interestRatePrices.ID.ID, point.Description));
                                        return results;
                                    }

                                    // Setting receive notionals of cross currency quotes to be par at cross currency spot. The points themselves
                                    // cannot set these values because they do not have access to the FXRate price factor when they set the deal attributes.
                                    if (payCcy != recCcy)
                                    {
                                        fFactors.TryGet(payCcy, out payFx);
                                        fFactors.TryGet(recCcy, out receiveFx);
                                        payCcyModel = payFx.GetPriceModel();
                                        recCcyModel = receiveFx.GetPriceModel();
                                        payFx.SetPriceModel(null);
                                        receiveFx.SetPriceModel(null);
                                        spotFx = receiveFx.BaseCurrencySpotPrice() / payFx.BaseCurrencySpotPrice();
                                    }

                                    if (crossCcySwap != null)
                                    {
                                        crossCcySwap.Receive_Principal = crossCcySwap.Pay_Principal / spotFx;
                                        crossCcySwap.UnBuild();
                                        crossCcySwap.BuildIfValid(new DealSkin.BuildParameters(fErrors, fFactors.CalendarData, fFactors.StaticData));

                                        // Rebuilding DealSkin creates new CashFlow deal object, the reference in valuation object needs to be reset.
                                        fValuation.fItems = new ValuationList(fValuationSelector, crossCcySwap.fItems, fErrors);
                                    }
                                    else if (oisBasisSwap != null)
                                    {
                                        oisBasisSwap.Receive_Principal = oisBasisSwap.Pay_Principal / spotFx;
                                        oisBasisSwap.UnBuild();
                                        oisBasisSwap.BuildIfValid(new DealSkin.BuildParameters(fErrors, fFactors.CalendarData, fFactors.StaticData));

                                        // Rebuilding DealSkin creates new CashFlow deal object, the reference in valuation object needs to be reset.
                                        fValuation.fItems = new ValuationList(fValuationSelector, oisBasisSwap.fItems, fErrors);
                                    }
                                    else if (fxPoint != null)
                                    {
                                        if (fxPoint.Quote_Type == ForwardFXPoint.QuoteTypes.Forward_Points)
                                        {
                                            fxForward.Buy_Amount = 1.0 / (spotFx + point.Quoted_Market_Value / fxPoint.QuoteScalar());
                                        }
                                        else
                                        {
                                            fxForward.Buy_Amount = fxPoint.Quoted_Market_Value / fxPoint.QuoteScalar();
                                        }
                                    }

                                    // valuation requires base time grid
                                    fBaseTimeGrid = new BaseTimeGrid(0, false);

                                    var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);
                                    fResults = new ValuationResults(resultsRequired);
                                    fValuationResults = new MultipleValuationResults(fResults);

                                    fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
                                    fValuationOptions = new ValuationOptions(fDealResultAssociations, false);

                                    double lastTenorYears = fBootstrapPoint == 0 ? 0.0 : fZeroCurve.Curve.X[fBootstrapPoint - 1];
                                    double thisIntervalYears = dealTermYears - lastTenorYears;

                                    // Lower_Bracket is set to the zero for dealTermYears that makes the forward from the previous rate be the given value of Lower_Bracket
                                    if (!isSpreadCurve)
                                    {
                                        Settings.Lower_Bracket = (minusLogDfPrevPoint + lowerLimitForSearch * thisIntervalYears) / dealTermYears;
                                    }
                                    else if (ConstrainSpreadByAllInForwards)
                                    {
                                        // lower limit of spread to keep the all-in curve forwards positive
                                        parentCurve.GetValue(df, 0.0, dealTermYears);
                                        double minusLogBaseCurve = -Math.Log(df[0]);
                                        Settings.Lower_Bracket = (minusLogDfPrevPoint - minusLogBaseCurve + lowerLimitForSearch * thisIntervalYears) / dealTermYears;
                                    }

                                    if (fValuation.Deal is Bond)
                                    {
                                        if (point.QuoteType() == "Yield")
                                            CalculateQuotedBondPriceFromYield(point.Quoted_Market_Value);
                                    }

                                    fValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                                    fHedgeValuation = point.CreateHedgeIfRequired(fDeals, fErrors, fFactors, fValuationSelector, fResults, fValuationResults, fDealResultAssociations, fBaseTimeGrid, fValuationOptions, resultsRequired);

                                    // Two attempts to find the root. If first search fails adjust the bracket range.
                                    for (var itry = 0; itry < 2; ++itry)
                                    {
                                        // root search
                                        // success will only be set if the Brent search finds a solution and no exceptions are thrown.
                                        bool success;
                                        try
                                        {
                                            // solve the fBootstrapPoint'th zero rate for this deal
                                            rootFinder.FindRoot(this);
                                            success = rootFinder.IsSolved && !double.IsNaN(fZeroCurve.Curve.Y[fBootstrapPoint]);
                                            if (success)
                                                PreparePoint(rootFinder.RootValue);
                                        }
                                        catch (Exception)
                                        {
                                            success = false;
                                        }

                                        // Root found so break out of iTry loop.
                                        if (success)
                                            break;

                                        double dLow, dHigh;

                                        try
                                        {
                                            // If there is a NaN at one or other limit then restrict the search range
                                            if (itry == 0)
                                            {
                                                // Do test valuations to see if either of the bracket values is NAN
                                                dLow = FunctionCaller(Settings.Lower_Bracket, new ErrorList());
                                                dHigh = FunctionCaller(Settings.Upper_Bracket, new ErrorList());

                                                if (!(double.IsNaN(dLow) || double.IsNaN(dHigh)))
                                                {
                                                    // Proxy from current best estimates
                                                    PreparePoint(ProxyRoot(interestRatePrices.ID.ID, point.Description, out dLow, out dHigh, fErrors));
                                                    break;
                                                }

                                                // If NaN at both limits then quit bootstrapper
                                                if (double.IsNaN(dLow) && double.IsNaN(dHigh))
                                                {
                                                    fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1} cannot be calibrated. Error is {2}", interestRatePrices.ID.ID, point.Description, "Both bracketing valuations are NAN"));
                                                    return results;
                                                }

                                                var moveUpper = double.IsNaN(dHigh);
                                                var xFixed = moveUpper ? Settings.Lower_Bracket : Settings.Upper_Bracket;
                                                var vFixed = moveUpper ? dLow : dHigh;
                                                var xTest = moveUpper ? Settings.Upper_Bracket : Settings.Lower_Bracket;

                                                // iterate to find range to search that brackets the root
                                                var foundNewBracket = false;
                                                var mostRecentInvalidX = xTest;
                                                xTest = 0.5 * (xFixed + xTest);
                                                for (var iter = 0; iter < 10; ++iter)
                                                {
                                                    var vTest = FunctionCaller(xTest, new ErrorList());
                                                    if (double.IsNaN(vTest))
                                                    {
                                                        mostRecentInvalidX = xTest;

                                                        // vTest is still NaN so bisect the search range
                                                        xTest = 0.5 * (xFixed + xTest);
                                                    }
                                                    else
                                                    {
                                                        if (vTest * vFixed > 0.0)
                                                        {
                                                            // vTest is not NaN but doesn't bracket the root so widen the search
                                                            // half way back to the narrowest NaN bracket found so far
                                                            xTest = 0.5 * (xTest + mostRecentInvalidX);
                                                        }
                                                        else
                                                        {
                                                            // assign the moveable bracket to the value found and quit bracket search
                                                            if (moveUpper)
                                                                Settings.Upper_Bracket = xTest;
                                                            else
                                                                Settings.Lower_Bracket = xTest;
                                                            foundNewBracket = true;
                                                            break;
                                                        }
                                                    }
                                                }

                                                // Improved brackets from NAN so try again
                                                if (foundNewBracket)
                                                    continue;

                                                // No improved bracket from NAN, bootstrapping has failed.
                                                fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1} cannot be calibrated. Error is {2}", interestRatePrices.ID.ID, point.Description, "Cannot find a bracket"));
                                                return results;
                                            }
                                        }
                                        catch (Exception e)
                                        {
                                            fErrors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture,
                                                            "Curve {0} quote {1} cannot be calibrated. Error is {2}", interestRatePrices.ID.ID, point.Description, e.Message));
                                            return results;
                                        }

                                        // Proxy from current best estimates
                                        PreparePoint(ProxyRoot(interestRatePrices.ID.ID, point.Description, out dLow, out dHigh, fErrors));
                                    }

                                    // lower limit of spread to keep the all-in curve forwards positive
                                    fZeroCurve.GetValue(df, 0.0, dealTermYears);
                                    minusLogDfPrevPoint = -Math.Log(df[0]);
                                }
                                finally
                                {
                                    point.PostBootstrap();

                                    // Restore FX rate price models
                                    if (payFx != null && payCcyModel != null)
                                        payFx.SetPriceModel(payCcyModel);
                                    if (receiveFx != null && recCcyModel != null)
                                        receiveFx.SetPriceModel(recCcyModel);
                                }
                            }
                        }
                    }
                    finally
                    {
                        fZeroCurve.SetPriceModel(priceModel);
                    }

                    // Store the calculated curve
                    var clone = (PriceFactor)fZeroCurve.Clone();
                    fZeroCurve = null;
                    results.Add(clone);
                }
            }
            catch (Exception e)
            {
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Curve {0} quote {1} out of {2}. Error: {3}", interestRatePrices.ID.ID, iValuationModel, interestRatePrices.Count(), e.Message));
            }

            return results;
        }

        private void CalculateQuotedBondPriceFromYield(double quotedMarketValue)
        {
            var bond = fValuation.Deal as Bond;
            var cashflowListDeal = fValuation.fItems != null && fValuation.fItems.Any() ? fValuation.fItems[0].Deal as CFFixedInterestListDeal : null;
            var cashflowList = cashflowListDeal != null ? cashflowListDeal.Cashflows : null;
            if (cashflowList == null || cashflowList.Count() == 0)
            {
                fErrors.Add(ErrorLevel.Error, "bond does not have a fixed interest cashflow list");
                return;
            }

            cashflowList.CalculateInterest(fFactors.BaseDate);
            var converter = new BondPriceYieldConverter(bond.Settlement_Date, bond.Coupon_Interval, cashflowList);
            double quotedYield = quotedMarketValue * Percentage.PercentagePoint;
            double quotedPrice = converter.PriceFromYield(quotedYield);

            bond.Price_Is_Clean = YesNo.No;
            bond.Price = Percentage.OverPercentagePoint * quotedPrice;
            cashflowListDeal.Settlement_Amount_Is_Clean = YesNo.No;
            cashflowListDeal.Settlement_Amount = quotedPrice;
        }
    }

    /// <summary>
    /// The InterestYieldVolProblem class which encapsulates calibrating a set of volatility curve points to a set of 
    /// interest rate and bond quotes. The method CalculateUnknowns calibrates the full set of volatility curve points using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    internal class InterestYieldVolProblem : BootstrapperProblem<InterestYieldVolBootstrapper>
    {
        const bool ImpliedVolQuoteType = false;

        private ValuationSelector fValuationConfig;
        private Valuation fValuation;
        private Valuation fSecondValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private PriceFactorList fFactors;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private InterestVol fInterestYieldVolatility;
        private double fTargetValue;
        private Dictionary<int, double> fTenorsForMonths;
        private double[] fBootstrapPoint = new double[] { 0, 0, 0 }; // moneyness, timeToExpiry, tenor 

        /// <summary>
        /// Apply the value to the bootstrap.
        /// </summary>
        public override void PreparePoint(double value)
        {
            fInterestYieldVolatility.Surface.SetValue(fBootstrapPoint, value);
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override string DescribePoint()
        {
            return fBootstrapPoint.ToString();
        }

        /// <summary>
        /// Target value for root search.
        /// </summary>
        public override double TargetValue()
        {
            return fTargetValue;
        }

        /// <summary>
        /// Calibrates the volatility points for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(
            InterestYieldVolPrices marketPrices,
            IBootstrappingData bootstrappingData,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;
            Evolution storedEvolution = priceFactors.NoModelEvolution;
            priceFactors.NoModelEvolution = Evolution.RiskNeutral;

            try
            {
                InitialiseProblem(bootstrappingData, priceFactors);
                return CalibrateUnknowns(marketPrices, rootFinder, errors);
            }
            finally
            {
                priceFactors.BaseDate = savedBaseDate;
                priceFactors.NoModelEvolution = storedEvolution;
            }
        }

        /// <summary>
        /// Value the underlying deal(s).
        /// </summary>
        public override double Value()
        {
            fResults.Clear();
            fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
            var pv = fResults.Profile.Y[0][0];

            if (fSecondValuation != null)
            {
                fResults.Clear();
                fSecondValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                pv += fResults.Profile.Y[0][0];
            }

            return pv;
        }

        /// <summary>
        /// Return a surface with zero value
        /// </summary>
        private static Surface ZeroVol()
        {
            var surface = new Surface(3);
            surface.SetValue(new double[] { 0, 0, 0 }, 0);
            return surface;
        }

        private static int TenorInMonths(double tenor)
        {
            return (int)(Math.Round(tenor * 12.0));
        }

        /// <summary>
        /// Return swapRate implied for the given swaptionDeal
        /// </summary>
        /// <param name="swaption">Base swaption.</param>
        /// <param name="errors">Error log.</param>
        /// <returns>Swap rate of the swaption passed in.</returns>
        private double SwapRate(SwaptionDeal swaption, ErrorList errors)
        {
            double swapRate;

            var storeYieldSurface = new Surface(fInterestYieldVolatility.Surface);

            try
            {
                const double LowStrike = 1.0e-4;
                const double HighStrike = 10;

                var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);

                // Swap is in the same direction as swaption argument. 
                SwaptionDeal cloneReceiver, clonePayer;
 
                if (swaption.Payer_Receiver == PayerReceiver.Payer)
                {
                    clonePayer = swaption.Clone() as SwaptionDeal;
                    cloneReceiver = CreateReversedSwaption(clonePayer);
                }
                else
                {
                    cloneReceiver = swaption.Clone() as SwaptionDeal;
                    clonePayer = CreateReversedSwaption(cloneReceiver);
                }

                if (cloneReceiver == null)
                    throw new AnalyticsException("Can't clone swaption");
                if (clonePayer == null)
                    throw new AnalyticsException("Can't clone swaption");

                clonePayer.Swap_Rate = LowStrike;
                cloneReceiver.Swap_Rate = HighStrike;
                clonePayer.Buy_Sell = cloneReceiver.Buy_Sell == BuySell.Buy ? BuySell.Sell : BuySell.Buy;

                fInterestYieldVolatility.Surface = ZeroVol();

                var tmpModel = new ValuationList(fValuationConfig, new DealList { clonePayer }, errors);
                tmpModel.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                fResults.Clear();
                tmpModel.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                double pv0 = fResults.Profile.Y[0][0];

                tmpModel = new ValuationList(fValuationConfig, new DealList { cloneReceiver }, errors);
                tmpModel.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                fResults.Clear();
                tmpModel.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                double pv1 = fResults.Profile.Y[0][0];

                // SwapRate is interpolation of these two values to zero.
                if (pv0 * pv1 > 0)
                    errors.Add(ErrorLevel.Error, "swap rate not between 1bp and 1000bps");

                swapRate = LowStrike + (HighStrike - LowStrike) * pv0 / (pv0 - pv1);
            }
            finally
            {
                fInterestYieldVolatility.Surface = storeYieldSurface;
            }

            return swapRate;
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(MarketPrice marketPrice, IRootFinder1D rootFinder, ErrorList errors)
        {
            var results = new List<PriceFactor>();
            
            var interestYieldMarketPrice = marketPrice as InterestYieldVolPrices;
            if (interestYieldMarketPrice == null)
                throw new AnalyticsException("MarketPrice cannot be cast to InterestYieldVolPrices");

            // We know that the price factor will exist by this point.
            fInterestYieldVolatility = fFactors.Get<InterestYieldVol>(interestYieldMarketPrice.ID.ID);
            fInterestYieldVolatility.Distribution_Type = interestYieldMarketPrice.Distribution_Type;

            var originalYieldVolatility = fInterestYieldVolatility.Clone() as InterestYieldVol;
            if (originalYieldVolatility  == null)
                throw new InvalidCastException("Interest yield volatility cannot be cloned as an InterestYieldVol");

            // Switch off model evolution
            PriceModel storedPriceModel = fInterestYieldVolatility.GetPriceModel();
            
            try
            {
                fInterestYieldVolatility.SetPriceModel(null);
                fInterestYieldVolatility.Surface.Clear();

                var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);

                fResults = new ValuationResults(resultsRequired);
                fValuationResults = new MultipleValuationResults(fResults);
                fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
                fValuationOptions = new ValuationOptions(fDealResultAssociations, false);

                // Make a set of tenors to store (the largest tenor in each month)
                fTenorsForMonths = new Dictionary<int, double>();
                IBenchmarkSurfacePoint prevPoint = null;
                var dealsToBootstrap = new List<IInterestYieldVolSurfacePoint<Deal>>();

                // Loop over all points in volatility market data.
                foreach (var point in interestYieldMarketPrice)
                {
                    // Only use active resolved points 
                    if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var dealPoint = point as IInterestYieldVolSurfacePoint<Deal>;
                    if (dealPoint == null)
                        throw new AnalyticsException("Point cannot be interpreted as a IInterestYieldVolSurfacePoint");

                    // Make sure we don't have coincident points
                    if (prevPoint != null)
                    {
                        // Warn if points have the same surface coordinate
                        if (dealPoint.ComparePointsInSurface(prevPoint) == 0)
                        {
                            errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Coincident surface points {0} using {1} ignoring {2} ", interestYieldMarketPrice.ID.ID, prevPoint.Description, point.Descriptor));
                            continue;
                        }
                    }

                    var tenor = GetTenor(dealPoint);
                    int tenorMonths = TenorInMonths(tenor);
                    fTenorsForMonths[tenorMonths] = Math.Max(tenor, fTenorsForMonths.ContainsKey(tenorMonths) ? fTenorsForMonths[tenorMonths] : 0.0);

                    dealsToBootstrap.Add(dealPoint);
                    prevPoint = point;
                }

                foreach (var point in dealsToBootstrap)
                {
                    var quoteType = PrepareValuation(errors, point, resultsRequired);

                    // If quote type is implied volatility then there is no need to do any valuation and method puts the given implied vol on the vol surface.
                    if (quoteType == ImpliedVolQuoteType)
                        continue;

                    try
                    {
                        // Root search volatility to match target quote.
                        // success will only be set if the Brent search finds a solution and no exceptions are throw.
                        rootFinder.FindRoot(this);
                        var success = rootFinder.IsSolved && !double.IsNaN(fInterestYieldVolatility.Surface.GetValueVarArgs(fBootstrapPoint));
                        if (success)
                        {
                            PreparePoint(rootFinder.RootValue);
                        }
                    }
                    catch
                    {
                        try
                        {
                            // If we have already adjusted the brackets or there is no NaN at either bracket then use the best proxy for a root
                            double dLow, dHigh;
                            PreparePoint(ProxyRoot(interestYieldMarketPrice.ID.ID, point.GetDescription(), out dLow, out dHigh, errors));
                        }
                        catch (Exception e)
                        {
                            errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture,
                                "Curve {0} quote {1} cannot be calibrated. Error is {2}", interestYieldMarketPrice.ID.ID, point.GetDescription(), e.Message));
                            return results;
                        }
                    }
                }

                // Store the calculated surfaces.
                results.Add(fInterestYieldVolatility);
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Curve {0}. Error: {1}", interestYieldMarketPrice.ID.ID, e.Message));
                fInterestYieldVolatility = originalYieldVolatility;
                fFactors.Replace(originalYieldVolatility);
            }
            finally
            {
                fInterestYieldVolatility.SetPriceModel(storedPriceModel);
            }

            return results;
        }

        private double GetTenor(IInterestYieldVolSurfacePoint<Deal> dealPoint)
        {
            var bondFutureOptionPoint = dealPoint as BondFuturesOptionPoint;
            var maturity = dealPoint.GetMaturity();
            if (bondFutureOptionPoint != null)
            {
                var bfb = fFactors.Get<BondFuturesBasis>(FutureBase.GetFactorID(bondFutureOptionPoint.BenchmarkDeal().Contract, maturity));
                maturity = bfb.CTD_Maturity_Date;
            }

            return dealPoint.CalculateTenor(maturity);
        }

        private void ConvertPriceVolToYieldVol(IInterestYieldVolSurfacePoint<Deal> dealPoint)
        {
            var bondFutureOptionPoint = dealPoint as BondFuturesOptionPoint;

            TDate bondMaturityDate = new TDate(0.0);
            Percentage couponRate = 0.0;
            Period couponInterval = 0.0;
            IInterestRate discountRate = new InterestRate();
            string discount;
            TDate maturity = new TDate(0.0);
            
            // If Bond Future Option Point is null, go to the transformation for the Bond Option Point
            if (bondFutureOptionPoint != null)
            {
                BondFutureOption underlyingBfoDeal = bondFutureOptionPoint.BenchmarkDeal();

                maturity = dealPoint.GetMaturity(); // Future Settlement Date
                var bfop = fFactors.Get<BondFuturesBasis>(FutureBase.GetFactorID(underlyingBfoDeal.Contract, maturity));
                bondMaturityDate = bfop.CTD_Maturity_Date;
                couponRate = bfop.CTD_Coupon_Rate;
                couponInterval = bfop.CTD_Coupon_Interval;
                discount = InterestRateUtils.GetRateId(underlyingBfoDeal.Discount_Rate, underlyingBfoDeal.Currency);   
            }
            else
            {
                var bondOptionPoint = dealPoint as BondOptionPoint;

                Debug.Assert(bondOptionPoint != null);

                BondOptionDeal underlyingBoDeal = bondOptionPoint.BenchmarkDeal();
                maturity = underlyingBoDeal.Expiry_Date; // Option Expiry Date
                bondMaturityDate = underlyingBoDeal.Bond_Maturity_Date;
                couponRate = underlyingBoDeal.Coupon_Rate;
                couponInterval = underlyingBoDeal.Coupon_Interval;
                discount = InterestRateUtils.GetRateId(underlyingBoDeal.Discount_Rate, underlyingBoDeal.Currency);   
            }

            discountRate = DiscountRate.Get(fFactors, discount); 
            
            using (var cache = Vector.Cache(1))
            {
                var price = cache.Get();
                var macaulayDuration = cache.Get();
                var modifiedDuration = cache.Get();
                var volatility = cache.Get();
                var discountFactor = cache.Get();
                var yield = cache.Get();

                double tSettlement = CalcUtils.DaysToYears(maturity - fFactors.BaseDate);
                double tMaturity = CalcUtils.DaysToYears(bondMaturityDate - fFactors.BaseDate);

                discountRate.GetValue(discountFactor, 0, tSettlement);

                // Calculate forward price, yield and adjusted duration using simple bond price functions
                PricingFunctions.BondForwardPriceAndAdjustedMacaulayDuration(price, macaulayDuration, 0.0, tSettlement, tMaturity, couponRate, couponInterval, discountFactor, discountRate, null);
                PricingFunctions.BondYieldFromPrice(yield, tSettlement, tMaturity, couponRate, couponInterval, price);

                // Calculate Modified Duration from Macaulay Duration.
                PricingFunctions.GetModifiedDuration(modifiedDuration, macaulayDuration, yield, couponInterval);

                volatility.Assign(dealPoint.Quoted_Market_Value);

                // Convert lognormal price vol to (normal) yield vol
                volatility.AssignQuotient(volatility, modifiedDuration);

                if (fInterestYieldVolatility.GetDistributionType() == ProbabilityDistribution.Lognormal)
                {
                    // Convert lognormal price vol to lognormal yield vol
                    volatility.AssignQuotient(volatility, yield);
                }

                dealPoint.Quoted_Market_Value = volatility[0];
            }
        }

        /// <summary>
        /// Prepare all valuation objects for all deal points.
        /// </summary>
        /// <returns>False if dealPoint parameter is of Implied Volatility quote type 
        /// and trues otherwise. A false return type means that volatility is being passed 
        /// through an given and no valuation needs to be done.</returns>
        private bool PrepareValuation(ErrorList errors, IInterestYieldVolSurfacePoint<Deal> dealPoint, RequiredResults resultsRequired)
        {
            var swaptionPoint = dealPoint as SwaptionPoint;
            fSecondValuation = null;
            var tExpiry = dealPoint.GetTimeToExpiry(fFactors.BaseDate);
            var tenor = GetTenor(dealPoint);
            if (dealPoint.QuoteType() == BondOptionQuoteType.Price_Volatility.ToString())
                ConvertPriceVolToYieldVol(dealPoint);

            // Note: look up is on Tenor surfaces so is essential to bucket the tenors
            var nominalTenor = fTenorsForMonths[TenorInMonths(tenor)];

            var moneyness = double.NaN;
            var quotedMarketValueAtSpot = dealPoint.ScaledQuotedMarketValue();

            var quoteType = !ImpliedVolQuoteType;
            if (swaptionPoint != null)
            {
                quoteType = PrepareSwaptionValuation(swaptionPoint, resultsRequired, ref quotedMarketValueAtSpot,
                    out moneyness, errors);
            }
            else
            {
                quoteType = PrepareBondOptionValuation((IInterestYieldVolSurfacePoint<IBondForwardOption>)dealPoint, tExpiry, out moneyness);
            }

            // Add point to volatility surface. Store as [moneyness, expiry years, maturity years].
            fBootstrapPoint = new[] { moneyness, tExpiry, nominalTenor };

            if (quoteType == ImpliedVolQuoteType)
            {
                PreparePoint(dealPoint.ScaledQuotedMarketValue());
                return ImpliedVolQuoteType;
            }

            // Set up valuation model. 
            fValuation = new ValuationList(fValuationConfig, new DealList { dealPoint.BenchmarkDeal() }, errors)[0];
            fValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

            // convert spot value to base currency
            if (!CalcUtils.IsTiny(quotedMarketValueAtSpot) && dealPoint.GetCurrency() != fFactors.BaseCcyCode)
            {
                FxRate fxRate;
                fFactors.TryGet(dealPoint.GetCurrency(), out fxRate);
                quotedMarketValueAtSpot /= fxRate.BaseCurrencySpotPrice();
            }

            // Store target premium.
            fTargetValue = quotedMarketValueAtSpot;
            return !ImpliedVolQuoteType;
        }

        /// <summary>
        /// Calculates moneyness for the given bond option point or bond futures option point.
        /// </summary>
        ////private bool PrepareBondOptionValuation(BondOptionPoint bondOptionPoint, BondFuturesOptionPoint bondFuturesOptionPoint, double tExpiry, out double moneyness)
        private bool PrepareBondOptionValuation(IInterestYieldVolSurfacePoint<IBondForwardOption> dealPoint, double tExpiry, out double moneyness)
        {
            using (var cache = Vector.Cache(fFactors.NumScenarios))
            {
                var forwardPrice = cache.Get();
                var yield        = cache.Get();
                var strikeYield  = cache.Get();
                var df           = cache.Get();
                
                var settlementAdjustedMacaulayDuration = cache.Get();

                IInterestRate discountRate;
                double tMaturity;
                double coupon;
                double couponInterval;

                var bondOptionPoint = dealPoint as BondOptionPoint;
                if (bondOptionPoint != null)
                {
                    CalculateParameters(bondOptionPoint, strikeYield, tExpiry, out discountRate, out tMaturity,
                        out coupon, out couponInterval);
                }
                else
                {
                    var bondFuturesOptionPoint = dealPoint as BondFuturesOptionPoint;
                    CalculateParameters(bondFuturesOptionPoint, strikeYield, out tExpiry, out discountRate,
                        out tMaturity, out coupon, out couponInterval);
                }

                discountRate.GetValue(df, 0.0, tExpiry);
                
                // Calculate bond forward price and adjusted Macaulay duration
                PricingFunctions.BondForwardPriceAndAdjustedMacaulayDuration(forwardPrice, settlementAdjustedMacaulayDuration, 0.0, tExpiry, tMaturity, coupon, couponInterval, df, discountRate, null);

                // Calculate yield; yield from price derived from interest rate price factor
                PricingFunctions.BondYieldFromPrice(yield, tExpiry, tMaturity, coupon, couponInterval, forwardPrice);

                // Calculating the moneyness as the difference between the yield( yield from price derived from interest rate price factor) and the strike yield (yield from Strike).
                moneyness = yield[0] - strikeYield[0];
            }

            if (dealPoint.QuoteType() != BondOptionQuoteType.Premium.ToString())
                return ImpliedVolQuoteType;

            return !ImpliedVolQuoteType;
        }

        private void CalculateParameters(BondOptionPoint bondOptionPoint, Vector strikeYield,
            double tExpiry, out IInterestRate discountRate, out double tMaturity, out double coupon, out double couponInterval)
        {
            var bondOptionDeal = bondOptionPoint.BenchmarkDeal();
            discountRate       = fFactors.GetInterface<IInterestRate>(bondOptionDeal.Discount_Rate);
            tMaturity          = CalcUtils.DaysToYears(bondOptionDeal.Bond_Maturity_Date - fFactors.BaseDate);
            coupon             = bondOptionDeal.Coupon_Rate * Percentage.PercentagePoint;
            couponInterval     = bondOptionDeal.Coupon_Interval;

            var dateGenerationResults = bondOptionDeal.GetDateGenerationResults();
            var payDates = dateGenerationResults.PayDates;
            var accruals = dateGenerationResults.AccrualYearFractions;

            // Calculate strike yield
            var dirtyStrike = bondOptionDeal.Strike_Price;
            strikeYield.Assign(bondOptionDeal.GetStrikeYield(ref dirtyStrike, tExpiry, tMaturity, payDates, accruals));
        }

        private void CalculateParameters(BondFuturesOptionPoint bondFuturesOptionPoint, Vector strikeYield,
            out double tSettle, out IInterestRate discountRate, out double tMaturity, out double coupon, out double couponInterval)
        {
            var bondFutureOption = bondFuturesOptionPoint.BenchmarkDeal();
            
            tSettle        = CalcUtils.DaysToYears(bondFutureOption.Settlement_Date - fFactors.BaseDate);
            var bfb        = fFactors.Get<BondFuturesBasis>(FutureBase.GetFactorID(bondFutureOption.Contract, bondFutureOption.Settlement_Date));
            discountRate   = fFactors.GetInterface<IInterestRate>(bondFutureOption.Discount_Rate);
            tMaturity      = CalcUtils.DaysToYears(bfb.CTD_Maturity_Date - fFactors.BaseDate);
            coupon         = bfb.CTD_Coupon_Rate;
            couponInterval = bfb.CTD_Coupon_Interval;

            var dateGenerationResults = bondFutureOption.GetDateGenerationResults(bfb.CTD_Issue_Date,
                                                                        bfb.CTD_Maturity_Date, couponInterval, bfb.CTD_First_Coupon_Date,
                                                                        bfb.CTD_Penultimate_Coupon_Date, bfb.CTD_Day_Count, bondFutureOption.GetHolidayCalendar());

            var payDates = dateGenerationResults.PayDates;
            var accruals = dateGenerationResults.AccrualYearFractions;
            var accrual  = PricingFunctions.AccruedInterest(bondFutureOption.Settlement_Date, bfb.CTD_Issue_Date, payDates, accruals, coupon, 1.0, null);

            var strike = BondFutureOptionValuation.PriceTransform(bondFutureOption.Strike, bfb.CTD_Conversion_Factor, accrual);

            // Calculate strike yield
            strikeYield.Assign(PricingFunctions.BondYieldFromPrice(tSettle, tMaturity, coupon, couponInterval, strike));
        }

        private bool PrepareSwaptionValuation(SwaptionPoint swaptionPoint, RequiredResults resultsRequired, ref double quotedMarketValueAtSpot, out double moneyNess, ErrorList errors)
        {
            var swaption = swaptionPoint.BenchmarkDeal();

            // Add point to volatility surface. Store as [moneyness, expiry years, maturity years].
            // Note: look up is on Tenor surfaces so is essential to bucket the tenors
            var forwardRate = SwapRate(swaption, errors) * Percentage.PercentagePoint;
            moneyNess = swaptionPoint.Strike_Type == StrikeType.Floating ? (double)swaptionPoint.Strike : forwardRate - swaptionPoint.Strike;

            if (swaptionPoint.Quote_Type == SwaptionQuoteType.Implied_Volatility)
            {
                return ImpliedVolQuoteType;
            }

            // If swaption strike is not fixed set it to par interest rate less moneyness.
            if (swaptionPoint.Strike_Type == StrikeType.Floating)
                swaption.Swap_Rate = (forwardRate - moneyNess) * Percentage.OverPercentagePoint;

            // Construct other side of straddle, fSecondValuation is null for a non straddle quote.
            fSecondValuation = null;
            if (swaptionPoint.IsStraddle())
            {
                fSecondValuation = new ValuationList(fValuationConfig, new DealList { CreateReversedSwaption(swaption) }, errors)[0];
                fSecondValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);
            }

            // If quote is forward premium convert it to spot premium.
            if (swaptionPoint.Premium_Timing == PremiumTimingType.Forward)
            {
                InterestRate interestRate;
                fFactors.TryGet(swaption.Discount_Rate, out interestRate);
                quotedMarketValueAtSpot *= interestRate.GetValue(0, CalcUtils.DaysToYears(swaption.Swap_Effective_Date - fFactors.BaseDate));
            }

            return !ImpliedVolQuoteType;
        }

        /// <summary>
        /// Create reversed swaption.
        /// </summary>
        private SwaptionDeal CreateReversedSwaption(SwaptionDeal existing)
        {
            var reversed = existing.Clone() as SwaptionDeal;

            if (reversed == null)
                throw new AnalyticsException("Could not clone existing SwaptionDeal");

            reversed.Payer_Receiver = existing.Payer_Receiver == PayerReceiver.Payer
                                                     ? PayerReceiver.Receiver
                                                     : PayerReceiver.Payer;

            reversed.Pay_Amortisation = existing.Receive_Amortisation;
            reversed.Pay_Calendars = existing.Receive_Calendars;
            reversed.Pay_Day_Count = existing.Receive_Day_Count;
            reversed.Pay_First_Coupon_Date = existing.Receive_First_Coupon_Date;
            reversed.Pay_Frequency = existing.Receive_Frequency;
            reversed.Pay_Penultimate_Coupon_Date = existing.Receive_Penultimate_Coupon_Date;
            reversed.Pay_Timing = existing.Receive_Timing;

            reversed.Receive_Amortisation = existing.Pay_Amortisation;
            reversed.Receive_Calendars = existing.Pay_Calendars;
            reversed.Receive_Day_Count = existing.Pay_Day_Count;
            reversed.Receive_First_Coupon_Date = existing.Pay_First_Coupon_Date;
            reversed.Receive_Frequency = existing.Pay_Frequency;
            reversed.Receive_Penultimate_Coupon_Date = existing.Pay_Penultimate_Coupon_Date;
            reversed.Receive_Timing = existing.Pay_Timing;

            return reversed;
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(IBootstrappingData bootstrappingData,
                                       PriceFactorList priceFactors)
        {
            fFactors = priceFactors;

            // Override priceFactors base date if a date is supplied in Settings.
            if (Settings.Base_Date != 0.0)
                fFactors.BaseDate = Settings.Base_Date;

            // Store valuation configuration.
            fFactors.InitializeForSingleScenario();
            fValuationConfig = bootstrappingData.MarketData.ValuationConfig;

            // Store the current point in the point field.
            fBaseTimeGrid = new BaseTimeGrid(0, false);
        }
    }

    /// <summary>
    /// The CDSSpreadVolProblem class which encapsulates calibrating a set of volatility curve points to a set of 
    /// default swap options. The method CalculateUnknowns calibrates the full set of volatility curve points using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    internal class CDSSpreadVolProblem : BootstrapperProblem<CDSSpreadVolBootstrapper>
    {
        private ValuationSelector fValuationConfig;
        private Valuation fValuation;
        private Valuation fSecondValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private PriceFactorList fFactors;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private CDSSpreadVol fCDSSpreadVolatility;
        private double fTargetValue;
        private double[] fBootstrapPoint = new double[] { 0, 0, 0 }; // moneyness, timeToExpiry, tenor 

        /// <summary>
        /// Apply the value to the bootstrap.
        /// </summary>
        public override void PreparePoint(double value)
        {
            fCDSSpreadVolatility.Surface.SetValue(fBootstrapPoint, value);
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override string DescribePoint()
        {
            return fBootstrapPoint.ToString();
        }

        /// <summary>
        /// Target value for the point to be bootstrapped.
        /// </summary>
        public override double TargetValue()
        {
            return fTargetValue;
        }

        /// <summary>
        /// Calibrates the volatility points for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(
            CreditVolatilityPrices marketPrices,
            IBootstrappingData bootstrappingData,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;
            Evolution storedEvolution = priceFactors.NoModelEvolution;
            priceFactors.NoModelEvolution = Evolution.RiskNeutral;

            try
            {
                InitialiseProblem(bootstrappingData, priceFactors);
                return CalibrateUnknowns(marketPrices, rootFinder, errors);
            }
            finally
            {
                priceFactors.BaseDate = savedBaseDate;
                priceFactors.NoModelEvolution = storedEvolution;
            }
        }

        /// <summary>
        /// Value the underlying deal(s).
        /// </summary>
        public override double Value()
        {
            fResults.Clear();
            fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
            var pv = fResults.Profile.Y[0][0];

            if (fSecondValuation != null)
            {
                fResults.Clear();
                fSecondValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                pv += fResults.Profile.Y[0][0];
            }

            return pv;
        }

        /// <summary>
        /// Return a surface with zero value
        /// </summary>
        private static Surface ZeroVol()
        {
            var surface = new Surface(3);
            surface.SetValue(new double[] { 0, 0, 0 }, 0);
            return surface;
        }

        /// <summary>
        /// Return ParCDSRate implied for the given swaptionDeal
        /// </summary>
        /// <param name="cds">Base Default Swap Option.</param>
        /// <param name="errors">Error log.</param>
        /// <returns>Swap rate of the swaption passed in.</returns>
        private double ParCDSRate(DealDefaultSwapOption cds, ErrorList errors)
        {
            double parCdsRate;

            var storeVolSurface = new Surface(fCDSSpreadVolatility.Surface);

            try
            {
                const double LowStrike = 1.0e-4;
                const double HighStrike = 10;

                var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);

                // Swap is in the same direction as swaption argument. 
                DealDefaultSwapOption cloneReceiver, clonePayer;

                if (cds.Payer_Receiver == PayerReceiver.Payer)
                {
                    clonePayer = cds.Clone() as DealDefaultSwapOption;
                    cloneReceiver = CreateReversedDefaultSwapOption(clonePayer);
                }
                else
                {
                    cloneReceiver = cds.Clone() as DealDefaultSwapOption;
                    clonePayer = CreateReversedDefaultSwapOption(cloneReceiver);
                }

                if (cloneReceiver == null)
                    throw new AnalyticsException("Can't clone receiver default swap option");
                if (clonePayer == null)
                    throw new AnalyticsException("Can't clone payer default swap option");

                clonePayer.Strike_Price = LowStrike;
                cloneReceiver.Strike_Price = HighStrike;
                clonePayer.Buy_Sell = cloneReceiver.Buy_Sell == BuySell.Buy ? BuySell.Sell : BuySell.Buy;

                fCDSSpreadVolatility.Surface = ZeroVol();

                var tmpModel = new ValuationList(fValuationConfig, new DealList { clonePayer }, errors);
                tmpModel.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                fResults.Clear();
                tmpModel.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                double pv0 = fResults.Profile.Y[0][0];

                tmpModel = new ValuationList(fValuationConfig, new DealList { cloneReceiver }, errors);
                tmpModel.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                fResults.Clear();
                tmpModel.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                double pv1 = fResults.Profile.Y[0][0];

                // par CDS rate is interpolation of these two values to zero value.
                if (pv0 * pv1 > 0)
                    errors.Add(ErrorLevel.Error, "CDS par rate is not between 1bp and 1000bps");

                parCdsRate = LowStrike + (HighStrike - LowStrike) * pv0 / (pv0 - pv1);
            }
            finally
            {
                fCDSSpreadVolatility.Surface = storeVolSurface;
            }

            return parCdsRate;
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(MarketPrice marketPrice, IRootFinder1D rootFinder, ErrorList errors)
        {
            var results = new List<PriceFactor>();

            var marketData = marketPrice as CreditVolatilityPrices;
            if (marketData == null)
                throw new AnalyticsException("MarketPrice cannot be cast to CreditVolatilityPrices");

            var exists = fFactors.TryGet(marketData.ID.ID, out fCDSSpreadVolatility);
            if (!exists)
            {
                fCDSSpreadVolatility = new CDSSpreadVol { fID = new FactorID(marketPrice.ID.ID) };
            }           

            var originalYieldVolatility = fCDSSpreadVolatility.Clone() as CDSSpreadVol;

            var dealsBootstrapped = new DealList();

            PriceModel storedPriceModel = fCDSSpreadVolatility.GetPriceModel();
            
            try
            {
                fCDSSpreadVolatility.SetPriceModel(null);
                fCDSSpreadVolatility.Surface.Clear();

                // Store the current point in the point field.
                fBaseTimeGrid = new BaseTimeGrid(0, false);
                var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);

                fResults = new ValuationResults(resultsRequired);
                fValuationResults = new MultipleValuationResults(fResults);
                fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
                fValuationOptions = new ValuationOptions(fDealResultAssociations, false);

                // Make a set of tenors to store (the largest tenor in each month)
                Dictionary<int, double> tenorsForMonths = new Dictionary<int, double>();
                foreach (var point in marketData)
                {
                    // Only use active resolved points 
                    if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var defaultSwapOptionPoint = point as CreditDefaultSwapOptionPoint;
                    if (defaultSwapOptionPoint == null)
                        throw new AnalyticsException("CDS spread vol price cannot be interpreted as a CreditDefaultSwapOptionPoint");

                    var defaultSwapOption = defaultSwapOptionPoint.DefaultSwapOption();

                    var tenor       = DefaultSwapOptionValuation.TenorInVolatilitySurface(defaultSwapOption);
                    int tenorMonths = (int)Math.Round(tenor * CalcUtils.MONTHS_IN_YEAR);
                    tenorsForMonths[tenorMonths] = Math.Max(tenor, tenorsForMonths.ContainsKey(tenorMonths) ? tenorsForMonths[tenorMonths] : 0.0);
                }

                // Loop over all points in volatility market data.
                IBenchmarkSurfacePoint prevPoint = null;
                foreach (var point in marketData)
                {
                    // Only use active resolved points 
                    if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var defaultSwapOptionPoint = point as CreditDefaultSwapOptionPoint;
                    if (defaultSwapOptionPoint == null)
                        throw new AnalyticsException("CDS spread vol price cannot be interpreted as a CreditDefaultSwapOptionPoint");

                    // Make sure we don't have coincident points
                    if (prevPoint != null)
                    {
                        // Warn if points have the same surface coordinate
                        if (defaultSwapOptionPoint.ComparePointsInSurface(prevPoint) == 0)
                        {
                            errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Coincident surface points {0} using {1} ignoring {2} ", marketData.ID.ID, prevPoint.Description, point.Descriptor));
                            continue;
                        }
                    }

                    var defaultSwapOption = defaultSwapOptionPoint.DefaultSwapOption();

                    // Add point to volatility surface. Store as [moneyness, expiry years, tenor years].
                    // Note: look up is on Tenor surfaces so is essential to bucket the tenors
                    var forwardRate = ParCDSRate(defaultSwapOption, errors);
                    var moneyness   = defaultSwapOptionPoint.Strike_Type == StrikeType.Floating ? (double)defaultSwapOptionPoint.Strike : forwardRate - defaultSwapOptionPoint.Strike;
                    var tExpiry     = DefaultSwapOptionValuation.ExpiryInVolatilitySurface(defaultSwapOption, fFactors.BaseDate);
                    var tenor       = DefaultSwapOptionValuation.TenorInVolatilitySurface(defaultSwapOption);
                    var nominalTenor = tenorsForMonths[(int)Math.Round(tenor * CalcUtils.MONTHS_IN_YEAR)];
                    fBootstrapPoint = new[] { moneyness, tExpiry, nominalTenor };

                    if (defaultSwapOptionPoint.Quote_Type == SwaptionQuoteType.Implied_Volatility)
                    {
                        PreparePoint(defaultSwapOptionPoint.Quoted_Market_Value / defaultSwapOptionPoint.QuoteScalar());
                        continue;
                    }

                    // If cds strike is not fixed set it to cds par less moneyness.
                    if (defaultSwapOptionPoint.Strike_Type == StrikeType.Floating)
                        defaultSwapOption.Strike_Price = forwardRate - moneyness;

                    // Set up valuation model. fSecondValuation is null for a non straddle quote
                    fValuation = new ValuationList(fValuationConfig, new DealList { defaultSwapOption }, errors)[0];
                    if (fValuation == null)
                    {
                        errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "There was a problem finding the valuation model for curve {0} deal {1} ", marketData.ID.ID, point.Description));
                        return results;
                    }

                    fValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                    // Construct other side of straddle.
                    if (defaultSwapOptionPoint.IsStraddle())
                    {
                        fSecondValuation = new ValuationList(fValuationConfig, new DealList { CreateReversedDefaultSwapOption(defaultSwapOption) }, errors)[0];

                        if (fSecondValuation == null)
                        {
                            errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "There was a problem finding the valuation model for curve {0} deal {1} ", marketData.ID.ID, point.Description));
                            return results;
                        }

                        fSecondValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);
                    }

                    // If quote is forward premium convert it to spot premium.
                    double quotedMarketValueAtSpot = defaultSwapOptionPoint.Quoted_Market_Value / defaultSwapOptionPoint.QuoteScalar();
                    if (defaultSwapOptionPoint.Premium_Timing == PremiumTimingType.Forward)
                    {
                        InterestRate interestRate;
                        fFactors.TryGet(defaultSwapOption.Discount_Rate, out interestRate);
                        quotedMarketValueAtSpot *= interestRate.GetValue(0, CalcUtils.DaysToYears(defaultSwapOption.Expiry_Date - fFactors.BaseDate));
                    }

                    // convert spot value to base currency
                    if (!CalcUtils.IsTiny(quotedMarketValueAtSpot) && defaultSwapOption.Currency != fFactors.BaseCcyCode)
                    {
                        FxRate fxRate;
                        fFactors.TryGet(defaultSwapOption.Currency, out fxRate);
                        quotedMarketValueAtSpot /= fxRate.BaseCurrencySpotPrice();
                    }

                    // Calculate and store target premium.
                    fTargetValue = quotedMarketValueAtSpot;

                    // Save bootstrapped deals
                    dealsBootstrapped.Add(fValuation.Deal);
                    if (fSecondValuation != null)
                        dealsBootstrapped.Add(fSecondValuation.Deal);

                    // Root search volatility to match target quote.
                    // success will only be set if the Brent search finds a solution and no exceptions are throw.
                    bool success;
                    try
                    {
                        rootFinder.FindRoot(this);
                        success = rootFinder.IsSolved && !double.IsNaN(fCDSSpreadVolatility.Surface.GetValueVarArgs(fBootstrapPoint));
                        if (success)
                            PreparePoint(rootFinder.RootValue);
                    }
                    catch
                    {
                        success = false;
                    }

                    if (!success)
                    {
                        try
                        {
                            // If we have already adjusted the brackets or there is no NaN at either bracket then use the best proxy for a root
                            double dLow, dHigh;
                            PreparePoint(ProxyRoot(marketData.ID.ID, point.Description, out dLow, out dHigh, errors));
                        }
                        catch (Exception e)
                        {
                            errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture,
                                            "Curve {0} quote {1} cannot be calibrated. Error is {2}", marketData.ID.ID, point.Description, e.Message));
                            return results;
                        }
                    }

                    prevPoint = point;
                }

                // Store the calculated surfaces.
                results.Add(fCDSSpreadVolatility);
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Curve {0}. Error: {1}", marketData.ID.ID, e.Message));
                fCDSSpreadVolatility = originalYieldVolatility;
                fFactors.Replace(originalYieldVolatility);
            }
            finally
            {
                fCDSSpreadVolatility.SetPriceModel(storedPriceModel);
            }

            return results;
        }

        /// <summary>
        /// Create reversed DealDefaultSwapOption.
        /// </summary>
        private DealDefaultSwapOption CreateReversedDefaultSwapOption(DealDefaultSwapOption existing)
        {
            var reversed = existing.Clone() as DealDefaultSwapOption;

            if (reversed == null)
                throw new InvalidCastException("Could not clone existing DealDefaultSwapOption");

            reversed.Payer_Receiver = existing.Payer_Receiver == PayerReceiver.Payer
                                                     ? PayerReceiver.Receiver
                                                     : PayerReceiver.Payer;

            return reversed;
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(IBootstrappingData bootstrappingData,
                                       PriceFactorList priceFactors)
        {
            fFactors = priceFactors;

            // Override priceFactors base date if a date is supplied in Settings.
            if (Settings.Base_Date != 0.0)
                fFactors.BaseDate = Settings.Base_Date;

            // Store valuation configuration.
            fFactors.InitializeForSingleScenario();
            fValuationConfig = bootstrappingData.MarketData.ValuationConfig;
        }
    }

    /// <summary>
    /// The BaseCorrelationProblem class which encapsulates calibrating a set of base correlation surface points to a set of 
    /// tranche prices. The method CalculateUnknowns calibrates the full set of base correlation curve points using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    internal class BaseCorrelationProblem : BootstrapperProblem<BaseCorrelationBootstrapper>
    {
        private ValuationSelector fValuationConfig;
        private Valuation fValuation;
        private BaseTimeGrid fBaseTimeGrid;
        private ValuationResults fResults;
        private PriceFactorList fFactors;
        private NullDealResultAssociations fDealResultAssociations;
        private ValuationOptions fValuationOptions;
        private MultipleValuationResults fValuationResults;
        private BaseCorrelation fBaseCorrelation;
        private DealList fDealsBootstrapped;
        private double fValueAdjustments;
        private double fRealizedLoss = 0.0; // pool size adjusted for realized losses
        private double fRealizedRecovery = 0.0; // pool size adjusted for realized losses

        private int fIndexPointAddedCurrentTenor;
        private double[] fStrikesAddedForCurrentTenor = null;
        private double[] fValuesAddedForCurrentTenor = null;
        private double[] fBootstrapPoint = new double[] { 0, 0 }; // detachment, tenor 

        /// <summary>
        /// The weight of extrapolation to high strikes.
        /// A weight of zero means no extrapolation i.e. use highest strike value for all higher strikes. 
        /// A weight of 100% means extrapolate to 100% correlation at 100% detachment.
        /// </summary>
        public Percentage Extrapolation_Weight { get; set; }

        /// <summary>
        /// Apply the value to the bootstrap.
        /// </summary>
        public override void PreparePoint(double value)
        {
            fBaseCorrelation.Surface.SetValue(fBootstrapPoint, value);
        }

        /// <summary>
        /// Extrapolate the base correlation to 100% smoothly
        /// </summary>
        /// <remarks>Extrapolate the strikes of the current tenor to 100% detachment smoothly and with zero asymptotic gradient at 100% detachment.</remarks> 
        public void ExtrapolateCorrelations()
        {
            const double Step = 0.05;
            const double FractionOfLastGradient = 1.0;
            const double OneHundredPercentDetachment = 1.0;

            if (fIndexPointAddedCurrentTenor < 2)
                return;

            if (Extrapolation_Weight <= 0.0)
                return;

            Debug.Assert(fValuesAddedForCurrentTenor != null);
            Debug.Assert(fStrikesAddedForCurrentTenor != null);

            double lastGradient = (fValuesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 1] - fValuesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 2])
                                / (fStrikesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 1] - fStrikesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 2]);

            double lastPoint = fStrikesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 1];
            double lastValue = fValuesAddedForCurrentTenor[fIndexPointAddedCurrentTenor - 1];
            int indexPointToAdd = (int)Math.Ceiling((lastPoint + CalcUtils.SMALL) / Step);

            double volStepToOneHundredPercent;
            if (lastGradient >= 0.0)
                volStepToOneHundredPercent = Math.Min(lastGradient * (1.0 - lastPoint), Extrapolation_Weight * (1.0 - lastValue));
            else
                volStepToOneHundredPercent = Math.Max(-lastValue, Extrapolation_Weight * lastGradient * (OneHundredPercentDetachment - lastPoint));

            // Only add points to extend the base correlation function to higher detachments that don't correspond to flat extrapolation.
            if (!CalcUtils.IsTiny(volStepToOneHundredPercent))
            {
                double beta = FractionOfLastGradient * lastGradient * (OneHundredPercentDetachment - lastPoint) / (volStepToOneHundredPercent * Math.PI / 2.0);

                    // Add a set of interpolated points to the surface to reach the required value of base correlation at 100% detachment asymptotically.
                int maxPoint = (int)Math.Round(OneHundredPercentDetachment / Step);
                for (; indexPointToAdd < maxPoint; ++indexPointToAdd)
                {
                    double newPoint = indexPointToAdd * Step;
                    double newValue = lastValue + volStepToOneHundredPercent * (1.0 - Math.Exp(-beta * Math.Tan((newPoint - lastPoint) / (OneHundredPercentDetachment - lastPoint) * Math.PI / 2.0)));
                    fBootstrapPoint[0] = newPoint;
                    fBaseCorrelation.Surface.SetValue(fBootstrapPoint, newValue);
                }

                // Add asymptotic base correlation to point with 100% detachment.
                fBootstrapPoint[0] = OneHundredPercentDetachment;
                fBaseCorrelation.Surface.SetValue(fBootstrapPoint, lastValue + volStepToOneHundredPercent);
            }
        }

        /// <summary>
        /// Describe the point to be bootstrapped.
        /// </summary>
        public override string DescribePoint()
        {
            return fBootstrapPoint.ToString();
        }

        /// <summary>
        /// Calibrates the base correlation points for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(
            BaseCorrelationPrices marketPrices,
            IBootstrappingData bootstrappingData,
            IRootFinder1D rootFinder,
            PriceFactorList priceFactors,
            ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;
            Evolution storedEvolution = priceFactors.NoModelEvolution;
            priceFactors.NoModelEvolution = Evolution.RiskNeutral;

            try
            {
                fDealsBootstrapped = new DealList();

                InitialiseProblem(marketPrices, bootstrappingData, priceFactors, errors);
                return CalibrateUnknowns(marketPrices, rootFinder, errors);
            }
            finally
            {
                priceFactors.BaseDate = savedBaseDate;
                priceFactors.NoModelEvolution = storedEvolution;
            }
        }

        /// <summary>
        /// Value the underlying deal(s).
        /// </summary>
        public override double Value()
        {
            fResults.Clear();
            fValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
            return fResults.Profile.Y[0][0] + fValueAdjustments;
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(MarketPrice marketPrice, IRootFinder1D rootFinder, ErrorList errors)
        {
            var results = new List<PriceFactor>();

            var marketData = marketPrice as BaseCorrelationPrices;
            if (marketData == null)
                throw new InvalidCastException("MarketPrice cannot be cast to BaseCorrelationPrices");

            // We know that the price factor will exist by this point.
            fBaseCorrelation = fFactors.Get<BaseCorrelation>(marketData.ID.ID);

            var originalBaseCorrelation = fBaseCorrelation.Clone() as BaseCorrelation;

            double remainingPool = 1.0 - fRealizedLoss - fRealizedRecovery;
            if (remainingPool <= 0.0)
            {
                errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "{0} cannot be bootstrapped because the credit pool is fully defaulted", marketData.ID.ID));
                return results;
            }

            // Switch off model evolution
            PriceModel storedPriceModel = fBaseCorrelation.GetPriceModel();
            
            try
            {
                fBaseCorrelation.SetPriceModel(null);
                fBaseCorrelation.Surface.Clear();

                // Store the current point in the point field.
                fBaseTimeGrid = new BaseTimeGrid(0, false);
                var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);

                fResults = new ValuationResults(resultsRequired);
                fValuationResults = new MultipleValuationResults(fResults);
                fDealResultAssociations = new NullDealResultAssociations(AggregationMode.Netted);
                fValuationOptions = new ValuationOptions(fDealResultAssociations, false);

                // Loop over all points in base correlation market data.
                CDOTranchePoint prevTranchePoint = null;

                foreach (var point in marketData)
                {
                    // Only use active resolved points 
                    if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var cdoTranchePoint = point as CDOTranchePoint;
                    if (cdoTranchePoint == null)
                        throw new InvalidCastException("CDO Tranche market price point cannot be interpreted as a CDOTranchePoint");

                    // Make sure we don't have coincident points
                    if (prevTranchePoint != null)
                    {
                        // Warn if points have the same surface coordinate
                        if (cdoTranchePoint.ComparePointsInSurface(prevTranchePoint) == 0)
                        {
                            errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Coincident surface points {0} using {1} ignoring {2} ", marketData.ID.ID, prevTranchePoint.Description, point.Descriptor));
                            continue;
                        }

                        if (cdoTranchePoint.Tenor.CompareTo(prevTranchePoint.Tenor) != 0)
                        {
                            ExtrapolateCorrelations();
                            fIndexPointAddedCurrentTenor = 0;
                        }
                    }

                    var cdoTranche = cdoTranchePoint.CDOTranche();

                    // adjust the quote interpretation for realized defaults
                    double adjustedDetachment = Math.Max(0.0,
                        (Math.Min(cdoTranche.Detachment, 1.0 - fRealizedRecovery) - fRealizedLoss) / remainingPool); 

                    if (adjustedDetachment == 0.0)
                    {
                        errors.Add(ErrorLevel.Info, string.Format(CultureInfo.InvariantCulture, "Tranche underlying price {0} {1} is completely exhausted by realized losses {2}. Ignoring this price", marketData.ID.ID, point.Descriptor, fRealizedLoss));
                        continue;
                    }

                    // Add point to base correlation surface. Store as [detachment, tenor years].
                    var tenor = CalcUtils.DaysToYears(cdoTranche.EndDate() - fFactors.BaseDate);
                    fBootstrapPoint = new[] { adjustedDetachment, tenor };

                    if (cdoTranchePoint.Quote_Type == CDOTranchePoint.QuoteTypes.Base_Correlation)
                    {
                        PreparePoint(cdoTranchePoint.Quoted_Market_Value / cdoTranchePoint.QuoteScalar());
                        continue;
                    }

                    fDealsBootstrapped.Add(cdoTranche);

                    // Set up valuation model. fSecondValuation is null for a non straddle quote
                    fValuation = new ValuationList(fValuationConfig, new DealList { cdoTranche }, errors)[0];
                    if (fValuation == null)
                    {
                        errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "There was a problem finding the valuation model for curve {0} deal {1} ", marketData.ID.ID, point.Description));
                        return results;
                    }

                    fValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

                    // Calculate and store adjustments for accrued and hedge.
                    fValueAdjustments = ValueIndexHedge(marketData, cdoTranchePoint, errors);

                    // calculate accrued and if necessary convert it to base currency
                    double accruedInterest = 0.0;

                    if (fFactors.BaseDate >= cdoTranche.Effective_Date)
                    {
                        CDOValuation cdoValuation = fValuation as CDOValuation;
                        if (cdoValuation == null)
                        {
                            errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "The valuation is expected to be of type CDOValuation for accrual calculations {0} deal {1} ", marketData.ID.ID, point.Description));
                            return results;
                        }

                        double currentAccrualBeginDate = cdoValuation.GetAccrualStartDate(fFactors.BaseDate);

                        if (currentAccrualBeginDate > 0.0)
                        {
                            accruedInterest = -cdoTranche.Spread * CalcUtils.DayCountFraction(currentAccrualBeginDate, fFactors.BaseDate, cdoTranche.Accrual_Day_Count, cdoTranche.GetHolidayCalendar(), cdoTranche.Pay_Frequency);
                        }
                    }

                    if (cdoTranche.Currency != fFactors.BaseCcyCode)
                    {
                        FxRate fxRate;
                        fFactors.TryGet(cdoTranche.Currency, out fxRate);
                        accruedInterest *= fxRate.BaseCurrencySpotPrice();
                    }

                    fValueAdjustments += accruedInterest;

                    // Root search base correlation to match target quote.
                    // success will only be set if the Brent search finds a solution and no exceptions are thrown.
                    bool success;
                    try
                    {
                        rootFinder.FindRoot(this);
                        success = rootFinder.IsSolved && !double.IsNaN(fBaseCorrelation.Surface.GetValueVarArgs(fBootstrapPoint));
                        if (success)
                            PreparePoint(rootFinder.RootValue);
                    }
                    catch
                    {
                        success = false;
                    }

                    if (!success)
                    {
                        try
                        {
                            // If we have already adjusted the brackets or there is no NaN at either bracket then use the best proxy for a root
                            double dLow, dHigh;
                            PreparePoint(ProxyRoot(marketData.ID.ID, point.Description, out dLow, out dHigh, errors));
                        }
                        catch (Exception e)
                        {
                            errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture,
                                            "Curve {0} quote {1} cannot be calibrated. Error is {2}", marketData.ID.ID, point.Description, e.Message));
                            return results;
                        }
                    }

                    // Add to store of the values added for the current Tenor
                    fStrikesAddedForCurrentTenor[fIndexPointAddedCurrentTenor] = fBootstrapPoint[0];
                    fValuesAddedForCurrentTenor[fIndexPointAddedCurrentTenor] = fBaseCorrelation.Surface.GetValueVarArgs(fBootstrapPoint);
                    ++fIndexPointAddedCurrentTenor;

                    prevTranchePoint = cdoTranchePoint;
                }

                if (prevTranchePoint != null)
                    ExtrapolateCorrelations();

                // Store the calculated surface.
                results.Add(fBaseCorrelation);
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Curve {0}. Error: {1}", marketData.ID.ID, e.Message));
                fBaseCorrelation = originalBaseCorrelation;
                fFactors.Replace(originalBaseCorrelation);
            }
            finally
            {
                fBaseCorrelation.SetPriceModel(storedPriceModel);
            }

            return results;
        }

        /// <summary>
        /// Value index hedge.
        /// </summary>
        private double ValueIndexHedge(BaseCorrelationPrices marketPrice, CDOTranchePoint cdoTranchePoint, ErrorList errors)
        {
            const string IndexHedgeFactorName = "IndexHedgeFactor";

            double valueIndexHedge = 0.0;

            if (cdoTranchePoint.Index_Delta == 0)
                return valueIndexHedge;

            var cdo = cdoTranchePoint.CDOTranche();
            if (cdo == null)
                throw new InvalidCastException("CDO Tranche market price point cannot be interpreted as a CDOTranche");

            Term term;
            if (!cdoTranchePoint.Tenor.TryGetTerm(out term))
                throw new InvalidDataException(string.Format("CDO Tranche market price {0} isn't defined by a Term ", cdoTranchePoint.Descriptor));

            BaseCorrelationPrices.IndexParams indexPrice;
            if (!marketPrice.TryFindIndexParameters(term, out indexPrice))
                throw new InvalidDataException(string.Format("CDO Tranche market price index doesn't contain {0}", term));

            DealDefaultSwap cds = new DealDefaultSwap
                                      {
                                          Reference = cdo.Reference + " Index Hedge", 
                                          Accrue_Fee = YesNo.Yes, 
                                          Buy_Sell = cdo.Buy_Sell, 
                                          Calendars = cdo.Calendars, 
                                          Currency = cdo.Currency, 
                                          Discount_Rate = cdo.Discount_Rate, 
                                          Effective_Date = cdo.Effective_Date, 
                                          Is_Digital = YesNo.No, 
                                          Maturity_Date = cdo.Maturity_Date, 
                                          Pay_Frequency = cdo.Pay_Frequency, 
                                          Pay_Rate = indexPrice.Coupon, 
                                          Principal = cdoTranchePoint.Index_Delta * cdo.Principal, 
                                          Recovery_Rate = IndexHedgeFactorName, 
                                          Name = IndexHedgeFactorName
                                      };
            cds.BuildIfValid(new DealSkin.BuildParameters(errors));

            fDealsBootstrapped.Add(cds);

            double indexRecovery       = indexPrice.Quote_Recovery_Rate;
            double indexReferenceQuote = indexPrice.Index_Reference_Quote;
            double indexQuote          = indexPrice.Index_Quote;

            var resultsRequired = new AccrualVectorRequiredResults(AccrualType.From_Tomorrow, 1, fBaseTimeGrid, false);
            Valuation localValuation = new ValuationList(fValuationConfig, new DealList { cds }, errors)[0];

            if (localValuation == null)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "There was a problem finding the valuation model for curve {0} deal {1} ", "marketData.ID.ID", cdoTranchePoint.Description));

            localValuation.FullInitialize(fFactors, fBaseTimeGrid, resultsRequired);

            double dealTermYears = CalcUtils.DaysToYears(cds.Maturity_Date - fFactors.BaseDate);
            SurvivalProb indexSurvProb = new SurvivalProb
                                             {
                                                 Issuer = IndexHedgeFactorName, 
                                                 Recovery_Rate = indexRecovery
                                             };
            indexSurvProb.Validate(errors);
            indexSurvProb.fID = new FactorID(IndexHedgeFactorName);
            indexSurvProb.fParent = fFactors;
            
            RecoveryRate indexRecoveryFactor = new RecoveryRate();
            indexRecoveryFactor.Rate = indexRecovery; 
            indexRecoveryFactor.Validate(errors);
            indexRecoveryFactor.fID = new FactorID(IndexHedgeFactorName);
            indexRecoveryFactor.fParent = fFactors;

            fFactors.Add(indexSurvProb);
            fFactors.Add(indexRecoveryFactor);

            try
            {
                // index needs a flat curve
                indexSurvProb.Recovery_Rate = indexRecovery;
                indexSurvProb.Curve = new DoubleCurve(new DoubleCurveGeneral());
                indexSurvProb.Curve[0] = 0;

                // base value
                indexSurvProb.Curve[dealTermYears] = dealTermYears * BasisPoint.BasisPointValue * indexReferenceQuote / (1.0 - indexRecovery);

                fResults.Clear();
                localValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                valueIndexHedge = fResults.Profile.Y[0][0];

                // now EOD value
                indexSurvProb.Curve[dealTermYears] = dealTermYears * BasisPoint.BasisPointValue * indexQuote / (1.0 - indexRecovery);

                fResults.Clear();
                localValuation.AggregateValueMultiple(fValuationResults, fDealResultAssociations, fFactors, fBaseTimeGrid, fValuationOptions);
                valueIndexHedge -= fResults.Profile.Y[0][0];
            }
            finally
            {
                // restore the system recovery and survival probability curve
                fFactors.Remove(indexSurvProb);
                fFactors.Remove(indexRecoveryFactor);
            }

            return valueIndexHedge;
        }
         
        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(MarketPrice marketPrice, IBootstrappingData bootstrappingData,
                                       PriceFactorList priceFactors, ErrorList errors)
        {
            using (var cache = Vector.Cache(1))
            {
                fFactors = priceFactors;

                var marketData = marketPrice as BaseCorrelationPrices;
                if (marketData == null)
                    throw new InvalidCastException("MarketPrice cannot be cast to BaseCorrelationPrices");

                // Loop over all points in base correlation market data.
                foreach (var point in marketData)
                {
                    // Only use active resolved points 
                    if (!UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var cdoTranchePoint = point as CDOTranchePoint;
                    if (cdoTranchePoint == null)
                        throw new InvalidCastException("CDO Tranche market price point cannot be interpreted as a CDOTranchePoint");

                    var cdoTranche = cdoTranchePoint.CDOTranche();

                    Vector realizedLoss = cache.Get();
                    Vector realizedRecovery = cache.Get();
                    IndexCDO indexCDO = fFactors.Get<IndexCDO>(cdoTranche.Reference_Index);
                    if (cdoTranche.Payoff_Is_Digital == YesNo.Yes)
                        indexCDO.RealizedLossAndRecovery(realizedLoss, realizedRecovery, 0.0, cdoTranche.Digital_Payoff_Percentage);
                    else
                        indexCDO.RealizedLossAndRecovery(realizedLoss, realizedRecovery, 0.0);

                    fRealizedLoss = realizedLoss[0];
                    fRealizedRecovery = realizedRecovery[0];
                    break;
                }

                fStrikesAddedForCurrentTenor = new double[marketData.Count()];
                fValuesAddedForCurrentTenor = new double[marketData.Count()];

                // Store valuation configuration.
                fFactors.InitializeForSingleScenario();
                fValuationConfig = bootstrappingData.MarketData.ValuationConfig;
            }
        }
    }

    /// <summary>
    /// The PriceToYieldProblem class which encapsulates calculation of a yield for a given
    /// set of cashflows and a specified value. The Period and DayCount of the yield can be specified.
    /// The method CalculateUnknowns calibrates the yield points using the 
    /// Function method which expresses an individual calibration as a function whose root is sought.
    /// </summary>
    internal class PriceToYieldProblem : IRootFindingProblem1D
    {
        private double fCtsCompoundingRate;
        private ErrorList fErrors;
        private CashAccumulators fCash;
        private double fDealCcyValue;
        private TDate fBaseDate;

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.LowerBracket
        {
            get { return -0.25; }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.UpperBracket
        {
            get { return 100.0; }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. 
        /// </summary>
        double IRootFindingProblem1D.Tolerance
        {
            get { return 1e-6; }
        }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Return equivalent yield at specified daycount and period to the given continuous compounding rate.
        /// </summary>
        public static double EquivalentYield(double ctsCompoundingYield, DayCount accrualDayCount, Period couponInterval, ErrorList errors)
        {
            var ytm = (Math.Exp(ctsCompoundingYield * couponInterval) - 1) / couponInterval;

            if (accrualDayCount == DayCount.ACT_360)
                ytm *= (360.0 / 365.0);

            if (accrualDayCount == DayCount.BUS_252)
                errors.Add(ErrorLevel.Error, "Cannot calculate yield for BUS_252");

            return ytm;
        }

        /// <summary>
        /// Return equivalent continuous compounding rate to ytm, ytm expressed with daycount and period.
        /// </summary>
        public static double ContinuousCompoundingRate(double ytm, DayCount accrualDayCount, Period couponInterval, ErrorList errors)
        {
            if (accrualDayCount == DayCount.ACT_360)
                ytm *= (365.0 / 360.0);

            if (accrualDayCount == DayCount.BUS_252)
                errors.Add(ErrorLevel.Error, "Cannot calculate yield for BUS_252");

            return Math.Log(1 + couponInterval * ytm) / couponInterval;
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since the zero curve problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double zero)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// This is the function of the root search. It is implemented as the value of the cashflows at the specified 
        /// continuous compounding yield
        /// </summary>
        double IRootFindingProblem1D.Function(double ctsCompoundingYield)
        {
            fCtsCompoundingRate = ctsCompoundingYield;
            return Value();
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        public void InitialiseProblem(TDate baseDate, CashAccumulators cash, double dealCcyValue, ErrorList errors)
        {
            fBaseDate = baseDate;
            fCash = cash;
            fDealCcyValue = dealCcyValue;
            fErrors = errors;
        }

        /// <summary>
        /// Calculate the yield for the specified cashflows and dealCcyValue 
        /// </summary>
        public double CalculateUnknowns(TDate baseDate, CashAccumulators cash, double dealCcyValue, 
             DayCount accrualDayCount, Period couponInterval, IRootFinder1D rootFinder, ErrorList errors)
        {
            InitialiseProblem(baseDate, cash, dealCcyValue, errors);
            var ctsCompoundingYield = CalibrateUnknowns(rootFinder);
            return EquivalentYield(ctsCompoundingYield, accrualDayCount, couponInterval, errors);
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private double CalibrateUnknowns(IRootFinder1D rootFinder)
        {
            // test the upper and lower limits
            var finder = this as IRootFindingProblem1D;
            var dLo = finder.Function(finder.LowerBracket);
            var dHi = finder.Function(finder.UpperBracket);

            // if no root is found in the range select the end of the range with the smaller absolute error
            if (dLo * dHi > 0)
            {
                var useLowerLimit = Math.Abs(dLo) < Math.Abs(dHi);
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Cannot solve yield"));
                return useLowerLimit ? finder.LowerBracket : finder.UpperBracket;
            }

            // solve the yield for this deal price.
            // success will only be set if the Brent search finds a solution and no exceptions are throw.
            bool success;
            try
            {
                rootFinder.FindRoot(this);
                success = rootFinder.IsSolved && !double.IsNaN(fCtsCompoundingRate);
            }
            catch (Exception)
            {
                success = false;
            }

            if (!success)
                throw new AnalyticsException("Could not find yield for deal value");
            return fCtsCompoundingRate;
        }

        /// <summary>
        /// Value the cashflows at the specified yield
        /// </summary>
        private double Value()
        {
            var netValue = -fDealCcyValue;
            var dailyCompounding = -fCtsCompoundingRate / 365.0;
            foreach (var d in fCash.CurrencyCashListSets)
            {
                var netCashflows = d.Value[CashListType.Net];
                var flowDates = netCashflows.X;
                var flowAmounts = netCashflows.Y;
                netValue += flowDates.Select((t, i) => flowAmounts[i][0] * Math.Exp((t - fBaseDate) * dailyCompounding)).Sum();
            }

            return netValue;
        }
    }

    /// <summary>
    /// The FXMinStrikeProblem class which encapsulates calculation of KMin given option parameters
    /// </summary>
    internal class FXMinStrikeProblem : IRootFindingProblem1D
    {
        private ErrorList fErrors;
        private double fK;
        private double fStdDev;
        private double fF;

        /// <summary>
        /// Initializes a new instance of the <see cref="FXMinStrikeProblem"/> class.
        /// </summary>
        public FXMinStrikeProblem(double lowerBracket, double upperBracket, double tolerance)
        {
            LowerBracket = lowerBracket;
            UpperBracket = upperBracket;
            Tolerance = tolerance;
        }

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        public double LowerBracket { get; private set; }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        public double UpperBracket { get; private set; }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. 
        /// </summary>
        public double Tolerance { get; private set; }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since the zero curve problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double x)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// This is the function of the root search.
        /// </summary>
        double IRootFindingProblem1D.Function(double k)
        {
            fK = k;
            double dMinus = (Math.Log(fF / k) - 0.5 * fStdDev * fStdDev) / fStdDev;
            return fStdDev * CalcUtils.N(dMinus) - CalcUtils.nd(dMinus);
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        public void InitialiseProblem(double t, double sigma, double f, ErrorList errors)
        {
            fStdDev = Math.Sqrt(t) * sigma;
            fF = f;
            fErrors = errors;
        }

        /// <summary>
        /// Calculate the yield for the specified cashflows and dealCcyValue 
        /// </summary>
        public double CalculateUnknowns(double t, double sigma, double f, IRootFinder1D rootFinder, ErrorList errors)
        {
            InitialiseProblem(t, sigma, f, errors);
            return CalibrateUnknowns(rootFinder);
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private double CalibrateUnknowns(IRootFinder1D rootFinder)
        {
            // test the upper and lower limits
            var finder = this as IRootFindingProblem1D;
            var dLo = finder.Function(finder.LowerBracket);
            var dHi = finder.Function(finder.UpperBracket);

            // if no root is found in the range select the end of the range with the smaller absolute error
            if (dLo * dHi > 0)
            {
                var useLowerLimit = Math.Abs(dLo) < Math.Abs(dHi);
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Cannot solve KMin"));
                return useLowerLimit ? finder.LowerBracket : finder.UpperBracket;
            }

            // solve the yield for this deal price.
            // success will only be set if the Brent search finds a solution and no exceptions are throw.
            bool success;
            try
            {
                rootFinder.FindRoot(this);
                success = rootFinder.IsSolved && !double.IsNaN(fK);
            }
            catch (Exception)
            {
                success = false;
            }

            if (!success)
                throw new AnalyticsException("Could not find kMin for deal value");

            return fK;
        }
    }

    /// <summary>
    /// The VolatilityForOptionValueProblem  class which encapsulates calculation of sigma given option parameters
    /// </summary>
    internal class VolatilityForOptionValueProblem : IRootFindingProblem1D
    {
        private ErrorList fErrors;
        private VannaVolgaOptionDirection fOptionDirection;
        private double fK;
        private double fOptionValue;
        private double fT;
        private double fF;
        private double fDfD;
        private double fSigma;

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.LowerBracket
        {
            get { return 0.0; }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.UpperBracket
        {
            get { return 100.0; }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. 
        /// </summary>
        double IRootFindingProblem1D.Tolerance
        {
            get { return 1e-6; }
        }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Return option value
        /// </summary>
        public static double OptionValue(VannaVolgaOptionDirection optionDirection, double t, double sigma, double f, double k, double dfD)
        {
            double stdDev = sigma * Math.Sqrt(t);
            return ((double)optionDirection) * dfD * (f * CalcUtils.N((double)optionDirection * (Math.Log(f / k) + 0.5 * stdDev * stdDev) / stdDev)
                                                    - k * CalcUtils.N((double)optionDirection * (Math.Log(f / k) - 0.5 * stdDev * stdDev) / stdDev));
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since the zero curve problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double x)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// This is the function of the root search.
        /// </summary>
        double IRootFindingProblem1D.Function(double sigma)
        {
            fSigma = sigma;
            return fOptionValue - OptionValue(this.fOptionDirection, fT, fSigma, fF, fK, fDfD);
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        public void InitialiseProblem(VannaVolgaOptionDirection optionDirection, double optionValue, double t, double k, double f, double dfD, ErrorList errors)
        {
            this.fOptionDirection = optionDirection;
            fK = k;
            fF = f;
            fT = t;
            fDfD = dfD;
            fOptionValue = optionValue;
            fErrors = errors;
        }

        /// <summary>
        /// Calculate the yield for the specified cashflows and dealCcyValue 
        /// </summary>
        public double CalculateUnknowns(VannaVolgaOptionDirection optionDirection, double optionValue, double t, double k, double f, double dfD, IRootFinder1D rootFinder, ErrorList errors)
        {
            InitialiseProblem(optionDirection, optionValue, t, k, f, dfD, errors);
            return CalibrateUnknowns(rootFinder);
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private double CalibrateUnknowns(IRootFinder1D rootFinder)
        {
            // test the upper and lower limits
            var finder = this as IRootFindingProblem1D;
            var dLo = finder.Function(finder.LowerBracket);
            var dHi = finder.Function(finder.UpperBracket);

            // if no root is found in the range select the end of the range with the smaller absolute error
            if (dLo * dHi > 0)
            {
                var useLowerLimit = Math.Abs(dLo) < Math.Abs(dHi);
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Cannot solve volatility for option value"));
                return useLowerLimit ? finder.LowerBracket : finder.UpperBracket;
            }

            // solve the yield for this deal price.
            // success will only be set if the Brent search finds a solution and no exceptions are throw.
            bool success;
            try
            {
                rootFinder.FindRoot(this);
                success = rootFinder.IsSolved && !double.IsNaN(fSigma);
            }
            catch (Exception)
            {
                success = false;
            }

            if (!success)
                throw new AnalyticsException("Could not find sigma for deal value");

            return fSigma;
        }
    }

    /// <summary>
    /// The FXMinStrikeProblem class which encapsulates calculation of KMin given option parameters
    /// </summary>
    internal class StrikeForDeltaProblem : IRootFindingProblem1D
    {
        private ErrorList fErrors;
        private double fT;
        private double fSigma;
        private double fK;
        private double fStdDev;
        private double fF;
        private double fDfF;
        private double fForwardDeltaEquivalent;
        private VannaVolgaOptionDirection fOptionDirection;
        private FXVolatilityPrices.FXVolDeltaType fDeltaType;

        private double fLowerBracket;
        private double fUpperBracket;

        /// <summary>
        /// A lower bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The LowerBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.LowerBracket
        {
            get { return fLowerBracket; }
        }

        /// <summary>
        /// An upper bound to use as a starting point for the root finder. The interval (LowerBound, UpperBound) must 
        /// bracket a root of the function. The UpperBound is specified as a decimal number. For example, '0.1' means 10%
        /// or 1000 basis points. 
        /// </summary>
        double IRootFindingProblem1D.UpperBracket
        {
            get { return fUpperBracket; }
        }

        /// <summary>
        /// The tolerance to use with the root finder. The tolerence applies to the x value in the equation F(x) = 0, 
        /// rather than how close F(x) is to zero. 
        /// </summary>
        double IRootFindingProblem1D.Tolerance
        {
            get { return 1e-6; }
        }

        /// <summary>
        /// Indicates whether this IRootFindingProblem1D implementation can use derivative information in the root finder.
        /// </summary>
        bool IRootFindingProblem1D.HasDerivative
        {
            get { return false; }
        }

        /// <summary>
        /// Calculates the derivative for the root finder. Throws NotImplementedException since the zero curve problem does not
        /// supply a derivative and thus this method should never be called.
        /// </summary>
        double IRootFindingProblem1D.Derivative(double x)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// This is the function of the root search.
        /// </summary>
        double IRootFindingProblem1D.Function(double k)
        {
            fK = k;
            return fForwardDeltaEquivalent - OptionForwardDelta();
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        public void InitialiseProblem(FXVolatilityPrices.FXVolDeltaType deltaType, double deltaIn, VannaVolgaOptionDirection optionDirection, double t, double sigma, double f, double dfF, ErrorList errors)
        {
            fErrors = errors;

            fT = t;
            fSigma = sigma;
            fStdDev = Math.Sqrt(t) * sigma;
            fF = f;
            this.fOptionDirection = optionDirection;
            fDfF = dfF;

            fDeltaType = deltaType;
            fForwardDeltaEquivalent = deltaIn;

            switch (deltaType)
            {
                case FXVolatilityPrices.FXVolDeltaType.Spot:
                    fDeltaType = FXVolatilityPrices.FXVolDeltaType.Forward;
                    fForwardDeltaEquivalent /= fDfF;
                    break;
                case FXVolatilityPrices.FXVolDeltaType.Spot_Premium_Adjusted:
                    fDeltaType = FXVolatilityPrices.FXVolDeltaType.Forward_Premium_Adjusted;
                    fForwardDeltaEquivalent /= fDfF;
                    break;
            }

            // kmin is solution of sig* root (t)*N(d -) = n(d -)
            if (fOptionDirection == VannaVolgaOptionDirection.Call)
            {
                fUpperBracket = ClosedFormStrikeForDelta(fDeltaType == FXVolatilityPrices.FXVolDeltaType.Forward_Premium_Adjusted
                                            ? FXVolatilityPrices.FXVolDeltaType.Forward
                                            : FXVolatilityPrices.FXVolDeltaType.Spot);

                var fxMinStrikeProblem = new FXMinStrikeProblem(0.015 * fF, fUpperBracket, 1e-6);
                fLowerBracket = fxMinStrikeProblem.CalculateUnknowns(fT, fSigma, fF, new BrentRootFinder(), fErrors);
            }
            else
            {
                fLowerBracket = 0.01 * fF;
                fUpperBracket = 3.0 * fF;
            }
        }

        /// <summary>
        /// Return option forward delta
        /// </summary>
        public double OptionForwardDelta()
        {
            switch (fDeltaType)
            {
                case FXVolatilityPrices.FXVolDeltaType.Forward:
                    return (double)fOptionDirection * CalcUtils.N((double)fOptionDirection * (Math.Log(fF / fK) + 0.5 * fStdDev * fStdDev) / fStdDev);
                case FXVolatilityPrices.FXVolDeltaType.Forward_Premium_Adjusted:
                    return (double)fOptionDirection * fK / fF * CalcUtils.N((double)fOptionDirection * (Math.Log(fF / fK) - 0.5 * fStdDev * fStdDev) / fStdDev);
                default:
                    throw new AnalyticsException("Unknown type of delta");
            }
        }

        /// <summary>
        /// Strike for delta in closed form
        /// </summary>
        public double ClosedFormStrikeForDelta(FXVolatilityPrices.FXVolDeltaType deltaType)
        {
            switch (deltaType)
            {
                case FXVolatilityPrices.FXVolDeltaType.Forward:
                case FXVolatilityPrices.FXVolDeltaType.Spot:
                {
                    return fF * Math.Exp(-(double)fOptionDirection * fStdDev * CalcUtils.N_inv((double)fOptionDirection * fForwardDeltaEquivalent) + 0.5 * fStdDev * fStdDev);
                }
            }

            return double.NaN;
        }

        /// <summary>
        /// Calculate the strike for the specified delta of this fx option. 
        /// </summary>
        public double CalculateUnknowns(FXVolatilityPrices.FXVolDeltaType deltaType, double deltaIn, VannaVolgaOptionDirection putCall, 
                                        double t, double sigma, double f, double dfF, IRootFinder1D rootFinder, ErrorList errors)
        {
            InitialiseProblem(deltaType, deltaIn, putCall, t, sigma, f, dfF, errors);
            return CalibrateUnknowns(rootFinder);
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private double CalibrateUnknowns(IRootFinder1D rootFinder)
        {
            double kClosedForm = ClosedFormStrikeForDelta(fDeltaType);
            if (!double.IsNaN(kClosedForm))
                return kClosedForm;

            // test the upper and lower limits
            var finder = this as IRootFindingProblem1D;
            var dLo = finder.Function(fLowerBracket);
            var dHi = finder.Function(fUpperBracket);

            // if no root is found in the range select the end of the range with the smaller absolute error
            if (dLo * dHi > 0)
            {
                var useLowerLimit = Math.Abs(dLo) < Math.Abs(dHi);
                fErrors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Cannot solve strike for given delta"));
                return useLowerLimit ? fLowerBracket : fUpperBracket;
            }

            // solve the strike for this delta.
            // success will only be set if the Brent search finds a solution and no exceptions are throw.
            bool success;
            try
            {
                rootFinder.FindRoot(this);
                success = rootFinder.IsSolved && !double.IsNaN(fK);
            }
            catch (Exception)
            {
                success = false;
            }

            if (!success)
                throw new AnalyticsException("Could not find kMin for deal value");

            return fK;
        }
    }
}
