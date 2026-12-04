// Adaptive.cs
// Adaptive procedures over coherence. All share IAdaptive so a block can interleave several
// (one per modality). Noise (0%) catch trials must not call Update().
//
//  weighted  : CRT version. After a correct response coherence is lowered (/stepFactor) with
//              p = pLowerAfterCorrect; after an error raised (*stepFactor) with p = pRaiseAfterIncorrect.
//              Defaults (1/3, 2/3) converge near 66.7% correct. Stops after reversalsToStop reversals.
//  nDown1Up  : Levitt transformed staircase. nDown consecutive correct -> lower; any error -> raise.
//              2-down = 70.7%, 3-down = 79.4% correct.
//  quest     : Watson & Pelli (1983) Bayesian adaptive in log10(coherence), Weibull likelihood with
//              guess rate gamma (0.5 for 2AFC) and lapse delta. Trials placed at the posterior-mean
//              threshold shifted to the target proportion correct. Threshold = posterior mean.
// Threshold estimate for staircases = geometric mean of the last reversalsForThreshold reversal values.

using System;
using System.Collections.Generic;

namespace AVMotion
{
    public interface IAdaptive
    {
        float Current { get; }
        bool Done { get; }
        int Trials { get; }
        int Reversals { get; }      // QUEST: 0
        void Update(bool correct);
        float ThresholdEstimate();  // NaN if not available
        string Describe();
    }

    public static class AdaptiveFactory
    {
        public static IAdaptive Create(StaircaseConfig s, int seed)
        {
            switch ((s.type ?? "").ToLowerInvariant())
            {
                case "quest": return new Quest(s);
                case "ndown1up": return new NDownStaircase(s);
                default: return new WeightedStaircase(s, seed);
            }
        }
    }

    public abstract class StaircaseBase : IAdaptive
    {
        protected readonly StaircaseConfig s;
        protected readonly List<float> reversalValues = new List<float>();
        int lastChange;
        public float Current { get; protected set; }
        public int Trials { get; protected set; }
        public int Reversals => reversalValues.Count;
        public bool Done => Reversals >= s.reversalsToStop || Trials >= s.maxTrials;

        protected StaircaseBase(StaircaseConfig cfg)
        {
            s = cfg;
            Current = Math.Max(cfg.minCoherence, Math.Min(cfg.maxCoherence, cfg.startCoherence));
        }

        public abstract void Update(bool correct);

        /// change: -1 lower, +1 raise. Returns true if the level changed.
        protected bool Step(int change)
        {
            float next = change < 0 ? Current / s.stepFactor : Current * s.stepFactor;
            if (next > s.maxCoherence) next = s.maxCoherence;
            if (next < s.minCoherence - 1e-7f || Math.Abs(next - Current) < 1e-7f) return false;
            if (lastChange != 0 && change != lastChange) reversalValues.Add(Current);
            lastChange = change;
            Current = next;
            return true;
        }

        public float ThresholdEstimate()
        {
            int k = Math.Min(s.reversalsForThreshold, reversalValues.Count);
            if (k <= 0) return float.NaN;
            double sumLog = 0;
            for (int i = reversalValues.Count - k; i < reversalValues.Count; i++) sumLog += Math.Log(reversalValues[i]);
            return (float)Math.Exp(sumLog / k);
        }

        public abstract string Describe();
    }

    public sealed class WeightedStaircase : StaircaseBase
    {
        readonly Random rng;
        public WeightedStaircase(StaircaseConfig cfg, int seed) : base(cfg) { rng = new Random(seed); }

        public override void Update(bool correct)
        {
            Trials++;
            if (correct) { if (rng.NextDouble() < s.pLowerAfterCorrect) Step(-1); }
            else { if (rng.NextDouble() < s.pRaiseAfterIncorrect) Step(+1); }
        }

        public override string Describe() => $"weighted(pLower={s.pLowerAfterCorrect:F2}, pRaise={s.pRaiseAfterIncorrect:F2})";
    }

    public sealed class NDownStaircase : StaircaseBase
    {
        int run;
        public NDownStaircase(StaircaseConfig cfg) : base(cfg) { }

