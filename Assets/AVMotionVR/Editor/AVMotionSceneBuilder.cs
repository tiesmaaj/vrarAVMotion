// AVMotionSceneBuilder.cs  (Editor only)
// Menu: AVMotion > Build Task Scene
// Creates/wires everything the task needs in the open scene:
//   Main Camera (XR camera; add your XR rig's tracking if you use one)
//     ├─ RDK            (RDKRenderer)
//     ├─ Fixation       (FixationCross)
//     ├─ SyncPatch      (SyncPatch, photodiode)
//     └─ Instructions   (InstructionDisplay / TextMeshPro)
//   AVMotionSession     (AVMotionSession, AudioStimulusPlayer, ResponseInput, HeadGazeMonitor)
// and a material asset for the AVMotion/Dot shader (referencing it from the scene guarantees the
// shader is included in the Quest build). Safe to run again: existing objects are reused.

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AVMotion.EditorTools
{
    public static class AVMotionSceneBuilder
    {
        const string AssetDir = "Assets/AVMotionVR";

        [MenuItem("AVMotion/Build Task Scene")]
        public static void Build()
        {
            var shader = Shader.Find("AVMotion/Dot");
            if (shader == null) { EditorUtility.DisplayDialog("AVMotion", "Shader 'AVMotion/Dot' not found. Is AVMotionDot.shader in the project?", "OK"); return; }
            if (!AssetDatabase.IsValidFolder(AssetDir)) AssetDatabase.CreateFolder("Assets", "AVMotionVR");
            string matPath = AssetDir + "/AVMotionDot.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }

            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                Undo.RegisterCreatedObjectUndo(go, "Create camera");
                cam = go.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;

            var rdk = Child(cam.transform, "RDK");
            Ensure<MeshFilter>(rdk); Ensure<MeshRenderer>(rdk);
            Ensure<RDKRenderer>(rdk).dotMaterial = mat;

            var fix = Child(cam.transform, "Fixation");
            Ensure<MeshFilter>(fix); Ensure<MeshRenderer>(fix);
            Ensure<FixationCross>(fix).material = mat;

            var patch = Child(cam.transform, "SyncPatch");
            Ensure<MeshFilter>(patch); Ensure<MeshRenderer>(patch);
            Ensure<SyncPatch>(patch).material = mat;

            var text = Child(cam.transform, "Instructions");
            var disp = Ensure<InstructionDisplay>(text);

            var root = GameObject.Find("AVMotionSession");
            if (root == null) { root = new GameObject("AVMotionSession"); Undo.RegisterCreatedObjectUndo(root, "Create session"); }
            var audio = Ensure<AudioStimulusPlayer>(root);
            var input = Ensure<ResponseInput>(root);
            var gaze = Ensure<HeadGazeMonitor>(root);
            gaze.headCamera = cam.transform;
            var session = Ensure<AVMotionSession>(root);
            session.headCamera = cam;
            session.rdkRenderer = rdk.GetComponent<RDKRenderer>();
            session.fixation = fix.GetComponent<FixationCross>();
            session.syncPatch = patch.GetComponent<SyncPatch>();
            session.audioPlayer = audio;
            session.input = input;
            session.headGaze = gaze;
            session.display = disp;

            EditorUtility.SetDirty(session);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[AVMotion] Task scene built. Remove or disable any old task scripts (e.g. SphereMovementController) in this scene.");
        }

        static GameObject Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            GameObject go;
            if (t != null) go = t.gameObject;
            else
            {
                go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, "Create " + name);
                go.transform.SetParent(parent, false);
            }
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go;
        }

        static T Ensure<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : Undo.AddComponent<T>(go);
        }
    }
}
