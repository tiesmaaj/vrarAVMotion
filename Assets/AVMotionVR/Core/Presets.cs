// Presets.cs
// Example experiment files written to the config folder on first run. Copy one, rename it, and
// edit the copy for a new experiment. No UnityEngine dependency.

using System.Collections.Generic;

namespace AVMotion
{
    public static class Presets
    {
        public static Dictionary<string, ExperimentConfig> All()
        {
            return new Dictionary<string, ExperimentConfig>
            {
                { "01_CRT_Replication", CrtReplication() },
                { "02_Interleaved_ConstantStimuli", InterleavedConstant() },
                { "03_QUEST_then_ThresholdMatchedAV", QuestThenMatchedAV() },
                { "04_AV_SOA_TemporalBinding", SoaFactor() },
            };
        }

        static BlockConfig Staircase(string modality, string type)
        {
            bool aud = modality == "A";
            return new BlockConfig
            {
                name = (aud ? "Auditory" : "Visual") + " staircase",
                instructions = aud
                    ? "In this block you will only HEAR a moving sound.\n\nReport its direction: LEFT trigger = leftward, RIGHT trigger = rightward.\nA tone tells you if you were correct.\n\nPress A or X to start."
                    : "In this block you will only SEE moving dots.\n\nReport their direction: LEFT trigger = leftward, RIGHT trigger = rightward.\nA tone tells you if you were correct.\n\nPress A or X to start.",
                modalities = new[] { modality },
                method = "staircase",
                feedback = true,
                breakEvery = 100,
                counterbalanceGroup = "staircases",
                staircase = new StaircaseConfig { type = type },
            };
        }

        static BlockConfig CuedAV(string cue, string group, CoherenceSet vis, CoherenceSet aud, int perDir, int incongPerDir, int noise)
        {
            string what = cue == "auditory" ? "what you HEAR (the sound)" : cue == "visual" ? "what you SEE (the dots)" : "what you SEE AND HEAR";
            return new BlockConfig
            {
                name = "AV cued " + cue,
                instructions = $"You will see moving dots AND hear a moving sound.\n\nPay attention to {what} and report its direction.\nNo feedback in this block.\n\nPress A or X to start.",
                cue = cue,
                modalities = new[] { "AV" },
                method = "constant",
                visualCoherences = vis,
                auditoryCoherences = aud,
                avPairing = "matched",
                trialsPerCondition = perDir,
                incongruentPerCondition = incongPerDir,
                noiseTrialsPerModality = noise,
                counterbalanceGroup = group,
            };
        }

        /// Mirrors the CRT study: weighted staircases (random order), then auditory- and visual-cued AV
        /// blocks (random order), then the both-cued block. 40 congruent + 8 incongruent trials per
        /// coherence (40/20/10/5%) + 20 noise trials = 212 trials per AV block.
        public static ExperimentConfig CrtReplication()
        {
            var coh = new CoherenceSet { mode = "list", values = new[] { 0.4f, 0.2f, 0.1f, 0.05f } };
            var cfg = new ExperimentConfig
            {
                name = "CRT replication",
                description = "Paper design (Tiesman et al., 2026) on the Quest Pro, circular aperture.",
                session = new SessionSettings { blockOrder = "randomWithinGroups" },
            };
            cfg.blocks = new[]
            {
                Staircase("A", "weighted"),
                Staircase("V", "weighted"),
                CuedAV("auditory", "cuedAV", coh, coh, 20, 4, 20),
                CuedAV("visual", "cuedAV", coh, coh, 20, 4, 20),
                CuedAV("both", "", coh, coh, 20, 4, 20),
            };
            return cfg;
        }

