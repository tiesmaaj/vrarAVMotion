// ConfigStore.cs
// Experiment files live in <persistentDataPath>/AVMotionConfigs/*.json
//   Quest: /sdcard/Android/data/<package name>/files/AVMotionConfigs/
//   Editor (Windows): %USERPROFILE%\AppData\LocalLow\<company>\<product>\AVMotionConfigs\
//   Editor (macOS): ~/Library/Application Support/<company>/<product>/AVMotionConfigs/
// The bundled presets are (re)written there whenever they are missing. Data go to .../AVMotionData/.
// Also handles the resume-progress file and the per-participant pan map (panmap_<group>_P###.json in the
// data folder). Both include the site + group ID (e.g. V01) so participants in different groups never collide.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AVMotion
{
    [Serializable]
    public class SessionProgress
    {
        public string configFile;
        public string groupId = "";
        public int participant;
        public int session;
        public int seed;
        public int nextBlock;
        public int totalBlocks;
        public string[] thresholdKeys = new string[0];
        public float[] thresholdValues = new float[0];
        public string updatedAt;

        public Dictionary<string, float> Thresholds()
        {
            var d = new Dictionary<string, float>();
            for (int i = 0; i < Math.Min(thresholdKeys.Length, thresholdValues.Length); i++) d[thresholdKeys[i]] = thresholdValues[i];
            return d;
        }
    }

    public static class ConfigStore
    {
        public static string ConfigDir => Path.Combine(Application.persistentDataPath, "AVMotionConfigs");
        public static string DataDir => Path.Combine(Application.persistentDataPath, "AVMotionData");

        public static void EnsurePresets()
        {
            Directory.CreateDirectory(ConfigDir);
            foreach (var kv in Presets.All())
            {
                string path = Path.Combine(ConfigDir, kv.Key + ".json");
                if (!File.Exists(path)) File.WriteAllText(path, JsonUtility.ToJson(kv.Value, true));
            }
        }

        public static string[] List()
        {
            Directory.CreateDirectory(ConfigDir);
            return Directory.GetFiles(ConfigDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static ExperimentConfig Load(string path, out string error)
        {
            error = null;
            try
            {
                var cfg = new ExperimentConfig();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), cfg);
                return cfg;
            }
            catch (Exception e)
            {
                error = $"Could not read {Path.GetFileName(path)}: {e.Message}";
                return null;
            }
        }

        static string ProgressPath(string groupId, int participant, int session) =>
            Path.Combine(DataDir, $"progress_{groupId}_P{participant:D3}_S{session}.json");

        public static SessionProgress LoadProgress(string groupId, int participant, int session)
        {
            string p = ProgressPath(groupId, participant, session);
            if (!File.Exists(p)) return null;
            try { return JsonUtility.FromJson<SessionProgress>(File.ReadAllText(p)); }
            catch { return null; }
        }

        public static string PanMapPath(string groupId, int participant) => Path.Combine(DataDir, $"panmap_{groupId}_P{participant:D3}.json");

        public static PanMap LoadPanMap(string groupId, int participant)
        {
            string p = PanMapPath(groupId, participant);
            if (!File.Exists(p)) return null;
            try { return JsonUtility.FromJson<PanMap>(File.ReadAllText(p)); }
            catch { return null; }
        }

        public static void SavePanMap(PanMap map, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(map.ForSaving(), true));
        }

        public static void SaveProgress(SessionProgress prog)
        {
            Directory.CreateDirectory(DataDir);
            prog.updatedAt = DateTime.Now.ToString("o");
            File.WriteAllText(ProgressPath(prog.groupId, prog.participant, prog.session), JsonUtility.ToJson(prog, true));
        }
    }
}
