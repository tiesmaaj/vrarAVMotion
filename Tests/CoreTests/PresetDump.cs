// PresetDump.cs: dumps every trial list the existing presets and example configs produce (same seeds), using only fields
// that exist before the Pilot v0 changes. The SHA-256 of this text is stored in golden/; it must not change.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using AVMotion;

public static class PresetDump
{
    // The four pre-Pilot-v0 presets under their ORIGINAL names (used as labels, so the golden hash is unchanged)
    // and the names they have had since the renumbering on 2026-12-18.
    static readonly string[] OldPresets = { "01_CRT_Replication", "02_Interleaved_ConstantStimuli", "03_QUEST_then_ThresholdMatchedAV", "04_AV_SOA_TemporalBinding" };
    static readonly Dictionary<string, string> CurrentName = new Dictionary<string, string>
    {
        { "01_CRT_Replication", "05_Motion_CRT_Replication" },
        { "02_Interleaved_ConstantStimuli", "01_Motion_Interleaved_ConstantStimuli" },
        { "03_QUEST_then_ThresholdMatchedAV", "06_Motion_QUEST_then_ThresholdMatchedAV" },
        { "04_AV_SOA_TemporalBinding", "07_Motion_AV_SOA_TemporalBinding" },
    };

    /// Text dump of every trial list the four pre-Pilot-v0 presets and example configs produce.
    public static string Build(string cfgDir)
    {
        var sb = new StringBuilder();
        var presets = Presets.All();
        foreach (var name in OldPresets) DumpConfig("preset:" + name, presets[CurrentName[name]], sb);
        var opts = new JsonSerializerOptions { IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
        foreach (var name in OldPresets)
        {
            var cfg = JsonSerializer.Deserialize<ExperimentConfig>(File.ReadAllText(Path.Combine(cfgDir, CurrentName[name] + ".json")), opts);
            DumpConfig("json:" + name, cfg, sb);
        }
        return sb.ToString().Replace("\r\n", "\n");
    }

    static List<TrialSpec> BuildTrials(BlockConfig b, Dictionary<string, float> thr, Random rng, out string err)
    {
        var mi = typeof(TrialGeneration).GetMethod("BuildBlockTrials");
        if (mi != null)
        {
            object[] a = { b, thr, rng, null };
            var r = (List<TrialSpec>)mi.Invoke(null, a);
            err = (string)a[3];
            return r;
        }
        return TrialGeneration.BuildConstant(b, thr, rng, out err);
    }

    static string Cue(BlockConfig b)
    {
        var mi = typeof(TrialGeneration).GetMethod("EffectiveCue");
        return mi != null ? (string)mi.Invoke(null, new object[] { b }) : b.cue;
    }

    static string T(TrialSpec t, BlockConfig b, float[] opts) =>
        $"{t.modality}|{t.visCoherence:R}|{t.audCoherence:R}|{t.visDirectionDeg:R}|{t.audDirection}|{t.isNoise}|{t.congruent}|{t.FactorLabel}|{t.staircaseIndex}|{t.seed}|{t.repeatCount}" +
        $"|{TrialGeneration.TargetOption(t, Cue(b), opts)}|{TrialGeneration.CuedDirectionDeg(t, Cue(b)):R}|{t.ConditionKey}|{TrialGeneration.DirectionKey(t)}";

    static void DumpConfig(string label, ExperimentConfig cfg, StringBuilder sb)
    {
        var errs = new List<string>(); var warns = new List<string>();
        ConfigValidator.Validate(cfg, errs, warns);
        sb.AppendLine($"=== {label} errors={errs.Count} warnings={warns.Count}");
        foreach (var e in errs) sb.AppendLine("E " + e);
        foreach (var w in warns) sb.AppendLine("W " + w);
        foreach (int participant in new[] { 1, 2, 3, 4, 17 })
        {
            int seed = 1000003 * participant + 12345;
            var plan = TrialGeneration.PlanBlocks(cfg, participant, new Random(seed));
            var opts = TrialGeneration.EffectiveOptions(cfg.response, participant);
            sb.AppendLine($"--- P{participant} plan: " + string.Join(",", plan.Select(p => $"{p.configIndex}:{p.repeatIndex}")) + $" opts {opts[0]}/{opts[1]}");
            var thr = new Dictionary<string, float> { { "A", 0.2f }, { "V", 0.08f } };
            for (int bi = 0; bi < plan.Count; bi++)
            {
                var b = plan[bi].config;
                var brng = new Random(unchecked(seed * 31 + bi * 7919));
                var bs = TrialGeneration.ForBlock(cfg.stimulus, b, null);
                sb.AppendLine($"block {bi} {b.name} method={b.method} cue={Cue(b)} dur={bs.timing.stimulusDurationSec:R} pan={bs.auditory.panStart:R}-{bs.auditory.panEnd:R}");
                if (string.Equals(b.method, "staircase", StringComparison.OrdinalIgnoreCase))
                {
                    var combos = TrialGeneration.FactorCombos(b.factors);
                    int k = b.modalities.Length;
                    var stairs = Enumerable.Range(0, k).Select(j => AdaptiveFactory.Create(b.staircase, brng.Next())).ToArray();
                    for (int t = 0; t < 120 && stairs.Any(x => !x.Done); t++)
                    {
                        var open = Enumerable.Range(0, k).Where(j => !stairs[j].Done).ToList();
                        int sj = open[brng.Next(open.Count)];
                        bool isNoise = brng.NextDouble() < b.staircase.noiseTrialProbability;
                        float v = stairs[sj].Current;
                        var ts = TrialGeneration.AdaptiveTrial(b, sj, v, isNoise, combos, brng);
                        if (!isNoise) stairs[sj].Update((t * 7 + sj) % 3 != 0);
                        sb.AppendLine($"  s{t} {v:R} " + T(ts, b, opts));
                    }
                }
                else
                {
                    var trials = BuildTrials(b, thr, brng, out string err);
                    sb.AppendLine($"  n={trials.Count} err={err}");
                    for (int i = 0; i < trials.Count; i++)
                    {
                        var s2 = TrialGeneration.ForTrial(bs, trials[i]);
                        sb.AppendLine($"  {i} " + T(trials[i], b, opts) + $" soa={s2.av.soaMs:R}");
                    }
                }
            }
        }
    }
}
