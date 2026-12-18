// ConfigValidator.cs
// Checks an ExperimentConfig before the session starts. Errors stop the session (shown on the
// headset); warnings are shown and logged but allow it to run. No UnityEngine dependency.

using System;
using System.Collections.Generic;
using System.Linq;

namespace AVMotion
{
    public static class ConfigValidator
    {
        static readonly string[] Shapes = { "circle", "square" };
        static readonly string[] Algorithms = { "limitedlifetime", "shadlen3" };
        static readonly string[] NoiseTypes = { "randomdirection", "randomwalk", "randomposition" };
        static readonly string[] Selections = { "fixed", "redraw" };
        static readonly string[] PanLaws = { "equalpower", "linear" };
        static readonly string[] Cues = { "none", "auditory", "visual", "both" };
        static readonly string[] Methods = { "constant", "staircase" };
        static readonly string[] Orderings = { "random", "maxrun", "balancedtransitions" };
        static readonly string[] BalanceOn = { "direction", "modality", "condition" };
        static readonly string[] StairTypes = { "weighted", "ndown1up", "quest" };
        static readonly string[] Pairings = { "matched", "crossed" };
        static readonly string[] BlockOrders = { "aslisted", "randomwithingroups", "latinsquarewithingroups" };
        static readonly string[] Mappings = { "fixed", "swapped", "byparticipantparity" };
        static readonly string[] TaskTypes = { "motion", "static", "panalignment", "audiopan" };
        static readonly string[] Reports = { "", "a", "v", "event" };
        static readonly string[] ResponseModes = { "singleinterval", "twoifc" };
        static readonly string[] PanSources = { "participant", "linear" };

