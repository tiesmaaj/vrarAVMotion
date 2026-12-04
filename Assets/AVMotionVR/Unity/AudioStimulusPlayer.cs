// AudioStimulusPlayer.cs
// Plays the generated stereo stimulus as plain 2-channel audio on the headset speakers:
// spatialBlend = 0 and every effect bypassed, so Unity's 3D spatializer/HRTF never touches it.
// Onsets are scheduled on the audio DSP clock (sample-accurate) via PlayScheduled.
//
// DspClock maps Time.realtimeSinceStartupAsDouble (frame clock) to AudioSettings.dspTime.
// dspTime only advances once per audio buffer, so a single (realtime, dspTime) pair is off by up
// to one buffer. We keep the max of (dspTime - realtime) over a sliding window, which is the value
// sampled just after a buffer boundary. The remaining constant output latency is removed with the
// avOffsetMs calibration measured with a photodiode + microphone (see README).

using System.Collections.Generic;
using UnityEngine;

namespace AVMotion
{
    public sealed class DspClock
    {
        readonly Queue<KeyValuePair<double, double>> samples = new Queue<KeyValuePair<double, double>>();
        readonly double windowSec;

        public DspClock(double windowSec = 2.0) { this.windowSec = windowSec; }

        public void Sample()
        {
            double rt = Time.realtimeSinceStartupAsDouble;
            samples.Enqueue(new KeyValuePair<double, double>(rt, AudioSettings.dspTime - rt));
            while (samples.Count > 0 && samples.Peek().Key < rt - windowSec) samples.Dequeue();
        }

        public double Offset
        {
            get
            {
                if (samples.Count == 0) return AudioSettings.dspTime - Time.realtimeSinceStartupAsDouble;
                double m = double.NegativeInfinity;
                foreach (var kv in samples) if (kv.Value > m) m = kv.Value;
                return m;
            }
        }

        public double RealtimeToDsp(double realtime) { return realtime + Offset; }
    }

    public class AudioStimulusPlayer : MonoBehaviour
    {
        AudioSource stim;
        AudioSource feedback;
        public readonly DspClock Clock = new DspClock();

        public int SampleRate => AudioSettings.outputSampleRate;

        void Awake()
        {
            stim = gameObject.AddComponent<AudioSource>();
            feedback = gameObject.AddComponent<AudioSource>();
            Configure(stim);
            Configure(feedback);
        }

        static void Configure(AudioSource a)
        {
            a.playOnAwake = false;
            a.loop = false;
            a.spatialBlend = 0f;
            a.spatialize = false;
            a.panStereo = 0f;
            a.dopplerLevel = 0f;
            a.bypassEffects = true;
            a.bypassListenerEffects = true;
            a.bypassReverbZones = true;
            a.volume = 1f;
            a.priority = 0;
        }

        void Update() { Clock.Sample(); }

        public AudioClip MakeClip(string clipName, float[] interleavedStereo)
        {
            var clip = AudioClip.Create(clipName, interleavedStereo.Length / 2, 2, SampleRate, false);
            clip.SetData(interleavedStereo, 0);
            return clip;
        }

        public void ScheduleStimulus(AudioClip clip, double dspTime)
        {
            stim.Stop();
            stim.clip = clip;
            stim.PlayScheduled(dspTime);
        }

        public void StopStimulus() { stim.Stop(); stim.clip = null; }

        public void PlayFeedback(AudioClip clip)
        {
            if (clip != null) feedback.PlayOneShot(clip);
        }
    }
}
