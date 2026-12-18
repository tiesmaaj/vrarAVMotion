// CoreTests: checks for the Unity-independent Core code, run outside Unity with the .NET SDK.
//   cd Tests/CoreTests && dotnet run -c Release
// Exit code 0 = all checks passed. Checks:
//   1. Preset regression: the trial lists of the four pre-Pilot-v0 presets and example configs are unchanged
//      (SHA-256 of a full dump, same seeds, compared with golden/preset_trials.sha256).
//   2. Pilot v0: preset validates; motion block identical to the running 02 block; static and pan-alignment
//      trial lists; signed cue values; pan-map fitting recovers simulated observers; static audio level, pan
//      and rove; static dot cloud; validator rules.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AVMotion;

static class Program
{
    static int failures, checks;

    static void Check(bool ok, string what)
    {
        checks++;
        if (!ok) failures++;
        Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + what);
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        string root = FindRepoRoot();
        string cfgDir = Path.Combine(root, "Assets", "AVMotionVR", "ExampleConfigs");

        if (args.Length >= 2 && args[0] == "--dump")
        {
            File.WriteAllText(args[1], PresetDump.Build(cfgDir));
            Console.WriteLine("wrote " + args[1]);
            return 0;
        }

        Console.WriteLine("1. Preset regression (existing motion presets must give identical trial lists)");
        string dump = PresetDump.Build(cfgDir);
        string hash = Sha256(dump);
        string golden = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "preset_trials.sha256")).Trim();
        Check(hash == golden, $"trial-list dump hash {hash.Substring(0, 12)}... matches golden {golden.Substring(0, 12)}... ({dump.Split('\n').Length} lines)");

        Console.WriteLine("2. Pilot v0 preset");
        TestPilotPreset();
        Console.WriteLine("2b. Static-only file and auditory pan check");
        TestStaticOnly();
        Console.WriteLine("3. Static task trial lists and cue values");
        TestStaticTrials();
        Console.WriteLine("4. Pan alignment and pan map");
        TestPanMap();
        Console.WriteLine("5. Static auditory burst");
        TestStaticAudio();
        Console.WriteLine("6. Static dot cloud");
        TestCloud();
        Console.WriteLine("7. Validator rules");
        TestValidator();
        Console.WriteLine("8. Site + group ID in file names");
        TestSiteGroup();

        Console.WriteLine($"\n{checks - failures}/{checks} checks passed");
        return failures == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ 2

    static void TestPilotPreset()
    {
        var cfg = Presets.All()["03_MotionStatic_PilotV0"];
        var errs = new List<string>(); var warns = new List<string>();
        ConfigValidator.Validate(cfg, errs, warns);
        Check(errs.Count == 0, "03_MotionStatic_PilotV0 validates with no errors" + (errs.Count > 0 ? ": " + string.Join(" | ", errs) : ""));
        Console.WriteLine("        warnings: " + (warns.Count == 0 ? "none" : string.Join(" | ", warns)));

        var p1 = TrialGeneration.PlanBlocks(cfg, 1, new Random(1)).Select(p => p.config.name).ToArray();
        var p2 = TrialGeneration.PlanBlocks(cfg, 2, new Random(1)).Select(p => p.config.name).ToArray();
        Check(p1.SequenceEqual(new[] { "Pan alignment", "Static practice", "Static", "Motion practice", "Motion" })
              && p2.SequenceEqual(new[] { "Pan alignment", "Motion practice", "Motion", "Static practice", "Static" }),
              $"pan alignment first; odd participants static first, even motion first; each practice right before its task (P1: {string.Join(" > ", p1)})");
        var odd = Enumerable.Range(1, 40).Count(n => TrialGeneration.PlanBlocks(cfg, n, new Random(n)).ElementAt(1).config.name == "Static practice");
        Check(odd == 20, $"participants 1-40: {odd} static first, {40 - odd} motion first");
        var rnd = Presets.All()["03_MotionStatic_PilotV0"]; rnd.session.blockOrder = "randomWithinGroups";
        bool paired = Enumerable.Range(0, 200).All(n =>
        {
            var names = TrialGeneration.PlanBlocks(rnd, 1, new Random(n)).Select(p => p.config.name).ToList();
            return names.IndexOf("Static") == names.IndexOf("Static practice") + 1 && names.IndexOf("Motion") == names.IndexOf("Motion practice") + 1;
        });
        Check(paired, "randomWithinGroups also keeps each practice with its task (200 shuffles)");

        var running = Presets.All()["01_Motion_Interleaved_ConstantStimuli"];
        bool same = true;
        foreach (int seed in new[] { 1, 99, 123456 })
        {
            var a = TrialGeneration.BuildBlockTrials(running.blocks[1], null, new Random(seed), out _);
            var b = TrialGeneration.BuildBlockTrials(cfg.blocks[2], null, new Random(seed), out _);
            same &= a.Count == b.Count && a.Zip(b, (x, y) => x.ConditionKey == y.ConditionKey && x.seed == y.seed).All(t => t);
            var pa = TrialGeneration.BuildBlockTrials(running.blocks[0], null, new Random(seed), out _);
            var pb = TrialGeneration.BuildBlockTrials(cfg.blocks[1], null, new Random(seed), out _);
            same &= pa.Count == pb.Count && pa.Zip(pb, (x, y) => x.ConditionKey == y.ConditionKey && x.seed == y.seed).All(t => t);
        }
        var main = TrialGeneration.BuildBlockTrials(cfg.blocks[2], null, new Random(5), out _);
        Check(same, "motion practice and motion block give the same trial lists as 01_Motion_Interleaved_ConstantStimuli (same seed)");
        Check(main.Count == 396 && cfg.blocks[2].breakEvery == 99, $"motion block: {main.Count} trials, break every {cfg.blocks[2].breakEvery}");
        var mw = TrialGeneration.ForBlock(cfg.stimulus, cfg.blocks[2], null).timing;
        var mpw = TrialGeneration.ForBlock(cfg.stimulus, cfg.blocks[1], null).timing;
        var rw = TrialGeneration.ForBlock(running.stimulus, running.blocks[1], null).timing;
        Check(mw.responseWindowMinSec == 1.5f && mw.responseWindowMaxSec == 2.0f && mpw.responseWindowMinSec == 1.5f && mpw.responseWindowMaxSec == 2.0f
              && rw.responseWindowMinSec == 1.5f && rw.responseWindowMaxSec == 2.5f,
              "motion practice and block: 1.5-2.0 s response window in 03; 01 unchanged at 1.5-2.5 s");
        var sp = TrialGeneration.BuildBlockTrials(cfg.blocks[3], null, new Random(5), out _);
        var mp = TrialGeneration.BuildBlockTrials(cfg.blocks[1], null, new Random(5), out _);
        var spOpts = TrialGeneration.EffectiveOptions(cfg.response, 1);
        Check(sp.Count == 24 && mp.Count == 24 && cfg.blocks[3].isPractice && cfg.blocks[3].feedback && cfg.blocks[3].practiceCriterion == 0.8f
              && sp.All(t => TrialGeneration.TargetOption(t, TrialGeneration.EffectiveCue(cfg.blocks[3]), spOpts) >= 0),
              "static practice: 24 trials like the motion practice (A/V/AV at +/-8, +/-12 deg), feedback, 80% criterion, every trial scored");
        var stat = TrialGeneration.BuildBlockTrials(cfg.blocks[4], null, new Random(5), out _);
        var pan = TrialGeneration.BuildBlockTrials(cfg.blocks[0], null, new Random(5), out _);
        Check(stat.Count == 315 && pan.Count == 210, $"static block {stat.Count} trials (7 az x 15 reps x A/V/AV); pan alignment {pan.Count} (5 lights x 7 pans x 6)");

        var q = Presets.All()["04_MotionStatic_PilotV0_QuickTest"];
        var qe = new List<string>(); var qw = new List<string>();
        ConfigValidator.Validate(q, qe, qw);
        var qn = q.blocks.Select(b => TrialGeneration.BuildBlockTrials(b, null, new Random(2), out _).Count).ToArray();
        double qsec = 0;
        for (int k = 0; k < q.blocks.Length; k++)
        {
            var t = TrialGeneration.ForBlock(q.stimulus, q.blocks[k], null);
            bool st = TrialGeneration.TaskType(q.blocks[k]) != "motion";
            qsec += qn[k] * (0.17 + (st ? t.staticStim.durationSec : t.timing.stimulusDurationSec) + 0.5 * (t.timing.responseWindowMinSec + t.timing.responseWindowMaxSec)) + 4;
        }
        Check(qe.Count == 0 && q.blocks.Length == 5 && qn.All(n => n > 0) && qsec < 200,
              $"06 quick test validates; blocks of {string.Join("/", qn)} trials; ~{qsec / 60:F1} min plus reading time");
        var bs = TrialGeneration.ForBlock(cfg.stimulus, cfg.blocks[4], null);
        Check(Math.Abs(bs.staticStim.durationSec - 0.1f) < 1e-6 && Math.Abs(bs.staticStim.levelRoveDb - 3f) < 1e-6 && Math.Abs(bs.timing.responseWindowMaxSec - 1.5f) < 1e-6,
              "static: 100 ms A = V, +/-3 dB rove, 1.0-1.5 s response window (block override)");
    }

    // ------------------------------------------------------------------ 2b

    static void TestStaticOnly()
    {
        var cfg = Presets.All()["02_Static_PilotV0"];
        var e = new List<string>(); var w = new List<string>();
        ConfigValidator.Validate(cfg, e, w);
        var names = TrialGeneration.PlanBlocks(cfg, 1, new Random(1)).Select(p => p.config.name).ToArray();
        var names2 = TrialGeneration.PlanBlocks(cfg, 2, new Random(1)).Select(p => p.config.name).ToArray();
        Check(e.Count == 0 && names.SequenceEqual(new[] { "Sound check", "Pan alignment", "Static practice", "Static" }) && names.SequenceEqual(names2),
              "07 validates; same order for everyone: sound check > pan alignment > static practice > static" + (e.Count > 0 ? ": " + string.Join(" | ", e) : ""));
        var n = cfg.blocks.Select(b => TrialGeneration.BuildBlockTrials(b, null, new Random(4), out _).Count).ToArray();
        double sec = 0;
        for (int k = 0; k < cfg.blocks.Length; k++)
        {
            var t = TrialGeneration.ForBlock(cfg.stimulus, cfg.blocks[k], null);
            sec += n[k] * (0.17 + t.staticStim.durationSec + 0.5 * (t.timing.responseWindowMinSec + t.timing.responseWindowMaxSec));
        }
        Check(n.SequenceEqual(new[] { 72, 210, 24, 315 }), $"trials per block {string.Join("/", n)}; ~{sec / 60:F1} min of trials");

        var ap = TrialGeneration.BuildBlockTrials(cfg.blocks[0], null, new Random(9), out string err);
        var opts = TrialGeneration.EffectiveOptions(cfg.response, 1);
        bool tg = ap.All(t =>
        {
            int tgt = TrialGeneration.TargetOption(t, cfg.blocks[0].cue, opts);
            return t.modality == "A" && t.taskType == "audioPan" && (t.audPan == 0.5f ? tgt == -1 : t.audPan > 0.5f ? opts[tgt] == 0f : opts[tgt] == 180f);
        });
        Check(err == null && tg && ap.GroupBy(t => t.audPan).All(g => g.Count() == 8),
              "sound check: 9 pans x 8, sound only; correct = side of centre (0.5 has none); pan used as given (no map)");
        var st = cfg.stimulus.staticStim;
        var c = RDKCore.StaticCloud(new VisualSettings(), 20, 0f, 0f, st.cloudSdDeg, st.cloudSdYDeg, st.recenterCloud, 3);
        Check(st.cloudSdYDeg == 2f && c.Y.All(y => Math.Abs(y) < 10f), "cloud flattened: vertical SD 2 deg (horizontal 14 deg)");
    }

    // ------------------------------------------------------------------ 3

    static void TestStaticTrials()
    {
        var cfg = Presets.All()["03_MotionStatic_PilotV0"];
        var b = cfg.blocks[4];
        var opts = TrialGeneration.EffectiveOptions(cfg.response, 1);
        var trials = TrialGeneration.BuildBlockTrials(b, null, new Random(42), out string err);
        Check(err == null, "static block builds");
        bool counts = new[] { "A", "V", "AV" }.All(m => b.azimuthsDeg.All(az =>
            trials.Count(t => t.modality == m && (m == "A" ? t.audAzimuthDeg : t.visAzimuthDeg) == az) == 15));
        Check(counts, "15 trials per modality x azimuth");
        Check(trials.Where(t => t.modality == "AV").All(t => t.audAzimuthDeg == t.visAzimuthDeg && t.congruent), "AV trials congruent: s_A = s_V (separate fields)");
        Check(trials.All(t => t.CueUnit == "deg" && (!t.HasAuditory || t.CueValueA == t.audAzimuthDeg) && (!t.HasVisual || t.CueValueV == t.visAzimuthDeg)),
              "s_A and s_V are the azimuths in deg");
        string cue = TrialGeneration.EffectiveCue(b);
        bool targets = trials.All(t =>
        {
            float az = t.HasVisual ? t.visAzimuthDeg : t.audAzimuthDeg;
            int tgt = TrialGeneration.TargetOption(t, cue, opts);
            return az == 0 ? tgt == -1 : az > 0 ? opts[tgt] == 0f : opts[tgt] == 180f;
        });
        Check(targets, "correct answer: right of fixation -> right trigger, left -> left trigger, 0 deg -> none");
        Check(cue == "both" && TrialGeneration.EffectiveCue(new BlockConfig { cue = "visual", report = "A" }) == "auditory"
              && TrialGeneration.EffectiveCue(new BlockConfig { cue = "auditory", report = "" }) == "auditory",
              "report A/V/event sets the cue; empty report keeps the block's cue");
        double imb = TrialGeneration.TransitionImbalance(trials, t => TrialGeneration.DirectionKey(t));
        Check(imb <= 3, $"balanced left/right/zero transitions (max deviation {imb:F1} trials)");

        var map = PanMap.Linear(30f);
        int outside = TrialGeneration.ApplyPanMap(trials, map);
        Check(outside == 0 && trials.Where(t => t.HasAuditory).All(t => Math.Abs(t.audPan - (0.5f + t.audAzimuthDeg / 60f)) < 1e-5),
              "ApplyPanMap: linear test map sets pan = 0.5 + az / 60");

        // Motion cue values
        var tA = new TrialSpec { modality = "A", audCoherence = 0.12f, audDirection = -1 };
        var tV = new TrialSpec { modality = "V", visCoherence = 0.24f, visDirectionDeg = 180f };
        var tAV = new TrialSpec { modality = "AV", visCoherence = 0.06f, visDirectionDeg = 0f, audCoherence = 0.06f, audDirection = 1 };
        var tN = new TrialSpec { modality = "AV", isNoise = true };
        Check(Math.Abs(tA.CueValueA + 0.12f) < 1e-6 && float.IsNaN(tA.CueValueV) && Math.Abs(tV.CueValueV + 0.24f) < 1e-6
              && Math.Abs(tAV.CueValueA - 0.06f) < 1e-6 && Math.Abs(tAV.CueValueV - 0.06f) < 1e-6 && tN.CueValueA == 0 && tN.CueValueV == 0 && tA.CueUnit == "coherence",
              "motion s_A / s_V = signed coherence (+ = rightward; noise = 0; absent modality = NaN)");

        float[] rv = Enumerable.Range(0, 4000).Select(i => TrialGeneration.StaticRoveDb(i * 7919 + 1, 3f)).ToArray();
        Check(rv.All(x => x >= -3f && x <= 3f) && Math.Abs(rv.Average()) < 0.15 && rv.Min() < -2.9 && rv.Max() > 2.9
              && TrialGeneration.StaticRoveDb(77, 3f) == TrialGeneration.StaticRoveDb(77, 3f),
              $"level rove uniform in +/-3 dB, reproducible from the trial seed (mean {rv.Average():F3} dB)");
    }

    // ------------------------------------------------------------------ 4

    static void TestPanMap()
    {
        var cfg = Presets.All()["03_MotionStatic_PilotV0"];
        var b = cfg.blocks[0];
        var trials = TrialGeneration.BuildBlockTrials(b, null, new Random(3), out string err);
        var opts = TrialGeneration.EffectiveOptions(cfg.response, 1);
        Check(err == null && trials.All(t => t.taskType == "panAlignment" && t.audPan >= 0 && t.audPan <= 1 && TrialGeneration.TargetOption(t, b.cue, opts) == -1),
              "pan-alignment trials: pans in [0, 1], no correct answer");

        Check(PanMap.Isotonic(new[] { 0.1, 0.3, 0.2, 0.4 }, new[] { 1.0, 1, 1, 1 }).Select(x => Math.Round(x, 6)).SequenceEqual(new[] { 0.1, 0.25, 0.25, 0.4 }),
              "pool-adjacent-violators makes the map monotonic");

        var m = new PanMap { mapAzimuthDeg = new[] { -16f, 0f, 16f }, mapPan = new[] { 0.2f, 0.5f, 0.9f } };
        float p1 = m.PanForAzimuth(8f, out bool c1), p2 = m.PanForAzimuth(-24f, out bool c2), p3 = m.PanForAzimuth(30f, out bool c3);
        Check(Math.Abs(p1 - 0.7f) < 1e-6 && !c1 && Math.Abs(p2 - 0.05f) < 1e-6 && c2 && p3 == 1f && c3,
              "interpolation inside the map; extrapolated and flagged outside; clamped to [0, 1]");

        // Simulated observers: true aligned pan(az) and logistic noise in pan; fit must recover it.
        var rng = new Random(11);
        int nSim = 300, usable = 0; double sumErr = 0; int nErr = 0, rangeOk = 0;
        for (int sim = 0; sim < nSim; sim++)
        {
            double bias = (rng.NextDouble() - 0.5) * 0.1, gain = 0.009 + rng.NextDouble() * 0.006, sd = 0.04 + rng.NextDouble() * 0.04;
            Func<double, double> truePan = az => 0.5 + bias + gain * az;
            var data = Simulate(trials, truePan, sd, rng);
            var fit = PanMap.Fit(data, 1);
            if (fit.IsUsable) usable++;
            if (fit.usableRangeDeg >= 16) rangeOk++;
            for (int j = 0; j < fit.lightAzimuthDeg.Length; j++)
                if (fit.pseValid[j]) { sumErr += Math.Abs(fit.psePan[j] - truePan(fit.lightAzimuthDeg[j])); nErr++; }
        }
        double mae = sumErr / Math.Max(1, nErr);
        Check(usable == nSim && mae < 0.03, $"linear observers: {usable}/{nSim} usable maps, mean |PSE error| = {mae:F4} pan units");
        Check(rangeOk >= nSim * 0.95, $"linear observers: usable range reaches +/-16 deg in {rangeOk}/{nSim}");

        // Compressed auditory space: perceived position saturates beyond ~8 deg.
        int narrow = 0;
        for (int sim = 0; sim < 100; sim++)
        {
            Func<double, double> truePan = az => 0.5 + 0.55 * Math.Tanh(az / 6.0);
            var fit = PanMap.Fit(Simulate(trials, truePan, 0.05, rng), 1);
            bool mono = fit.mapPan.Zip(fit.mapPan.Skip(1), (a, c) => c >= a).All(x => x);
            if (mono && (float.IsNaN(fit.usableRangeDeg) || fit.usableRangeDeg < 16)) narrow++;
        }
        Check(narrow >= 95, $"compressed observers: map stays monotonic and reports a usable range under 16 deg ({narrow}/100)");

        var flat = trials.Select(t => new PanAlignmentTrial(t.visAzimuthDeg, t.audPan, true)).ToList();
        var bad = PanMap.Fit(flat, 1);
        Check(!bad.IsUsable && bad.notes.Contains("always answered right"), "always 'right': fit refused with a reason");
    }

    static List<PanAlignmentTrial> Simulate(List<TrialSpec> trials, Func<double, double> truePan, double sd, Random rng)
    {
        var data = new List<PanAlignmentTrial>();
        foreach (var t in trials)
        {
            double pRight = 1.0 / (1.0 + Math.Exp(-(t.audPan - truePan(t.visAzimuthDeg)) / sd));
            data.Add(new PanAlignmentTrial(t.visAzimuthDeg, t.audPan, rng.NextDouble() < pRight));
        }
        return data;
    }

    // ------------------------------------------------------------------ 5

    static void TestStaticAudio()
    {
        var a = new AuditorySettings();
        int fs = 48000;
        double Rms(float[] x, int ch) { double s = 0; int n = x.Length / 2; for (int i = 0; i < n; i++) s += x[2 * i + ch] * x[2 * i + ch]; return Math.Sqrt(s / n); }

        bool ild = true; double minTot = 1e9, maxTot = 0;
        foreach (float pan in new[] { 0.1f, 0.25f, 0.5f, 0.75f, 0.9f })
        {
            var x = AuditoryMotionSynth.GenerateStatic(a, fs, 0.1f, 0.005f, pan, 0f, 1234, out _);
            double l = Rms(x, 0), r = Rms(x, 1);
            double expect = 20 * Math.Log10(Math.Tan(0.5 * Math.PI * pan));
            ild &= Math.Abs(20 * Math.Log10(r / l) - expect) < 0.01;
            double tot = Math.Sqrt(l * l + r * r);
            minTot = Math.Min(minTot, tot); maxTot = Math.Max(maxTot, tot);
        }
        Check(ild, "interaural level difference follows the equal-power pan law");
        Check(20 * Math.Log10(maxTot / minTot) < 0.05, $"overall level constant across pan (spread {20 * Math.Log10(maxTot / minTot):F3} dB)");

        var x0 = AuditoryMotionSynth.GenerateStatic(a, fs, 0.1f, 0.005f, 0.5f, 0f, 99, out _);
        var x3 = AuditoryMotionSynth.GenerateStatic(a, fs, 0.1f, 0.005f, 0.5f, 3f, 99, out _);
        Check(Math.Abs(20 * Math.Log10(Rms(x3, 0) / Rms(x0, 0)) - 3.0) < 0.01, "rove of +3 dB raises the level by 3 dB");

        // Same overall level as the motion stimulus (any coherence).
        double motTot = 0, statTot = 0; int nRep = 40;
        for (int k = 0; k < nRep; k++)
        {
            var mx = AuditoryMotionSynth.Generate(a, fs, 0.7f, 0.5f, 1, 500 + k, out _);
            var sx = AuditoryMotionSynth.GenerateStatic(a, fs, 0.7f, 0.01f, 0.5f, 0f, 900 + k, out _);
            motTot += Rms(mx, 0) * Rms(mx, 0) + Rms(mx, 1) * Rms(mx, 1);
            statTot += Rms(sx, 0) * Rms(sx, 0) + Rms(sx, 1) * Rms(sx, 1);
        }
        double diffDb = 10 * Math.Log10(statTot / motTot);
        Check(Math.Abs(diffDb) < 0.3, $"static burst level matches the motion stimulus ({diffDb:F2} dB)");

        var bp = new AuditorySettings { lowCutHz = 200f, highCutHz = 8000f };
        var xb = AuditoryMotionSynth.GenerateStatic(bp, fs, 0.1f, 0.005f, 0.5f, 0f, 7, out _);
        Check(Math.Abs(20 * Math.Log10(Rms(xb, 0) / Rms(x0, 0))) < 0.3, "band-passed burst keeps the same level");

        int clipped = 0, worst = 0;
        for (int k = 0; k < 300; k++)
        {
            float pan = (float)(k % 11) / 10f;
            AuditoryMotionSynth.GenerateStatic(a, fs, 0.1f, 0.005f, pan, 3f, 3000 + k, out int c);
            if (c > 0) clipped++;
            worst = Math.Max(worst, c);
        }
        Check(clipped == 0, $"no clipping at the default level + 3 dB rove, any pan ({clipped}/300 bursts with any clipped sample, worst {worst} samples)");
        var xs = AuditoryMotionSynth.GenerateStatic(a, fs, 0.1f, 0.005f, 0.5f, 0f, 5, out _);
        Check(xs.Length == 2 * 4800 && Math.Abs(xs[0]) < 1e-6 && Math.Abs(xs[xs.Length - 1]) < 1e-6, "100 ms at 48 kHz = 4800 frames, ramped to zero at both ends");
    }

    // ------------------------------------------------------------------ 6

    static void TestCloud()
    {
        var v = new VisualSettings();
        bool centred = true, allVis = true; double sdSum = 0; int n = 400;
        for (int k = 0; k < n; k++)
        {
            float target = (k % 7 - 3) * 4f;
            var c = RDKCore.StaticCloud(v, 20, target, 0f, 6f, 6f, true, 100 + k);
            centred &= Math.Abs(c.CloudCentroidX - target) < 1e-4;
            allVis &= c.Visible.All(x => x) && c.NTotal == 20;
            sdSum += c.CloudSdX;
            float x0 = c.X[0];
            c.AdvanceTo(9);
            allVis &= c.X[0] == x0 && c.FrameIndex == 9;
        }
        Check(centred, "recentred cloud: mean azimuth exactly equals the target");
        Check(allVis, "all dots visible, no motion across frames");
        double meanSd = sdSum / n;
        Check(meanSd > 5.2 && meanSd < 6.2, $"realised horizontal SD averages {meanSd:F2} deg for SD 6 (n = 20 dots)");
        // Pilot v0 default: 14 deg SD, not recentred. The cloud centre should vary around the target with SD 14/sqrt(20) = 3.13 deg.
        var cfg05 = Presets.All()["03_MotionStatic_PilotV0"].stimulus.staticStim;
        var cents = Enumerable.Range(0, 4000).Select(k => (double)RDKCore.StaticCloud(v, cfg05.cloudDotCount, 5f, 0f, cfg05.cloudSdDeg, cfg05.cloudSdDeg, cfg05.recenterCloud, 7000 + k).CloudCentroidX).ToArray();
        double cm = cents.Average(), csd = Math.Sqrt(cents.Select(x => (x - cm) * (x - cm)).Average());
        double wrongSide = cents.Count(x => x < 0) / (double)cents.Length;
        Check(cfg05.cloudSdDeg == 14f && !cfg05.recenterCloud && Math.Abs(cm - 5) < 0.2 && Math.Abs(csd - 14 / Math.Sqrt(20)) < 0.15,
              $"05 cloud (SD 14, 20 dots, not recentred): centre mean {cm:F2} deg, SD {csd:F2} deg (expected 3.13) for a 5 deg target; centre left of fixation on {wrongSide:P1} of trials");
        var light = RDKCore.StaticCloud(v, 1, 8f, -2f, 0f, 0f, true, 5);
        Check(light.NTotal == 1 && light.X[0] == 8f && light.Y[0] == -2f, "pan-alignment light: one disc at (8, -2) deg");
    }

    // ------------------------------------------------------------------ 7

    static void TestValidator()
    {
        List<string> E(ExperimentConfig c, out List<string> w) { var e = new List<string>(); w = new List<string>(); ConfigValidator.Validate(c, e, w); return e; }
        var cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.stimulus.staticStim.responseMode = "twoIFC";
        Check(E(cfg, out _).Any(x => x.Contains("twoIFC")), "twoIFC rejected (not built in v0)");

        cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.blocks = new[] { cfg.blocks[4] };
        var e1 = E(cfg, out var w1);
        Check(e1.Count == 0 && w1.Any(x => x.Contains("pan map")), "static block with no pan-alignment block: warning, not error");

        cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.blocks[4].azimuthsDeg = new[] { -40f, 0f, 40f };
        Check(E(cfg, out _).Any(x => x.Contains("maxAzimuthDeg")), "azimuth beyond maxAzimuthDeg rejected");

        cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.blocks[4].taskType = "statik";
        Check(E(cfg, out _).Any(x => x.Contains("taskType")), "unknown taskType rejected");

        cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.blocks[4].method = "staircase";
        Check(E(cfg, out _).Any(x => x.Contains("needs method 'constant'")), "static block must use constant stimuli");

        cfg = Presets.All()["03_MotionStatic_PilotV0"];
        cfg.stimulus.staticStim.levelRoveDb = 0f;
        E(cfg, out var w2);
        Check(w2.Any(x => x.Contains("loudness")), "no level rove: loudness-cue warning");
    }

    // ------------------------------------------------------------------ 8

    static void TestSiteGroup()
    {
        Check(SiteGroup.Codes.SequenceEqual(new[] { "V", "Y", "I", "C" }) && SiteGroup.SiteName("i") == "IIT" && SiteGroup.SiteName("C") == "CHUV",
              "sites: V = Vanderbilt, Y = Yale, I = IIT, C = CHUV");
        Check(SiteGroup.Id("V", 1) == "V01" && SiteGroup.Id("y", 12) == "Y12" && SiteGroup.Id("C", 99) == "C99", "group ID: site letter + two-digit group (V01, Y12, C99)");
        Check(!SiteGroup.IsValid("X", 1) && !SiteGroup.IsValid("V", 0) && !SiteGroup.IsValid("V", 100) && SiteGroup.IsValid("v", 5),
              "unknown site letters and groups outside 1-99 rejected");
        string stem = SiteGroup.Stem("V01", 7, 1, "01_Motion_Interleaved_ConstantStimuli", new DateTime(2026, 12, 18, 14, 5, 9));
        Check(stem == "avmotionVR_V01_P007_S1_01_Motion_Interleaved_ConstantStimuli_20261218_140509", "file stem: " + stem);
    }

    // ------------------------------------------------------------------ helpers

    static string Sha256(string s)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")));
    }

    static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "AVMotionVR"))) d = d.Parent;
        if (d == null)
        {
            d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "AVMotionVR"))) d = d.Parent;
        }
        if (d == null) throw new DirectoryNotFoundException("run from inside the vrarAVMotion repo");
        return d.FullName;
    }
}
