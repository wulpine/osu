// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;

namespace osu.Game.Rulesets.Difficulty.Aggregation
{
    public static class HarmonicSeries
    {
        /// <summary>
        /// Harmonic series (https://en.wikipedia.org/wiki/Harmonic_series_(mathematics)) summation
        /// </summary>
        /// <param name="difficulties">List of difficulties to sum.</param>
        /// <param name="harmonicScale">
        /// Scaling factor applied as HarmonicScale / (1 + index) during weight calculations.
        /// A higher value will increase the influence of the hardest object difficulties during summation.
        /// </param>
        /// <param name="decayExponent">
        /// Exponent that controls the rate of which decay increases as the index increases.
        /// Values closer to 1 decay faster whilst lower values give more weight to lower object difficulties.
        /// </param>
        /// <returns>
        /// difficulty: Summation result.
        /// weightSum: The sum of difficulty weights, calculated during summation.
        /// </returns>
        public static (double difficulty, double weightSum) Aggregate(List<double> difficulties, double harmonicScale = 1.0, double decayExponent = 0.9)
        {
            if (difficulties.Count == 0)
                return (0, 0);

            double difficulty = 0;
            int index = 0;
            double objectWeightSum = 0;

            foreach (double obj in difficulties.OrderDescending().Where(v => v > 0))
            {
                // Use a harmonic sum that considers each object of the map according to a predefined weight.
                double weight = harmonicWeight(index, harmonicScale, decayExponent);

                objectWeightSum += weight;

                difficulty += obj * weight;
                index += 1;
            }

            return (difficulty, objectWeightSum);
        }

        /// <summary>
        /// Continuous harmonic series (https://en.wikipedia.org/wiki/Harmonic_series_(mathematics)) summation
        /// </summary>
        /// <param name="strains">List of strains to sum.</param>
        /// <param name="harmonicScale">
        /// Scaling factor applied as HarmonicScale / (1 + index) during weight calculations.
        /// A higher value will increase the influence of the hardest object difficulties during summation.
        /// </param>
        /// <param name="decayExponent">
        /// Exponent that controls the rate of which decay increases as the index increases.
        /// Values closer to 1 decay faster whilst lower values give more weight to lower object difficulties.
        /// </param>
        /// <param name="maxSectionLength">Maximum possible strain section length.</param>
        /// <returns>
        /// difficulty: Summation result.
        /// weightSum: The sum of difficulty weights, calculated during summation.
        /// </returns>
        public static (double difficulty, double weightSum) AggregateStrains(IEnumerable<VariableLengthStrainSkill.StrainPeak> strains, double harmonicScale = 1.0, double decayExponent = 0.9,
                                                                             double maxSectionLength = 400)
        {
            double difficulty = 0;
            double time = 0;
            double objectWeightSum = 0;

            // Difficulty is a continuous weighted sum of the sorted strains
            foreach (VariableLengthStrainSkill.StrainPeak strain in strains.Where(p => p.Value > 0).OrderByDescending(p => p.Value))
            {
                double startTime = time;
                double endTime = time + strain.SectionLength / maxSectionLength;

                double stepSize = (endTime - startTime) / 3;

                /* Weighting function can be thought of as:
                        b
                        ∫ harmonicWeight(x, h, d) dx
                        a
                    where a = startTime and b = endTime

                    The harmonic weight formula makes the integral computationally expensive to calculate,
                    thus Simpson's 3/8 rule (https://en.wikipedia.org/wiki/Simpson's_rule#Simpson's_3/8_rule) is used
                    to approximate the value.
                    With default function parameters, the approximation is at least 99.9% close to the actual integral value.
                */
                double weight = 0.375 * stepSize * (harmonicWeight(startTime, harmonicScale, decayExponent)
                                                    + 3 * harmonicWeight(startTime + stepSize, harmonicScale, decayExponent)
                                                    + 3 * harmonicWeight(endTime - stepSize, harmonicScale, decayExponent)
                                                    + harmonicWeight(endTime, harmonicScale, decayExponent));

                objectWeightSum += weight;

                difficulty += strain.Value * weight;
                time = endTime;
            }

            return (difficulty, objectWeightSum);
        }

        private static double harmonicWeight(double index, double harmonicScale, double decayExponent) => (1 + (harmonicScale / (1 + index))) / (DiffUtils.Pow(index, decayExponent) + 1 + (harmonicScale / (1 + index)));
    }
}
