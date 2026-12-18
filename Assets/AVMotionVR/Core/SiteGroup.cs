// SiteGroup.cs
// Site + group ID used in every data file name. The experimenter picks the site (one letter) and a group
// number (1-99) in the setup menu; together they form the group ID, e.g. "V01". Change the group number
// when the task changes, so data from different task versions never share a name.
// No UnityEngine dependency.

using System;

namespace AVMotion
{
    public static class SiteGroup
    {
        /// Site letters and names. Adding a site needs a new build.
        public static readonly string[] Codes = { "V", "Y", "I", "C" };
        public static readonly string[] Names = { "Vanderbilt", "Yale", "IIT", "CHUV" };

        public const int MinGroup = 1, MaxGroup = 99;

        public static int SiteIndex(string code) =>
            Array.FindIndex(Codes, c => string.Equals(c, (code ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        public static bool IsValid(string code, int group) => SiteIndex(code) >= 0 && group >= MinGroup && group <= MaxGroup;

        public static string SiteName(string code) { int i = SiteIndex(code); return i >= 0 ? Names[i] : "?"; }

        /// "V" + 1 -> "V01".
        public static string Id(string code, int group) => $"{Codes[SiteIndex(code)]}{group:D2}";

        /// File stem for a session: avmotionVR_V01_P001_S1_<experiment file>_<yyyyMMdd_HHmmss>.
        public static string Stem(string groupId, int participant, int session, string configName, DateTime t) =>
            $"avmotionVR_{groupId}_P{participant:D3}_S{session}_{configName}_{t:yyyyMMdd_HHmmss}";
    }
}
