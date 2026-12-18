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
                { "01_Motion_Interleaved_ConstantStimuli", InterleavedConstant() },   // motion only (the original pilot)
                { "02_Static_PilotV0", PilotV0StaticOnly() },             // static only
                { "03_MotionStatic_PilotV0", PilotV0() },                                   // static + motion
                { "04_MotionStatic_PilotV0_QuickTest", PilotV0QuickTest() },                // short test of 03
                { "05_Motion_CRT_Replication", CrtReplication() },
                { "06_Motion_QUEST_then_ThresholdMatchedAV", QuestThenMatchedAV() },
                { "07_Motion_AV_SOA_TemporalBinding", SoaFactor() },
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
                    ordering = "balancedTransitions", balanceOn = "direction", breakEvery = 99,   // 396 trials -> 3 breaks
                },
            };
            return cfg;
        }

        /// Pilot v0 (design spec, "Pilot v0: first build"): pan alignment, then the motion task (its practice + main
        /// block) and the static task (its practice + main block) in counterbalanced order: odd participant numbers
        /// do static first, even do motion first. Each practice stays right before its task (counterbalanceUnit).
        /// The motion practice and block keep the trial lists of 01_Motion_Interleaved_ConstantStimuli; only their
        /// response window differs (1.5-2.0 s instead of 1.5-2.5 s). AV trials are congruent (s_A = s_V).
        public static ExperimentConfig PilotV0()
        {
            var interleaved = InterleavedConstant();
            BlockConfig motionPractice = interleaved.blocks[0];
            BlockConfig motion = interleaved.blocks[1];
            motionPractice.name = "Motion practice";
            motion.name = "Motion";
            foreach (var b in new[] { motionPractice, motion })
            {
                b.counterbalanceGroup = "mainTasks";
                b.counterbalanceUnit = "motion";
                b.overrides = Window(1.5f, 2.0f);
            }
            motionPractice.instructions = "Practice: MOTION.\n\nYou will see moving dots, hear a moving sound, or both.\nReport the direction of motion: LEFT trigger = leftward, RIGHT trigger = rightward.\nA tone tells you if you were correct.\n\nPress A or X to start.";
            motion.instructions = "MOTION task.\n\nYou will see moving dots, hear a moving sound, or both. Report the direction of motion.\nNo feedback in this part.\n\nPress A or X to start.";

            var pan = new BlockConfig
            {
                name = "Pan alignment", taskType = "panAlignment", method = "constant", modalities = new[] { "AV" },
                instructions = "You will see a brief light and hear a short sound at the same time.\n\n" +
                               "Was the SOUND to the LEFT or to the RIGHT of the LIGHT?\nLEFT trigger = left of the light, RIGHT trigger = right of the light.\n" +
                               "Keep your eyes on the red cross.\n\nPress A or X to start.",
                panAlignment = new PanAlignmentConfig(),
                trialsPerCondition = 6, ordering = "random", feedback = false, breakEvery = 105,
                overrides = Window(1.0f, 1.5f),
            };
            var staticPractice = new BlockConfig
            {
                name = "Static practice", taskType = "static", method = "constant", cue = "both", report = "event",
                modalities = new[] { "A", "V", "AV" }, isPractice = true, practiceCriterion = 0.8f, maxPracticeRepeats = 3, feedback = true,
                instructions = "Practice: LOCATION.\n\nYou will see a cloud of dots, hear a short sound, or both, in the same place.\n" +
                               "Was it to the LEFT or to the RIGHT of the red cross?\nLEFT trigger = left, RIGHT trigger = right.\nA tone tells you if you were correct.\n\nPress A or X to start.",
                azimuthsDeg = new[] { -12f, -8f, 8f, 12f },
                trialsPerCondition = 2, ordering = "random",
                counterbalanceGroup = "mainTasks", counterbalanceUnit = "static",
                overrides = Window(1.0f, 1.5f),
            };
            var stat = new BlockConfig
            {
                name = "Static", taskType = "static", method = "constant", cue = "both", report = "event",
                modalities = new[] { "A", "V", "AV" },
                instructions = "LOCATION task.\n\nYou will see a cloud of dots, hear a short sound, or both, in the same place.\n" +
                               "Was it to the LEFT or to the RIGHT of the red cross?\nNo feedback in this part.\n\nPress A or X to start.",
                azimuthsDeg = new[] { 0f, -2f, 2f, -5f, 5f, -10f, 10f },
                trialsPerCondition = 15, ordering = "balancedTransitions", balanceOn = "direction", breakEvery = 105,
                counterbalanceGroup = "mainTasks", counterbalanceUnit = "static",
                overrides = Window(1.0f, 1.5f),
            };
            var stim = new StimulusSettings();
            stim.staticStim.cloudSdDeg = 14f;      // 20 dots, not recentred: cloud centre varies ~3.1 deg (SD) around the target
            stim.staticStim.cloudSdYDeg = 2f;      // flat band: vertical spread adds nothing to a left/right judgment
            stim.staticStim.recenterCloud = false;
            return new ExperimentConfig
            {
                name = "Pilot v0: pan alignment, motion and static",
                stimulus = stim,
                description = "Pan alignment, then motion (practice + 02 block) and static (practice + block) in counterbalanced order by participant number. Congruent AV only.",
                session = new SessionSettings { blockOrder = "latinSquareWithinGroups" },
                blocks = new[] { pan, motionPractice, motion, staticPractice, stat },
            };
        }

        /// Troubleshooting version of Pilot v0 (~3 min): every block, modality and screen of 03_MotionStatic_PilotV0 with
        /// very few trials, to check that everything runs. Not for data. The pan-alignment block still has
        /// enough trials (3 lights x 5 pans x 2) for its fit to run.
        public static ExperimentConfig PilotV0QuickTest()
        {
            var cfg = PilotV0();
            cfg.name = "Pilot v0 QUICK TEST (troubleshooting only, not for data)";
            cfg.description = "Same blocks as 03_MotionStatic_PilotV0 with very few trials.";
            var b = cfg.blocks;   // pan, motion practice, motion, static practice, static
            b[0].panAlignment = new PanAlignmentConfig
            {
                lightAzimuthsDeg = new[] { -16f, 0f, 16f },
                panOffsets = new[] { -0.3f, -0.15f, 0f, 0.15f, 0.3f },
            };
            b[0].trialsPerCondition = 2; b[0].breakEvery = 0;
            b[1].trialsPerCondition = 1; b[1].practiceCriterion = 0f;
            b[2].visualCoherences = new CoherenceSet { mode = "list", values = new[] { 0.06f, 0.48f } };
            b[2].auditoryCoherences = new CoherenceSet { mode = "list", values = new[] { 0.06f, 0.48f } };
            b[2].trialsPerCondition = 1; b[2].noiseTrialsPerModality = 1; b[2].breakEvery = 8;
            b[3].trialsPerCondition = 1; b[3].practiceCriterion = 0f;
            b[4].azimuthsDeg = new[] { 0f, -5f, 5f, -10f, 10f };
            b[4].trialsPerCondition = 1; b[4].breakEvery = 8;
            return cfg;
        }

        /// Static task only, for setting the static levels and checking the auditory calibration (~17 min):
        /// an auditory-only pan check (raw pans, "left or right of straight ahead?"), the full pan alignment,
        /// the static practice and the full static block, all as in 03_MotionStatic_PilotV0. No motion blocks.
        public static ExperimentConfig PilotV0StaticOnly()
        {
            var cfg = PilotV0();
            cfg.name = "Pilot v0 STATIC ONLY (testing the static task)";
            cfg.description = "Auditory pan check, pan alignment, static practice and static block from 03_MotionStatic_PilotV0; no motion.";
            cfg.session.blockOrder = "asListed";
            var audio = new BlockConfig
            {
                name = "Sound check", taskType = "audioPan", method = "constant", modalities = new[] { "A" },
                instructions = "You will hear a short sound.\n\nWas the sound to the LEFT or to the RIGHT of straight ahead?\n" +
                               "LEFT trigger = left, RIGHT trigger = right.\nKeep your eyes on the red cross.\n\nPress A or X to start.",
                pans = new[] { 0.3f, 0.35f, 0.4f, 0.45f, 0.5f, 0.55f, 0.6f, 0.65f, 0.7f },
                trialsPerCondition = 8, ordering = "random", feedback = false,
                overrides = Window(1.0f, 1.5f),
            };
            var b = cfg.blocks;   // pan, motion practice, motion, static practice, static
            foreach (var x in new[] { b[3], b[4] }) { x.counterbalanceGroup = ""; x.counterbalanceUnit = ""; }
            cfg.blocks = new[] { audio, b[0], b[3], b[4] };
            return cfg;
        }

        static ParamOverride[] Window(float min, float max) => new[]
        {
            new ParamOverride { key = "timing.responseWindowMinSec", value = min },
            new ParamOverride { key = "timing.responseWindowMaxSec", value = max },
        };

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
