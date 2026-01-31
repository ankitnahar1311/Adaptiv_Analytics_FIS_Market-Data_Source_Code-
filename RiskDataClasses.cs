/*
 * These classes are documented in both:
 * Section 3.13 "'Risk Data' Request" in "//Dev/Adaptiv/Live/Analytics/Documentation/Interfacing Guide/Interfacing Guide.docx" in development's Perforce.
 * "Factor Rules" in "AABootstrapperProcess" in "//Documentation/Adaptiv Market Data Service/Market Data Service Toolkit User Guide.docx" in development's Perforce.
 */
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Resamples InflationRate price factors onto a grid of year fractions or terms.
    /// </summary>
    public class InflationRateTransformer : CurveBaseTransformer<IInflationRate>
    {
        /// <summary>
        /// Default resampling grid.
        /// </summary>
        public const string DefaultGrid = "0m 1y 2y 3y 4y 5y 7y 10y 15y 20y 30y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public InflationRateTransformer()
        {
            Resampling_Grid = DefaultGrid;
        }
    }

    /// <summary>
    /// Resamples InterestRate price factors onto a grid of year fractions or terms.
    /// </summary>
    public class InterestRateTransformer : CurveBaseTransformer<IInterestRate>
    {
        /// <summary>
        /// Default resampling grid.
        /// </summary>
        public const string DefaultGrid = "0d 1d 2d 1w 2w 1m 2m 3m 6m 9m 1y 2y 3y 4y 5y 7y 10y 15y 20y 30y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public InterestRateTransformer()
        {
            Resampling_Grid = DefaultGrid;
        }
    }

    /// <summary>
    /// Resamples SurvivalProb price factors onto a grid of year fractions or terms.
    /// </summary>
    public class SurvivalProbTransformer : CurveBaseTransformer<ISurvivalProb>
    {
        /// <summary>
        /// Default resampling grid.
        /// </summary>
        public const string DefaultGrid = "0d 1y 2y 3y 5y 7y 10y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public SurvivalProbTransformer()
        {
            Resampling_Grid = DefaultGrid;
        }
    }

    /// <summary>
    /// Resamples price factors derived from VectorCurveBase onto a grid of year fractions or terms.
    /// </summary>
    /// <typeparam name="TPriceFactor">IInflationRate, IInterestRate or ISurvivalProb</typeparam>
    public abstract class CurveBaseTransformer<TPriceFactor> : IRiskDataTransformer
                where TPriceFactor : class, ICurveBase
    {
        /// <summary>
        /// The grid onto which the price factor values will be resampled.
        /// </summary>
        public string Resampling_Grid { get; set; }

        #region IRiskDataTransformer

        /// <inheritdoc />
        public Type GetPriceFactorType()
        {
            return typeof(TPriceFactor);
        }

        /// <inheritdoc />
        public void Transform(IPriceFactor priceFactor, RiskData riskData, ErrorList errors)
        {
            var unsampledYieldCurve = (ICurveBase)priceFactor;
            var riskDataType = priceFactor.TypeDotSubType();
            foreach (var point in RiskDataUtils.ParseGridString("Resampling_Grid", Resampling_Grid, 0, priceFactor.GetPointAliases(), errors))
            {
                VectorInter zeroRate = unsampledYieldCurve.GetRate(point.Item2);
                riskData.Add(riskDataType, unsampledYieldCurve.GetID(), point.Item1, zeroRate.V[0]);
                zeroRate.Release();
            }
        }

        #endregion
    }

    /// <summary>
    /// Resamples ForwardPrice price factors onto a grid of terms.
    /// </summary>
    public class ForwardPriceTransformer : IRiskDataTransformer
    {
        /// <summary>
        /// Default sampling grid for tenor terms.
        /// </summary>
        private const string DefaultTenorGrid = "1m 2m 3m 4m 5m 6m 7m 8m 9m 10m 11m 12m";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public ForwardPriceTransformer()
        {
            Tenor_Grid = DefaultTenorGrid;
        }

        /// <summary>
        /// Gets or sets the tenor grid for sampling.
        /// </summary>
        public string Tenor_Grid
        {
            get;
            set;
        }

        #region IRiskDataTransformer

        /// <inheritdoc />
        public Type GetPriceFactorType()
        {
            return typeof(ForwardPrice);
        }

        /// <inheritdoc />
        public void Transform(IPriceFactor priceFactor, RiskData riskData, ErrorList errors)
        {
            var forwardPricePriceFactor = (ForwardPrice)priceFactor;

            var grid = RiskDataUtils.SplitGridString(Tenor_Grid);

            // Usually we want the interpolation in Transform to be the same as the price factor's. Here the pf has flat left interpolation, 
            // which periodically jumps to a new point, giving a discontinuity in the time series that has to be coped with by adjusting the
            // earlier time series data. We don't want to do that, so instead force linear interpolation to avoid the jumps.
            var interpolationCurve = new DoubleCurveFE();
            interpolationCurve.Assign(forwardPricePriceFactor.Curve);
            interpolationCurve.SetGetValueMethod(string.Empty);

            var riskDataType = priceFactor.TypeDotSubType();
            foreach (var tenor in grid)
            {
                Term term;
                if (Term.TryParse(tenor, out term))
                {
                    // Approximate. "To convert the term to a date, a reference date is computed by looking up in the price factor’s Fixings property 
                    // the Price Date (which is expected to be the last date of a month) corresponding to the calculation date and then subtracting a 
                    // month (using ‘sticky month end’ so the reference date is also the last date of a month). If the Fixings property is left 
                    // unpopulated then the reference date is set to the calculation date. Coordinates that are terms are converted to numbers by 
                    // adding the term to the reference date (using ‘sticky month end’) and dividing the number of days forward this has gone by 365. 
                    // The year fractions are then added to the reference date."
                    var interpolationDate = priceFactor.GetParent().BaseDate + term.ToDays();

                    riskData.Add(riskDataType, priceFactor.GetID(), tenor, interpolationCurve[interpolationDate]);
                }
                else
                {
                    errors.Add(ErrorLevel.Error, "Invalid Tenor_Grid coordinate '" + tenor + "' ignored; coordinates must be terms.");
                }
            }
        }

        #endregion
    }

    /// <summary>
    /// Resamples ForwardPriceVol price factors onto a DeliveryTerm / ExpiryTerm / Moneyness 3D grid.
    /// </summary>
    public class ForwardPriceVolTransformer : IRiskDataTransformer
    {
        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public ForwardPriceVolTransformer()
        {
            this.Time_To_Delivery_Grid = "1m";
            this.Time_To_Expiry_Grid = "1m";
            this.Moneyness_Grid = "1";
        }

        /// <summary>
        /// Gets or sets delivery terms to be used for generating risk data.
        /// </summary>
        public string Time_To_Delivery_Grid { get; set; }

        /// <summary>
        /// Gets or sets expiry terms to be used for generating risk data.
        /// </summary>
        public string Time_To_Expiry_Grid { get; set; }

        /// <summary>
        /// Gets or sets moneyness grid to be used for generating risk data.
        /// </summary>
        public string Moneyness_Grid { get; set; }

        #region IRiskDataTransformer

        /// <inheritdoc />
        public Type GetPriceFactorType()
        {
            return typeof(IForwardPriceVol);
        }

        /// <inheritdoc />
        public void Transform(IPriceFactor priceFactor, RiskData riskData, ErrorList errors)
        {
            PointAliases pointAliases = priceFactor.GetPointAliases();

            var timeToExpiryPoints = RiskDataUtils.ParseGridString("Time_To_Expiry_Grid", Time_To_Expiry_Grid, 1, pointAliases, errors);

            var moneynessStrings = new List<string>();
            var moneynesses = new List<double>();
            foreach (string moneynessString in RiskDataUtils.SplitGridString(Moneyness_Grid))
            {
                double moneyness;
                if (double.TryParse(moneynessString, NumberStyles.Float, CultureInfo.InvariantCulture, out moneyness))
                {
                    moneynessStrings.Add(moneynessString);
                    moneynesses.Add(moneyness);
                }
                else
                {
                    errors.Add(ErrorLevel.Warning, "Invalid Moneyness_Grid coordinate '" + moneynessString + "' ignored; coordinates must be numbers.");
                }
            }

            var forwardPriceVol = (IForwardPriceVol)priceFactor;
            string typeSubtype = priceFactor.TypeDotSubType();
            foreach (var delivery in RiskDataUtils.ParseGridString("Time_To_Delivery_Grid", Time_To_Delivery_Grid, 0, pointAliases, errors))
            {
                var deliveryYearFraction = delivery.Item2;
                foreach (var expiry in timeToExpiryPoints)
                {
                    var expiryString = expiry.Item1;
                    var expiryYearFraction = expiry.Item2;

                    if (expiryYearFraction > deliveryYearFraction)
                        continue; // Delivery term cannot be earlier than expiry.

                    for (int k = 0; k < moneynessStrings.Count; ++k)
                    {
                        // Get vol value from the surface.
                        var vol = forwardPriceVol.GetSurface()[deliveryYearFraction][expiryYearFraction][moneynesses[k]];

                        // Add a point to risk data.
                        string pointID = string.Concat(delivery.Item1, ",", expiryString, ",", moneynessStrings[k]);
                        riskData.Add(typeSubtype, forwardPriceVol.GetID(), pointID, vol.Get());
                    }
                }
            }
        }

        #endregion
    }

    /// <summary>
    /// Resamples FXVol price factors onto a rectangular moneyness/expiry grid.
    /// </summary>
    public class FXVolTransformer : IRiskDataTransformer
    {
        /// <summary>
        /// Define the default grid for MD sampling calculated rates.
        /// </summary>
        public const string DefaultMoneynessGrid = "0.8 0.9 0.95 1.0 1.05 1.1 1.2";
        public const string DefaultExpiryGrid = "1m 2m 3m 6m 9m 1y 2y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public FXVolTransformer()
        {
            Moneyness_Grid = DefaultMoneynessGrid;
            Time_To_Expiry_Grid = DefaultExpiryGrid;
        }

        /// <summary>
        /// Defines the moneyness points at which the calculated factors will be sampled for MD.
        /// </summary>
        public string Moneyness_Grid { get; set; }

        /// <summary>
        /// Defines the expiry points at which the calculated factors will be sampled for MD.
        /// </summary>
        public string Time_To_Expiry_Grid { get; set; }
        
        #region IRiskDataTransformer

        /// <inheritdoc />
        public Type GetPriceFactorType()
        {
            return typeof(IFXVol);
        }

        /// <inheritdoc />
        public void Transform(IPriceFactor priceFactor, RiskData riskData, ErrorList errors)
        {
            var unsampledFXVolatility = (IFXVol)priceFactor;

            Surface unsampledSurface = unsampledFXVolatility.GetSurface();

            var timeToExpiryPoints = RiskDataUtils.ParseGridString("Time_To_Expiry_Grid", Time_To_Expiry_Grid, 1, priceFactor.GetPointAliases(), errors);

            var riskDataType = priceFactor.TypeDotSubType();

            var point = new double[2];
            foreach (string moneynessString in RiskDataUtils.SplitGridString(Moneyness_Grid))
            {
                float moneyness;
                if (!float.TryParse(moneynessString, NumberStyles.Float, CultureInfo.InvariantCulture, out moneyness))
                {
                    errors.Add(ErrorLevel.Warning, "Invalid Moneyness_Grid coordinate '" + moneynessString + "' ignored; coordinates must be numbers.");
                    continue;
                }

                point[0] = moneyness;
                foreach (var expiry in timeToExpiryPoints)
                {
                    point[1] = expiry.Item2;
                    double value = unsampledSurface.GetValueVarArgs(point);
                    string pointID = moneynessString + "," + expiry.Item1;
                    riskData.Add(riskDataType, unsampledFXVolatility.GetID(), pointID, value);
                }
            }
        }

        #endregion
    }

    /// <summary>
    /// Resamples InterestRateVol price factors onto a rectangular moneyness/expiry/tenor grid.
    /// </summary>
    public class InterestRateVolTransformer : InterestVolTransformer<IInterestRateVol>
    {
        public const string DefaultMoneynessGrid = "0.5 0.6 0.7 0.8 0.9 1.0 1.1 1.2 1.4 1.6 1.8 2.0";

        public const string DefaultExpiryGrid = "1y 2y 3y 4y 5y 7y 10y 15y 20y";

        public const string DefaultTenorGrid = "3m 6m";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public InterestRateVolTransformer()
        {
            Moneyness_Grid = DefaultMoneynessGrid;
            Time_To_Expiry_Grid = DefaultExpiryGrid;
            Tenor_Grid = DefaultTenorGrid;
        }
    }

    /// <summary>
    /// Resamples InterestYieldVol price factors onto a rectangular moneyness/expiry/tenor grid.
    /// </summary>
    public class InterestYieldVolTransformer : InterestVolTransformer<IInterestYieldVol>
    {
        public const string DefaultMoneynessGrid = "0.5 0.6 0.7 0.8 0.9 1.0 1.1 1.2 1.4 1.6 1.8 2.0";

        public const string DefaultExpiryGrid = "1m 3m 6m 1y 2y 3y 4y 5y 7y 10y 15y";
        
        public const string DefaultTenorGrid = "1y 2y 3y 4y 5y 7y 10y 15y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public InterestYieldVolTransformer()
        {
            Moneyness_Grid = DefaultMoneynessGrid;
            Time_To_Expiry_Grid = DefaultExpiryGrid;
            Tenor_Grid = DefaultTenorGrid;
        }
    }

    /// <summary>
    /// Resamples CDSSpreadVol price factors onto a rectangular moneyness/expiry/tenor grid.
    /// </summary>
    public class CDSSpreadVolTransformer : InterestVolTransformer<CDSSpreadVol>
    {
        /// <summary>
        /// Default sampling grid for moneyness.
        /// </summary>
        public const string DefaultMoneynessGrid = "0.5 1 2";

        /// <summary>
        /// Default sampling grid for tenor terms.
        /// </summary>
        public const string DefaultTenorGrid = "1y 2y 3y 4y 5y 7y 10y";

        /// <summary>
        /// Default sampling grid for expiry terms.
        /// </summary>
        public const string DefaultExpiryGrid = "1m 3m 6m 1y 2y 3y 4y 5y";

        /// <summary>
        /// Parameterless constructor.
        /// </summary>
        public CDSSpreadVolTransformer()
        {
            Moneyness_Grid = DefaultMoneynessGrid;
            Time_To_Expiry_Grid = DefaultExpiryGrid;
            Tenor_Grid = DefaultTenorGrid;
        }
    }

    /// <summary>
    /// Resamples price factors derived from InterestVol onto a rectangular moneyness/expiry/tenor grid.
    /// </summary>
    /// <typeparam name="TPriceFactor">InterestRateVol or InterestYieldVol.</typeparam>
    public abstract class InterestVolTransformer<TPriceFactor> : IRiskDataTransformer
        where TPriceFactor : IInterestVol
    {
        /// <summary>
        /// The moneyness values at which the volatility will be resampled.
        /// </summary>
        public string Moneyness_Grid { get; set; }

        /// <summary>
        /// The time to expiry values at which the volatility will be resampled.
        /// </summary>
        public string Time_To_Expiry_Grid { get; set; }

        /// <summary>
        /// The tenors at which the volatility will be resampled.
        /// </summary>
        public string Tenor_Grid { get; set; }

        #region IRiskDataTransformer

        /// <inheritdoc />
        public Type GetPriceFactorType()
        {
            return typeof(TPriceFactor);
        }

        /// <inheritdoc />
        public void Transform(IPriceFactor priceFactor, RiskData riskData, ErrorList errors)
        {
            var unsampledVolatility = (IInterestVol)priceFactor;

            Surface unsampledSurface = unsampledVolatility.GetSurface();

            var moneynessStrings = RiskDataUtils.SplitGridString(Moneyness_Grid);

            PointAliases pointAliases = priceFactor.GetPointAliases();

            var timeToExpiryPoints = RiskDataUtils.ParseGridString("Time_To_Expiry_Grid", Time_To_Expiry_Grid, 1, pointAliases, errors);

            var tenors = RiskDataUtils.ParseGridString("Tenor_Grid", Tenor_Grid, 2, pointAliases, errors);

            var riskDataType = priceFactor.TypeDotSubType();

            var point = new double[3];
            foreach (string moneynessString in moneynessStrings)
            {
                float moneyness;
                if (!float.TryParse(moneynessString, NumberStyles.Float, CultureInfo.InvariantCulture, out moneyness))
                {
                    errors.Add(ErrorLevel.Warning, "Invalid Moneyness_Grid coordinate '" + moneynessString + "' ignored; coordinates must be numbers.");
                    continue;
                }

                point[0] = moneyness;
                foreach (var expiry in timeToExpiryPoints)
                {
                    point[1] = expiry.Item2;
                    foreach (var tenor in tenors)
                    {
                        point[2] = tenor.Item2;
                        double value = unsampledSurface.GetValueVarArgs(point);
                        string pointID = moneynessString + "," + expiry.Item1 + "," + tenor.Item1;
                        riskData.Add(riskDataType, unsampledVolatility.GetID(), pointID, value);
                    }
                }
            }
        }

        #endregion
    }
}
