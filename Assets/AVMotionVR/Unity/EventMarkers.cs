// EventMarkers.cs
// Every trial event is (1) written to <session>_events.csv with frame time and audio DSP time and
// (2) optionally pushed as an LSL string marker for EEG recording.
// LSL support compiles only when the scripting define AVMOTION_LSL is set (Project Settings > Player >
// Scripting Define Symbols) and the LSL4Unity / liblsl C# package is in the project.
// For ERP-grade timing use the photodiode SyncPatch (and an audio splitter into an aux channel);
// network markers carry condition labels and are accurate only to tens of ms.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
#if AVMOTION_LSL
using LSL;
#endif

namespace AVMotion
{
    public enum EventCode
    {
        BlockStart = 10, BlockEnd = 11, TrialStart = 20, VisualOn = 21, AudioOn = 22,
        VisualOff = 23, AudioOff = 24, Response = 25, Feedback = 26, TrialEnd = 29, Message = 30
    }

    public sealed class EventMarkers : IDisposable
    {
        readonly StreamWriter writer;
#if AVMOTION_LSL
        readonly StreamOutlet outlet;
#endif

        public EventMarkers(string directory, string fileStem, EEGSettings eeg)
        {
            Directory.CreateDirectory(directory);
            writer = new StreamWriter(Path.Combine(directory, fileStem + "_events.csv"), false, new UTF8Encoding(false));
            writer.WriteLine("realtime_s,dsp_time_s,frame,code,event,label");
            writer.Flush();
            if (eeg != null && eeg.lslMarkers)
            {
#if AVMOTION_LSL
                var info = new StreamInfo(eeg.lslStreamName, "Markers", 1, LSL.LSL.IRREGULAR_RATE, channel_format_t.cf_string, "avmotion_" + fileStem);
                outlet = new StreamOutlet(info);
#else
                Debug.LogWarning("[AVMotion] eeg.lslMarkers is true but the build has no AVMOTION_LSL define / LSL package: markers go to the events CSV only.");
#endif
            }
        }

        /// time: the realtime the event refers to (e.g. frame time of the first stimulus frame).
        public void Send(EventCode code, string label, double time)
        {
            string line = string.Join(",",
                time.ToString("F6", CultureInfo.InvariantCulture),
                AudioSettings.dspTime.ToString("F6", CultureInfo.InvariantCulture),
                Time.frameCount.ToString(CultureInfo.InvariantCulture),
                ((int)code).ToString(CultureInfo.InvariantCulture),
                code.ToString(),
                "\"" + (label ?? "").Replace("\"", "'") + "\"");
            writer.WriteLine(line);
            writer.Flush();
#if AVMOTION_LSL
            outlet?.push_sample(new[] { $"{(int)code}|{code}|{label}" });
#endif
        }

        public void Dispose()
        {
            writer?.Dispose();
#if AVMOTION_LSL
            outlet?.Dispose();
#endif
        }
    }
}
