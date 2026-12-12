// Disk persistence for TrackerState: load, save and an atomic text write.
// Used by the module, the set session, the refresh loop and the account reader.
using System;
using System.IO;
using Newtonsoft.Json;
using LLLA.Core;

namespace LLLA
{
    /// <summary>Loads and saves <see cref="TrackerState"/> as state.json in the module's directory.</summary>
    internal static class StateStore
    {
        /// <summary>Reads the state file at <paramref name="path"/>; returns an empty state when it is missing or unreadable (an unreadable file is copied to path + ".bad").</summary>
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

        /// <summary>Writes the state as indented JSON to <paramref name="path"/> through <see cref="WriteAtomic"/>.</summary>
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
