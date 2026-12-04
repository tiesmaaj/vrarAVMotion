// RDKRenderer.cs
// Draws an RDKCore as one dynamic mesh (one draw call), head-locked: this object is a child of the
// XR camera at local pose zero. Each dot is placed on a sphere of radius viewingDistanceM around the
// eye point at the azimuth/elevation given by RDKCore (+ aperture centre offset), so every dot has
// the same angular size and positions/speeds are true visual angles. Dot quads lie parallel to the
// image plane (foreshortening < 1% within ~8 deg of the line of sight).

using UnityEngine;

namespace AVMotion
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class RDKRenderer : MonoBehaviour
    {
        [Tooltip("Material using the AVMotion/Dot shader (created by the scene builder).")]
        public Material dotMaterial;

        RDKCore core;
        Mesh mesh;
        Vector3[] verts;
        Color32[] colors;
        MeshRenderer mr;
        float halfSizeM, distM, offAz, offEl;
        int builtFor = -1;

        void Awake()
        {
            mr = GetComponent<MeshRenderer>();
            if (dotMaterial == null)
            {
                var sh = Shader.Find("AVMotion/Dot");
                if (sh == null) Debug.LogError("[AVMotion] AVMotion/Dot shader not found: assign dotMaterial (run AVMotion > Build Task Scene).");
                dotMaterial = new Material(sh);
            }
            dotMaterial = new Material(dotMaterial);
            dotMaterial.SetFloat("_Round", 1f);
            dotMaterial.SetColor("_Color", Color.white);
            mr.sharedMaterial = dotMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
        }

        public void Bind(RDKCore rdk, VisualSettings v)
        {
            core = rdk;
            distM = v.viewingDistanceM;
            offAz = v.apertureCenterAzDeg;
            offEl = v.apertureCenterElDeg;
            halfSizeM = distM * Mathf.Tan(0.5f * v.dotDiameterDeg * Mathf.Deg2Rad);
            if (builtFor != rdk.NTotal) BuildMesh(rdk.NTotal);

            Color32 c1 = ColorUtil.Parse(v.dotColor, Color.white);
            Color32 c2 = ColorUtil.Parse(v.dotColor2, Color.black);
            for (int i = 0; i < rdk.NTotal; i++)
            {
                Color32 c = rdk.UseColor2[i] ? c2 : c1;
                colors[4 * i] = colors[4 * i + 1] = colors[4 * i + 2] = colors[4 * i + 3] = c;
            }
            mesh.colors32 = colors;
            mesh.bounds = new Bounds(new Vector3(0, 0, distM), Vector3.one * 2f * distM);
            Refresh();
        }

        void BuildMesh(int n)
        {
            mesh = new Mesh { name = "RDK" };
            mesh.MarkDynamic();
            verts = new Vector3[4 * n];
            colors = new Color32[4 * n];
            var uv = new Vector2[4 * n];
            var tris = new int[6 * n];
            for (int i = 0; i < n; i++)
            {
                int v = 4 * i, t = 6 * i;
                uv[v] = new Vector2(0, 0); uv[v + 1] = new Vector2(1, 0);
                uv[v + 2] = new Vector2(1, 1); uv[v + 3] = new Vector2(0, 1);
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
            }
            if (4 * n > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = uv;
            mesh.colors32 = colors;
            mesh.triangles = tris;
            GetComponent<MeshFilter>().sharedMesh = mesh;
            builtFor = n;
        }

        /// Push the current dot positions to the mesh. Call once per displayed frame.
        public void Refresh()
        {
            if (core == null) return;
            float s = halfSizeM;
            for (int i = 0; i < core.NTotal; i++)
            {
                int v = 4 * i;
                if (!core.Visible[i])
                {
                    verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;
                    continue;
                }
                Vector3 c = AngleToLocal(core.X[i] + offAz, core.Y[i] + offEl, distM);
                verts[v] = new Vector3(c.x - s, c.y - s, c.z);
                verts[v + 1] = new Vector3(c.x + s, c.y - s, c.z);
                verts[v + 2] = new Vector3(c.x + s, c.y + s, c.z);
                verts[v + 3] = new Vector3(c.x - s, c.y + s, c.z);
            }
            mesh.vertices = verts;
        }

        public void SetVisible(bool on) { if (mr != null) mr.enabled = on; }

        /// Azimuth/elevation (deg) to a point on a sphere of radius d in camera-local space.
        public static Vector3 AngleToLocal(float azDeg, float elDeg, float d)
        {
            float az = azDeg * Mathf.Deg2Rad, el = elDeg * Mathf.Deg2Rad;
            return new Vector3(d * Mathf.Cos(el) * Mathf.Sin(az), d * Mathf.Sin(el), d * Mathf.Cos(el) * Mathf.Cos(az));
        }
    }

    public static class ColorUtil
    {
        public static Color Parse(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out Color c)) return c;
            return fallback;
        }
    }
}
