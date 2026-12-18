// PanMap.cs
// Pan-to-degree map for the static task (Pilot v0). With headset stereo panning, a pan value has no
// visual-degree meaning until it is measured. The pan-alignment block asks "was the sound left or right
// of the light?" with the light at several azimuths and the pan varied; the pan at which the participant
// says "right" half the time (the PSE) is the pan that lines up with that light. This file fits those PSEs,
// forces the map to be monotonic, and converts azimuths to pans by linear interpolation.
// No UnityEngine dependency. Saved per participant as JSON (JsonUtility-compatible fields).

using System;
using System.Collections.Generic;
using System.Linq;

namespace AVMotion
{
    /// One pan-alignment trial: light azimuth (deg), pan played, and whether the response was "right".
    public struct PanAlignmentTrial
    {
        public float lightAzimuthDeg;
        public float pan;
        public bool respondedRight;
        public PanAlignmentTrial(float lightAzimuthDeg, float pan, bool respondedRight)
        { this.lightAzimuthDeg = lightAzimuthDeg; this.pan = pan; this.respondedRight = respondedRight; }
    }

    [Serializable]
    public class PanMap
    {
        public string source = "panAlignment";   // panAlignment | linear
        public int participant;
        public string groupId = "";              // site + group, e.g. V01
        public string createdAt = "";
        public string configFile = "";
        // Fitted map (sorted by azimuth, monotonic non-decreasing pan)
        public float[] mapAzimuthDeg = new float[0];
        public float[] mapPan = new float[0];
        // Raw fits, one per light azimuth
        public float[] lightAzimuthDeg = new float[0];
        public float[] psePan = new float[0];        // NaN when the fit failed
        public float[] slopePerPan = new float[0];   // logistic slope (per unit pan)
        public int[] nTrials = new int[0];
        public bool[] pseValid = new bool[0];
        public bool monotonicAdjusted;               // true if pool-adjacent-violators changed any PSE
        public float usableRangeDeg = float.NaN;     // largest |azimuth| covered on both sides by valid, unsaturated PSEs
        public string notes = "";

        /// Copy with NaN replaced by -1 (JSON has no NaN); -1 = not available.
        public PanMap ForSaving()
        {
            var m = (PanMap)MemberwiseClone();
            m.psePan = psePan?.Select(v => float.IsNaN(v) ? -1f : v).ToArray() ?? new float[0];
            m.slopePerPan = slopePerPan?.Select(v => float.IsNaN(v) ? -1f : v).ToArray() ?? new float[0];
            m.usableRangeDeg = float.IsNaN(usableRangeDeg) ? -1f : usableRangeDeg;
            return m;
        }

        public bool IsUsable => mapAzimuthDeg != null && mapPan != null && mapAzimuthDeg.Length >= 2 && mapAzimuthDeg.Length == mapPan.Length;

        /// Linear map for testing without a calibration: pan 0 at -rangeDeg, 0.5 at 0, 1 at +rangeDeg.
        public static PanMap Linear(float rangeDeg)
        {
            float r = Math.Max(1e-3f, Math.Abs(rangeDeg));
            return new PanMap
            {
                source = "linear",
                mapAzimuthDeg = new[] { -r, r },
                mapPan = new[] { 0f, 1f },
                usableRangeDeg = r,
                notes = "linear test map, not a calibration",
            };
        }

        /// Pan for an azimuth by linear interpolation; outside the map, the end segment is extended and the
        /// result clamped to [0, 1]. clamped = true when the azimuth lies outside the measured range.
        public float PanForAzimuth(float azDeg, out bool clamped)
        {
            clamped = false;
            if (!IsUsable) throw new InvalidOperationException("pan map is not usable (fewer than 2 points)");
            var x = mapAzimuthDeg; var y = mapPan; int n = x.Length;
            int i;
            if (azDeg < x[0]) { clamped = true; i = 0; }
            else if (azDeg > x[n - 1]) { clamped = true; i = n - 2; }
            else { i = 0; while (i < n - 2 && azDeg > x[i + 1]) i++; }
            float dx = x[i + 1] - x[i];
            float p = dx > 0 ? y[i] + (y[i + 1] - y[i]) * (azDeg - x[i]) / dx : 0.5f * (y[i] + y[i + 1]);
            if (p < 0f) { p = 0f; clamped = true; }
            if (p > 1f) { p = 1f; clamped = true; }
            return p;
        }

