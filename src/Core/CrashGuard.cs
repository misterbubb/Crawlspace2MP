using System.IO;

namespace Crawlspace2MP
{
    /// <summary>
    /// A crash in native code cannot be caught. Something risky leaves a marker file while it runs; if the marker
    /// is still there on the next launch, that step took the game down and is skipped once.
    /// </summary>
    internal static class CrashGuard
    {
        private static string PathOf(string what) => Path.Combine(Plugin.SettingsFolder, $"loading-{what}.txt");

        /// <summary>False when the last launch died in this step. The launch after this one tries it again.</summary>
        public static bool Enter(string what)
        {
            if (Crashed(what)) return false;
            Mark(what);
            return true;
        }

        /// <summary>True once after a launch that died in this step. For steps that only begin later, with Mark.</summary>
        public static bool Crashed(string what)
        {
            if (!File.Exists(PathOf(what))) return false;
            Plugin.Log.LogError($"The game stopped while loading {what} last time, so it is off until the next launch");
            Leave(what);
            return true;
        }

        public static void Mark(string what)
        {
            try { File.WriteAllText(PathOf(what), PluginInfo.PLUGIN_VERSION); }
            catch (System.Exception ex) { Plugin.Log.LogWarning($"No crash marker for {what}: {ex.Message}"); }
        }

        public static void Leave(string what)
        {
            try { File.Delete(PathOf(what)); }
            catch (System.Exception ex) { Plugin.Log.LogWarning($"Could not remove the crash marker for {what}: {ex.Message}"); }
        }
    }
}
