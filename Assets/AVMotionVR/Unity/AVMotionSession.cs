// AVMotionSession.cs
// Runs an experiment defined by a JSON experiment file (see ExperimentConfig.cs / README).
//
// Start-up (in the headset, controller-driven): choose experiment file -> site -> group number ->
// participant number -> session number -> (resume an unfinished session?) -> validation ->
// experimenter summary -> run. Site and group form the group ID (e.g. V01) in every data file name;
// the headset remembers the last site and group, and the experimenter confirms them each session.
//
// Trial timeline: fixation (always on) -> optional pre-stimulus jitter -> stimulus (visual and/or
// auditory, with optional A-V SOA) -> response window (fixed, or wait-for-response with deadline)
// -> optional feedback -> optional confidence rating. Responses can be accepted during the stimulus.
//
// Timing: the visual stimulus advances in whole display frames on a schedule anchored at its first
// frame; skipped frames are stepped through (stimulus stays on schedule) and counted per trial.
// Audio is scheduled on the DSP clock for its target time (+ hardware calibration offset).
// RT is measured from the first stimulus onset (visual frame time / audio target time).
//
// Pilot v0 task types (BlockConfig.taskType): "motion" (default, the existing task), "static" (Gaussian dot
// cloud and/or band-passed noise burst left/right of fixation) and "panAlignment" ("was the sound left or
// right of the light?"; fits and saves the participant's pan-to-degree map that static blocks read).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.XR;

namespace AVMotion
{
    public class AVMotionSession : MonoBehaviour
    {
        [Header("Scene references (filled by AVMotion > Build Task Scene)")]
        public Camera headCamera;
        public RDKRenderer rdkRenderer;
        public FixationCross fixation;
        public SyncPatch syncPatch;
        public AudioStimulusPlayer audioPlayer;
        public ResponseInput input;
        public HeadGazeMonitor headGaze;
        public InstructionDisplay display;

        [Header("Editor quick start (skips the in-headset setup menu in Play mode)")]
        public bool skipSetupMenuInEditor = false;
        public string editorConfigFile = "01_Motion_Interleaved_ConstantStimuli.json";
        [Tooltip("Site letter: V = Vanderbilt, Y = Yale, I = IIT, C = CHUV")]
        public string editorSite = "V";
        public int editorGroup = 1;
        public int editorParticipant = 1;
        public int editorSession = 1;

        ExperimentConfig cfg;
        string cfgPath;
        int participant = 1, sessionNum = 1, seed;
        string site = "";                      // site letter (SiteGroup.Codes)
        int group = 1;                         // group number 1-99
        string groupId = "";                   // site + group, e.g. V01
        const string PrefSite = "AVMotion.site", PrefGroup = "AVMotion.group";
        double refreshHz, measuredRefreshHz = double.NaN;
        float[] options;
        Dictionary<string, float> thresholds = new Dictionary<string, float>();
        TrialLogger log;
        EventMarkers events;
        SessionProgress progress;
        AudioClip correctClip, incorrectClip;
        int globalTrial;
        string stem;
        StreamWriter thresholdWriter;
        PanMap panMap;                         // pan-to-degree map for static blocks (this participant)
        string blockPanSource = "";            // logged per trial: participant | linear | guess
        List<PanAlignmentTrial> panTrials;     // responses collected in the current pan-alignment block

        class Outcome
        {
            public int targetOption = -1, responseOption = -1, correct = -1, earlyPresses, confidence = -1;
            public double rtMs = double.NaN, confidenceRtMs = double.NaN;
            public int framesPlanned, framesDisplayed, framesSkipped;
            public double visOnset = double.NaN, visOffset = double.NaN, audTargetRt = double.NaN, audDsp = double.NaN;
            public float audDurSec = float.NaN, soaMs = float.NaN;
            public double window = double.NaN;
            public float headMax; public float gazeMax = float.NaN, gazeValidFrac = float.NaN;
            public bool headFlag, gazeFlag;
            public RDKCore core; public int clipped;
            public float staircaseValue = float.NaN; public int staircaseReversals = -1; public string staircaseType = "";
            public float roveDb = float.NaN;
        }

        class BlockStats
        {
            public int scored, correct;
            public float Accuracy => scored > 0 ? (float)correct / scored : 0f;
        }

        // ================================================================== start-up

        IEnumerator Start()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            rdkRenderer.SetVisible(false);
            fixation.SetVisible(false);
            display.Show("Loading...");
            for (int i = 0; i < 10; i++) yield return null;   // let the XR display start
            refreshHz = DetectRefreshHz();
            ConfigStore.EnsurePresets();

            if (Application.isEditor && skipSetupMenuInEditor)
            {
                cfgPath = Path.Combine(ConfigStore.ConfigDir, editorConfigFile);
                participant = editorParticipant;
                sessionNum = editorSession;
                site = editorSite; group = editorGroup;
                if (!SiteGroup.IsValid(site, group))
                {
                    yield return Fatal($"Editor Site '{editorSite}' / Group {editorGroup} is not valid.\nUse a site letter ({string.Join(", ", SiteGroup.Codes)}) and a group 1-99.");
                    yield break;
                }
                cfg = ConfigStore.Load(cfgPath, out string err);
                if (cfg == null) { yield return Fatal(err); yield break; }
            }
            else
            {
                yield return SetupMenu();
                if (cfg == null) yield break;
            }

            site = SiteGroup.Codes[SiteGroup.SiteIndex(site)];
            groupId = SiteGroup.Id(site, group);

            var errors = new List<string>();
            var warnings = new List<string>();
            ConfigValidator.Validate(cfg, errors, warnings);
            if (errors.Count > 0)
            {
                yield return Fatal("The experiment file has errors:\n\n" + Bullet(errors, 8) + "\n\nFix the .json and restart the app.");
                yield break;
            }