        /// Practice, then A, V and AV trials interleaved in one constant-stimulus block, ordered so
        /// previous-trial direction transitions are balanced (for serial-dependence analyses).
        public static ExperimentConfig InterleavedConstant()
        {
            var levels = new CoherenceSet { mode = "log", nLevels = 5, min = 0.03f, max = 0.48f };
            var cfg = new ExperimentConfig { name = "Interleaved constant stimuli" };
            cfg.blocks = new[]
            {
                new BlockConfig
                {
                    name = "Practice", isPractice = true, practiceCriterion = 0.8f, maxPracticeRepeats = 3, feedback = true,
                    instructions = "Practice.\n\nYou will see dots, hear a sound, or both. Report the direction of motion.\n\nPress A or X to start.",
                    modalities = new[] { "A", "V", "AV" }, cue = "both", method = "constant",
                    visualCoherences = new CoherenceSet { values = new[] { 0.5f, 0.8f } },
                    auditoryCoherences = new CoherenceSet { values = new[] { 0.5f, 0.8f } },
                    trialsPerCondition = 2,
                },
                new BlockConfig
                {
                    name = "Main interleaved", cue = "both", method = "constant",
                    instructions = "Main block.\n\nYou will see dots, hear a sound, or both. Report the direction of motion.\n\nPress A or X to start.",
                    modalities = new[] { "A", "V", "AV" },
                    visualCoherences = levels, auditoryCoherences = levels, avPairing = "matched",
                    trialsPerCondition = 12, incongruentPerCondition = 0, noiseTrialsPerModality = 12,
                    ordering = "balancedTransitions", balanceOn = "direction", breakEvery = 90,
                },
            };
            return cfg;
        }

        /// Interleaved QUEST staircases for A and V, then a constant-stimulus block in which A, V and AV
        /// are interleaved at multiples of each participant's own unisensory thresholds (so the two cues
        /// have comparable reliability, the regime where reliability-weighted integration predicts the
        /// largest AV benefit). Unisensory trials in the same block give the MLE prediction.
        public static ExperimentConfig QuestThenMatchedAV()
        {
            var cfg = new ExperimentConfig { name = "QUEST then threshold-matched AV" };
            cfg.blocks = new[]
            {
                new BlockConfig
                {
                    name = "QUEST A+V", method = "staircase", feedback = true, modalities = new[] { "A", "V" },
                    instructions = "You will see dots OR hear a sound. Report the direction of motion.\nA tone tells you if you were correct.\n\nPress A or X to start.",
                    staircase = new StaircaseConfig { type = "quest", questTrials = 60, questPriorThreshold = 0.15f, questTargetPCorrect = 0.75f },
                },
                new BlockConfig
                {
                    name = "Threshold-matched A/V/AV", method = "constant", cue = "both", modalities = new[] { "A", "V", "AV" },
                    instructions = "You will see dots, hear a sound, or both. Report the direction of motion.\nNo feedback.\n\nPress A or X to start.",
                    visualCoherences = new CoherenceSet { mode = "thresholdScaled", thresholdKey = "V", multipliers = new[] { 0.5f, 1f, 1.5f, 2f } },
                    auditoryCoherences = new CoherenceSet { mode = "thresholdScaled", thresholdKey = "A", multipliers = new[] { 0.5f, 1f, 1.5f, 2f } },
                    avPairing = "matched", trialsPerCondition = 12, noiseTrialsPerModality = 12,
                    ordering = "maxRun", maxRunLength = 4, breakEvery = 100,
                },
            };
            return cfg;
        }

        /// Example of a within-block factor: auditory onset asynchrony crossed with coherence.
        public static ExperimentConfig SoaFactor()
        {
            var coh = new CoherenceSet { values = new[] { 0.1f, 0.3f } };
            var cfg = new ExperimentConfig { name = "AV SOA / temporal binding" };
            cfg.blocks = new[]
            {
                new BlockConfig
                {
                    name = "AV with SOA factor", method = "constant", cue = "both", modalities = new[] { "AV" },
                    instructions = "You will see dots and hear a sound. Report the direction of motion.\n\nPress A or X to start.",
                    visualCoherences = coh, auditoryCoherences = coh, avPairing = "matched",
                    trialsPerCondition = 8, incongruentPerCondition = 2,
                    factors = new[] { new Factor { key = "av.soaMs", values = new[] { -300f, -150f, 0f, 150f, 300f } } },
                    ordering = "random", breakEvery = 80,
                },
            };
            return cfg;
        }
    }
}
