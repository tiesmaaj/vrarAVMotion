// SyncPatch.cs
// Photodiode patch for EEG timing: a head-locked square that is white while the stimulus is on and
// black otherwise. Tape a photodiode to the headset lens over the patch and record it on an EEG
// auxiliary channel to get the true photon onset of every stimulus.

using UnityEngine;

namespace AVMotion
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SyncPatch : MonoBehaviour
    {
        public Material material;

        MeshRenderer mr;
        Material mat;
        public bool IsOn { get; private set; }

        void Awake()
        {
            mr = GetComponent<MeshRenderer>();
            mat = material != null ? new Material(material) : new Material(Shader.Find("AVMotion/Dot"));
            mat.SetFloat("_Round", 0f);
            mat.renderQueue = 4002;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
        }

        public void Configure(EEGSettings e, float viewingDistanceM)
        {
            mr.enabled = e.syncPatch;
            if (!e.syncPatch) return;
            Vector3 c = RDKRenderer.AngleToLocal(e.syncPatchAzDeg, e.syncPatchElDeg, viewingDistanceM);
            float h = viewingDistanceM * Mathf.Tan(0.5f * e.syncPatchSizeDeg * Mathf.Deg2Rad);
            // Square facing the eye: build it in a frame whose z axis points at the patch centre.
            Quaternion q = Quaternion.LookRotation(c.normalized, Vector3.up);
            Vector3 r = q * Vector3.right * h, u = q * Vector3.up * h;
            var mesh = new Mesh { name = "SyncPatch" };
            mesh.vertices = new[] { c - r - u, c + r - u, c + r + u, c - r + u };
            mesh.uv = new Vector2[4];
            mesh.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.bounds = new Bounds(c, Vector3.one * (4 * h + 0.1f));
            GetComponent<MeshFilter>().sharedMesh = mesh;
            Set(false);
        }

        public void Set(bool on)
        {
            IsOn = on;
            if (mat != null) mat.SetColor("_Color", on ? Color.white : Color.black);
        }
    }
}