            // Resume?
            int startBlock = 0;
            progress = cfg.session.allowResume ? ConfigStore.LoadProgress(groupId, participant, sessionNum) : null;
            if (progress != null && progress.nextBlock > 0 && progress.nextBlock < progress.totalBlocks &&
                string.Equals(Path.GetFileName(progress.configFile), Path.GetFileName(cfgPath), StringComparison.OrdinalIgnoreCase))
            {
                display.Show($"An unfinished session exists for group {groupId}, participant {participant:D3}, session {sessionNum}.\n" +
                             $"It stopped before block {progress.nextBlock + 1} of {progress.totalBlocks}.\n\nA/X = resume there\nB/Y = start over");
                int choice = 0;
                while (choice == 0) { yield return null; if (input.ContinueDown) choice = 1; else if (input.BackDown) choice = -1; }
                yield return null;
                if (choice == 1) { startBlock = progress.nextBlock; seed = progress.seed; thresholds = progress.Thresholds(); }
                else progress = null;
            }
            else progress = null;

            if (progress == null)
            {
                seed = cfg.session.seed != 0 ? cfg.session.seed
                     : (unchecked(participant * 73856093 ^ sessionNum * 19349663 ^ Environment.TickCount) & 0x7fffffff) | 1;
                progress = new SessionProgress { configFile = Path.GetFileName(cfgPath), groupId = groupId, participant = participant, session = sessionNum, seed = seed };
            }

            List<PlannedBlock> plan = TrialGeneration.PlanBlocks(cfg, participant, new System.Random(seed));
            progress.totalBlocks = plan.Count;
            options = TrialGeneration.EffectiveOptions(cfg.response, participant);
            headGaze.useEyeTracking = cfg.monitoring.useEyeTracking;

            string cfgName = SafeName(Path.GetFileNameWithoutExtension(cfgPath));
            stem = SiteGroup.Stem(groupId, participant, sessionNum, cfgName, DateTime.Now);
            Directory.CreateDirectory(ConfigStore.DataDir);
            log = new TrialLogger(ConfigStore.DataDir, stem);
            events = new EventMarkers(ConfigStore.DataDir, stem, cfg.eeg);
            thresholdWriter = new StreamWriter(Path.Combine(ConfigStore.DataDir, stem + "_thresholds.csv"), false, new UTF8Encoding(false));
            thresholdWriter.WriteLine("block_index,block_name,key,threshold,procedure,trials,reversals");
            thresholdWriter.Flush();
            File.Copy(cfgPath, Path.Combine(ConfigStore.DataDir, stem + "_config.json"), true);

            int fs = audioPlayer.SampleRate;
            var fb = cfg.feedback;
            correctClip = audioPlayer.MakeClip("fb_correct", AuditoryMotionSynth.Tone(fs, fb.correctToneHz, fb.toneDurationSec, 0.005f, fb.toneGain));
            incorrectClip = audioPlayer.MakeClip("fb_incorrect", AuditoryMotionSynth.Tone(fs, fb.incorrectToneHz, fb.toneDurationSec, 0.005f, fb.toneGain));

            // Experimenter summary (also measures the real frame rate).
            var sb = new StringBuilder();
            sb.AppendLine($"<b>{cfg.name}</b>  ({Path.GetFileName(cfgPath)})");
            sb.AppendLine($"Site {site} ({SiteGroup.SiteName(site)}), group {groupId}");
            sb.AppendLine($"Participant {participant:D3}, session {sessionNum}, seed {seed}");
            sb.AppendLine($"{plan.Count} blocks: " + string.Join(" > ", plan.Select(p => p.config.name)));
            if (startBlock > 0) sb.AppendLine($"Resuming at block {startBlock + 1}.");
            sb.AppendLine($"Refresh {refreshHz:F1} Hz | audio {fs} Hz | response: L={options[0]:F0} deg, R={options[1]:F0} deg");
            if (plan.Any(pb => TrialGeneration.TaskType(pb.config) == "static"))
            {
                var pm = ConfigStore.LoadPanMap(groupId, participant);
                bool aligns = plan.Any(pb => TrialGeneration.TaskType(pb.config) == "panAlignment");
                sb.AppendLine(pm != null && pm.IsUsable
                    ? $"Pan map {groupId} P{participant:D3}: saved {pm.createdAt.Split('T')[0]}, usable range +/-{pm.usableRangeDeg:F0} deg" + (aligns ? " (the pan-alignment block will replace it)" : "")
                    : aligns ? "Pan map: made by the pan-alignment block in this session" : $"Pan map: NONE for {groupId} participant {participant:D3}; static blocks with sound will be skipped");
            }
            if (warnings.Count > 0) sb.AppendLine("\nWarnings:\n" + Bullet(warnings, 5));
            sb.AppendLine("\nA/X: begin");
            display.Show(sb.ToString());
            var dts = new List<float>();
            while (true)
            {
                yield return null;
                dts.Add(Time.unscaledDeltaTime);
                if (input.ContinueDown) break;
            }
            yield return null;
            if (dts.Count > 30) { dts.Sort(); measuredRefreshHz = 1.0 / dts[dts.Count / 2]; }
            WriteSessionInfo(plan, warnings, startBlock);
            Debug.Log($"[AVMotion] {stem}: refresh {refreshHz:F2} Hz (measured {measuredRefreshHz:F2}), seed {seed}");

            yield return Message(cfg.session.welcomeText);
            for (int bi = startBlock; bi < plan.Count; bi++)
            {
                yield return RunBlock(plan[bi], bi, plan.Count);
                progress.nextBlock = bi + 1;
                progress.thresholdKeys = thresholds.Keys.ToArray();
                progress.thresholdValues = thresholds.Values.ToArray();
                ConfigStore.SaveProgress(progress);
            }

            fixation.SetVisible(false);
            rdkRenderer.SetVisible(false);
            display.Show(cfg.session.endText);
            events.Send(EventCode.Message, "session_end", Time.realtimeSinceStartupAsDouble);
            CloseFiles();
        }

