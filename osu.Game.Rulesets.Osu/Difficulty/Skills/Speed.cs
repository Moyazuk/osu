// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Difficulty.Aggregation;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Evaluators.Speed;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    /// <summary>
    /// Represents the skill required to press keys with regards to keeping up with the speed at which objects need to be hit.
    /// </summary>
    public class Speed : Skill
    {
        private readonly List<double> sliderStrains = new List<double>();
        private readonly List<double> accuracyStrains = new List<double>();

        private double currentStrain;
        private double harmonicWeightSum;

        public Speed(Mod[] mods)
            : base(mods)
        {
        }

        private double strainDecay(double ms) => DiffUtils.Pow(0.3, ms / 1000);

        protected override double ProcessInternal(DifficultyHitObject current)
        {
            const double skill_multiplier = 66.2;

            if (Mods.Any(m => m is OsuModRelax))
                return 0;

            double decay = strainDecay(((OsuDifficultyHitObject)current).AdjustedDeltaTime);

            currentStrain *= decay;
            currentStrain += calculateAdjustedDifficulty(current) * (1 - decay) * skill_multiplier;

            double currentRhythm = RhythmEvaluator.EvaluateDifficultyOf(current);

            double totalStrain = currentStrain * currentRhythm;


            if (current.BaseObject is HitCircle)
            {
                accuracyStrains.Add(((OsuDifficultyHitObject)current).Alternatingness * ((OsuDifficultyHitObject)current).Rhythmness);
            } else {
                bool usingClassicSliderAccuracy = Mods.OfType<OsuModClassic>().Any(m => m.NoSliderHeadAccuracy.Value);
                bool usingScoreV2 = Mods.Any(m => m is ModScoreV2);
                if (current.BaseObject is Slider && (!usingClassicSliderAccuracy || usingScoreV2)) {
                    accuracyStrains.Add(((OsuDifficultyHitObject)current).Alternatingness * ((OsuDifficultyHitObject)current).Rhythmness);
                }
            }

            if (current.BaseObject is Slider)
                sliderStrains.Add(totalStrain);

            return totalStrain;
        }

        private double calculateAdjustedDifficulty(DifficultyHitObject current)
        {
            double difficulty = SpeedEvaluator.EvaluateDifficultyOf(current);

            if (Mods.Any(m => m is OsuModAutopilot))
                difficulty *= 0.5;

            return difficulty;
        }

        public override double DifficultyValue()
        {
            if (ObjectDifficulties.Count == 0)
                return 0;

            (double difficulty, harmonicWeightSum) = HarmonicSeries.Aggregate(ObjectDifficulties, harmonicScale: 20);

            return difficulty;
        }

        public double RelevantObjectCount()
        {
            if (ObjectDifficulties.Count == 0)
                return 0;

            double maxStrain = ObjectDifficulties.Max();

            if (maxStrain == 0)
                return 0;

            return ObjectDifficulties.Sum(strain => DiffUtils.Logistic(strain / maxStrain, 0.5, 12.0));
        }

        public virtual double CountTopWeightedObjectDifficulties(double difficultyValue)
        {
            if (ObjectDifficulties.Count == 0)
                return 0.0;

            if (harmonicWeightSum == 0)
                return 0.0;

            double consistentTopObject = difficultyValue / harmonicWeightSum; // What would the top difficulty be if all object difficulties were identical

            if (consistentTopObject == 0)
                return 0;

            return ObjectDifficulties.Sum(d => DiffUtils.Logistic(d / consistentTopObject, 0.88, 10, 1.1));
        }

        public double CountTopWeightedSliders(double difficultyValue)
        {
            if (sliderStrains.Count == 0)
                return 0;

            if (harmonicWeightSum == 0)
                return 0.0;

            double consistentTopObject = difficultyValue / harmonicWeightSum; // What would the top note be if all note values were identical

            if (consistentTopObject == 0)
                return 0;

            // Use a weighted sum of all notes. Constants are arbitrary and give nice values
            return sliderStrains.Sum(s => DiffUtils.Logistic(s / consistentTopObject, 0.88, 10, 1.1));
        }

        public List<double> CountRhythmfulNotes() 
        {
            List<double> RhythmCounts = new List<double>();

            for (int i = 0; i < 3; i++) {
                RhythmCounts.Add(0.0);
            }

            foreach(double rhythmness in accuracyStrains)
            {
                // TODO: HARDCODED VALUES NOT ATTACHED TO THE CONSTANTS IN ODHO
                if (rhythmness > 1.0)
                {
                    // 0.02 buffer because often notes get 1.01 rhythmness from the bpm not lining up into milliseconds which pushes alternated notes into instead being counted as a third of a rhythm note
                    if (rhythmness <= 1.12)
                    {
                        double notesPerNote = ((rhythmness * rhythmness) - 1) / ((1.12 * 1.12) - 1);
                        RhythmCounts[0] = RhythmCounts[0] + notesPerNote;
                    } else if (rhythmness <= 1.32) {
                        double notesPerNote = ((rhythmness * rhythmness) - 1) / ((1.32 * 1.32) - 1);
                        RhythmCounts[1] = RhythmCounts[1] + notesPerNote;
                    } else {
                        double notesPerNote = ((rhythmness * rhythmness) - 1) / ((1.43 * 1.43) - 1);
                        RhythmCounts[2] = RhythmCounts[2] + notesPerNote;
                    }
                }
            }
            //calculating the average just because its nice to look at in osutools
            double rhythmlessNotes = accuracyStrains.Count - RhythmCounts[0] - RhythmCounts[1] - RhythmCounts[2];
            double rhythmAverage = rhythmlessNotes + (RhythmCounts[0] * (1.12 * 1.12));
            rhythmAverage += (RhythmCounts[1] * (1.32 * 1.32)) + (RhythmCounts[2] * (1.43 * 1.43));
            rhythmAverage = (rhythmAverage / accuracyStrains.Count);
            RhythmCounts.Add(rhythmAverage);
            return RhythmCounts;
        }
    }
}
