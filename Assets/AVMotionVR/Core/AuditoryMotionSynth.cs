// AuditoryMotionSynth.cs
// Two-channel (L/R) auditory motion stimulus in partially correlated noise, following the
// four-component design of the CRT version (Tiesman et al., 2026, Sci Rep):
//   N1, N2 : independent noise, one per channel        (interaural correlation 0)
//   N3     : common noise, identical in both channels  (interaural correlation 1)
//   N4     : motion signal, noise amplitude-panned across the two channels
// Coherence c in [0, 1] sets the signal/noise mix. The mix is normalised so the overall level is
// the same at every coherence (otherwise loudness would co-vary with coherence).
// Options: pan law (equal-power default), pan start/end positions (trajectory extent and so the
// rate of interaural-level change), band-pass filtering of every noise stream (each stream is
// re-normalised after filtering so level stays constant), level in dB re referenceGain.
//
// Direction: +1 = rightward (pan moves toward the right channel), -1 = leftward, 0 = noise only.
// Output: interleaved stereo float samples [L0, R0, L1, R1, ...]. No UnityEngine dependency.

using System;

namespace AVMotion
{
    public static class AuditoryMotionSynth
    {
        public static float[] Generate(AuditorySettings s, int sampleRate, float durationSec,
                                       float coherence, int direction, int seed, out int clippedSamples)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            if (sampleRate <= 0) throw new ArgumentException("sampleRate must be > 0");

            float c = direction == 0 ? 0f : Math.Max(0f, Math.Min(1f, coherence));
            int nLead = Math.Max(0, (int)Math.Round(s.leadSilenceSec * sampleRate));
            int nSig = Math.Max(2, (int)Math.Round(durationSec * sampleRate));
            int nRamp = Math.Min(nSig / 2, (int)Math.Round(s.rampSec * sampleRate));
            var rng = new Random(seed);

            double[] n1 = Noise(rng, nSig), n2 = Noise(rng, nSig), n3 = Noise(rng, nSig), n4 = Noise(rng, nSig);
            if (s.lowCutHz > 0f || s.highCutHz > 0f)
            {
                foreach (var x in new[] { n1, n2, n3, n4 })
                {
                    BandPass(x, sampleRate, s.lowCutHz, s.highCutHz);
                    NormaliseUnitVariance(x);
                }
            }

            double rho = Math.Max(0.0, Math.Min(1.0, s.noiseInterauralCorrelation));
            double aInd = Math.Sqrt(1.0 - rho), aCom = Math.Sqrt(rho);
            double norm = 1.0 / Math.Sqrt(c * c + (1.0 - c) * (1.0 - c));
            double gain = s.referenceGain * Math.Pow(10.0, s.levelDb / 20.0);
            bool equalPower = !string.Equals(s.panLaw, "linear", StringComparison.OrdinalIgnoreCase);
            double p0 = Clamp01(s.panStart), p1 = Clamp01(s.panEnd);

            float[] outBuf = new float[2 * (nLead + nSig)];
            clippedSamples = 0;
            for (int n = 0; n < nSig; n++)
            {
                double noiseL = aInd * n1[n] + aCom * n3[n];
                double noiseR = aInd * n2[n] + aCom * n3[n];

                double prog = (double)n / (nSig - 1);
                double pr = p0 + (p1 - p0) * prog;          // rightward trajectory
                double p = direction >= 0 ? pr : 1.0 - pr;  // leftward = mirror image
                double gL, gR;
                if (equalPower) { gL = Math.Cos(0.5 * Math.PI * p); gR = Math.Sin(0.5 * Math.PI * p); }
                else { gL = 1.0 - p; gR = p; }
                // sqrt(2): the signal's mean per-channel power matches the noise (variance 1).
                double sigL = Math.Sqrt(2.0) * gL * n4[n];
                double sigR = Math.Sqrt(2.0) * gR * n4[n];

                double env = 1.0;
                if (nRamp > 0)
                {
                    if (n < nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * n / nRamp);
                    else if (n >= nSig - nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * (nSig - 1 - n) / nRamp);
                }

                double g = gain * env * norm;
                float l = (float)(g * (c * sigL + (1.0 - c) * noiseL));
                float r = (float)(g * (c * sigR + (1.0 - c) * noiseR));
                if (l > 1f) { l = 1f; clippedSamples++; } else if (l < -1f) { l = -1f; clippedSamples++; }
                if (r > 1f) { r = 1f; clippedSamples++; } else if (r < -1f) { r = -1f; clippedSamples++; }
                int k = 2 * (nLead + n);
                outBuf[k] = l;
                outBuf[k + 1] = r;
            }
            return outBuf;
        }

        /// Static noise burst (Pilot v0 static task and pan alignment): one band-passed noise stream at a fixed pan
        /// position, with the motion stimulus's filter, pan law, reference gain and level. Its per-channel power
        /// matches the motion stimulus at any coherence (same sqrt(2) signal scaling, unit-variance noise), so
        /// the two tasks play at the same overall level. extraDb adds the per-trial level rove.
        /// pan: 0 = full left, 0.5 = centre, 1 = full right.
        public static float[] GenerateStatic(AuditorySettings s, int sampleRate, float durationSec, float rampSec,
                                             float pan, float extraDb, int seed, out int clippedSamples)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            if (sampleRate <= 0) throw new ArgumentException("sampleRate must be > 0");
            int nLead = Math.Max(0, (int)Math.Round(s.leadSilenceSec * sampleRate));
            int nSig = Math.Max(2, (int)Math.Round(durationSec * sampleRate));
            int nRamp = Math.Min(nSig / 2, (int)Math.Round(Math.Max(0f, rampSec) * sampleRate));
            var rng = new Random(seed);
            double[] x = Noise(rng, nSig);
            if (s.lowCutHz > 0f || s.highCutHz > 0f) { BandPass(x, sampleRate, s.lowCutHz, s.highCutHz); }
            NormaliseUnitVariance(x);   // exact unit variance for every burst, so only the rove changes level
            // Limit rare Gaussian peaks to +/-4 SD (about 6 samples in 100,000): with a full-left/right pan and
            // +3 dB rove, an unlimited peak can exceed full scale. The change in level is under 0.001 dB.
            for (int i = 0; i < nSig; i++) x[i] = Math.Max(-4.0, Math.Min(4.0, x[i]));

