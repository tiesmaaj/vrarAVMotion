// TrialGeneration.cs
// Builds trial lists from BlockConfig: coherence sets, within-block factors, constant-stimulus
// condition crossing, trial ordering constraints, adaptive-block trials, block order and
// counterbalancing, response targets, and parameter overrides by path.
// No UnityEngine dependency.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace AVMotion
{
    public class TrialSpec
    {
        public string modality = "V";          // A | V | AV
        public float visCoherence;
        public float audCoherence;
        public float visDirectionDeg;          // V / AV
        public int audDirection;               // +1 right, -1 left, 0 none
        public bool isNoise;
        public bool congruent = true;
        public List<KeyValuePair<string, float>> factorValues = new List<KeyValuePair<string, float>>();
        public int staircaseIndex = -1;
        public int seed;
        public int repeatCount;
        // Pilot v0: task type and the static-task cue values. Motion trials leave these at their defaults.
        public string taskType = "motion";     // motion | static | panAlignment
        public float visAzimuthDeg = float.NaN; // static / panAlignment: visual target azimuth re fixation (deg, + right)
        public float audAzimuthDeg = float.NaN; // static: auditory target azimuth (deg); set independently of the visual one
        public float audPan = float.NaN;        // static / panAlignment: pan position actually played (0 = left, 1 = right)
        public float panOffset = float.NaN;     // panAlignment: offset from the guessed pan
        public bool panClamped;                 // static: requested azimuth was outside the pan map's measured range

        public bool HasVisual => modality == "V" || modality == "AV";
        public bool HasAuditory => modality == "A" || modality == "AV";
        public bool IsMotion => taskType == null || taskType == "motion";

        /// Signed auditory cue value s_A: signed coherence (motion; + = rightward) or azimuth in deg (static).
        /// NaN when the trial has no auditory stimulus or (pan alignment) no auditory azimuth.
        public float CueValueA
        {
            get
            {
                if (!HasAuditory) return float.NaN;
                if (!IsMotion) return audAzimuthDeg;
                return isNoise ? 0f : audDirection * audCoherence;
            }
        }

        /// Signed visual cue value s_V: signed coherence of the horizontal motion (motion) or azimuth in deg (static).
        public float CueValueV
        {
            get
            {
                if (!HasVisual) return float.NaN;
                if (!IsMotion) return visAzimuthDeg;
                if (isNoise) return 0f;
                double c = Math.Cos(visDirectionDeg * Math.PI / 180.0);
                int sgn = c > 1e-3 ? 1 : c < -1e-3 ? -1 : 0;
                return sgn * visCoherence;
            }
        }

        public string CueUnit => IsMotion ? "coherence" : "deg";

        public string FactorLabel =>
            string.Join(";", factorValues.Select(kv => kv.Key + "=" + kv.Value.ToString("R", CultureInfo.InvariantCulture)));

        public string ConditionKey => IsMotion
            ? $"{modality}|{(isNoise ? "noise" : "")}|{visCoherence:R}|{audCoherence:R}|{visDirectionDeg:R}|{audDirection}|{congruent}|{FactorLabel}"
            : $"{taskType}|{modality}|{visAzimuthDeg:R}|{audAzimuthDeg:R}|{audPan:R}|{FactorLabel}";

        public TrialSpec CopyForRepeat(int newSeed)
        {
            var t = (TrialSpec)MemberwiseClone();
            t.factorValues = new List<KeyValuePair<string, float>>(factorValues);
            t.seed = newSeed;
            t.repeatCount = repeatCount + 1;
            return t;
        }
    }

    public class PlannedBlock
    {
        public BlockConfig config;
        public int configIndex;    // index in ExperimentConfig.blocks
        public int repeatIndex;    // 0..repeats-1
    }

    public static class TrialGeneration
    {
        // ------------------------------------------------------------------ directions & targets

        /// Auditory direction implied by a motion direction: sign of its horizontal component.
        public static int AudDirFromDeg(float deg)
        {
            double c = Math.Cos(deg * Math.PI / 180.0);
            return c > 1e-3 ? 1 : c < -1e-3 ? -1 : 0;
        }

        public static float DegFromAudDir(int dir) => dir > 0 ? 0f : 180f;

        static double AngDist(double a, double b)
        {
            double d = Math.Abs(((a - b) % 360.0 + 540.0) % 360.0 - 180.0);
            return d;
        }

        /// The direction (deg) that defines the correct answer, or NaN if there is none.
        /// Static trials use the same coding: 0 = right of fixation, 180 = left. Pan-alignment trials have none.
        public static double CuedDirectionDeg(TrialSpec t, string cue)
        {
            if (t.taskType == "panAlignment") return double.NaN;
            if (t.isNoise) return double.NaN;
            switch (t.modality)
            {
                case "V": return t.visDirectionDeg;
                case "A": return t.audDirection == 0 ? double.NaN : DegFromAudDir(t.audDirection);
            }
            string c = (cue ?? "none").ToLowerInvariant();
            if (c == "visual") return t.visDirectionDeg;
            if (c == "auditory") return t.audDirection == 0 ? double.NaN : DegFromAudDir(t.audDirection);
            return t.congruent ? t.visDirectionDeg : double.NaN; // both / none: no correct answer on conflict trials
        }

        /// Index (0 = left trigger, 1 = right trigger) of the correct option, or -1 if none.
        public static int TargetOption(TrialSpec t, string cue, float[] optionDeg)
        {
            double cued = CuedDirectionDeg(t, cue);
            if (double.IsNaN(cued) || optionDeg == null || optionDeg.Length < 2) return -1;
            double d0 = AngDist(cued, optionDeg[0]), d1 = AngDist(cued, optionDeg[1]);
            if (Math.Abs(d0 - d1) < 1e-6) return -1;
            return d0 < d1 ? 0 : 1;
        }

        /// The cue that defines the correct answer: block.report when set (A -> auditory, V -> visual,
        /// event -> both), otherwise block.cue (existing behaviour).
        public static string EffectiveCue(BlockConfig b)
        {
            switch ((b.report ?? "").Trim().ToLowerInvariant())
            {
                case "a": return "auditory";
                case "v": return "visual";
                case "event": return "both";
                default: return b.cue;
            }
        }

        public static string TaskType(BlockConfig b)
        {
            string t = string.IsNullOrEmpty(b.taskType) ? "motion" : b.taskType.Trim().ToLowerInvariant();
            return t == "panalignment" ? "panAlignment" : t == "audiopan" ? "audioPan" : t;
        }

        public static float[] EffectiveOptions(ResponseSettings r, int participantNumber)
        {
            float[] o = (r.optionDirectionsDeg != null && r.optionDirectionsDeg.Length >= 2)
                ? new[] { r.optionDirectionsDeg[0], r.optionDirectionsDeg[1] } : new[] { 180f, 0f };
            string m = (r.mapping ?? "fixed").ToLowerInvariant();
            bool swap = m == "swapped" || (m == "byparticipantparity" && participantNumber % 2 == 1);
            if (swap) { float tmp = o[0]; o[0] = o[1]; o[1] = tmp; }
            return o;
        }

        // ------------------------------------------------------------------ coherence sets

        public static float[] Resolve(CoherenceSet cs, IDictionary<string, float> thresholds, out string error)
        {
            error = null;
            string mode = (cs.mode ?? "list").ToLowerInvariant();
            float[] v;
            switch (mode)
            {
                case "linear":
                    v = new float[Math.Max(1, cs.nLevels)];
                    for (int i = 0; i < v.Length; i++)
                        v[i] = v.Length == 1 ? cs.min : cs.min + (cs.max - cs.min) * i / (v.Length - 1);
                    break;
                case "log":
                    v = new float[Math.Max(1, cs.nLevels)];
                    for (int i = 0; i < v.Length; i++)
                        v[i] = v.Length == 1 ? cs.min : (float)(cs.min * Math.Pow(cs.max / cs.min, (double)i / (v.Length - 1)));
                    break;
                case "thresholdscaled":
                    if (thresholds == null || !thresholds.TryGetValue(cs.thresholdKey ?? "", out float thr) || float.IsNaN(thr))
                    {
                        error = $"threshold '{cs.thresholdKey}' not available (run a staircase block that saves it first)";
                        return new float[0];
                    }
                    v = cs.multipliers.Select(m => thr * m).ToArray();
                    break;
                default:
                    v = cs.values != null ? (float[])cs.values.Clone() : new float[0];
                    break;
            }
            for (int i = 0; i < v.Length; i++) v[i] = Math.Max(0f, Math.Min(1f, v[i]));
            return v;
        }

        // ------------------------------------------------------------------ factors

        public static List<List<KeyValuePair<string, float>>> FactorCombos(Factor[] factors)
        {
            var combos = new List<List<KeyValuePair<string, float>>> { new List<KeyValuePair<string, float>>() };
            if (factors == null) return combos;
            foreach (var f in factors)
            {
                if (f == null || f.values == null || f.values.Length == 0) continue;
                var next = new List<List<KeyValuePair<string, float>>>();
                foreach (var c in combos)
                    foreach (float val in f.values)
                    {
                        var n = new List<KeyValuePair<string, float>>(c) { new KeyValuePair<string, float>(f.key, val) };
                        next.Add(n);
                    }
                combos = next;
            }
            return combos;
        }

        // ------------------------------------------------------------------ constant stimuli

        public static List<TrialSpec> BuildConstant(BlockConfig b, IDictionary<string, float> thresholds, Random rng, out string error)
        {
            error = null;
            var trials = new List<TrialSpec>();
            var combos = FactorCombos(b.factors);
            float[] dirs = b.directionsDeg != null && b.directionsDeg.Length > 0 ? b.directionsDeg : new[] { 0f, 180f };
            int[] audDirs = dirs.Select(AudDirFromDeg).Where(d => d != 0).Distinct().ToArray();

            foreach (string mRaw in b.modalities ?? new string[0])
            {
                string m = (mRaw ?? "").ToUpperInvariant();
                float[] vc = null, ac = null;
                if (m == "V" || m == "AV") { vc = Resolve(b.visualCoherences, thresholds, out string e); if (e != null) { error = "visualCoherences: " + e; return trials; } }
                if (m == "A" || m == "AV") { ac = Resolve(b.auditoryCoherences, thresholds, out string e); if (e != null) { error = "auditoryCoherences: " + e; return trials; } }

                if (m == "V")
                {
                    foreach (float c in vc) foreach (float d in dirs) foreach (var combo in combos)
                        for (int r = 0; r < b.trialsPerCondition; r++)
                            trials.Add(new TrialSpec { modality = "V", visCoherence = c, visDirectionDeg = d, factorValues = combo });
                }
                else if (m == "A")
                {
                    foreach (float c in ac) foreach (int d in audDirs) foreach (var combo in combos)
                        for (int r = 0; r < b.trialsPerCondition; r++)
                            trials.Add(new TrialSpec { modality = "A", audCoherence = c, audDirection = d, factorValues = combo });
                }
                else if (m == "AV")
                {
                    var pairs = new List<KeyValuePair<float, float>>();
                    if (string.Equals(b.avPairing, "crossed", StringComparison.OrdinalIgnoreCase))
                    { foreach (float x in vc) foreach (float y in ac) pairs.Add(new KeyValuePair<float, float>(x, y)); }
                    else
                    {
                        if (vc.Length != ac.Length) { error = "avPairing 'matched' needs the same number of visual and auditory coherence levels"; return trials; }
                        for (int i = 0; i < vc.Length; i++) pairs.Add(new KeyValuePair<float, float>(vc[i], ac[i]));
                    }
                    foreach (var p in pairs) foreach (float d in dirs) foreach (var combo in combos)
                    {
                        int ad = AudDirFromDeg(d);
                        for (int r = 0; r < b.trialsPerCondition; r++)
                            trials.Add(new TrialSpec { modality = "AV", visCoherence = p.Key, audCoherence = p.Value, visDirectionDeg = d, audDirection = ad, congruent = true, factorValues = combo });
                        if (ad != 0)
                            for (int r = 0; r < b.incongruentPerCondition; r++)
                                trials.Add(new TrialSpec { modality = "AV", visCoherence = p.Key, audCoherence = p.Value, visDirectionDeg = d, audDirection = -ad, congruent = false, factorValues = combo });
                    }
                }
                else { error = $"unknown modality '{mRaw}'"; return trials; }

                for (int i = 0; i < b.noiseTrialsPerModality; i++)
                {
                    var combo = combos[rng.Next(combos.Count)];
                    trials.Add(new TrialSpec { modality = m, isNoise = true, visCoherence = 0f, audCoherence = 0f, visDirectionDeg = 0f, audDirection = 0, factorValues = combo });
                }
            }

            Order(trials, b, rng);
            foreach (var t in trials) t.seed = rng.Next();
            return trials;
        }

        // ------------------------------------------------------------------ any constant-stimulus block

        /// Trial list for a constant-stimulus block of any task type. Motion blocks go through BuildConstant
        /// unchanged (same random draws), so existing presets give identical trial lists.
        public static List<TrialSpec> BuildBlockTrials(BlockConfig b, IDictionary<string, float> thresholds, Random rng, out string error)
        {
            switch (TaskType(b))
            {
                case "static": return BuildStatic(b, rng, out error);
                case "panAlignment": return BuildPanAlignment(b, rng, out error);
                case "audioPan": return BuildAudioPan(b, rng, out error);
                default: return BuildConstant(b, thresholds, rng, out error);
            }
        }

        // ------------------------------------------------------------------ static task (Pilot v0)

        /// Modalities x azimuthsDeg x factor levels x trialsPerCondition. Each trial carries separate auditory and
        /// visual azimuths (equal here: congruent AV). Azimuth 0 has no correct answer (logged as is_noise = 1).
        /// The auditory pan is filled in later from the participant's pan map (ApplyPanMap).
        public static List<TrialSpec> BuildStatic(BlockConfig b, Random rng, out string error)
        {
            error = null;
            var trials = new List<TrialSpec>();
            var combos = FactorCombos(b.factors);
            float[] az = b.azimuthsDeg ?? new float[0];
            if (az.Length == 0) { error = "azimuthsDeg is empty"; return trials; }
            foreach (string mRaw in b.modalities ?? new string[0])
            {
                string m = (mRaw ?? "").ToUpperInvariant();
                if (m != "A" && m != "V" && m != "AV") { error = $"unknown modality '{mRaw}'"; return trials; }
                foreach (float a in az) foreach (var combo in combos)
                    for (int r = 0; r < b.trialsPerCondition; r++)
                        trials.Add(StaticTrial(m, a, a, combo));
            }
            Order(trials, b, rng);
            foreach (var t in trials) t.seed = rng.Next();
            return trials;
        }

        public static TrialSpec StaticTrial(string modality, float audAz, float visAz, List<KeyValuePair<string, float>> combo)
        {
            var t = new TrialSpec { taskType = "static", modality = modality, factorValues = combo ?? new List<KeyValuePair<string, float>>() };
            bool hasV = t.HasVisual, hasA = t.HasAuditory;
            if (hasV) t.visAzimuthDeg = visAz;
            if (hasA) t.audAzimuthDeg = audAz;
            float main = hasV ? visAz : audAz;
            t.isNoise = main == 0f;
            t.visDirectionDeg = hasV ? (visAz > 0 ? 0f : 180f) : 0f;
            t.audDirection = hasA ? Math.Sign(audAz) : 0;
            t.congruent = !(hasV && hasA) || Math.Sign(audAz) == Math.Sign(visAz);
            return t;
        }

        /// Lights x pan offsets x trialsPerCondition, in the block's ordering (random by default). Pan = guess +
        /// offset, clamped to [0, 1]. No correct answer: the response says where the sound was relative to the light.
        public static List<TrialSpec> BuildPanAlignment(BlockConfig b, Random rng, out string error)
        {
            error = null;
            var trials = new List<TrialSpec>();
            var pa = b.panAlignment ?? new PanAlignmentConfig();
            if (pa.lightAzimuthsDeg == null || pa.lightAzimuthsDeg.Length == 0) { error = "panAlignment.lightAzimuthsDeg is empty"; return trials; }
            if (pa.panOffsets == null || pa.panOffsets.Length == 0) { error = "panAlignment.panOffsets is empty"; return trials; }
            foreach (float light in pa.lightAzimuthsDeg)
                foreach (float off in pa.panOffsets)
                    for (int r = 0; r < b.trialsPerCondition; r++)
                    {
                        float pan = Math.Max(0f, Math.Min(1f, 0.5f + pa.guessPanPerDeg * light + off));
                        trials.Add(new TrialSpec
                        {
                            taskType = "panAlignment", modality = "AV", visAzimuthDeg = light, audPan = pan, panOffset = off,
                            visDirectionDeg = light > 0 ? 0f : 180f, audDirection = 0, congruent = false,
                        });
                    }
            Order(trials, b, rng);
            foreach (var t in trials) t.seed = rng.Next();
            return trials;
        }

        /// Auditory-only pan check: pans x trialsPerCondition, sound only, "left or right of straight ahead?".
        /// Pan 0.5 has no correct answer; otherwise the correct side is the side of 0.5 the pan lies on.
        public static List<TrialSpec> BuildAudioPan(BlockConfig b, Random rng, out string error)
        {
            error = null;
            var trials = new List<TrialSpec>();
            var pans = b.pans ?? new float[0];
            if (pans.Length == 0) { error = "pans is empty"; return trials; }
            foreach (float pan in pans)
                for (int r = 0; r < b.trialsPerCondition; r++)
                {
                    float p = Math.Max(0f, Math.Min(1f, pan));
                    int side = p > 0.5f ? 1 : p < 0.5f ? -1 : 0;
                    trials.Add(new TrialSpec { taskType = "audioPan", modality = "A", audPan = p, audDirection = side, isNoise = side == 0 });
                }
            Order(trials, b, rng);
            foreach (var t in trials) t.seed = rng.Next();
            return trials;
        }

        /// Sets the auditory pan of static trials from a pan map. Returns the number of trials whose azimuth lay
        /// outside the map's measured range (pan extrapolated and clamped).
        public static int ApplyPanMap(List<TrialSpec> trials, PanMap map)
        {
            int outside = 0;
            foreach (var t in trials)
            {
                if (t.taskType != "static" || !t.HasAuditory) continue;
                t.audPan = map.PanForAzimuth(t.audAzimuthDeg, out bool clamped);
                t.panClamped = clamped;
                if (clamped) outside++;
            }
            return outside;
        }

        /// Per-trial level rove (dB), uniform in [-rove, +rove], drawn from the trial's own seed (reproducible).
        public static float StaticRoveDb(int trialSeed, float roveDb)
        {
            if (roveDb <= 0f) return 0f;
            var r = new Random(unchecked(trialSeed ^ 0x2c1b3c6d));
            return (float)((r.NextDouble() * 2.0 - 1.0) * roveDb);
        }

        // ------------------------------------------------------------------ adaptive blocks

        /// One trial for interleaved staircase k (modality = b.modalities[k]) at coherence c.
        public static TrialSpec AdaptiveTrial(BlockConfig b, int k, float c, bool isNoise,
                                              List<List<KeyValuePair<string, float>>> combos, Random rng)
        {
            string m = b.modalities[k].ToUpperInvariant();
            float[] dirs = b.directionsDeg != null && b.directionsDeg.Length > 0 ? b.directionsDeg : new[] { 0f, 180f };
            var t = new TrialSpec { modality = m, staircaseIndex = k, isNoise = isNoise, factorValues = combos[rng.Next(combos.Count)], seed = rng.Next() };
            if (isNoise) return t;
            if (m == "A")
            {
                int[] ad = dirs.Select(AudDirFromDeg).Where(d => d != 0).Distinct().ToArray();
                t.audDirection = ad[rng.Next(ad.Length)];
                t.audCoherence = c;
            }
            else
            {
                float d = dirs[rng.Next(dirs.Length)];
                t.visDirectionDeg = d;
                t.visCoherence = c;
                if (m == "AV") { t.audDirection = AudDirFromDeg(d); t.audCoherence = c; }
            }
            return t;
        }

        // ------------------------------------------------------------------ ordering

        public static string BalanceKey(TrialSpec t, string balanceOn)
        {
            switch ((balanceOn ?? "direction").ToLowerInvariant())
            {
                case "modality": return t.modality;
                case "condition": return t.ConditionKey;
                default: return DirectionKey(t);
            }
        }

        public static string DirectionKey(TrialSpec t)
        {
            if (t.isNoise) return "noise";
            if (t.modality == "A") return t.audDirection > 0 ? "0" : "180";
            return Math.Round(t.visDirectionDeg).ToString(CultureInfo.InvariantCulture);
        }

        public static void Order(List<TrialSpec> trials, BlockConfig b, Random rng)
        {
            string mode = (b.ordering ?? "random").ToLowerInvariant();
            if (mode == "maxrun") OrderMaxRun(trials, Math.Max(1, b.maxRunLength), rng);
            else if (mode == "balancedtransitions") OrderBalanced(trials, b.balanceOn, rng);
            else Shuffle(trials, rng);
        }

        /// Weighted greedy construction: at each position draw a direction key that would not exceed the
        /// run limit, with probability proportional to (remaining count)^2 so abundant keys are used up
        /// early and the end of the block is not forced into a long run. Best of up to 200 attempts.
        static void OrderMaxRun(List<TrialSpec> trials, int maxRun, Random rng)
        {
            List<TrialSpec> best = null; int bestLongest = int.MaxValue;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var pool = new Dictionary<string, List<TrialSpec>>();
                foreach (var t in trials)
                {
                    string k = DirectionKey(t);
                    if (!pool.TryGetValue(k, out var lst)) pool[k] = lst = new List<TrialSpec>();
                    lst.Add(t);
                }
                foreach (var lst in pool.Values) Shuffle(lst, rng);

                var seq = new List<TrialSpec>(trials.Count);
                string last = null; int run = 0;
                while (seq.Count < trials.Count)
                {
                    var cands = pool.Where(kv => kv.Value.Count > 0 && (kv.Key != last || run < maxRun)).Select(kv => kv.Key).ToList();
                    if (cands.Count == 0) cands = pool.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).ToList();
                    double totalW = cands.Sum(k => (double)pool[k].Count * pool[k].Count);
                    double x = rng.NextDouble() * totalW, acc = 0;
                    string pick = cands[cands.Count - 1];
                    foreach (var k in cands) { acc += (double)pool[k].Count * pool[k].Count; if (x <= acc) { pick = k; break; } }
                    var list = pool[pick];
                    seq.Add(list[list.Count - 1]);
                    list.RemoveAt(list.Count - 1);
                    run = pick == last ? run + 1 : 1; last = pick;
                }
                int longest = LongestRun(seq, DirectionKey);
                if (longest < bestLongest) { bestLongest = longest; best = seq; }
                if (longest <= maxRun) break;
            }
            trials.Clear();
            trials.AddRange(best);
        }

        public static int LongestRun(List<TrialSpec> trials, Func<TrialSpec, string> key)
        {
            int best = 0, run = 0; string last = null;
            foreach (var t in trials)
            {
                string k = key(t);
                run = k == last ? run + 1 : 1; last = k;
                best = Math.Max(best, run);
            }
            return best;
        }

        /// Greedy randomised construction that keeps every previous->current key transition as close to
        /// its expected count as possible; best of several attempts (smallest max deviation).
        static void OrderBalanced(List<TrialSpec> trials, string balanceOn, Random rng)
        {
            if (trials.Count < 3) { Shuffle(trials, rng); return; }
            List<TrialSpec> best = null; double bestScore = double.MaxValue;
            var keys = trials.Select(t => BalanceKey(t, balanceOn)).Distinct().ToList();
            var total = keys.ToDictionary(k => k, k => trials.Count(t => BalanceKey(t, balanceOn) == k));

            for (int attempt = 0; attempt < 200; attempt++)
            {
                var pool = new List<TrialSpec>(trials);
                Shuffle(pool, rng);
                var seq = new List<TrialSpec>(trials.Count);
                var trans = new Dictionary<string, int>();
                var remaining = new Dictionary<string, int>(total);
                var first = pool[0]; pool.RemoveAt(0); seq.Add(first);
                string prev = BalanceKey(first, balanceOn); remaining[prev]--;
                while (pool.Count > 0)
                {
                    // choose the next key with the fewest transitions from prev (ties random), weighted by availability
                    string bestKey = null; double bestVal = double.MaxValue;
                    foreach (var k in keys)
                    {
                        if (remaining[k] <= 0) continue;
                        trans.TryGetValue(prev + ">" + k, out int n);
                        double expected = (double)total[k] / trials.Count;
                        double val = n / Math.Max(1e-9, expected) + rng.NextDouble() * 1e-3;
                        if (val < bestVal) { bestVal = val; bestKey = k; }
                    }
                    int idx = pool.FindIndex(t => BalanceKey(t, balanceOn) == bestKey);
                    var tr = pool[idx]; pool.RemoveAt(idx); seq.Add(tr);
                    string key = prev + ">" + bestKey;
                    trans[key] = trans.TryGetValue(key, out int c) ? c + 1 : 1;
                    remaining[bestKey]--; prev = bestKey;
                }
                double score = TransitionImbalance(seq, t => BalanceKey(t, balanceOn));
                if (score < bestScore) { bestScore = score; best = seq; }
            }
            trials.Clear();
            trials.AddRange(best);
        }

        /// Max over ordered key pairs of |observed - expected| transition count.
        public static double TransitionImbalance(List<TrialSpec> seq, Func<TrialSpec, string> key)
        {
            var keys = seq.Select(key).ToList();
            var tot = keys.GroupBy(k => k).ToDictionary(g => g.Key, g => (double)g.Count());
            var obs = new Dictionary<string, int>();
            for (int i = 1; i < keys.Count; i++)
            {
                string k = keys[i - 1] + ">" + keys[i];
                obs[k] = obs.TryGetValue(k, out int c) ? c + 1 : 1;
            }
            double n = keys.Count, worst = 0;
            foreach (var a in tot) foreach (var b in tot)
            {
                double expected = (n - 1) * (a.Value / n) * (b.Value / n);
                obs.TryGetValue(a.Key + ">" + b.Key, out int o);
                worst = Math.Max(worst, Math.Abs(o - expected));
            }
            return worst;
        }

        public static void Shuffle<T>(IList<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
            }
        }

        // ------------------------------------------------------------------ block order

        public static List<PlannedBlock> PlanBlocks(ExperimentConfig cfg, int participantNumber, Random rng)
        {
            // Units = consecutive blocks; consecutive blocks sharing a non-empty counterbalanceGroup are one group.
            // Inside a group, consecutive blocks sharing a non-empty counterbalanceUnit are reordered as one unit
            // (e.g. a practice block stays right before its task). With no units every block is its own unit, so
            // the random draws and orders are exactly as before units existed.
            var plan = new List<PlannedBlock>();
            var blocks = cfg.blocks ?? new BlockConfig[0];
            string mode = (cfg.session.blockOrder ?? "asListed").ToLowerInvariant();
            int i = 0;
            while (i < blocks.Length)
            {
                string g = blocks[i].counterbalanceGroup ?? "";
                int j = i + 1;
                if (g.Length > 0) while (j < blocks.Length && (blocks[j].counterbalanceGroup ?? "") == g) j++;
                var idx = Enumerable.Range(i, j - i).ToList();
                if (g.Length > 0 && idx.Count > 1)
                {
                    var units = new List<List<int>>();
                    foreach (int k in idx)
                    {
                        string u = blocks[k].counterbalanceUnit ?? "";
                        var last = units.Count > 0 ? units[units.Count - 1] : null;
                        if (u.Length > 0 && last != null && (blocks[last[0]].counterbalanceUnit ?? "") == u) last.Add(k);
                        else units.Add(new List<int> { k });
                    }
                    if (units.Count > 1)
                    {
                        var order = Enumerable.Range(0, units.Count).ToList();
                        if (mode == "randomwithingroups") Shuffle(order, rng);
                        else if (mode == "latinsquarewithingroups")
                        {
                            var rows = WilliamsRows(units.Count);
                            order = rows[((participantNumber % rows.Count) + rows.Count) % rows.Count].ToList();
                        }
                        idx = order.SelectMany(u => units[u]).ToList();
                    }
                }
                foreach (int bi in idx)
                    for (int r = 0; r < Math.Max(1, blocks[bi].repeats); r++)
                        plan.Add(new PlannedBlock { config = blocks[bi], configIndex = bi, repeatIndex = r });
                i = j;
            }
            return plan;
        }

        /// Williams balanced Latin square (first-order carry-over balanced). n rows (even n) or 2n (odd n).
        public static List<int[]> WilliamsRows(int n)
        {
            var first = new int[n];
            int lo = 1, hi = n - 1;
            first[0] = 0;
            for (int k = 1; k < n; k++) first[k] = (k % 2 == 1) ? lo++ : hi--;
            var rows = new List<int[]>();
            for (int r = 0; r < n; r++) rows.Add(first.Select(x => (x + r) % n).ToArray());
            if (n % 2 == 1)
            {
                int count = rows.Count;
                for (int r = 0; r < count; r++) rows.Add(rows[r].Reverse().ToArray());
            }
            return rows;
        }

        // ------------------------------------------------------------------ parameter paths

        /// Apply "section.field" = value to a StimulusSettings (sections: visual, auditory, av, timing, staticStim).
        public static bool TryApply(StimulusSettings s, string key, float value, string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(key)) { error = "empty key"; return false; }
            string[] parts = key.Split('.');
            if (parts.Length != 2) { error = $"'{key}' must look like section.field"; return false; }
            object target;
            switch (parts[0].ToLowerInvariant())
            {
                case "visual": target = s.visual; break;
                case "auditory": target = s.auditory; break;
                case "av": target = s.av; break;
                case "timing": target = s.timing; break;
                case "staticstim": target = s.staticStim; break;
                default: error = $"unknown section '{parts[0]}' in '{key}'"; return false;
            }
            FieldInfo f = target.GetType().GetField(parts[1], BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (f == null) { error = $"unknown field '{parts[1]}' in '{key}'"; return false; }
            if (f.FieldType == typeof(float)) f.SetValue(target, value);
            else if (f.FieldType == typeof(int)) f.SetValue(target, (int)Math.Round(value));
            else if (f.FieldType == typeof(bool)) f.SetValue(target, value != 0f);
            else if (f.FieldType == typeof(string))
            {
                if (string.IsNullOrEmpty(text)) { error = $"'{key}' is text: give it in the override's \"text\" field"; return false; }
                f.SetValue(target, text);
            }
            else { error = $"'{key}' has unsupported type {f.FieldType.Name}"; return false; }
            return true;
        }

        public static StimulusSettings ForBlock(StimulusSettings baseSettings, BlockConfig b, List<string> errors)
        {
            var s = baseSettings.Clone();
            foreach (var o in b.overrides ?? new ParamOverride[0])
                if (!TryApply(s, o.key, o.value, o.text, out string e)) errors?.Add($"block '{b.name}' override: {e}");
            return s;
        }

        public static StimulusSettings ForTrial(StimulusSettings blockSettings, TrialSpec t)
        {
            if (t.factorValues == null || t.factorValues.Count == 0) return blockSettings;
            var s = blockSettings.Clone();
            foreach (var kv in t.factorValues) TryApply(s, kv.Key, kv.Value, null, out _);
            return s;
        }
    }
}
