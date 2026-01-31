using System;
using System.Diagnostics;

using SunGard.Adaptiv.Analytics.Algorithms;
using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Class to encapsulate the 1D root-finding problem of finding the volatility implied by a cap value.
    /// </summary>
    public class VolatilityForCapValueProblem : IRootFindingProblem1D
    {
        private readonly PriceFactorList fPriceFactors;
        private readonly ErrorList fErrors;

        private CapPoint fCapPoint;
        private double fCapValue;

        /// <summary>
        /// Initializes a new instance of the <see cref="VolatilityForCapValueProblem"/> class.
        /// </summary>
        /// <param name="lowerBracket">The root-finding lower bracket.</param>
        /// <param name="upperBracket">The root-finding upper bracket.</param>
        /// <param name="tolerance">The root-finding tolerance.</param>
        /// <param name="priceFactors">The price factors.</param>
        /// <param name="errors">An error list.</param>
        public VolatilityForCapValueProblem(double lowerBracket, double upperBracket, double tolerance, PriceFactorList priceFactors, ErrorList errors)
        {
            LowerBracket = lowerBracket;
            UpperBracket = upperBracket;
            Tolerance = tolerance;

            fCapPoint = null;
            fPriceFactors = priceFactors;
            fErrors = errors;
        }

        /// <inheritdoc />
        public bool HasDerivative
        {
            get { return false; }
        }

        /// <inheritdoc />
        public double LowerBracket { get; private set; }

        /// <inheritdoc />
        public double UpperBracket { get; private set; }

        /// <inheritdoc />
        public double Tolerance { get; private set; }

        /// <inheritdoc />
        /// <exception cref="NotImplementedException">Always thrown as this method is not applicable.</exception>
        public double Derivative(double x)
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public double Function(double x)
        {
            Debug.Assert(fCapPoint != null, "fCapPoint cannot be null.");

            fCapPoint.SetVolatility(x);
            return fCapPoint.GetValue(fPriceFactors) - fCapValue;
        }

        /// <summary>
        /// Set the cap point.
        /// </summary>
        /// <param name="capPoint">The cap volatility point.</param>
        public void SetCapPoint(CapPoint capPoint)
        {
            fCapPoint = capPoint;
        }

        /// <summary>
        /// Calculate the volatility corresponding to the supplied value of the cap.
        /// </summary>
        /// <param name="rootFinder">The root finder.</param>
        /// <param name="capValue">The value of the cap.</param>
        /// <returns>The implied volatility.</returns>
        public double Calculate(IRootFinder1D rootFinder, double capValue)
        {
            Ensure.ArgumentNotNull(rootFinder, "rootFinder");

            if (fCapPoint == null)
            {
                throw new AnalyticsException("Cap point has not been set.");
            }

            fCapValue = capValue;

            try
            {
                rootFinder.FindRoot(this);
            }
            catch (AlgorithmsException)
            {
            }

            double result = rootFinder.RootValue;

            if (double.IsNaN(result) || !rootFinder.IsSolved)
            {
                if (CapPriceOutsideLimit(CalcUtils.MinVolatility, true))
                {
                    result = CalcUtils.MinVolatility;
                }
                else if (CapPriceOutsideLimit(CalcUtils.MaxVolatility, false))
                {
                    result = CalcUtils.MaxVolatility;
                }
            }

            if (double.IsNaN(result))
            {
                fErrors.Add(ErrorLevel.Error, "Calculated volatility is NaN.");
            }

            return result;
        }

        /// <summary>
        /// Calculates the current cap point price at the given minimum or maximum volatility, and checks
        /// whether the premium to be solved for is lower than this if <paramref name="limitIsMinimum"/> is true,
        /// or greater than this if <paramref name="limitIsMinimum"/> is false.  If the premium is lower or higher than
        /// the price at the limit volatility a suitable warning is added to the error log.
        /// </summary>
        /// <param name="limit">The minimum or maximum limit volatility to be checked.</param>
        /// <param name="limitIsMinimum">True if the given limit volatility is the minimum, false if it is the maximum.</param>
        /// <returns>True if the premium to be solved for is higher / lower than the cap point price at the limit volatility, false otherwise.</returns>
        private bool CapPriceOutsideLimit(double limitVol, bool limitIsMinimum)
        {
            fCapPoint.SetVolatility(limitVol);

            double capPointPriceAtLimit = fCapPoint.GetValue(fPriceFactors);

            if ((limitIsMinimum && fCapPoint.GetPremium() < capPointPriceAtLimit) || (!limitIsMinimum && fCapPoint.GetPremium() > capPointPriceAtLimit))
            {
                string limitDesc = limitIsMinimum ? "minimum" : "maximum";
                fErrors.Add(ErrorLevel.Warning, string.Format("Failed to find a solution for cap point {0}. The implied volatility has been set to the {1} value of {2:F2}%.", fCapPoint.QuoteDescription(), limitDesc, limitVol * 100.0));                       
                return true;
            }

            return false;
        }
    }
}