        void OnDestroy() { CloseFiles(); }

        void CloseFiles()
        {
            log?.Dispose(); log = null;
            events?.Dispose(); events = null;
            thresholdWriter?.Dispose(); thresholdWriter = null;
        }

        IEnumerator SetupMenu()
        {
            string[] files = ConfigStore.List();
            if (files.Length == 0) { yield return Fatal("No experiment files in\n" + ConfigStore.ConfigDir); yield break; }
            // Start on the default experiment file (editorConfigFile) if it exists, otherwise the first file.
            int idx = Math.Max(0, Array.FindIndex(files, f => string.Equals(Path.GetFileName(f), editorConfigFile, StringComparison.OrdinalIgnoreCase)));
            while (true)
            {
                display.Show("<b>EXPERIMENTER SETUP</b>\n\nExperiment file " + (idx + 1) + " of " + files.Length + ":\n<b>" +
                             Path.GetFileNameWithoutExtension(files[idx]) + "</b>\n\nThumbstick left/right: change\nA/X: select");
                yield return null;
                if (input.StickXDown != 0) idx = (idx + input.StickXDown + files.Length) % files.Length;
                if (input.ContinueDown) break;
            }
            yield return null;
            cfgPath = files[idx];
            cfg = ConfigStore.Load(cfgPath, out string err);
            if (cfg == null) { yield return Fatal(err); yield break; }

            // Site: starts on the site this headset used last (if any); the experimenter must confirm it.
            int si = SiteGroup.SiteIndex(PlayerPrefs.GetString(PrefSite, ""));
            int nSites = SiteGroup.Codes.Length;
            while (true)
            {
                string cur = si >= 0 ? $"<size=150%>{SiteGroup.Codes[si]}</size>\n{SiteGroup.Names[si]}" : "<size=150%>-</size>\n(choose a site)";
                string list = string.Join("   ", SiteGroup.Codes.Select((c, k) => $"{c} = {SiteGroup.Names[k]}"));
                display.Show($"<b>Site</b>\n\n{cur}\n\n{list}\n\nThumbstick left/right: change\nA/X: confirm");
                yield return null;
                if (input.StickXDown != 0) si = si < 0 ? (input.StickXDown > 0 ? 0 : nSites - 1) : (si + input.StickXDown + nSites) % nSites;
                if (input.ContinueDown && si >= 0) break;
            }
            yield return null;
            site = SiteGroup.Codes[si];

            // Group number: starts on the last one used on this headset.
            int g = Mathf.Clamp(PlayerPrefs.GetInt(PrefGroup, 1), SiteGroup.MinGroup, SiteGroup.MaxGroup);
            while (true)
            {
                display.Show($"<b>Group number</b>\n\n<size=150%>{SiteGroup.Id(site, g)}</size>\n\nChange the group only when the task version changes.\n\nThumbstick left/right: -1 / +1\nup/down: +10 / -10\nA/X: confirm");
                yield return null;
                g = Mathf.Clamp(g + input.StickXDown + 10 * input.StickYDown, SiteGroup.MinGroup, SiteGroup.MaxGroup);
                if (input.ContinueDown) break;
            }
            yield return null;
            group = g;
            PlayerPrefs.SetString(PrefSite, site);
            PlayerPrefs.SetInt(PrefGroup, group);
            PlayerPrefs.Save();

            int p = participant;
            while (true)
            {
                display.Show($"<b>Participant number</b>\n\n<size=150%>{p:D3}</size>\n\nThumbstick left/right: -1 / +1\nup/down: +10 / -10\nA/X: confirm");
                yield return null;
                p = Mathf.Clamp(p + input.StickXDown + 10 * input.StickYDown, 0, 999);
                if (input.ContinueDown) break;
            }
            yield return null;
            participant = p;

            int s = sessionNum;
            while (true)
            {
                display.Show($"<b>Session number</b>\n\n<size=150%>{s}</size>\n\nThumbstick left/right: -1 / +1\nA/X: confirm");
                yield return null;
                s = Mathf.Clamp(s + input.StickXDown, 1, 99);
                if (input.ContinueDown) break;
            }
            yield return null;
            sessionNum = s;
        }

        IEnumerator Fatal(string msg)
        {
            rdkRenderer.SetVisible(false);
            fixation.SetVisible(false);
            display.Show("<b>Cannot start</b>\n\n" + msg);
            Debug.LogError("[AVMotion] " + msg);
            while (true) yield return null;
        }