        public static void Validate(ExperimentConfig c, List<string> errors, List<string> warnings)
        {
            if (c == null) { errors.Add("Config is empty or could not be parsed."); return; }
            if (c.blocks == null || c.blocks.Length == 0) errors.Add("No blocks defined.");

            OneOf("session.blockOrder", c.session.blockOrder, BlockOrders, errors);
            OneOf("response.mapping", c.response.mapping, Mappings, errors);
            if (c.response.optionDirectionsDeg == null || c.response.optionDirectionsDeg.Length != 2)
                errors.Add("response.optionDirectionsDeg must have exactly 2 values (left trigger, right trigger).");
            if (c.response.collectConfidence && c.response.confidenceLevels < 2)
                errors.Add("response.confidenceLevels must be >= 2.");

            CheckStimulus("stimulus", c.stimulus, errors, warnings);

            var savedThresholds = new HashSet<string>();
            bool panAlignmentSeen = false;
            for (int i = 0; i < (c.blocks?.Length ?? 0); i++)
            {
                var b = c.blocks[i];
                string p = $"blocks[{i}] '{b.name}'";
                OneOf(p + ".taskType", string.IsNullOrEmpty(b.taskType) ? "motion" : b.taskType, TaskTypes, errors);
                OneOf(p + ".report", (b.report ?? "").Trim(), Reports, errors);
                string task = TrialGeneration.TaskType(b);
                if (task != "motion")
                {
                    CheckNonMotionBlock(c, b, p, task, ref panAlignmentSeen, errors, warnings);
                    continue;
                }
                OneOf(p + ".cue", b.cue, Cues, errors);
                OneOf(p + ".method", b.method, Methods, errors);
                OneOf(p + ".ordering", b.ordering, Orderings, errors);
                OneOf(p + ".balanceOn", b.balanceOn, BalanceOn, errors);
                OneOf(p + ".avPairing", b.avPairing, Pairings, errors);
                if (b.modalities == null || b.modalities.Length == 0) { errors.Add(p + ": no modalities."); continue; }
                foreach (var m in b.modalities)
                    if (!new[] { "A", "V", "AV" }.Contains((m ?? "").ToUpperInvariant())) errors.Add($"{p}: unknown modality '{m}' (use A, V, AV).");

                float[] dirs = b.directionsDeg ?? new float[0];
                if (dirs.Length == 0) errors.Add(p + ": directionsDeg is empty.");
                bool hasAud = b.modalities.Any(m => m.ToUpperInvariant() != "V");
                bool hasAV = b.modalities.Any(m => m.ToUpperInvariant() == "AV");
                if (hasAud && dirs.Any(d => TrialGeneration.AudDirFromDeg(d) == 0))
                    errors.Add($"{p}: auditory motion is left/right only on the headset speakers; directions with no horizontal component (e.g. 90/270) cannot be used with A or AV.");
                if (hasAud && dirs.Any(d => { double s = Math.Abs(Math.Sin(d * Math.PI / 180)); return s > 1e-3 && TrialGeneration.AudDirFromDeg(d) != 0; }))
                    warnings.Add($"{p}: oblique directions with A/AV: the sound only carries the left/right component.");
                if (hasAV && Is(b.method, "constant") && b.incongruentPerCondition > 0 && Is(b.cue ?? "none", "none"))
                    warnings.Add($"{p}: incongruent AV trials with cue 'none' have no correct answer (logged as correct = -1).");

                // Response options must separate the directions used.
                var opts = c.response.optionDirectionsDeg ?? new float[0];
                if (opts.Length == 2)
                    foreach (float d in dirs)
                    {
                        var t = new TrialSpec { modality = "V", visDirectionDeg = d };
                        if (TrialGeneration.TargetOption(t, "visual", opts) < 0)
                            errors.Add($"{p}: direction {d} deg is equidistant from both response options {opts[0]}/{opts[1]} deg.");
                    }

                if (string.Equals(b.method, "constant", StringComparison.OrdinalIgnoreCase))
                {
                    if (b.trialsPerCondition < 0 || b.incongruentPerCondition < 0 || b.noiseTrialsPerModality < 0)
                        errors.Add(p + ": trial counts must be >= 0.");
                    CheckCoh(p + ".visualCoherences", b.visualCoherences, savedThresholds, errors, b.modalities.Any(m => m.ToUpperInvariant() != "A"));
                    CheckCoh(p + ".auditoryCoherences", b.auditoryCoherences, savedThresholds, errors, hasAud);
                    if (hasAV && (b.avPairing ?? "matched").ToLowerInvariant() == "matched")
                    {
                        int nv = CountLevels(b.visualCoherences), na = CountLevels(b.auditoryCoherences);
                        if (nv >= 0 && na >= 0 && nv != na) errors.Add($"{p}: avPairing 'matched' needs equal numbers of visual ({nv}) and auditory ({na}) levels.");
                    }
                    if (Is(b.ordering, "maxRun") && b.maxRunLength < 1) errors.Add(p + ": maxRunLength must be >= 1.");
                }
                else
                {
                    var s = b.staircase;
                    OneOf(p + ".staircase.type", s.type, StairTypes, errors);
                    if (s.minCoherence <= 0 || s.maxCoherence > 1 || s.minCoherence >= s.maxCoherence)
                        errors.Add(p + ": staircase needs 0 < minCoherence < maxCoherence <= 1.");
                    if (!Is(s.type, "quest") && s.stepFactor <= 1) errors.Add(p + ": staircase.stepFactor must be > 1.");
                    if (Is(s.type, "quest") && s.questTargetPCorrect <= s.questGamma) errors.Add(p + ": questTargetPCorrect must exceed questGamma.");
                    if (s.saveThreshold)
                        foreach (var m in b.modalities) savedThresholds.Add((s.thresholdKeyPrefix ?? "") + m.ToUpperInvariant());
                }

                if (b.isPractice && b.practiceCriterion > 0 && b.maxPracticeRepeats < 1)
                    errors.Add(p + ": maxPracticeRepeats must be >= 1.");

                // Overrides and factors must address real numeric fields.
                var probe = c.stimulus.Clone();
                foreach (var o in b.overrides ?? new ParamOverride[0])
                    if (!TrialGeneration.TryApply(probe, o.key, o.value, o.text, out string e)) errors.Add($"{p} override: {e}");
                foreach (var f in b.factors ?? new Factor[0])
                {
                    if (f.values == null || f.values.Length == 0) errors.Add($"{p} factor '{f.key}': no values.");
                    else if (!TrialGeneration.TryApply(probe.Clone(), f.key, f.values[0], null, out string e)) errors.Add($"{p} factor: {e}");
                }
                var bs = TrialGeneration.ForBlock(c.stimulus, b, null);
                CheckStimulus(p, bs, errors, warnings);
            }
        }