        public override void Update(bool correct)
        {
            Trials++;
            if (correct)
            {
                run++;
                if (run >= Math.Max(1, s.nDown)) { run = 0; Step(-1); }
            }
            else { run = 0; Step(+1); }
        }

        public override string Describe() => $"{s.nDown}-down-1-up";
    }

    public sealed class Quest : IAdaptive
    {
        readonly StaircaseConfig s;
        readonly double[] grid;     // candidate log10 thresholds
        readonly double[] logPost;
        readonly double xOffset;    // placement offset so trials target questTargetPCorrect
        readonly double xMin, xMax;

        public int Trials { get; private set; }
        public int Reversals => 0;
        public float Current { get; private set; }
        public bool Done => Trials >= Math.Min(s.questTrials, s.maxTrials) ||
                            (s.questStopSdLog10 > 0 && Trials >= 10 && PosteriorSd() < s.questStopSdLog10);

        public Quest(StaircaseConfig cfg)
        {
            s = cfg;
            xMin = Math.Log10(Math.Max(1e-4, cfg.minCoherence));
            xMax = Math.Log10(Math.Max(cfg.minCoherence, cfg.maxCoherence));
            double lo = xMin - 1.0, hi = xMax + 1.0, d = 0.01;
            int n = (int)Math.Round((hi - lo) / d) + 1;
            grid = new double[n];
            logPost = new double[n];
            double mu = Math.Log10(Math.Max(1e-4, cfg.questPriorThreshold));
            double sd = Math.Max(1e-3, cfg.questPriorSdLog10);
            for (int i = 0; i < n; i++)
            {
                grid[i] = lo + i * d;
                double z = (grid[i] - mu) / sd;
                logPost[i] = -0.5 * z * z;
            }
            // Solve psi(xOffset) = target with threshold at 0.
            double target = Math.Max(cfg.questGamma + 0.01, Math.Min(0.99, cfg.questTargetPCorrect));
            double loX = -3, hiX = 3;
            for (int it = 0; it < 80; it++)
            {
                double mid = 0.5 * (loX + hiX);
                if (Psi(mid, 0) < target) loX = mid; else hiX = mid;
            }
            xOffset = 0.5 * (loX + hiX);
            Current = Place();
        }

        double Psi(double x, double t)
        {
            double weib = 1.0 - Math.Exp(-Math.Pow(10.0, s.questBeta * (x - t)));
            return s.questDelta * s.questGamma + (1.0 - s.questDelta) * (s.questGamma + (1.0 - s.questGamma) * weib);
        }

        double PosteriorMean()
        {
            double max = double.NegativeInfinity;
            foreach (double v in logPost) if (v > max) max = v;
            double sw = 0, sx = 0;
            for (int i = 0; i < grid.Length; i++) { double w = Math.Exp(logPost[i] - max); sw += w; sx += w * grid[i]; }
            return sx / sw;
        }

        double PosteriorSd()
        {
            double max = double.NegativeInfinity;
            foreach (double v in logPost) if (v > max) max = v;
            double sw = 0, sx = 0, sxx = 0;
            for (int i = 0; i < grid.Length; i++)
            {
                double w = Math.Exp(logPost[i] - max);
                sw += w; sx += w * grid[i]; sxx += w * grid[i] * grid[i];
            }
            double m = sx / sw;
            return Math.Sqrt(Math.Max(0, sxx / sw - m * m));
        }

        float Place()
        {
            double x = PosteriorMean() + xOffset;
            x = Math.Max(xMin, Math.Min(xMax, x));
            return (float)Math.Pow(10.0, x);
        }

        public void Update(bool correct)
        {
            Trials++;
            double x = Math.Log10(Current);
            for (int i = 0; i < grid.Length; i++)
            {
                double p = Psi(x, grid[i]);
                p = Math.Max(1e-12, Math.Min(1 - 1e-12, p));
                logPost[i] += Math.Log(correct ? p : 1.0 - p);
            }
            Current = Place();
        }

        public float ThresholdEstimate() => (float)Math.Pow(10.0, PosteriorMean());
        public string Describe() => $"QUEST(beta={s.questBeta}, gamma={s.questGamma}, delta={s.questDelta}, target={s.questTargetPCorrect})";
    }
}