            double p = Clamp01(pan);
            bool equalPower = !string.Equals(s.panLaw, "linear", StringComparison.OrdinalIgnoreCase);
            double gL, gR;
            if (equalPower) { gL = Math.Cos(0.5 * Math.PI * p); gR = Math.Sin(0.5 * Math.PI * p); }
            else { gL = 1.0 - p; gR = p; }
            double gain = s.referenceGain * Math.Pow(10.0, (s.levelDb + extraDb) / 20.0) * Math.Sqrt(2.0);

            float[] outBuf = new float[2 * (nLead + nSig)];
            clippedSamples = 0;
            for (int n = 0; n < nSig; n++)
            {
                double env = 1.0;
                if (nRamp > 0)
                {
                    if (n < nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * n / nRamp);
                    else if (n >= nSig - nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * (nSig - 1 - n) / nRamp);
                }
                double v = gain * env * x[n];
                float l = (float)(gL * v), r = (float)(gR * v);
                if (l > 1f) { l = 1f; clippedSamples++; } else if (l < -1f) { l = -1f; clippedSamples++; }
                if (r > 1f) { r = 1f; clippedSamples++; } else if (r < -1f) { r = -1f; clippedSamples++; }
                int k = 2 * (nLead + n);
                outBuf[k] = l;
                outBuf[k + 1] = r;
            }
            return outBuf;
        }

        /// Diotic pure tone (feedback), interleaved stereo.
        public static float[] Tone(int sampleRate, float freqHz, float durationSec, float rampSec, float gain)
        {
            int nSig = Math.Max(2, (int)Math.Round(durationSec * sampleRate));
            int nRamp = Math.Min(nSig / 2, (int)Math.Round(rampSec * sampleRate));
            float[] buf = new float[2 * nSig];
            for (int n = 0; n < nSig; n++)
            {
                double env = 1.0;
                if (nRamp > 0)
                {
                    if (n < nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * n / nRamp);
                    else if (n >= nSig - nRamp) env = 0.5 - 0.5 * Math.Cos(Math.PI * (nSig - 1 - n) / nRamp);
                }
                float v = (float)(gain * env * Math.Sin(2.0 * Math.PI * freqHz * n / sampleRate));
                buf[2 * n] = v;
                buf[2 * n + 1] = v;
            }
            return buf;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static double[] Noise(Random rng, int n)
        {
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
                x[i] = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            }
            return x;
        }

        static void NormaliseUnitVariance(double[] x)
        {
            double m = 0, v = 0;
            for (int i = 0; i < x.Length; i++) m += x[i];
            m /= x.Length;
            for (int i = 0; i < x.Length; i++) v += (x[i] - m) * (x[i] - m);
            double sd = Math.Sqrt(v / x.Length);
            if (sd <= 0) return;
            for (int i = 0; i < x.Length; i++) x[i] = (x[i] - m) / sd;
        }

        /// 4th-order Butterworth band-pass as cascaded 2nd-order RBJ biquads (two high-pass, two low-pass).
        /// Forward-backward (zero-phase) filtering so the onset/offset are not smeared asymmetrically.
        static void BandPass(double[] x, int fs, float lowCut, float highCut)
        {
            double nyq = 0.5 * fs;
            if (lowCut > 0f && lowCut < nyq)
                for (int k = 0; k < 2; k++) FiltFilt(x, Biquad(fs, lowCut, highPass: true));
            if (highCut > 0f && highCut < nyq)
                for (int k = 0; k < 2; k++) FiltFilt(x, Biquad(fs, highCut, highPass: false));
        }

        static double[] Biquad(int fs, double f0, bool highPass)
        {
            double w0 = 2.0 * Math.PI * f0 / fs, cw = Math.Cos(w0), sw = Math.Sin(w0);
            double q = Math.Sqrt(0.5), alpha = sw / (2.0 * q);
            double b0, b1, b2;
            if (highPass) { b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = (1 + cw) / 2; }
            else { b0 = (1 - cw) / 2; b1 = 1 - cw; b2 = (1 - cw) / 2; }
            double a0 = 1 + alpha, a1 = -2 * cw, a2 = 1 - alpha;
            return new[] { b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0 };
        }

        static void FiltFilt(double[] x, double[] c)
        {
            Run(x, c, forward: true);
            Run(x, c, forward: false);
        }

        static void Run(double[] x, double[] c, bool forward)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            int n = x.Length;
            for (int k = 0; k < n; k++)
            {
                int i = forward ? k : n - 1 - k;
                double xi = x[i];
                double yi = c[0] * xi + c[1] * x1 + c[2] * x2 - c[3] * y1 - c[4] * y2;
                x2 = x1; x1 = xi; y2 = y1; y1 = yi;
                x[i] = yi;
            }
        }
    }
}