        /// Static and pan-alignment blocks (Pilot v0).
        static void CheckNonMotionBlock(ExperimentConfig c, BlockConfig b, string p, string task, ref bool panAlignmentSeen,
                                        List<string> errors, List<string> warnings)
        {
            if (!Is(b.method, "constant")) errors.Add($"{p}: taskType '{task}' needs method 'constant'.");
            OneOf(p + ".ordering", b.ordering, Orderings, errors);
            OneOf(p + ".balanceOn", b.balanceOn, BalanceOn, errors);
            if (b.trialsPerCondition < 1) errors.Add(p + ": trialsPerCondition must be >= 1.");
            if (b.isPractice && b.practiceCriterion > 0 && b.maxPracticeRepeats < 1) errors.Add(p + ": maxPracticeRepeats must be >= 1.");
            var probe = c.stimulus.Clone();
            foreach (var o in b.overrides ?? new ParamOverride[0])
                if (!TrialGeneration.TryApply(probe, o.key, o.value, o.text, out string e)) errors.Add($"{p} override: {e}");
            foreach (var f in b.factors ?? new Factor[0])
            {
                if (f.values == null || f.values.Length == 0) errors.Add($"{p} factor '{f.key}': no values.");
                else if (!TrialGeneration.TryApply(probe.Clone(), f.key, f.values[0], null, out string e)) errors.Add($"{p} factor: {e}");
            }
            var bs = TrialGeneration.ForBlock(c.stimulus, b, null);
            CheckStimulus(p, bs, errors, warnings);
            var st = bs.staticStim;
            OneOf(p + ".staticStim.responseMode", st.responseMode, ResponseModes, errors);
            if (Is(st.responseMode, "twoIFC")) errors.Add($"{p}: responseMode 'twoIFC' is not built yet (Pilot v0 has singleInterval only).");
            OneOf(p + ".staticStim.panMapSource", st.panMapSource, PanSources, errors);
            if (st.durationSec <= 0) errors.Add(p + ": staticStim.durationSec must be > 0.");
            if (st.rampSec < 0 || 2 * st.rampSec > st.durationSec) errors.Add(p + ": staticStim.rampSec must be >= 0 and at most half of durationSec.");
            if (st.levelRoveDb < 0) errors.Add(p + ": staticStim.levelRoveDb must be >= 0.");
            if (st.levelRoveDb == 0) warnings.Add(p + ": staticStim.levelRoveDb = 0: loudness in one ear becomes a usable location cue.");
            if (bs.auditory.levelDb + st.levelRoveDb > 6) warnings.Add(p + ": levelDb + levelRoveDb > +6 dB re reference may clip.");

            if (task == "static")
            {
                foreach (var m in b.modalities ?? new string[0])
                    if (!new[] { "A", "V", "AV" }.Contains((m ?? "").ToUpperInvariant())) errors.Add($"{p}: unknown modality '{m}' (use A, V, AV).");
                if (b.modalities == null || b.modalities.Length == 0) errors.Add(p + ": no modalities.");
                var az = b.azimuthsDeg ?? new float[0];
                if (az.Length == 0) errors.Add(p + ": azimuthsDeg is empty.");
                if (az.Any(a => Math.Abs(a) > st.maxAzimuthDeg)) errors.Add($"{p}: |azimuth| above staticStim.maxAzimuthDeg ({st.maxAzimuthDeg} deg).");
                if (az.Length > 0 && Math.Abs(az.Count(a => a > 0) - az.Count(a => a < 0)) > 0)
                    warnings.Add(p + ": azimuthsDeg is not balanced left/right.");
                if (st.cloudDotCount < 1) errors.Add(p + ": staticStim.cloudDotCount must be >= 1.");
                if (st.cloudSdDeg < 0) errors.Add(p + ": staticStim.cloudSdDeg must be >= 0.");
                bool hasAud = (b.modalities ?? new string[0]).Any(m => (m ?? "").ToUpperInvariant() != "V");
                if (hasAud && Is(st.panMapSource, "participant") && !panAlignmentSeen)
                    warnings.Add(p + ": needs this participant's pan map; run a panAlignment block earlier in this file or in an earlier session.");
                if (hasAud && Is(st.panMapSource, "linear"))
                    warnings.Add(p + ": panMapSource 'linear' is for testing only; auditory azimuths are not calibrated.");
                if (!string.IsNullOrEmpty(b.report) && (b.report ?? "").Trim().ToLowerInvariant() != "event" && (b.modalities ?? new string[0]).Length > 1)
                    warnings.Add(p + ": report A or V with interleaved modalities: unimodal trials of the other modality are still scored on their own cue.");
            }
            else if (task == "audioPan")
            {
                var pans = b.pans ?? new float[0];
                if (pans.Length < 3) errors.Add(p + ": pans needs at least 3 values.");
                if (pans.Any(x => x < 0f || x > 1f)) errors.Add(p + ": pans must be in [0, 1].");
                if ((b.modalities ?? new string[0]).Any(m => (m ?? "").ToUpperInvariant() != "A"))
                    warnings.Add(p + ": audioPan blocks are sound-only; modalities other than A are ignored.");
            }
            else // panAlignment
            {
                panAlignmentSeen = true;
                var pa = b.panAlignment ?? new PanAlignmentConfig();
                if (pa.lightAzimuthsDeg == null || pa.lightAzimuthsDeg.Length < 2) errors.Add(p + ": panAlignment.lightAzimuthsDeg needs at least 2 azimuths.");
                if (pa.panOffsets == null || pa.panOffsets.Length < 3) errors.Add(p + ": panAlignment.panOffsets needs at least 3 values.");
                if (pa.lightAzimuthsDeg != null && pa.lightAzimuthsDeg.Any(a => Math.Abs(a) > st.maxAzimuthDeg))
                    errors.Add($"{p}: light azimuth above staticStim.maxAzimuthDeg ({st.maxAzimuthDeg} deg).");
                if (pa.lightAzimuthsDeg != null && pa.panOffsets != null)
                {
                    int clampedLights = pa.lightAzimuthsDeg.Count(a => pa.panOffsets.Any(o => { float x = 0.5f + pa.guessPanPerDeg * a + o; return x < 0f || x > 1f; }));
                    if (clampedLights > 0) warnings.Add($"{p}: some pan values fall outside [0, 1] and are clamped ({clampedLights} light(s)).");
                }
                if (b.feedback) warnings.Add(p + ": feedback has no meaning in pan alignment (there is no correct answer).");
                if (b.trialsPerCondition < 4) warnings.Add(p + ": fewer than 4 reps per pan value gives noisy PSEs.");
            }
        }

