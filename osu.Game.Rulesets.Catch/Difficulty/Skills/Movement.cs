// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Catch.Difficulty.Evaluators;
using osu.Game.Rulesets.Difficulty.Aggregation;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Catch.Difficulty.Skills
{
    public class Movement : VariableLengthStrainSkill
    {
        private const int max_section_length = 750;

        public Movement(Mod[] mods)
            : base(mods, maxSectionLength: max_section_length, useGeometricSumOptimisations: false)
        {
        }

        private double currentStrain;

        private double strainDecay(double ms) => DiffUtils.Pow(0.05, ms / 1000);

        protected override double CalculateInitialStrain(double time, DifficultyHitObject current) =>
            currentStrain * strainDecay(time - current.Previous()!.StartTime);

        protected override double StrainValueAt(DifficultyHitObject current)
        {
            currentStrain *= strainDecay(current.DeltaTime);
            currentStrain += reducedDifficultyOf(current);

            return currentStrain;
        }

        private double reducedDifficultyOf(DifficultyHitObject current)
        {
            // Difficulty reduction based on time: the earlier strain is, the easier it is to catch
            const double reduced_difficulty_time = 3000.0; // the first 30 seconds are affected
            const double reduced_difficulty_base_line = 0.5;
            const double reduced_difficulty_power = 0.5;

            double difficultyValue = MovementEvaluator.EvaluateDifficultyOf(current);

            double scale = DiffUtils.Pow(Math.Min(1.0, current.StartTime / reduced_difficulty_time), reduced_difficulty_power);
            difficultyValue *= double.Lerp(reduced_difficulty_base_line, 1.0, scale);

            return difficultyValue;
        }

        public override double DifficultyValue()
        {
            if (ObjectDifficulties.Count == 0)
                return 0;

            (double difficulty, _) = HarmonicSeries.AggregateStrains(GetCurrentStrainPeaks(), harmonicScale: 15, decayExponent: 0.7, max_section_length);

            return difficulty;
        }
    }
}
