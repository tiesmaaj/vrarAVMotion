// AVMotionProjectSetup.cs  (Editor only)
// Menu: AVMotion > Configure Project for Quest
// Applies the project settings the task needs so a fresh clone builds for Meta Quest Pro:
//   * switches the build target to Android (ASTC), IL2CPP, ARM64, min API 29, Linear colour space,
//     Minimal managed stripping, product/company/package name (these set the data folder on the headset)
//   * audio: 48 kHz, "Best latency" DSP buffer, no spatializer
//   * installs XR Plugin Management + OpenXR through the Package Manager
//   * opens the TextMeshPro "Import TMP Essential Resources" dialog (fonts for the instruction text)
// The OpenXR feature checkboxes are left to the short manual checklist printed at the end (and in the
// README), because they are fragile to set from code across package versions.

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace AVMotion.EditorTools
{
    public static class AVMotionProjectSetup
    {
        const string PackageId = "com.wallacelab.avmotionvr";
        static readonly Queue<string> pending = new Queue<string>();
        static AddRequest current;

        [MenuItem("AVMotion/Configure Project for Quest")]
        public static void Configure()
        {
            if (!EditorUtility.DisplayDialog("AVMotion",
                    "Configure this project for Meta Quest Pro?\n\nSwitches the build target to Android, sets player/audio settings and installs XR Plugin Management + OpenXR.",
                    "Configure", "Cancel")) return;

            // Player / build settings
            PlayerSettings.companyName = "WallaceLab";
            PlayerSettings.productName = "AVMotionVR";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, PackageId);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            // Audio settings (ProjectSettings/AudioManager.asset)
            var audioAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset");
            if (audioAssets != null && audioAssets.Length > 0)
            {
                var so = new SerializedObject(audioAssets[0]);
                Set(so, "m_SampleRate", 48000);
                Set(so, "m_RequestedDSPBufferSize", 256);   // "Best latency"
                Set(so, "m_DSPBufferSize", 256);
                var spat = so.FindProperty("m_SpatializerPlugin");
                if (spat != null) spat.stringValue = "";
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Packages
            pending.Clear();
            pending.Enqueue("com.unity.xr.management");
            pending.Enqueue("com.unity.xr.openxr");
            EditorApplication.update -= PumpPackages;
            EditorApplication.update += PumpPackages;

            // TextMeshPro essentials (fonts/settings) if not imported yet
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length == 0)
                EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Import TMP Essential Resources");

            AssetDatabase.SaveAssets();
            Debug.Log("[AVMotion] Player and audio settings applied; installing XR packages...");
        }

        static void Set(SerializedObject so, string prop, int value)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.intValue = value;
        }

        static void PumpPackages()
        {
            if (current != null)
            {
                if (!current.IsCompleted) return;
                if (current.Status == StatusCode.Success) Debug.Log("[AVMotion] Installed " + current.Result.packageId);
                else Debug.LogError("[AVMotion] Package install failed: " + current.Error?.message);
                current = null;
            }
            if (pending.Count > 0) { current = Client.Add(pending.Dequeue()); return; }

            EditorApplication.update -= PumpPackages;
            const string checklist =
                "XR packages installed. Remaining one-time steps:\n\n" +
                "1. Project Settings > XR Plug-in Management > Android tab: tick OpenXR, and tick the Meta Quest feature group.\n" +
                "2. XR Plug-in Management > OpenXR (Android tab): Render Mode = Single Pass Instanced; Interaction Profiles: add Oculus Touch Controller Profile (+ Eye Gaze Interaction Profile if using eye tracking).\n" +
                "3. In the Meta Quest feature settings: refresh rate 90 Hz; foveated rendering and Application SpaceWarp off.\n" +
                "4. Open Assets/Scenes/AVMotionTask.unity, or create a scene and run AVMotion > Build Task Scene, then add it to Build Settings.\n\n" +
                "Then commit ProjectSettings/, Packages/ and the .meta files so other clones need none of this.";
            Debug.Log("[AVMotion] " + checklist);
            EditorUtility.DisplayDialog("AVMotion", checklist, "OK");
        }
    }
}