        static void CheckStimulus(string p, StimulusSettings s, List<string> errors, List<string> warnings)
        {
            var v = s.visual; var a = s.auditory; var t = s.timing;
            OneOf(p + ".visual.apertureShape", v.apertureShape, Shapes, errors);
            OneOf(p + ".visual.algorithm", v.algorithm, Algorithms, errors);
            OneOf(p + ".visual.noiseType", v.noiseType, NoiseTypes, errors);
            OneOf(p + ".visual.signalSelection", v.signalSelection, Selections, errors);
            OneOf(p + ".auditory.panLaw", a.panLaw, PanLaws, errors);
            if (v.apertureDiameterDeg <= 0) errors.Add(p + ": apertureDiameterDeg must be > 0.");
            if (v.dotDiameterDeg <= 0) errors.Add(p + ": dotDiameterDeg must be > 0.");
            if (v.dotDensity <= 0 && v.dotCount <= 0) errors.Add(p + ": set dotDensity or dotCount.");
            if (v.speedDegPerSec < 0) errors.Add(p + ": speedDegPerSec must be >= 0.");
            if (v.viewingDistanceM <= 0.2f) errors.Add(p + ": viewingDistanceM must be > 0.2 m.");
            if (v.dotDiameterDeg < 0.1f) warnings.Add(p + ": dots smaller than ~0.1 deg are near the Quest Pro pixel size (~0.05 deg) and will alias/shimmer.");
            float ecc = (float)Math.Sqrt(v.apertureCenterAzDeg * v.apertureCenterAzDeg + v.apertureCenterElDeg * v.apertureCenterElDeg) + v.apertureDiameterDeg / 2;
            if (ecc > 35) warnings.Add(p + $": aperture extends to {ecc:F0} deg eccentricity; check it stays inside the headset's clear field of view.");
            if (Is(v.algorithm, "limitedLifetime") && v.dotLifetimeSec > 0 && v.dotLifetimeSec < 0.03f)
                warnings.Add(p + ": dot lifetime under ~3 frames makes the stimulus mostly flicker.");
            if (t.stimulusDurationSec <= 0) errors.Add(p + ": stimulusDurationSec must be > 0.");
            if (t.preStimulusMaxSec < t.preStimulusMinSec) errors.Add(p + ": preStimulusMaxSec < preStimulusMinSec.");
            if (t.responseWindowMaxSec < t.responseWindowMinSec) errors.Add(p + ": responseWindowMaxSec < responseWindowMinSec.");
            if (t.scheduleLeadSec < 0.05f) warnings.Add(p + ": scheduleLeadSec below 50 ms risks late audio scheduling.");
            if (a.panStart < 0 || a.panStart > 1 || a.panEnd < 0 || a.panEnd > 1) errors.Add(p + ": panStart/panEnd must be in [0, 1].");
            if (a.panEnd <= a.panStart) errors.Add(p + ": panEnd must be greater than panStart (rightward trajectory).");
            if (a.highCutHz > 0 && a.lowCutHz > 0 && a.highCutHz <= a.lowCutHz) errors.Add(p + ": highCutHz must exceed lowCutHz.");
            if (a.levelDb > 6) warnings.Add(p + ": auditory levelDb > +6 dB re reference may clip at high coherence.");
            if (Is(a.panLaw, "linear"))
                warnings.Add(p + ": linear panning loses power mid-trajectory, so overall loudness falls as coherence rises (about -2 dB at c = 1): a non-directional loudness cue. equalPower avoids this.");
        }

