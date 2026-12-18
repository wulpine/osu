// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Catch.Beatmaps;
using osu.Game.Rulesets.Catch.Difficulty.Preprocessing;
using osu.Game.Rulesets.Catch.Difficulty.Skills;
using osu.Game.Rulesets.Catch.Mods;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Catch.UI;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Catch.Difficulty
{
    public class CatchDifficultyCalculator : DifficultyCalculator
    {
        private const double difficulty_multiplier = 5.94;

        public override int Version => 20260706;

        public CatchDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
            : base(ruleset, beatmap)
        {
        }

        protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
        {
            if (beatmap.HitObjects.Count == 0)
                return new CatchDifficultyAttributes { Mods = mods };

            var movement = skills.OfType<Movement>().Single();
            double starRating = Math.Sqrt(skills.OfType<Movement>().Single().DifficultyValue()) * difficulty_multiplier;

            double clockRate = ModUtils.CalculateRateWithMods(mods);

            // this is the same as osu!, so there's potential to share the implementation... maybe
            double preempt = IBeatmapDifficultyInfo.DifficultyRange(beatmap.Difficulty.ApproachRate, 1800, 1200, 450) / clockRate;

            double approachRate = preempt > 1200 ? -(preempt - 1800) / 120 : -(preempt - 1200) / 150 + 5;

            double approachRateFactor = 1;
            if (approachRate >= 9)
                approachRateFactor += Math.Pow((approachRate - 9) / 2, 2.1) * 0.26; // 26% for AR11
            if (approachRate < 8 && approachRate >= 5)
                approachRateFactor += 0.025 * (7 - approachRate); // 5% for AR5
            if (approachRate < 5) // Pace of time->AR function is slower below AR5
                approachRateFactor += 0.025 * (2 + 1.25 * (5 - approachRate)); // 20.875% for AR0

            if (!mods.Any(m => m is ModFlashlight))
                starRating *= Math.Pow(approachRateFactor, 1 / 2.1);

            // HD bonus: hidden gives almost nothing on max approach rate, and more the lower it is.
            double hiddenFactor = 1.01;

            if (mods.Any(m => m is ModHidden))
            {
                if (approachRate < 11 && approachRate >= 8)
                    hiddenFactor += 0.25 * Math.Pow(((11 - approachRate) / 3), 1.6); // 26% for AR8
                if (approachRate < 8 && approachRate >= 5)
                    hiddenFactor += 0.25 * (1.0 + 1.65 * (8 - approachRate) / 3); // tangent line to the function above at AR8
                if (approachRate < 5) // Pace of time->AR function is slower below AR5
                    hiddenFactor += 0.25 * (1 + 1.65 * (3 + 1.25 * (5 - approachRate)) / 3); // around 153% for AR0

                if (!mods.Any(m => m is ModFlashlight))
                    starRating *= Math.Pow(hiddenFactor, 1 / 2.1);
            }

            // Flashlight bonuses.
            if (mods.Any(m => m is ModFlashlight))
            {
                starRating *= Math.Pow(1.07, 1 / 2.1); // Base Flashlight bonus: it is always harder to play with Flashlight than without it.

                // Flashlight approach rate bonus: the higher approach rate is, the harder flashlight is.
                double flashlightApproachRateFactor = 1;

                if (approachRate >= 0)
                    flashlightApproachRateFactor += 0.6 * Math.Pow(approachRate / 11, 3); // 0% for AR0, 60% for AR11

                // Make sure that FL doesn't give less pp than NM
                flashlightApproachRateFactor = Math.Max(approachRateFactor, flashlightApproachRateFactor);

                if (mods.Any(m => m is ModHidden))
                {
                    // HDFL bonus: when AR is low, the main difficulty is HD, so we take hiddenFactor.
                    // When AR is high, the main difficulty is FL, so we take flashlightApproachRateFactor.
                    starRating *= Math.Pow(Math.Max(flashlightApproachRateFactor, approachRateFactor * hiddenFactor), 1 / 2.1);
                    starRating *= Math.Pow(1.05, 1 / 2.1); // Base Hidden Flashlight bonus.
                }
                else
                    starRating *= Math.Pow(flashlightApproachRateFactor, 1 / 2.1);

                // Flashlight length bonus: the higher the cumulative distance is, the more player has to memorise.
                float cumulativeDistance = movement.CumulativeDistance;
                starRating *= Math.Pow(1 + 2 * (DiffUtils.Pow(1 + cumulativeDistance / 100000, 0.2) - 1), 1 / 2.1);
            }

            CatchDifficultyAttributes attributes = new CatchDifficultyAttributes
            {
                StarRating = starRating,
                Mods = mods,
                MaxCombo = beatmap.GetMaxCombo(),
                CumulativeDistance = movement.CumulativeDistance,
            };

            return attributes;
        }

        protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
        {
            CatchHitObject? lastObject = null;

            List<DifficultyHitObject> objects = new List<DifficultyHitObject>(beatmap.HitObjects.Count);
            List<Flow> flows = new List<Flow>();

            double clockRate = ModUtils.CalculateRateWithMods(mods);

            float halfCatcherWidth = Catcher.CalculateCatchWidth(beatmap.Difficulty) * 0.5f;

            // For circle sizes above 6, reduce the catcher width further to simulate imperfect gameplay.
            halfCatcherWidth *= 1 - (Math.Max(0, beatmap.Difficulty.CircleSize - 6.0f) * 0.0625f);

            // In 2B beatmaps, it is possible that a normal Fruit is placed in the middle of a JuiceStream.
            foreach (var hitObject in CatchBeatmap.GetPalpableObjects(beatmap.HitObjects))
            {
                // We want to only consider fruits that contribute to the combo.
                if (hitObject is Banana || hitObject is TinyDroplet)
                    continue;

                if (lastObject != null)
                    objects.Add(new CatchDifficultyHitObject(hitObject, lastObject, clockRate, halfCatcherWidth, objects, objects.Count, flows));

                lastObject = hitObject;
            }

            return objects;
        }

        protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
        {
            return new Skill[]
            {
                new Movement(mods, beatmap.Difficulty.CircleSize),
            };
        }

        protected override Mod[] DifficultyAdjustmentMods => new Mod[]
        {
            new CatchModDoubleTime(),
            new CatchModHalfTime(),
            new CatchModHardRock(),
            new CatchModEasy(),
        };
    }
}
