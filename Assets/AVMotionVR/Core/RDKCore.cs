// RDKCore.cs
// Random-dot kinematogram defined entirely in visual angle (degrees). No UnityEngine dependency:
// this class only computes dot positions; RDKRenderer draws them.
//
// Common to all algorithms:
//  * Dots live on a square field larger than the aperture that wraps toroidally; only dots whose
//    centres fall inside the aperture are drawn. Wrapping happens outside the visible window, so
//    there are no edge streaks or edge depletion and density inside the aperture is uniform.
//  * Signal and noise dots move at the same speed (except randomPosition noise, which has no speed).
//  * Motion advances in whole display frames (step = speed / refreshHz). The caller passes the frame
//    that should be on screen; skipped frames are stepped through so the stimulus stays on schedule.
//  * The signal direction is any angle (deg; 0 = right, 90 = up).
//
// algorithm = "limitedLifetime" (default)
//    Each dot lives dotLifetimeSec (staggered ages) and is then re-born at a random location.
//    signalSelection "fixed": round(c*N) dot slots carry the signal (identity refreshed by lifetime).
//    signalSelection "redraw": a new random subset of round(c*N) dots carries the signal every frame.
//    noiseType "randomDirection": each noise dot keeps one random direction for its lifetime.
//              "randomWalk":      each noise dot takes a new random direction every frame.
//              "randomPosition":  each noise dot is re-plotted at a random location every frame.
// algorithm = "shadlen3"
//    Three interleaved dot sets shown on successive frames (Shadlen & Newsome style). When a set
//    reappears (3 frames later), each dot independently, with probability c, is displaced by
//    3 * step in the signal direction; otherwise it is re-plotted at random. Coherence is stochastic
//    per frame; the realised visible signal fraction is logged.

using System;

namespace AVMotion
{
    public sealed class RDKCore
    {
        public readonly int NTotal;            // dot slots on the whole field (all sets)
        public readonly float[] X;             // deg from aperture centre (+ right)
        public readonly float[] Y;             // deg (+ up)
        public readonly bool[] Visible;
        public readonly bool[] IsSignal;
        public readonly bool[] UseColor2;
        public readonly int SignalCountTotal;  // limitedLifetime: exact signal slots; shadlen3: expected per set
        public readonly int LifetimeFrames;
        public readonly float StepDegPerFrame;
        public readonly float Coherence;
        public readonly float DirectionDeg;
        public readonly bool HasSignal;
        public readonly bool Shadlen;

        public int FrameIndex { get; private set; }
        public int FramesSampled { get; private set; }
        public double SumVisible { get; private set; }
        public double SumVisibleSignal { get; private set; }
        public int Rebirths { get; private set; }
        public double MeanVisibleDots => FramesSampled > 0 ? SumVisible / FramesSampled : double.NaN;
        public double MeanVisibleSignalFraction => SumVisible > 0 ? SumVisibleSignal / SumVisible : double.NaN;

        readonly int[] age;
        readonly float[] ux, uy;
        readonly Random rng;
        readonly float half, radius, radius2, excl2;
        readonly bool square;
        readonly float sigDx, sigDy;
        readonly int noiseMode;    // 0 randomDirection, 1 randomWalk, 2 randomPosition
        readonly bool redraw;
        readonly int setSize;      // shadlen3
        readonly int[] perm;       // scratch for redraw

        /// coherence in [0,1]; hasSignal = false for 0% (noise) trials.
        public RDKCore(VisualSettings v, double refreshHz, float coherence, float directionDeg, bool hasSignal, int seed)
        {
            if (v == null) throw new ArgumentNullException(nameof(v));
            if (refreshHz <= 0) throw new ArgumentException("refreshHz must be > 0");
            rng = new Random(seed);
            HasSignal = hasSignal;
            Coherence = hasSignal ? Math.Max(0f, Math.Min(1f, coherence)) : 0f;
            DirectionDeg = directionDeg;

            square = string.Equals(v.apertureShape, "square", StringComparison.OrdinalIgnoreCase);
            radius = v.apertureDiameterDeg * 0.5f;
            radius2 = radius * radius;
            excl2 = v.fixationExclusionDeg * v.fixationExclusionDeg;
            half = radius + Math.Max(v.fieldMarginDeg, v.dotDiameterDeg);
            float side = 2f * half;

            double apertureArea = square ? v.apertureDiameterDeg * v.apertureDiameterDeg : Math.PI * radius2;
            double density = v.dotCount > 0 ? v.dotCount / apertureArea : v.dotDensity;
            int nField = Math.Max(1, (int)Math.Round(density * side * side));

            StepDegPerFrame = (float)(v.speedDegPerSec / refreshHz);
            double th = directionDeg * Math.PI / 180.0;
            sigDx = (float)Math.Cos(th);
            sigDy = (float)Math.Sin(th);

            Shadlen = string.Equals(v.algorithm, "shadlen3", StringComparison.OrdinalIgnoreCase);
            noiseMode = Eq(v.noiseType, "randomWalk") ? 1 : Eq(v.noiseType, "randomPosition") ? 2 : 0;
            redraw = Eq(v.signalSelection, "redraw");

            if (Shadlen) { setSize = nField; NTotal = 3 * nField; LifetimeFrames = 3; }
            else
            {
                NTotal = nField;
                LifetimeFrames = v.dotLifetimeSec > 0 ? Math.Max(1, (int)Math.Round(v.dotLifetimeSec * refreshHz)) : int.MaxValue;
            }

            X = new float[NTotal]; Y = new float[NTotal];
            Visible = new bool[NTotal]; IsSignal = new bool[NTotal]; UseColor2 = new bool[NTotal];
            age = new int[NTotal]; ux = new float[NTotal]; uy = new float[NTotal];
            perm = new int[NTotal];
            for (int i = 0; i < NTotal; i++) perm[i] = i;

            int perGroup = Shadlen ? setSize : NTotal;
            SignalCountTotal = (int)Math.Round(Coherence * perGroup, MidpointRounding.AwayFromZero);

            // Dot colours: exact fraction, random assignment.
            int nColor2 = (int)Math.Round(Math.Max(0f, Math.Min(1f, v.fractionColor2)) * NTotal);
            ChooseSubset(nColor2, UseColor2);

            for (int i = 0; i < NTotal; i++) Place(i);

            if (!Shadlen)
            {
                ChooseSubset(SignalCountTotal, IsSignal);
                for (int i = 0; i < NTotal; i++)
                    age[i] = LifetimeFrames == int.MaxValue ? 0 : rng.Next(LifetimeFrames);
            }
            FrameIndex = 0;
            UpdateVisibility(true);
        }

        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// Advance so that targetFrame is on screen. Returns frames stepped (0 = no change).
        public int AdvanceTo(int targetFrame)
        {
            int n = targetFrame - FrameIndex;
            for (int k = 0; k < n; k++)
            {
                if (Shadlen) StepShadlen(); else StepLifetime();
                FrameIndex++;
                UpdateVisibility(k == n - 1);
            }
            return Math.Max(0, n);
        }

