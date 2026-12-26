using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// Special ways to start the game, used only while developing the mod. Nothing here is saved: they last for one
    /// launch, and a normal launch is always normal.
    ///   PC, -c2mphost         no VR; hosts by itself and stands still, for playing on the Quest with one headset
    ///   PC, -c2mptest NAME    no VR; hosts as NAME and runs the automatic test with the Quest
    ///   Quest, autotest.txt   joins the test host whose name is in that file, which is deleted right away
    /// </summary>
    internal static class TestMode
    {
        /// <summary>The automatic test is running on this device.</summary>
        public static bool Auto { get; private set; }
        /// <summary>This PC only stands in as the host.</summary>
        public static bool StandIn { get; private set; }
        public static string HostName { get; private set; } = "";
        public static bool Any => Auto || StandIn;

        /// <summary>Monsters cannot kill this player, so that only the deaths being tested happen.</summary>
        public static bool Immortal { get; set; }

        /// <summary>Who would have killed this player while they were protected.</summary>
        public static readonly SortedSet<string> CaughtBy = new SortedSet<string>();

        /// <summary>True when a kill has to be cancelled because of the test. It is written down instead.</summary>
        public static bool Survives(string killer)
        {
            if (Immortal) CaughtBy.Add(killer);
            return Immortal;
        }

        private static bool _hadProgress;
        private static int _progress;

        public static void Detect()
        {
#if QUEST
            string path = Path.Combine(Plugin.SettingsFolder, "autotest.txt");
            try
            {
                if (!File.Exists(path)) return;
                HostName = File.ReadAllText(path).Trim();
                Auto = HostName.Length > 0;
                File.Delete(path);
            }
            // The test script removes the file as well.
            catch (Exception ex) { Plugin.Log.LogWarning($"[Test] {path}: {ex.Message}"); }
#else
            var args = Environment.GetCommandLineArgs();
            StandIn = Array.IndexOf(args, "-c2mphost") >= 0;
            int at = Array.IndexOf(args, "-c2mptest");
            if (at < 0 || at + 1 >= args.Length) return;
            HostName = args[at + 1];
            Auto = true;
#endif
        }

        public static void RememberProgress()
        {
            _hadProgress = PlayerPrefs.HasKey("NightsCompleted");
            _progress = PlayerPrefs.GetInt("NightsCompleted", 0);
        }

        /// <summary>Finishing nights in a test must not unlock them in the player's own save.</summary>
        public static void ProtectProgress()
        {
            if (_hadProgress)
            {
                if (PlayerPrefs.GetInt("NightsCompleted", 0) != _progress) PlayerPrefs.SetInt("NightsCompleted", _progress);
            }
            else if (PlayerPrefs.HasKey("NightsCompleted")) PlayerPrefs.DeleteKey("NightsCompleted");
        }
    }
}
