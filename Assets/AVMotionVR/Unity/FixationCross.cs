// FixationCross.cs
// Head-locked fixation cross sized in degrees (child of the XR camera, local pose zero).
// Configure() is called per block from the experiment settings; SetColor() is used for
// optional colour feedback.

using UnityEngine;

namespace AVMotion
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class FixationCross : MonoBehaviour
    {
        public Material material;   // AVMotion/Dot material (cloned at runtime)

        MeshRenderer mr;
        Material mat;
        Color baseColor = Color.red;

        void Awake()
        {
            mr = GetComponent<MeshRenderer>();
            mat = material != null ? new Material(material) : new Material(Shader.Find("AVMotion/Dot"));
            mat.SetFloat("_Round", 0f);
            mat.renderQueue = 4001; // over the dots
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Configure(new VisualSettings());
        }

        public void Configure(VisualSettings v)
        {
            baseColor = ColorUtil.Parse(v.fixationColor, Color.red);
            mat.SetColor("_Color", baseColor);
            float d = v.viewingDistanceM;
            float h = d * Mathf.Tan(0.5f * v.fixationSizeDeg * Mathf.Deg2Rad);
            float t = d * Mathf.Tan(0.5f * v.fixationThicknessDeg * Mathf.Deg2Rad);
            var verts = new[]
            {
                new Vector3(-h, -t, d), new Vector3(h, -t, d), new Vector3(h, t, d), new Vector3(-h, t, d),
                new Vector3(-t, -h, d), new Vector3(t, -h, d), new Vector3(t, h, d), new Vector3(-t, h, d),
            };
            var cols = new Color32[8];
            for (int i = 0; i < 8; i++) cols[i] = new Color32(255, 255, 255, 255);
            var mesh = new Mesh { name = "Fixation" };
            mesh.vertices = verts;
            mesh.uv = new Vector2[8];
            mesh.colors32 = cols;
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 };
            mesh.bounds = new Bounds(new Vector3(0, 0, d), Vector3.one);
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void SetColor(Color c) { mat.SetColor("_Color", c); }
        public void ResetColor() { mat.SetColor("_Color", baseColor); }
        public void SetVisible(bool on) { if (mr != null) mr.enabled = on; }
    }
}