        static int CountLevels(CoherenceSet cs)
        {
            switch ((cs.mode ?? "list").ToLowerInvariant())
            {
                case "linear": case "log": return cs.nLevels;
                case "thresholdscaled": return cs.multipliers?.Length ?? 0;
                default: return cs.values?.Length ?? 0;
            }
        }

        static void CheckCoh(string p, CoherenceSet cs, HashSet<string> saved, List<string> errors, bool used)
        {
            if (!used) return;
            string mode = (cs.mode ?? "list").ToLowerInvariant();
            if (!new[] { "list", "linear", "log", "thresholdscaled" }.Contains(mode)) { errors.Add($"{p}.mode '{cs.mode}' unknown."); return; }
            if (mode == "list" && (cs.values == null || cs.values.Length == 0)) errors.Add(p + ": empty values.");
            if (mode == "list" && cs.values != null && cs.values.Any(x => x < 0 || x > 1)) errors.Add(p + ": coherences must be in [0, 1].");
            if ((mode == "linear" || mode == "log") && (cs.nLevels < 1 || cs.min < 0 || cs.max > 1 || cs.max < cs.min)) errors.Add(p + ": need nLevels >= 1 and 0 <= min <= max <= 1.");
            if (mode == "log" && cs.min <= 0) errors.Add(p + ": log spacing needs min > 0.");
            if (mode == "thresholdscaled")
            {
                if (cs.multipliers == null || cs.multipliers.Length == 0) errors.Add(p + ": empty multipliers.");
                if (!saved.Contains(cs.thresholdKey ?? "")) errors.Add($"{p}: threshold '{cs.thresholdKey}' is not saved by any earlier staircase block (keys available: {string.Join(", ", saved)}).");
            }
        }

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static void OneOf(string field, string value, string[] allowed, List<string> errors)
        {
            if (!allowed.Contains((value ?? "").ToLowerInvariant()))
                errors.Add($"{field} = '{value}' (allowed: {string.Join(", ", allowed)})");
        }
    }
}
