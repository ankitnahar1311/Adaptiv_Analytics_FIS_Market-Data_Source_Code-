using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Definition of enum to represent OptionDirection using the values defined in 
    /// 'Consistent Pricing of FX Options' (Castagna and Mercurio).
    /// </summary>
    public enum VannaVolgaOptionDirection
    {
        Put = -1,
        Call = 1
    }

    /// <summary>
    /// The VannaVolgaWing struct has four properties (call strike, put strike, call volatility and put volatility).
    /// These four properties, together with atm strike and atm volatility make three points which is to be used for Vana Volga bootstraping
    /// </summary>
    public struct VannaVolgaWing
    {
        /// <summary>
        /// Constructor for the VannaVolgaWing
        /// </summary>
        public VannaVolgaWing(double callStrike, double putStrike, double callVolatility, double putVolatility) : this()
        {
            CallStrike = callStrike;
            PutStrike = putStrike;
            CallVolatility = callVolatility;
            PutVolatility = putVolatility;
        }

        /// <summary>
        /// Call strike
        /// </summary>
        public double CallStrike
        {
            get; private set;
        }

        /// <summary>
        /// Put strike
        /// </summary>
        public double PutStrike
        {
            get; private set;
        }

        /// <summary>
        /// Call volatility
        /// </summary>
        public double CallVolatility
        {
            get; private set;
        }

        /// <summary>
        /// Put volatility
        /// </summary>
        public double PutVolatility
        {
            get; private set;
        }
    }

    /// <summary>
    /// AtmAndWingsPoints class defines set of points to be used for Vanna Volga bootstraping. 
    /// These points are defined through the ATM strike, ATM vol and a list of Vanna Volga Wings, defined using VannaVolgaWing struct.
    /// </summary>
    public class AtmAndWingsPoints
    {
        private List<VannaVolgaWing> fWings;

        /// <summary>
        /// Constructor for the AtmAndWingPoints
        /// </summary>
        public AtmAndWingsPoints()
        {
            fWings = new List<VannaVolgaWing>();
        }

        /// <summary>
        /// Atm Strike
        /// </summary>
        public double Atm_Strike
        {
            get; set;
        }

        /// <summary>
        /// Atm volatility
        /// </summary>
        public double Atm_Volatility
        {
            get; set;
        }

        /// <summary>
        /// Adds a wing into fWings list
        /// </summary>
        public void AddWing(VannaVolgaWing wing)
        {
            fWings.Add(wing);
        }

        /// <summary>
        /// Returns the i-th element in the fWings list 
        /// </summary>
        public VannaVolgaWing GetWing(int i)
        {
            if (i < 0 || i > fWings.Count - 1)
                throw new ArgumentOutOfRangeException(string.Format("The index cannot be less than 0 or greater than number of elements in the list."));

            return fWings[i];
        }
    }

    /// <summary>
    /// The FXVolatilityVannaVolgaProblemBase class encapsulates calibrating a set of FX option volatility surface points to a set of 
    /// FXVol points. The method CalculateUnknowns calibrates the full set of FX Volatility points using the 
    /// method described in the paper 'Consistent Pricing of FX Options' (Castagna and Mercurio).
    /// The PopulateVannaVolgaPoint and CalculateVolatilityForMoneynessGrid methods are set as abstract in order to support 
    /// implementation of the 5 point fx vol vanna volga bootstrapping customization
    /// </summary>
    public abstract class FXVolatilityVannaVolgaProblemBase
    {
        protected FXVolatilityPrices fFxVolatilityPrices;
        protected FXVol fFXVolatility;
        protected IInterestRate fDomesticInterestRate;
        protected IInterestRate fForeignInterestRate;
        protected double fForwardFX;
        protected double fSpotFX;
        private PriceFactorList fFactors;

        /// <summary>
        /// Calibrates the volatility points for the supplied deals (which are in the calibration data).
        /// </summary>
        public List<PriceFactor> CalculateUnknowns(FXVolatilityPrices marketPrices, IBootstrappingData bootstrappingData, IRootFinder1D rootFinder, PriceFactorList priceFactors, ErrorList errors)
        {
            Ensure.ArgumentNotNull(marketPrices, "marketPrices");
            Ensure.ArgumentNotNull(bootstrappingData, "bootstrappingData");
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");
            Ensure.ArgumentNotNull(priceFactors, "priceFactors");
            Ensure.ArgumentNotNull(errors, "errors");

            double savedBaseDate = priceFactors.BaseDate;

            try
            {
                InitialiseProblem(marketPrices, priceFactors, errors);
                return CalibrateUnknowns(errors);
            }
            finally
            {
                priceFactors.BaseDate = savedBaseDate;
            }
        }

        /// <summary>
        /// Return the strike of the ATM quote
        /// </summary>
        /// <returns>The ATM Strike for the fxVolQuote</returns>
        internal static double ATMStrike(double spotFX, double forwardFX, double atmVolatility, double tExpiry, FXVolatilityATMQuote atmQuote)
        {
            switch (atmQuote.ATM_Strike_Type)
            {
                case FXVolatilityPrices.FXVolATMType.Spot:
                    return spotFX;

                case FXVolatilityPrices.FXVolATMType.Forward:
                case FXVolatilityPrices.FXVolATMType.Value_Neutral:
                    return forwardFX;

                case FXVolatilityPrices.FXVolATMType.Delta_Neutral:
                    {
                        var halfVariance = 0.5 * atmVolatility * atmVolatility * tExpiry;

                        switch (atmQuote.ATM_Delta_Type)
                        {
                            case FXVolatilityPrices.FXVolDeltaType.Forward:
                            case FXVolatilityPrices.FXVolDeltaType.Spot:
                                return CalcUtils.SafeExpMultiply(halfVariance, forwardFX);

                            default:
                                return CalcUtils.SafeExpMultiply(-halfVariance, forwardFX);
                        }
                    }

                default:
                    Debug.Assert(false, "No value for ATM Strike");
                    return 0.0;
            }
        }

        /// <summary>
        /// Goes through the Vanna Volga wings (rr and bf points), and populates them, alongside with atm strike and volatility. 
        /// For now, Vanna Volga point can contain only one set of wings (1 rr and 1 bf point)
        /// </summary>
        protected abstract bool TryPopulateVannaVolgaPoint(IBenchmarkSurfacePoint point, FXVolatilityATMQuote fxVolatilityAtmQuote, FXVolatilityQuote thisPointX,
            double tExpiry, ErrorList errors, double dfD, double dfF, out AtmAndWingsPoints vannaVolgaPoint);

        /// <summary>
        /// Sample values for all required moneynesses at the given expiry time onto the given FX volatility surface.
        /// </summary>
        protected abstract void CalculateVolatilityForMoneynessGrid(AtmAndWingsPoints vannaVolgaPoint, double dfD,
            double tExpiry, YesNo firstCurrencyIsDomestic, YesNo removeArbitrages, ErrorList errors);

        /// <summary>
        /// Fix arbitrages by ensuring that dVcall/dK is an increasing function.
        /// </summary>
        /// <remarks>This is done from the strike = atmStrike point working out in directions of increasing and decreasing strike.
        /// Note moneyness are in decreasing order so strikes are increasing.</remarks>
        protected void FixArbs(double tExpiry, double[] moneynesses, double[] targetMoneynesses, double[] volatilitySmile, double dfD, double atmStrike, ErrorList errors)
        {
            // Report any arbitrages in the values of call options on smile.
            // An arbitrage is indicated if the gradient dValue/dK is anywhere positive or not increasing with strike.

            // Store strikes and values to subsequently check for arbs
            double[] strikes                = new double[moneynesses.Length];
            double[] hedgePortfolioValues   = new double[moneynesses.Length];
            double[] hedgePortfolioValues01 = new double[moneynesses.Length];
            var fxSigmaProblem = new VolatilityForOptionValueProblem();

            for (int i = 0; i < moneynesses.Count(); ++i)
            {
                strikes[i] = fSpotFX / moneynesses[i];
                hedgePortfolioValues[i] = VolatilityForOptionValueProblem.OptionValue(VannaVolgaOptionDirection.Call, tExpiry, volatilitySmile[i], fForwardFX, strikes[i], dfD);

                if (i != 0)
                    hedgePortfolioValues01[i - 1] = (hedgePortfolioValues[i] - hedgePortfolioValues[i - 1]) / (strikes[i] - strikes[i - 1]);
            }

            // To avoid arbitrage the delta of call option wrt strike should be a negative, increasing function of strike.
            // First check this for increasing strikes above the atmStrike.
            for (int i = 2; i < moneynesses.Count(); ++i)
            {
                if (strikes[i] >= atmStrike)
                {
                    // Select a new gradient for hedgePortfolioValues01[i-1] if it is outside the range [hedgePortfolioValues01[i-2], 0]
                    double newGradient = double.NaN;
                    if (hedgePortfolioValues01[i - 1] > 0)
                        newGradient = 0.0;
                    else if (hedgePortfolioValues01[i - 1] < hedgePortfolioValues01[i - 2] - CalcUtils.SMALL)
                        newGradient = hedgePortfolioValues01[i - 2];

                    // Calculate hedge value[i] and gradient[i-1] for the bounded value of gradient[i-1].
                    if (!double.IsNaN(newGradient))
                    {
                        double arbFreeValue = hedgePortfolioValues[i - 1] + (strikes[i] - strikes[i - 1]) * newGradient;
                        double equivVolatility = fxSigmaProblem.CalculateUnknowns(VannaVolgaOptionDirection.Call, arbFreeValue, tExpiry, strikes[i], fForwardFX, dfD, new BrentRootFinder(), errors);

                        StringBuilder sb = new StringBuilder();
                        sb.Append(fFxVolatilityPrices.ID + ": expiry " + tExpiry.ToString("0.##", CultureInfo.InvariantCulture) 
                            + " potential arb. at moneyness " + moneynesses[i].ToString("0.##", CultureInfo.InvariantCulture)
                            + ". Change vol from " + (100.0 * volatilitySmile[i]).ToString("0.##", CultureInfo.InvariantCulture)
                            + " to " + (100.0 * equivVolatility).ToString("0.##", CultureInfo.InvariantCulture));
                        errors.Add(ErrorLevel.Info, sb.ToString());

                        fFXVolatility.Surface.SetValue(new[] { targetMoneynesses[i], tExpiry }, equivVolatility);
                        hedgePortfolioValues[i] = arbFreeValue;
                        hedgePortfolioValues01[i - 1] = (hedgePortfolioValues[i] - hedgePortfolioValues[i - 1]) / (strikes[i] - strikes[i - 1]);
                    }
                }
            }

            // To avoid arbitrage the delta of call option wrt strike should be a negative, increasing function of strike.
            // Now check this for decreasing strikes below the atmStrike.
            for (int i = moneynesses.Count() - 3; i >= 0; --i)
            {
                if (strikes[i] <= atmStrike)
                {
                    // Select a new gradient for hedgePortfolioValues01[i] if it is outside the range [-dfD, hedgePortfolioValues01[i+1]]
                    double newGradient = double.NaN;
                    if (hedgePortfolioValues01[i] < -dfD)
                        newGradient = -dfD;
                    else if (hedgePortfolioValues01[i] > hedgePortfolioValues01[i + 1] + CalcUtils.SMALL)
                        newGradient = hedgePortfolioValues01[i + 1];

                    // Calculate hedge value[i] and gradient[i] for the bounded value of gradient[i].
                    if (!double.IsNaN(newGradient))
                    {
                        // calculate arb free value for moneyness[i] from gradient[i+1] for interval i+1 to i+2
                        double arbFreeValue = hedgePortfolioValues[i + 1] - (strikes[i + 1] - strikes[i]) * newGradient;
                        double equivVolatility = fxSigmaProblem.CalculateUnknowns(VannaVolgaOptionDirection.Call, arbFreeValue, tExpiry, strikes[i], fForwardFX, dfD, new BrentRootFinder(), errors);

                        StringBuilder sb = new StringBuilder();
                        sb.Append(fFxVolatilityPrices.ID + ": expiry " + tExpiry.ToString("0.##", CultureInfo.InvariantCulture) 
                            + " potential arb. at moneyness " + moneynesses[i].ToString("0.##", CultureInfo.InvariantCulture)
                            + ". Change vol from " + (100.0 * volatilitySmile[i]).ToString("0.##", CultureInfo.InvariantCulture)
                            + " to " + (100.0 * equivVolatility).ToString("0.##", CultureInfo.InvariantCulture));
                        errors.Add(ErrorLevel.Info, sb.ToString());

                        fFXVolatility.Surface.SetValue(new[] { targetMoneynesses[i], tExpiry }, equivVolatility);
                        hedgePortfolioValues[i] = arbFreeValue;
                        hedgePortfolioValues01[i] = (hedgePortfolioValues[i + 1] - hedgePortfolioValues[i]) / (strikes[i + 1] - strikes[i]);
                    }
                }
            }
        }

        /// <summary>
        /// Replace all NaN in the wings with the value for the closest moneyness with a good volatility value.
        /// </summary>
        /// <remarks>This approach has been chosen to ensure that the volatility smile is a continuous function of strike. 
        /// This is important because volatilities against strike functions are interpolated between expiries.
        /// Note moneynesses are in decreasing order so strikes are increasing.</remarks>
        protected void FillInBadValues(double[] moneynesses, double[] volatilities, ErrorList errors)
        {
            int numMoneynesses = volatilities.Count();

            // Looking in decreasing moneyness (increasing strike) find the first strike at or over spot value with NaN value and replace all further values with the last good value
            int indexLastGoodValue = -1;
            for (int k = 0; k < numMoneynesses; ++k)
            {
                double strike = fSpotFX / moneynesses[k];
                if (strike < fSpotFX)
                    continue;

                if (double.IsNaN(volatilities[k]))
                {
                    if (indexLastGoodValue == -1)
                        errors.Add(ErrorLevel.Error, "Failed to calculate volatility for strike >= spot");
                    else
                    {
                        for (int m = k; m < numMoneynesses; ++m)
                            volatilities[m] = volatilities[indexLastGoodValue];
                    }

                    break;
                }

                indexLastGoodValue = k;
            }

            // Looking in increasing moneyness (decreasing strike) find the first strike at or below spot value with NaN value and replace all further values with the last good value
            indexLastGoodValue = -1;
            for (int k = numMoneynesses - 1; k >= 0; --k)
            {
                double strike = fSpotFX / moneynesses[k];
                if (strike > fSpotFX)
                    continue;

                if (double.IsNaN(volatilities[k]))
                {
                    if (indexLastGoodValue == -1)
                        errors.Add(ErrorLevel.Error, "Failed to calculate volatility for strike <= spot");
                    else
                    {
                        for (int m = k; m >= 0; --m)
                            volatilities[m] = volatilities[indexLastGoodValue];
                    }

                    break;
                }

                indexLastGoodValue = k;
            }
        }

        /// <summary>
        /// Calculates the time to expiry of an fx volatility atm quote point.
        /// </summary>
        private static double GetTimeToExpiry(FXVolatilityATMQuote fxVolatilityAtmQuote, double baseDate, bool constantExpiryTenors)
        {
            if (constantExpiryTenors)
            {
                Term term;
                if (fxVolatilityAtmQuote.Expiry.TryGetTerm(out term))
                    return term.ToYears();
            }

            return CalcUtils.DaysToYears(fxVolatilityAtmQuote.Expiry_Date - baseDate);
        }

        /// <summary>
        /// Initialises the problem prior to calling the main (private) CalibrateUnknowns method.
        /// </summary>
        private void InitialiseProblem(FXVolatilityPrices marketPrice, PriceFactorList priceFactors, ErrorList errors)
        {
            fFactors = priceFactors;

            if (fFactors.BaseDate == 0)
                throw new AnalyticsException("Base date not set in the price factor list passed to " + GetType().Name);

            fFactors.InitializeForSingleScenario();
            fFxVolatilityPrices = marketPrice;

            foreach (var point in fFxVolatilityPrices)
            {
                // Only use active resolved points 
                if (!BootstrapperProblem<FXVolatilityVannaVolgaBootstrapper>.UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                    continue;

                var fxVolatilityOption = point as FXVolatilityQuote;
                if (fxVolatilityOption == null)
                    throw new AnalyticsException("Interest yield vol point cannot be interpreted as a FX option Point");

                FxRate payFx;
                FxRate receiveFx;

                fFactors.TryGet(marketPrice.Foreign_Currency, out receiveFx);
                fForeignInterestRate = receiveFx.FactorRate();

                fFactors.TryGet(marketPrice.Domestic_Currency, out payFx);
                fDomesticInterestRate = payFx.FactorRate();

                fSpotFX = receiveFx.BaseCurrencySpotPrice() / payFx.BaseCurrencySpotPrice();

                if (fSpotFX < CalcUtils.TINY)
                    errors.Add(ErrorLevel.Error, fFxVolatilityPrices.ID.ID + " FX spot is invalid");
            }
        }

        /// <summary>
        /// Performs the actual calibration of the unknowns for this problem.
        /// </summary>
        private List<PriceFactor> CalibrateUnknowns(ErrorList errors)
        {
            var results = new List<PriceFactor>();

            // We know that the price factor will exist by this point.
            fFXVolatility = fFactors.Get<FXVol>(fFxVolatilityPrices.ID.ID);

            var originalVolatility = fFXVolatility.Clone() as FXVol;
            if (originalVolatility == null)
                throw new InvalidCastException("FX volatility cannot be cloned as an FXVol");

            PriceModel storedModel = fFXVolatility.GetPriceModel();

            try
            {
                fFXVolatility.SetPriceModel(null);
                fFXVolatility.Surface.Clear(); 

                // Loop over all points in volatility market data.
                IBenchmarkSurfacePoint prevPoint = null;
                foreach (var point in fFxVolatilityPrices)
                {
                    // Only use active resolved points 
                    if (!BootstrapperProblem<FXVolatilityVannaVolgaBootstrapper>.UsePointInBootstrapper(point, fFactors.BaseDate, fFactors.CalendarData, fFactors.StaticData, errors))
                        continue;

                    var thisPointX = point as FXVolatilityQuote;
                    if (thisPointX == null)
                        throw new InvalidCastException("Point cannot be interpreted as a FX option Point");

                    var fxVolatilityAtmQuote = point as FXVolatilityATMQuote;
                    if (fxVolatilityAtmQuote == null)
                        continue;

                    // Check for an expired quote.
                    var tExpiry = GetTimeToExpiry(fxVolatilityAtmQuote, fFactors.BaseDate, fFxVolatilityPrices.Constant_Expiry_Tenors == YesNo.Yes);
                    if (tExpiry <= 0)
                    {
                        errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "{0}:{1} is an expired quote which will be ignored.", fFxVolatilityPrices.ID.ID, prevPoint.Description));
                        continue;
                    }

                    // Make sure we don't have coincident points
                    if (prevPoint != null)
                    {
                        // Warn if ATM points have the same surface coordinate.
                        if (fxVolatilityAtmQuote.ComparePointsInSurface(prevPoint) == 0)
                        {
                            errors.Add(ErrorLevel.Warning, string.Format(CultureInfo.InvariantCulture, "Coincident surface points {0} using {1} ignoring {2} ", fFxVolatilityPrices.ID.ID, prevPoint.Description, point.Descriptor));
                            continue;
                        }
                    }

                    // calculate forward FX and discount factors
                    double dfD = fDomesticInterestRate.GetValue(0, tExpiry);
                    double dfF = fForeignInterestRate.GetValue(0, tExpiry);

                    if (dfF < CalcUtils.TINY)
                        throw new AnalyticsException(
                            string.Format("{0} Foreign Currency interest rate {1} has returned an invalid value",
                                fFxVolatilityPrices.ID.ID, fForeignInterestRate.GetID().fID));

                    fForwardFX = fSpotFX * dfF / dfD;

                    AtmAndWingsPoints vannaVolgaPoint;
                    if (!TryPopulateVannaVolgaPoint(point, fxVolatilityAtmQuote, thisPointX, tExpiry, errors, dfD, dfF, out vannaVolgaPoint))
                        continue;

                    // Calculate volatility and write into the benchmark surface for the required moneyness grid.
                    CalculateVolatilityForMoneynessGrid(vannaVolgaPoint, dfD, tExpiry, fFxVolatilityPrices.First_Currency_Is_Domestic, fFxVolatilityPrices.Remove_Arbitrages, errors);
                    prevPoint = point;
                }

                // Store the calculated surfaces.
                results.Add(fFXVolatility);
            }
            catch (Exception e)
            {
                errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Curve {0}. Error: {1}", fFxVolatilityPrices.ID.ID, e.Message));
                fFXVolatility = originalVolatility;
                fFactors.Replace(originalVolatility);
            }
            finally
            {
                fFXVolatility.SetPriceModel(storedModel);
            }

            return results;
        }
    }

    /// <summary>
    /// The FXVolatilityVannaVolgaProblem class encapsulates calibrating a set of FX option volatility surface points to a set of 
    /// FXVol points. The method CalculateUnknowns calibrates the full set of FX Volatility points using the 
    /// method described in the paper 'Consistent Pricing of FX Options' (Castagna and Mercurio).
    /// </summary>
    internal class FXVolatilityVannaVolgaProblem : FXVolatilityVannaVolgaProblemBase
    {
        /// <inheritdoc/>
        protected override bool TryPopulateVannaVolgaPoint(IBenchmarkSurfacePoint point, FXVolatilityATMQuote fxVolatilityAtmQuote, FXVolatilityQuote thisPointX, double tExpiry, ErrorList errors, double dfD, double dfF, out AtmAndWingsPoints vannaVolgaPoint)
        {
            vannaVolgaPoint = new AtmAndWingsPoints();
            double atmVolatility = point.Quoted_Market_Value * Percentage.PercentagePoint;
            double butterflyQuote = double.NaN;
            double riskReversalQuote = double.NaN;
            double rrDelta = double.NaN;
            double bfDelta = double.NaN;
            int countRiskReversals = 0;
            int countButterflies = 0;
            var rrPutCallDeltaType = FXVolatilityPrices.FXVolDeltaType.Spot;
            var bfPutCallDeltaType = FXVolatilityPrices.FXVolDeltaType.Spot;

            foreach (var point2 in fFxVolatilityPrices)
            {
                var otherPoint = point2 as FXVolatilityWingsQuote;
                if (otherPoint != null && otherPoint.Expiry.CompareTo(fxVolatilityAtmQuote.Expiry) == 0)
                {
                    if ((countRiskReversals > 1) || (countButterflies > 1))
                        break;
                    switch (otherPoint.Quote_Type)
                    {
                        case FXVolatilityPoint.FXVolQuoteType.Risk_Reversal:
                            countRiskReversals++;

                            riskReversalQuote = otherPoint.Quoted_Market_Value * Percentage.PercentagePoint;
                            rrDelta = otherPoint.Delta;
                            rrPutCallDeltaType = otherPoint.Put_Call_Delta_Type;
                            break;

                        case FXVolatilityPoint.FXVolQuoteType.Butterfly:
                            countButterflies++;

                            butterflyQuote = otherPoint.Quoted_Market_Value * Percentage.PercentagePoint;
                            bfDelta = otherPoint.Delta;
                            bfPutCallDeltaType = otherPoint.Put_Call_Delta_Type;
                            break;
                    }
                }
            }

            int numErrors = errors.Count;

            // more than one RR or BF found for ATM quote
            if (countRiskReversals > 1)
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": more than one RR quote for ATM point " + thisPointX.Expiry);
            if (countButterflies > 1)
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": more than one BF quote for ATM point" + thisPointX.Expiry);
            if (countRiskReversals == 0)
                errors.Add(ErrorLevel.Error, fFxVolatilityPrices.ID.ID + ": no RR quote for ATM point " + thisPointX.Expiry);
            if (countButterflies == 0)
                errors.Add(ErrorLevel.Error, fFxVolatilityPrices.ID.ID + ": no BF quote for ATM point" + thisPointX.Expiry);

            // have we found a set of three associated quotes
            if (double.IsNaN(riskReversalQuote))
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": RR quote entered as ATM point or missing RR quote for expiry " +
                    thisPointX.Expiry);
            if (double.IsNaN(butterflyQuote))
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": BF quote entered as ATM point or missing BF quote for expiry " +
                    thisPointX.Expiry);

            // we have found one and only one RR and BF quote for this ATM quote: check the deltas and delta_types match
            if ((Math.Abs(bfDelta) != Math.Abs(rrDelta)) && (!double.IsNaN(rrDelta) && (!double.IsNaN(bfDelta))))
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": deltas of RR and BF are not the same for expiry " + thisPointX.Expiry);
            if (!(rrPutCallDeltaType).Equals(bfPutCallDeltaType))
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": Put_Call_Delta types of RR and BF are not the same for expiry " +
                    thisPointX.Expiry);

            if (atmVolatility == 0)
                errors.Add(ErrorLevel.Error,
                    fFxVolatilityPrices.ID.ID + ": ATM Volatility should be greater than zero for expiry " + thisPointX.Expiry);

            if (errors.Count != numErrors)
                return false;

            // set up ATM and delta targets
            double atmStrike = ATMStrike(fSpotFX, fForwardFX, atmVolatility, tExpiry, fxVolatilityAtmQuote);
            double deltaTarget = Math.Abs(rrDelta) * Percentage.PercentagePoint;

            // find strikes for delta put and call
            var fxDeltaProblem = new StrikeForDeltaProblem();

            double putVolatility = atmVolatility + butterflyQuote - 0.5 * riskReversalQuote;
            double callVolatility = atmVolatility + butterflyQuote + 0.5 * riskReversalQuote;

            double putStrike = fxDeltaProblem.CalculateUnknowns(rrPutCallDeltaType, -deltaTarget, VannaVolgaOptionDirection.Put,
                tExpiry, putVolatility, fForwardFX, dfF, new BrentRootFinder(), errors);
            double callStrike = fxDeltaProblem.CalculateUnknowns(rrPutCallDeltaType, deltaTarget, VannaVolgaOptionDirection.Call,
                tExpiry, callVolatility, fForwardFX, dfF, new BrentRootFinder(), errors);

            if (putStrike == callStrike || putStrike == atmStrike || callStrike == atmStrike)
            {
                errors.Add(ErrorLevel.Error, "Call strike, put strike and ATM strike must be distinct");
                return false;
            }

            VannaVolgaWing vannaVolgaWing = new VannaVolgaWing(callStrike, putStrike, callVolatility, putVolatility);

            vannaVolgaPoint.Atm_Strike = atmStrike;
            vannaVolgaPoint.Atm_Volatility = atmVolatility;

            vannaVolgaPoint.AddWing(vannaVolgaWing); 

            return true;
        }

        /// <inheritdoc/>
        protected override void CalculateVolatilityForMoneynessGrid(AtmAndWingsPoints vannaVolgaPoint, double dfD, double tExpiry, YesNo firstCurrencyIsDomestic, YesNo removeArbitrages, ErrorList errors)
        {
            double atmStrike = vannaVolgaPoint.Atm_Strike;
            double atmVolatility = vannaVolgaPoint.Atm_Volatility;
            double callStrike = vannaVolgaPoint.GetWing(0).CallStrike;
            double callVolatility = vannaVolgaPoint.GetWing(0).CallVolatility;
            double putStrike = vannaVolgaPoint.GetWing(0).PutStrike;
            double putVolatility = vannaVolgaPoint.GetWing(0).PutVolatility;

            double logK1 = Math.Log(putStrike);
            double logK2 = Math.Log(atmStrike);
            double logK3 = Math.Log(callStrike);
            double atmStdDev = atmVolatility * Math.Sqrt(tExpiry);

            double k31 = logK3 - logK1;
            double k32 = logK3 - logK2;
            double k21 = logK2 - logK1;
            double logForwardFX = Math.Log(fForwardFX);

            // Castagna and Mercurio eqn 10
            double d1K1 = (logForwardFX - logK1 + 0.5 * atmStdDev * atmStdDev) / atmStdDev;
            double d1K3 = (logForwardFX - logK3 + 0.5 * atmStdDev * atmStdDev) / atmStdDev;

            double d2K1 = d1K1 - atmStdDev;
            double d2K3 = d1K3 - atmStdDev;

            string[] moneynessStrings = fFxVolatilityPrices.Bootstrap_Moneyness_Grid.Split(new[] { FXVolatilityPrices.GridDelimiter }, StringSplitOptions.RemoveEmptyEntries);

            // Use arrays because we are concerned with the order the values are stored.
            double[] moneynesses = new double[moneynessStrings.Length];
            double[] targetMoneynesses = new double[moneynessStrings.Length];

            double[] volatilitySmile = new double[moneynessStrings.Length];
            for (int i = 0; i < moneynessStrings.Length; ++i)
            {
                targetMoneynesses[i] = float.Parse(moneynessStrings[i], CultureInfo.InvariantCulture);
            }

            // Sort and reverse the moneynesses to get them into increasing strike order
            Array.Sort(targetMoneynesses); // targetMoneyness now in ascending order.

            if (firstCurrencyIsDomestic == YesNo.No)
            {
                Array.Reverse(targetMoneynesses); // targetMoneyness now in descending order.
            }

            for (int i = 0; i < moneynessStrings.Length; ++i)
            {
                // We know every element of targetMoneynesses is strictly positive because we CheckGridIsValid when setting Bootstrap_Moneyness_Grid in FXVolatilityPrices.
                moneynesses[i] = firstCurrencyIsDomestic == YesNo.Yes ? 1.0 / targetMoneynesses[i] // moneynesses in descending order
                                                                      : targetMoneynesses[i];      // moneynesses also in descending order in this case
            }

            // Calculate the volatility for each moneyness.
            for (int i = 0; i < moneynesses.Length; ++i)
            {
                // We have checked the moneyness samples are all positive value and non-zero.
                double moneyness = moneynesses[i];
                double strike = fSpotFX / moneyness;

                double volatility = atmVolatility; // see footnote 5, Castagna page 5
                double stdDev = volatility * Math.Sqrt(tExpiry);

                double logK = Math.Log(strike);
                double k3P = logK3 - logK;
                double k2P = logK2 - logK;
                double k1P = logK1 - logK;

                // Castagna and Mercurio eqn 11 and 12
                double d1K = (Math.Log(fForwardFX / strike) + 0.5 * stdDev * stdDev) / stdDev;
                double d2K = d1K - stdDev;

                double equivVolatility;
                if (CalcUtils.IsTiny(k1P))
                {
                    equivVolatility = putVolatility;
                }
                else if (CalcUtils.IsTiny(k2P))
                {
                    equivVolatility = atmVolatility;
                }
                else if (CalcUtils.IsTiny(k3P))
                {
                    equivVolatility = callVolatility;
                }
                else
                {
                    double commonK = (k1P * k2P * k3P) / (k31 * k32 * k21);
                    double kFrac1 = commonK * k32 / k1P;
                    double kFrac2 = commonK * k31 / k2P;
                    double kFrac3 = commonK * k21 / k3P;

                    double capitalD1 = kFrac1 * putVolatility - kFrac2 * atmVolatility + kFrac3 * callVolatility - volatility;
                    double capitalD2 = kFrac1 * d1K1 * d2K1 * (putVolatility - volatility) * (putVolatility - volatility) + kFrac3 * d1K3 * d2K3 * (callVolatility - volatility) * (callVolatility - volatility);
                    double equivVolatilitySquared = volatility * volatility + d1K * d2K * (2.0 * volatility * capitalD1 + capitalD2);

                    if (equivVolatilitySquared < 0.0)
                        equivVolatility = double.NaN;
                    else
                    {
                        equivVolatility = Math.Sqrt(volatility * volatility + d1K * d2K * (2.0 * volatility * capitalD1 + capitalD2));
                        equivVolatility = volatility + (-volatility + equivVolatility) / (d1K * d2K);
                    }
                }

                volatilitySmile[i] = equivVolatility;
            }

            // Replace NaN in the wings with the value for the closest moneyness with a good volatility value.
            FillInBadValues(moneynesses, volatilitySmile, errors);

            if (removeArbitrages == YesNo.Yes)
            {
                FixArbs(tExpiry, moneynesses, targetMoneynesses, volatilitySmile, dfD, atmStrike, errors);
            }

            // Apply the values into the surface at tExpiry
            for (int i = 0; i < moneynesses.Count(); ++i)
                fFXVolatility.Surface.SetValue(new[] { targetMoneynesses[i], tExpiry }, volatilitySmile[i]);
        }
    }
}