        /// Fits one logistic PSE per light azimuth and builds the monotonic map.
        public static PanMap Fit(IList<PanAlignmentTrial> trials, int participant = 0)
        {
            var map = new PanMap { participant = participant };
            var lights = trials.Select(t => t.lightAzimuthDeg).Distinct().OrderBy(a => a).ToArray();
            int k = lights.Length;
            map.lightAzimuthDeg = lights;
            map.psePan = new float[k]; map.slopePerPan = new float[k]; map.nTrials = new int[k]; map.pseValid = new bool[k];
            var notes = new List<string>();
            for (int j = 0; j < k; j++)
            {
                var sub = trials.Where(t => t.lightAzimuthDeg == lights[j]).ToList();
                map.nTrials[j] = sub.Count;
                bool ok = FitLogistic(sub.Select(t => (double)t.pan).ToArray(), sub.Select(t => t.respondedRight).ToArray(),
                                      out double pse, out double slope, out string why);
                map.psePan[j] = ok ? (float)pse : float.NaN;
                map.slopePerPan[j] = ok ? (float)slope : float.NaN;
                map.pseValid[j] = ok;
                if (!ok) notes.Add($"light {lights[j]:0.#} deg: {why}");
            }

            // Monotonic (non-decreasing in azimuth) by pool-adjacent-violators on the valid PSEs.
            var idx = Enumerable.Range(0, k).Where(j => map.pseValid[j]).ToList();
            var xs = idx.Select(j => lights[j]).ToArray();
            var ys = idx.Select(j => (double)map.psePan[j]).ToArray();
            var iso = Isotonic(ys, idx.Select(j => (double)map.nTrials[j]).ToArray());
            map.monotonicAdjusted = ys.Zip(iso, (a, b) => Math.Abs(a - b) > 1e-9).Any(d => d);
            map.mapAzimuthDeg = xs;
            map.mapPan = iso.Select(v => (float)Math.Max(0.0, Math.Min(1.0, v))).ToArray();
            if (map.monotonicAdjusted) notes.Add("PSEs were not monotonic in azimuth; pooled to make the map monotonic");
            if (!map.IsUsable) notes.Add("fewer than 2 valid PSEs: map not usable");

            // Usable range: valid, unsaturated PSEs (pan strictly inside 0.02..0.98) on both sides of 0.
            var good = idx.Where(j => map.psePan[j] > 0.02f && map.psePan[j] < 0.98f).Select(j => lights[j]).ToList();
            float left = good.Where(a => a <= 0).Select(a => -a).DefaultIfEmpty(float.NaN).Max();
            float right = good.Where(a => a >= 0).DefaultIfEmpty(float.NaN).Max();
            map.usableRangeDeg = float.IsNaN(left) || float.IsNaN(right) ? float.NaN : Math.Min(left, right);
            map.notes = string.Join("; ", notes);
            return map;
        }

        /// Logistic regression P(right) = 1 / (1 + exp(-(a + b * pan))) by Newton-Raphson with a weak ridge on b
        /// (keeps perfectly separated data finite). PSE = -a / b. Fails if responses do not vary, the slope is not
        /// positive, or the PSE falls far outside the pans tested.
        public static bool FitLogistic(double[] pan, bool[] right, out double pse, out double slope, out string why)
        {
            pse = double.NaN; slope = double.NaN; why = "";
            int n = pan.Length;
            if (n < 4) { why = "too few trials"; return false; }
            int nRight = right.Count(r => r);
            if (nRight == 0 || nRight == n) { why = nRight == 0 ? "never answered right" : "always answered right"; return false; }
            double mean = pan.Average();
            double sd = Math.Sqrt(pan.Select(p => (p - mean) * (p - mean)).Average());
            if (sd <= 1e-6) { why = "pan did not vary"; return false; }
            // Work in standardised pan z = (pan - mean) / sd for conditioning.
            double a = 0, b = 1, ridge = 1e-2;
            for (int it = 0; it < 100; it++)
            {
                double ga = 0, gb = -ridge * b, haa = 0, hab = 0, hbb = -ridge;
                for (int i = 0; i < n; i++)
                {
                    double z = (pan[i] - mean) / sd;
                    double p = 1.0 / (1.0 + Math.Exp(-(a + b * z)));
                    double r = (right[i] ? 1.0 : 0.0) - p, w = p * (1 - p);
                    ga += r; gb += r * z;
                    haa -= w; hab -= w * z; hbb -= w * z * z;
                }
                double det = haa * hbb - hab * hab;
                if (Math.Abs(det) < 1e-12) break;
                double da = (hbb * ga - hab * gb) / det, db = (haa * gb - hab * ga) / det;
                a -= da; b -= db;
                if (Math.Abs(da) < 1e-9 && Math.Abs(db) < 1e-9) break;
            }
            if (!(b > 0)) { why = "slope not positive (more 'right' at lower pans)"; return false; }
            pse = mean - a * sd / b;
            slope = b / sd;
            double lo = pan.Min(), hi = pan.Max(), span = hi - lo;
            if (pse < lo - 0.5 * span || pse > hi + 0.5 * span) { why = $"PSE {pse:0.###} far outside the pans tested ({lo:0.##}-{hi:0.##})"; return false; }
            return true;
        }

        /// Weighted pool-adjacent-violators: closest non-decreasing sequence in weighted least squares.
        public static double[] Isotonic(double[] y, double[] w)
        {
            int n = y.Length;
            var vals = new List<double>(); var wts = new List<double>(); var cnt = new List<int>();
            for (int i = 0; i < n; i++)
            {
                vals.Add(y[i]); wts.Add(w[i] > 0 ? w[i] : 1); cnt.Add(1);
                while (vals.Count > 1 && vals[vals.Count - 2] > vals[vals.Count - 1])
                {
                    int m = vals.Count;
                    double wt = wts[m - 2] + wts[m - 1];
                    double v = (vals[m - 2] * wts[m - 2] + vals[m - 1] * wts[m - 1]) / wt;
                    int c = cnt[m - 2] + cnt[m - 1];
                    vals.RemoveAt(m - 1); wts.RemoveAt(m - 1); cnt.RemoveAt(m - 1);
                    vals[m - 2] = v; wts[m - 2] = wt; cnt[m - 2] = c;
                }
            }
            var outv = new double[n]; int k = 0;
            for (int g = 0; g < vals.Count; g++) for (int c = 0; c < cnt[g]; c++) outv[k++] = vals[g];
            return outv;
        }
    }
}
