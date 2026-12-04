// TrialLogger.cs
// Trial-by-trial CSV, flushed after every trial so a crash loses at most the current trial.
// The header is taken from the first row's keys; every later row must have the same keys in the
// same order (checked), so columns can never silently shift.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AVMotion
{
    public sealed class Row
    {
        public readonly List<KeyValuePair<string, object>> Cells = new List<KeyValuePair<string, object>>();
        public Row Add(string key, object value) { Cells.Add(new KeyValuePair<string, object>(key, value)); return this; }
    }

    public sealed class TrialLogger : IDisposable
    {
        public readonly string FilePath;
        readonly StreamWriter writer;
        string[] header;

        public TrialLogger(string directory, string fileStem)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileStem + ".csv");
            int v = 1;
            while (File.Exists(path)) path = Path.Combine(directory, fileStem + "_v" + (v++) + ".csv");
            FilePath = path;
            writer = new StreamWriter(FilePath, false, new UTF8Encoding(false));
        }

        public void Write(Row row)
        {
            var keys = row.Cells.Select(c => c.Key).ToArray();
            if (header == null)
            {
                header = keys;
                writer.WriteLine(string.Join(",", header));
            }
            else if (!keys.SequenceEqual(header))
                throw new InvalidOperationException("TrialLogger: row columns differ from the header.");
            writer.WriteLine(string.Join(",", row.Cells.Select(c => Format(c.Value))));
            writer.Flush();
        }

        public static string Format(object o)
        {
            switch (o)
            {
                case null: return "";
                case float f: return float.IsNaN(f) ? "NaN" : f.ToString("R", CultureInfo.InvariantCulture);
                case double d: return double.IsNaN(d) ? "NaN" : d.ToString("R", CultureInfo.InvariantCulture);
                case bool b: return b ? "1" : "0";
                case string s: return (s.Contains(",") || s.Contains("\"") || s.Contains("\n")) ? "\"" + s.Replace("\"", "\"\"").Replace("\n", " ") + "\"" : s;
                default: return Convert.ToString(o, CultureInfo.InvariantCulture);
            }
        }

        public void Dispose() { writer?.Dispose(); }
    }
}