        IEnumerator Message(string text)
        {
            fixation.SetVisible(false);
            rdkRenderer.SetVisible(false);
            display.Show(text);
            events?.Send(EventCode.Message, "message", Time.realtimeSinceStartupAsDouble);
            float shownAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - shownAt < 1.0f) yield return null;   // avoid accidental skips
            while (!input.ContinueDown) yield return null;
            display.Hide();
            fixation.SetVisible(true);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.0f) yield return null;       // settle on fixation
        }

        // ================================================================== blocks

        IEnumerator RunBlock(PlannedBlock pb, int bi, int nBlocks)
        {
            BlockConfig b = pb.config;
            StimulusSettings bs = TrialGeneration.ForBlock(cfg.stimulus, b, null);
            if (headCamera != null)
            {
                headCamera.clearFlags = CameraClearFlags.SolidColor;
                headCamera.backgroundColor = ColorUtil.Parse(bs.visual.backgroundColor, Color.black);
            }
            fixation.Configure(bs.visual);
            syncPatch.Configure(cfg.eeg, bs.visual.viewingDistanceM);

            int attempt = 0;
            BlockStats stats;
            do
            {
                var brng = new System.Random(unchecked(seed * 31 + bi * 7919 + attempt * 104729));
                yield return Message(attempt > 0 ? "Let's practise once more.\n\n" + b.instructions : b.instructions);
                events.Send(EventCode.BlockStart, $"{bi}|{b.name}|attempt={attempt}", Time.realtimeSinceStartupAsDouble);
                stats = new BlockStats();
                if (string.Equals(b.method, "staircase", StringComparison.OrdinalIgnoreCase))
                    yield return RunAdaptiveBlock(b, bs, bi, attempt, brng, stats);
                else
                    yield return RunConstantBlock(b, bs, bi, attempt, brng, stats);
                events.Send(EventCode.BlockEnd, $"{bi}|{b.name}|accuracy={stats.Accuracy:F3}", Time.realtimeSinceStartupAsDouble);
                attempt++;
            } while (b.isPractice && b.practiceCriterion > 0f && stats.Accuracy < b.practiceCriterion && attempt < b.maxPracticeRepeats);

            if (bi + 1 < nBlocks) yield return Message("End of this block. Take a short break.\n\nPress A or X to continue.");
        }

        IEnumerator RunConstantBlock(BlockConfig b, StimulusSettings bs, int bi, int attempt, System.Random brng, BlockStats stats)
        {
            // Motion blocks: identical to TrialGeneration.BuildConstant (same random draws).
            List<TrialSpec> trials = TrialGeneration.BuildBlockTrials(b, thresholds, brng, out string err);
            string task = TrialGeneration.TaskType(b);
            blockPanSource = task == "panAlignment" ? "guess" : task == "audioPan" ? "direct" : "";
            if (err == null && task == "static" && trials.Any(t => t.HasAuditory))
            {
                if (!TryGetPanMap(bs.staticStim, out PanMap map, out string why)) err = why;
                else
                {
                    int outside = TrialGeneration.ApplyPanMap(trials, map);
                    blockPanSource = map.source;
                    events.Send(EventCode.Message, $"panmap|source={map.source}|outside_range_trials={outside}", Time.realtimeSinceStartupAsDouble);
                    if (outside > 0) Debug.LogWarning($"[AVMotion] {outside} static trials lie outside the pan map's measured range (pan extrapolated/clamped).");
                }
            }
            if (err != null)
            {
                yield return Message($"Block '{b.name}' was skipped:\n{err}\n\n(Experimenter: check the experiment file.)\nPress A or X.");
                yield break;
            }
            if (task == "panAlignment") panTrials = new List<PanAlignmentTrial>();
            var queue = new List<TrialSpec>(trials);
            for (int i = 0; i < queue.Count; i++)
            {
                TrialSpec ts = queue[i];
                var o = new Outcome();
                StimulusSettings s = TrialGeneration.ForTrial(bs, ts);
                yield return RunTrial(ts, s, b, o, brng);
                Score(o, stats);
                Log(bi, b, attempt, i + 1, ts, s, o);
                if (task == "panAlignment" && o.responseOption >= 0)
                    panTrials.Add(new PanAlignmentTrial(ts.visAzimuthDeg, ts.audPan, IsRightOption(o.responseOption)));
                if (cfg.monitoring.repeatFlaggedTrials && (o.headFlag || o.gazeFlag) && ts.repeatCount < cfg.monitoring.maxRepeatsPerTrial)
                    queue.Add(ts.CopyForRepeat(brng.Next()));
                if (b.breakEvery > 0 && (i + 1) % b.breakEvery == 0 && i + 1 < queue.Count)
                    yield return Message("Take a short break.\n\nPress A or X to continue.");
            }
            if (task == "panAlignment" && !b.isPractice) yield return FinishPanAlignment(bi, b);
        }

        bool IsRightOption(int option) => Math.Cos(options[option] * Math.PI / 180.0) > 0;

        bool TryGetPanMap(StaticStimSettings st, out PanMap map, out string why)
        {
            why = null; map = null;
            if (string.Equals(st.panMapSource, "linear", StringComparison.OrdinalIgnoreCase))
            {
                map = PanMap.Linear(st.linearPanRangeDeg);
                return true;
            }
            if (panMap != null && panMap.IsUsable) { map = panMap; return true; }
            var loaded = ConfigStore.LoadPanMap(groupId, participant);
            if (loaded != null && loaded.IsUsable) { panMap = loaded; map = loaded; return true; }
            why = $"No usable pan map for {groupId} participant {participant:D3}.\nRun the pan-alignment block first\n(or set staticStim.panMapSource to \"linear\" for testing only).";
            return false;
        }

        /// Fits the pan-alignment responses, saves the map with this session's data and (if usable) as the
        /// participant's current map, which later static blocks read.
        IEnumerator FinishPanAlignment(int bi, BlockConfig b)
        {
            var map = PanMap.Fit(panTrials, participant);
            map.groupId = groupId;
            map.createdAt = DateTime.Now.ToString("o");
            map.configFile = Path.GetFileName(cfgPath);
            ConfigStore.SavePanMap(map, Path.Combine(ConfigStore.DataDir, stem + $"_panmap_block{bi}.json"));
            string range = float.IsNaN(map.usableRangeDeg) ? "NaN" : map.usableRangeDeg.ToString("F1", CultureInfo.InvariantCulture);
            events.Send(EventCode.Message, $"panmap_fit|usable={map.IsUsable}|range_deg={range}|{map.notes}", Time.realtimeSinceStartupAsDouble);
            Debug.Log($"[AVMotion] Pan alignment: usable={map.IsUsable}, range +/-{range} deg. {map.notes}");
            if (map.IsUsable)
            {
                ConfigStore.SavePanMap(map, ConfigStore.PanMapPath(groupId, participant));
                panMap = map;
            }
            else
                yield return Message("Calibration could not be completed.\n\n(Experimenter: the pan-alignment fit failed; see the _panmap file. Static blocks with sound will be skipped.)\n\nPress A or X.");
        }

        IEnumerator RunAdaptiveBlock(BlockConfig b, StimulusSettings bs, int bi, int attempt, System.Random brng, BlockStats stats)
        {
            var combos = TrialGeneration.FactorCombos(b.factors);
            int k = b.modalities.Length;
            var stairs = new IAdaptive[k];
            for (int j = 0; j < k; j++) stairs[j] = AdaptiveFactory.Create(b.staircase, brng.Next());

            int t = 0;
            while (stairs.Any(x => !x.Done))
            {
                var open = Enumerable.Range(0, k).Where(j => !stairs[j].Done).ToList();
                int sj = open[brng.Next(open.Count)];
                bool isNoise = brng.NextDouble() < b.staircase.noiseTrialProbability;
                float value = stairs[sj].Current;
                TrialSpec ts = TrialGeneration.AdaptiveTrial(b, sj, value, isNoise, combos, brng);
                StimulusSettings s = TrialGeneration.ForTrial(bs, ts);
                var o = new Outcome();
                yield return RunTrial(ts, s, b, o, brng);
                if (!isNoise) stairs[sj].Update(o.correct == 1);   // no response counts as incorrect
                o.staircaseValue = value;
                o.staircaseReversals = stairs[sj].Reversals;
                o.staircaseType = b.staircase.type;
                Score(o, stats);
                Log(bi, b, attempt, ++t, ts, s, o);
                if (b.breakEvery > 0 && t % b.breakEvery == 0 && stairs.Any(x => !x.Done))
                    yield return Message("Take a short break.\n\nPress A or X to continue.");
            }

            for (int j = 0; j < k; j++)
            {
                string key = (b.staircase.thresholdKeyPrefix ?? "") + b.modalities[j].ToUpperInvariant();
                float thr = stairs[j].ThresholdEstimate();
                thresholdWriter.WriteLine(string.Join(",", bi, TrialLogger.Format(b.name), key, TrialLogger.Format(thr),
                    TrialLogger.Format(stairs[j].Describe()), stairs[j].Trials, stairs[j].Reversals));
                thresholdWriter.Flush();
                events.Send(EventCode.Message, $"threshold|{key}|{thr.ToString("R", CultureInfo.InvariantCulture)}", Time.realtimeSinceStartupAsDouble);
                if (b.staircase.saveThreshold && !b.isPractice && !float.IsNaN(thr)) thresholds[key] = thr;
            }
        }

        static void Score(Outcome o, BlockStats stats)
        {
            if (o.targetOption < 0) return;
            stats.scored++;
            if (o.correct == 1) stats.correct++;
        }

        // ================================================================== trial

        IEnumerator RunTrial(TrialSpec ts, StimulusSettings s, BlockConfig b, Outcome o, System.Random rng)
        {
            VisualSettings v = s.visual; AuditorySettings a = s.auditory; TimingSettings tm = s.timing;
            double fp = 1.0 / refreshHz;
            bool hasV = ts.HasVisual, hasA = ts.HasAuditory;
            bool staticLike = !ts.IsMotion;
            StaticStimSettings st = s.staticStim;
            o.targetOption = TrialGeneration.TargetOption(ts, TrialGeneration.EffectiveCue(b), options);
            string label = $"{b.name}|{ts.modality}|noise={ts.isNoise}|vc={ts.visCoherence:R}|vd={ts.visDirectionDeg:R}|ac={ts.audCoherence:R}|ad={ts.audDirection}|{ts.FactorLabel}";
            if (staticLike) label += $"|task={ts.taskType}|vaz={ts.visAzimuthDeg:R}|aaz={ts.audAzimuthDeg:R}|pan={ts.audPan:R}";

            // ---- prepare stimuli
            AudioClip clip = null;
            float durV = staticLike ? st.durationSec : tm.stimulusDurationSec;
            float durA = staticLike ? st.durationSec : (a.durationSec > 0f ? a.durationSec : tm.stimulusDurationSec);
            if (hasA)
            {
                o.audDurSec = durA;
                float[] samples;
                if (staticLike)
                {
                    o.roveDb = TrialGeneration.StaticRoveDb(ts.seed, st.levelRoveDb);
                    float pan = float.IsNaN(ts.audPan) ? 0.5f : ts.audPan;
                    samples = AuditoryMotionSynth.GenerateStatic(a, audioPlayer.SampleRate, durA, st.rampSec, pan, o.roveDb,
                                                                 unchecked(ts.seed ^ 0x5bd1e995), out o.clipped);
                }
                else
                    samples = AuditoryMotionSynth.Generate(a, audioPlayer.SampleRate, durA, ts.audCoherence, ts.audDirection,
                                                           unchecked(ts.seed ^ 0x5bd1e995), out o.clipped);
                clip = audioPlayer.MakeClip("stim", samples);
            }
            if (hasV)
            {
                if (staticLike)
                {
                    // Static cloud / pan-alignment light: positions are absolute (re fixation), so no aperture offset.
                    bool light = ts.taskType == "panAlignment";
                    VisualSettings vr = v.Clone();
                    vr.apertureCenterAzDeg = 0f; vr.apertureCenterElDeg = 0f;
                    if (light) vr.dotDiameterDeg = st.lightSizeDeg;
                    float sdY = st.cloudSdYDeg > 0f ? st.cloudSdYDeg : st.cloudSdDeg;
                    o.core = light
                        ? RDKCore.StaticCloud(vr, 1, ts.visAzimuthDeg, st.lightElevationDeg, 0f, 0f, true, ts.seed)
                        : RDKCore.StaticCloud(vr, st.cloudDotCount, ts.visAzimuthDeg, 0f, st.cloudSdDeg, sdY, st.recenterCloud, ts.seed);
                    rdkRenderer.Bind(o.core, vr);
                }
                else
                {
                    o.core = new RDKCore(v, refreshHz, ts.visCoherence, ts.visDirectionDeg, !ts.isNoise, ts.seed);
                    rdkRenderer.Bind(o.core, v);
                }
                o.framesPlanned = Mathf.Max(1, Mathf.RoundToInt((float)(durV * refreshHz)));
            }
            rdkRenderer.SetVisible(false);
            fixation.SetVisible(true);
            fixation.ResetColor();
            events.Send(EventCode.TrialStart, label, Time.realtimeSinceStartupAsDouble);

            // ---- pre-stimulus fixation
            double pre = tm.preStimulusMinSec + rng.NextDouble() * Math.Max(0, tm.preStimulusMaxSec - tm.preStimulusMinSec);
            double preEnd = Time.realtimeSinceStartupAsDouble + pre;
            while (Time.realtimeSinceStartupAsDouble < preEnd)
            {
                yield return null;
                if (input.AnyResponseDown) o.earlyPresses++;
            }
            yield return null;

            // ---- schedule
            double soa = hasV && hasA ? s.av.soaMs / 1000.0 : 0.0;
            if (hasV && hasA) o.soaMs = s.av.soaMs;
            double t0 = Time.realtimeSinceStartupAsDouble + tm.scheduleLeadSec + Math.Max(0.0, -soa);
            double visTarget = t0, audTarget = t0 + soa;
            if (hasA)
            {
                o.audTargetRt = audTarget;
                o.audDsp = audioPlayer.Clock.RealtimeToDsp(audTarget) + tm.avOffsetCalibrationMs / 1000.0 - a.leadSilenceSec;
                audioPlayer.ScheduleStimulus(clip, o.audDsp);
            }
            if (!tm.waitForResponse)
                o.window = tm.responseWindowMinSec + rng.NextDouble() * Math.Max(0, tm.responseWindowMaxSec - tm.responseWindowMinSec);

            bool visStarted = false, visDone = !hasV, audStarted = false, audDone = !hasA, monitoring = false, feedbackDone = false;
            int frameIdx = 0, patchFrames = 0, gazeFrames = 0, gazeValid = 0;
            Quaternion head0 = Quaternion.identity;
            double stimEnd = double.NaN, windowEnd = double.NaN, postEnd = double.NaN;

            while (true)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;

                // visual
                if (hasV && !visStarted && now >= visTarget - 0.5 * fp)
                {
                    visStarted = true;
                    o.visOnset = now;
                    rdkRenderer.SetVisible(true);
                    o.framesDisplayed = 1;
                    if (cfg.eeg.syncPatch) { syncPatch.Set(true); patchFrames = 1; }
                    events.Send(EventCode.VisualOn, label, now);
                }
                else if (visStarted && !visDone)
                {
                    int target = (int)Math.Round((now - o.visOnset) * refreshHz);
                    if (target >= o.framesPlanned)
                    {
                        visDone = true;
                        rdkRenderer.SetVisible(false);
                        o.visOffset = now;
                        events.Send(EventCode.VisualOff, label, now);
                    }
                    else if (target > frameIdx)
                    {
                        o.core.AdvanceTo(target);
                        rdkRenderer.Refresh();
                        o.framesSkipped += target - frameIdx - 1;
                        o.framesDisplayed++;
                        frameIdx = target;
                    }
                }

                // auditory (follows its DSP schedule)
                if (hasA && !audStarted && now >= audTarget - 0.5 * fp)
                {
                    audStarted = true;
                    events.Send(EventCode.AudioOn, label, audTarget);
                    if (!hasV && cfg.eeg.syncPatch && cfg.eeg.syncPatchOnAudioOnly) { syncPatch.Set(true); patchFrames = 1; }
                }
                if (hasA && audStarted && !audDone && now >= audTarget + durA + Math.Max(0.0, tm.avOffsetCalibrationMs / 1000.0))
                {
                    audDone = true;
                    events.Send(EventCode.AudioOff, label, audTarget + durA);
                }

                // photodiode patch
                if (syncPatch.IsOn)
                {
                    patchFrames++;
                    bool markEnded = hasV ? visDone : audDone;
                    if ((cfg.eeg.syncPatchFrames > 0 && patchFrames > cfg.eeg.syncPatchFrames) || markEnded) syncPatch.Set(false);
                }

                // head / gaze monitoring while the stimulus is on
                bool stimActive = (visStarted && !visDone) || (audStarted && !audDone);
                if (stimActive)
                {
                    if (!monitoring) { monitoring = true; head0 = headGaze.HeadRotation; }
                    o.headMax = Mathf.Max(o.headMax, Quaternion.Angle(head0, headGaze.HeadRotation));
                    gazeFrames++;
                    if (headGaze.TryGetGazeEccentricityDeg(out float g))
                    {
                        gazeValid++;
                        o.gazeMax = float.IsNaN(o.gazeMax) ? g : Mathf.Max(o.gazeMax, g);
                    }
                }

                bool started = visStarted || audStarted;
                if (double.IsNaN(stimEnd) && visDone && audDone)
                {
                    stimEnd = now;
                    windowEnd = tm.waitForResponse
                        ? (tm.responseDeadlineSec > 0 ? now + tm.responseDeadlineSec : double.PositiveInfinity)
                        : now + o.window;
                }
                bool ended = !double.IsNaN(stimEnd);

                // responses (first valid press only)
                if (input.AnyResponseDown)
                {
                    if (!started) o.earlyPresses++;
                    else if (o.responseOption < 0)
                    {
                        if (ended || tm.allowResponseDuringStimulus)
                        {
                            o.responseOption = input.OptionDown;
                            o.rtMs = (input.LastPressRealtime - OnsetRef(hasV, hasA, o)) * 1000.0;
                            events.Send(EventCode.Response, $"option={o.responseOption}|rt_ms={o.rtMs:F1}", input.LastPressRealtime);
                        }
                        else o.earlyPresses++;
                    }
                }

                // feedback (after stimulus offset so it never overlaps the stimulus)
                if (b.feedback && !feedbackDone && ended && o.responseOption >= 0 && o.targetOption >= 0)
                {
                    GiveFeedback(o.responseOption == o.targetOption);
                    feedbackDone = true;
                }

                // end of trial
                if (ended)
                {
                    if (tm.waitForResponse && o.responseOption >= 0)
                    {
                        if (double.IsNaN(postEnd)) postEnd = now + tm.postResponseSec;
                        if (now >= postEnd) break;
                    }
                    else if (now >= windowEnd) break;
                }
            }

            if (b.feedback && !feedbackDone && o.targetOption >= 0) GiveFeedback(false);   // no response
            o.correct = o.targetOption < 0 ? -1 : (o.responseOption == o.targetOption ? 1 : 0);
            o.headFlag = o.headMax > cfg.monitoring.headRotationFlagDeg;
            o.gazeFlag = !float.IsNaN(o.gazeMax) && o.gazeMax > cfg.monitoring.gazeFlagDeg;
            o.gazeValidFrac = headGaze.useEyeTracking && gazeFrames > 0 ? (float)gazeValid / gazeFrames : float.NaN;
            syncPatch.Set(false);

            if (cfg.response.collectConfidence && o.responseOption >= 0) yield return Confidence(o);

            audioPlayer.StopStimulus();
            if (clip != null) Destroy(clip);
            events.Send(EventCode.TrialEnd, label, Time.realtimeSinceStartupAsDouble);
        }

        static double OnsetRef(bool hasV, bool hasA, Outcome o)
        {
            if (hasV && hasA) return double.IsNaN(o.visOnset) ? o.audTargetRt : Math.Min(o.visOnset, o.audTargetRt);
            return hasV ? o.visOnset : o.audTargetRt;
        }

        void GiveFeedback(bool correct)
        {
            audioPlayer.PlayFeedback(correct ? correctClip : incorrectClip);
            events.Send(EventCode.Feedback, correct ? "correct" : "incorrect", Time.realtimeSinceStartupAsDouble);
            if (cfg.feedback.fixationColorFeedback) StartCoroutine(FlashFixation(correct));
        }

        IEnumerator FlashFixation(bool correct)
        {
            fixation.SetColor(correct ? Color.green : new Color(1f, 0.3f, 0.3f));
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < cfg.feedback.fixationFeedbackSec) yield return null;
            fixation.ResetColor();
        }

        IEnumerator Confidence(Outcome o)
        {
            var r = cfg.response;
            int n = Mathf.Max(2, r.confidenceLevels);
            int sel = (n + 1) / 2;
            double t0 = Time.realtimeSinceStartupAsDouble;
            fixation.SetVisible(false);
            while (true)
            {
                var sb = new StringBuilder(r.confidencePrompt + "\n\n");
                for (int i = 1; i <= n; i++) sb.Append(i == sel ? $"<b><u>[{i}]</u></b>  " : $" {i}   ");
                sb.Append("\n\nlow  →  high");
                display.Show(sb.ToString());
                yield return null;
                sel = Mathf.Clamp(sel + input.StickXDown, 1, n);
                if (input.ContinueDown) { o.confidence = sel; o.confidenceRtMs = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0; break; }
                if (r.confidenceTimeoutSec > 0 && Time.realtimeSinceStartupAsDouble - t0 > r.confidenceTimeoutSec) break;
            }
            display.Hide();
            fixation.SetVisible(true);
            yield return null;
        }

        // ================================================================== logging

        void Log(int bi, BlockConfig b, int attempt, int trialInBlock, TrialSpec ts, StimulusSettings s, Outcome o)
        {
            globalTrial++;
            var c = o.core;
            var v = s.visual; var a = s.auditory; var st = s.staticStim;
            string effCue = TrialGeneration.EffectiveCue(b);
            double cued = TrialGeneration.CuedDirectionDeg(ts, effCue);
            bool staticLike = !ts.IsMotion;
            var row = new Row()
                .Add("participant", participant).Add("session", sessionNum).Add("config", Path.GetFileNameWithoutExtension(cfgPath))
                .Add("block_index", bi).Add("block_name", b.name).Add("method", b.method).Add("is_practice", b.isPractice).Add("practice_attempt", attempt)
                .Add("cue", b.cue).Add("trial_in_block", trialInBlock).Add("global_trial", globalTrial).Add("repeat_count", ts.repeatCount)
                .Add("modality", ts.modality).Add("is_noise", ts.isNoise).Add("congruent", ts.congruent)
                .Add("vis_coherence", ts.HasVisual && !staticLike ? ts.visCoherence : float.NaN).Add("vis_direction_deg", ts.HasVisual && !ts.isNoise ? ts.visDirectionDeg : float.NaN)
                .Add("aud_coherence", ts.HasAuditory && !staticLike ? ts.audCoherence : float.NaN).Add("aud_direction", ts.audDirection)
                .Add("factors", ts.FactorLabel)
                .Add("cued_direction_deg", cued)
                .Add("target_option", o.targetOption).Add("target_direction_deg", o.targetOption >= 0 ? options[o.targetOption] : float.NaN)
                .Add("response_option", o.responseOption).Add("response_direction_deg", o.responseOption >= 0 ? options[o.responseOption] : float.NaN)
                .Add("correct", o.correct).Add("rt_ms", o.rtMs).Add("early_presses", o.earlyPresses)
                .Add("confidence", o.confidence).Add("confidence_rt_ms", o.confidenceRtMs)
                .Add("staircase_index", ts.staircaseIndex).Add("staircase_type", o.staircaseType).Add("staircase_value", o.staircaseValue).Add("staircase_reversals", o.staircaseReversals)
                .Add("seed", ts.seed).Add("refresh_hz", refreshHz)
                .Add("frames_planned", o.framesPlanned).Add("frames_displayed", o.framesDisplayed).Add("frames_skipped", o.framesSkipped)
                .Add("vis_onset_s", o.visOnset).Add("vis_duration_ms", (o.visOffset - o.visOnset) * 1000.0)
                .Add("aud_target_s", o.audTargetRt).Add("aud_dsp_s", o.audDsp).Add("aud_duration_ms", o.audDurSec * 1000f).Add("soa_ms", o.soaMs)
                .Add("rdk_n_field", c != null ? c.NTotal : 0).Add("rdk_signal_slots", c != null ? c.SignalCountTotal : 0)
                .Add("rdk_mean_visible", c != null ? c.MeanVisibleDots : double.NaN).Add("rdk_visible_signal_frac", c != null ? c.MeanVisibleSignalFraction : double.NaN)
                .Add("rdk_rebirths", c != null ? c.Rebirths : 0)
                .Add("speed_deg_s", v.speedDegPerSec).Add("aperture_shape", v.apertureShape).Add("aperture_deg", v.apertureDiameterDeg)
                .Add("aperture_az_deg", v.apertureCenterAzDeg).Add("aperture_el_deg", v.apertureCenterElDeg)
                .Add("dot_deg", v.dotDiameterDeg).Add("lifetime_s", v.dotLifetimeSec).Add("algorithm", v.algorithm).Add("noise_type", v.noiseType).Add("signal_selection", v.signalSelection)
                .Add("aud_level_db", a.levelDb).Add("aud_pan_start", a.panStart).Add("aud_pan_end", a.panEnd).Add("aud_pan_law", a.panLaw)
                .Add("aud_low_cut_hz", a.lowCutHz).Add("aud_high_cut_hz", a.highCutHz).Add("aud_clipped_samples", o.clipped)
                .Add("response_window_s", o.window)
                .Add("head_rot_max_deg", o.headMax).Add("head_flag", o.headFlag)
                .Add("gaze_max_ecc_deg", o.gazeMax).Add("gaze_valid_frac", o.gazeValidFrac).Add("gaze_flag", o.gazeFlag)
                // Pilot v0 columns (appended so existing analysis code keeps working)
                .Add("task_type", ts.taskType).Add("report", b.report ?? "").Add("cue_effective", effCue)
                .Add("s_A", ts.CueValueA).Add("s_V", ts.CueValueV).Add("cue_unit", ts.CueUnit)
                .Add("vis_azimuth_deg", ts.visAzimuthDeg).Add("aud_azimuth_deg", ts.audAzimuthDeg)
                .Add("aud_pan", ts.audPan).Add("pan_offset", ts.panOffset).Add("pan_clamped", ts.panClamped)
                .Add("pan_map_source", staticLike && ts.HasAuditory ? blockPanSource : "")
                .Add("static_duration_ms", staticLike ? st.durationSec * 1000f : float.NaN).Add("aud_rove_db", o.roveDb)
                .Add("cloud_n_dots", c != null && c.IsStaticCloud ? c.NTotal : 0)
                .Add("cloud_sd_deg", ts.taskType == "static" && ts.HasVisual ? st.cloudSdDeg : float.NaN)
                .Add("cloud_centroid_deg", c != null && c.IsStaticCloud ? c.CloudCentroidX : float.NaN)
                .Add("cloud_sd_realised_deg", c != null && c.IsStaticCloud ? c.CloudSdX : float.NaN)
                // Site + group (appended)
                .Add("site", site).Add("group", group).Add("group_id", groupId);
            log.Write(row);
        }

        [Serializable]
        class SessionInfo
        {
            public string configFile, startedAt, deviceModel, unityVersion, xrDevice, operatingSystem, site, groupId;
            public int group;
            public int participant, session, seed, startBlock, audioSampleRate, dspBufferLength, dspNumBuffers;
            public double refreshHz, measuredRefreshHz;
            public float[] responseOptionsDeg;
            public string[] plannedBlocks, warnings;
            public ExperimentConfig config;
        }

        void WriteSessionInfo(List<PlannedBlock> plan, List<string> warnings, int startBlock)
        {
            AudioSettings.GetDSPBufferSize(out int bufLen, out int nBuf);
            var info = new SessionInfo
            {
                configFile = Path.GetFileName(cfgPath), startedAt = DateTime.Now.ToString("o"),
                deviceModel = SystemInfo.deviceModel, unityVersion = Application.unityVersion,
                xrDevice = XRSettings.loadedDeviceName, operatingSystem = SystemInfo.operatingSystem,
                site = site, group = group, groupId = groupId,
                participant = participant, session = sessionNum, seed = seed, startBlock = startBlock,
                audioSampleRate = AudioSettings.outputSampleRate, dspBufferLength = bufLen, dspNumBuffers = nBuf,
                refreshHz = refreshHz, measuredRefreshHz = measuredRefreshHz, responseOptionsDeg = options,
                plannedBlocks = plan.Select(p => $"{p.configIndex}:{p.config.name}#{p.repeatIndex}").ToArray(),
                warnings = warnings.ToArray(), config = cfg,
            };
            File.WriteAllText(Path.Combine(ConfigStore.DataDir, stem + "_session.json"), JsonUtility.ToJson(info, true));
        }

        // ================================================================== helpers

        double DetectRefreshHz()
        {
            // XRDisplaySubsystem.TryGetDisplayRefreshRate, via reflection so this compiles on any 2021+/2022 setup.
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetInstances(displays);
            var mi = typeof(XRDisplaySubsystem).GetMethod("TryGetDisplayRefreshRate");
            if (mi != null)
                foreach (var d in displays)
                {
                    object[] args = { 0f };
                    if (d.running && (bool)mi.Invoke(d, args) && (float)args[0] > 1f) return (float)args[0];
                }
            float fb = cfg != null ? cfg.stimulus.timing.fallbackRefreshHz : 90f;
            Debug.LogWarning($"[AVMotion] Could not read the headset refresh rate; using {fb} Hz.");
            return fb;
        }

        static string Bullet(List<string> items, int max)
        {
            var shown = items.Take(max).Select(x => "• " + x);
            string s = string.Join("\n", shown);
            if (items.Count > max) s += $"\n... and {items.Count - max} more (see the log)";
            foreach (var x in items) Debug.LogWarning("[AVMotion] " + x);
            return s;
        }

        static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s) sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            return sb.ToString();
        }
    }
}
