using System;
using System.IO;
using Newtonsoft.Json;
using ObsidianTracker.Core;

namespace ObsidianTracker
{
    /// <summary>Loads and saves <see cref="TrackerState"/> as state.json in the module's directory.</summary>
    internal static class StateStore
    {
        public static TrackerState Load(string path)
        {
            try
            {
                if (File.Exists(path)) return JsonConvert.DeserializeObject<TrackerState>(File.ReadAllText(path), Req.JsonSettings) ?? new TrackerState();
            }
            catch (Exception)
            {
                // Keep the unreadable file for inspection instead of overwriting it on the next save.
                try { File.Copy(path, path + ".bad", true); } catch (Exception) { }
            }
            return new TrackerState();
        }

        public static void Save(string path, TrackerState state) => WriteAtomic(path, JsonConvert.SerializeObject(state, Formatting.Indented, Req.JsonSettings));

        /// <summary>Writes a temp file and swaps it in, so a crash mid-write never leaves a half file.</summary>
        public static void WriteAtomic(string path, string text)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