        void StepLifetime()
        {
            if (redraw)
            {
                for (int i = 0; i < NTotal; i++) IsSignal[i] = false;
                ChooseSubset(SignalCountTotal, IsSignal);
            }
            float s = StepDegPerFrame;
            for (int i = 0; i < NTotal; i++)
            {
                age[i]++;
                if (age[i] >= LifetimeFrames) { Place(i); age[i] = 0; Rebirths++; continue; }

                if (IsSignal[i]) { X[i] = Wrap(X[i] + sigDx * s); Y[i] = Wrap(Y[i] + sigDy * s); continue; }

                switch (noiseMode)
                {
                    case 2: // random position
                        PlacePositionOnly(i);
                        break;
                    case 1: // random walk
                        NewDirection(i);
                        X[i] = Wrap(X[i] + ux[i] * s); Y[i] = Wrap(Y[i] + uy[i] * s);
                        break;
                    default: // random direction (fixed for the lifetime)
                        X[i] = Wrap(X[i] + ux[i] * s); Y[i] = Wrap(Y[i] + uy[i] * s);
                        break;
                }
            }
        }

        void StepShadlen()
        {
            // Frame f shows set f % 3; that set was last shown at f - 3.
            int set = (FrameIndex + 1) % 3;
            if (FrameIndex + 1 < 3) return; // sets 1 and 2 appear for the first time at their initial positions
            float s = 3f * StepDegPerFrame;
            int start = set * setSize;
            for (int i = start; i < start + setSize; i++)
            {
                bool sig = HasSignal && rng.NextDouble() < Coherence;
                IsSignal[i] = sig;
                if (sig) { X[i] = Wrap(X[i] + sigDx * s); Y[i] = Wrap(Y[i] + sigDy * s); }
                else { PlacePositionOnly(i); Rebirths++; }
            }
        }

        void ChooseSubset(int k, bool[] flags)
        {
            // Partial Fisher-Yates over perm[]
            for (int i = 0; i < k && i < NTotal; i++)
            {
                int j = i + rng.Next(NTotal - i);
                int tmp = perm[i]; perm[i] = perm[j]; perm[j] = tmp;
                flags[perm[i]] = true;
            }
        }

        void Place(int i) { PlacePositionOnly(i); NewDirection(i); }

        void PlacePositionOnly(int i)
        {
            X[i] = (float)(rng.NextDouble() * 2.0 * half - half);
            Y[i] = (float)(rng.NextDouble() * 2.0 * half - half);
        }

        void NewDirection(int i)
        {
            double th = rng.NextDouble() * 2.0 * Math.PI;
            ux[i] = (float)Math.Cos(th);
            uy[i] = (float)Math.Sin(th);
        }

        float Wrap(float v)
        {
            float side = 2f * half;
            while (v >= half) v -= side;
            while (v < -half) v += side;
            return v;
        }

        bool InsideAperture(float x, float y)
        {
            float r2 = x * x + y * y;
            if (r2 < excl2) return false;
            if (square) return Math.Abs(x) <= radius && Math.Abs(y) <= radius;
            return r2 <= radius2;
        }

        void UpdateVisibility(bool sample)
        {
            int vis = 0, visSig = 0;
            int curSet = FrameIndex % 3;
            for (int i = 0; i < NTotal; i++)
            {
                bool inSet = !Shadlen || (i / setSize) == curSet;
                bool v = inSet && InsideAperture(X[i], Y[i]);
                Visible[i] = v;
                if (v) { vis++; if (IsSignal[i]) visSig++; }
            }
            if (!sample) return;
            FramesSampled++;
            SumVisible += vis;
            SumVisibleSignal += visSig;
        }
    }
}
