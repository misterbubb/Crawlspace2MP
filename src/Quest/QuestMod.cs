#if QUEST
using System;
using System.IO;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: MelonInfo(typeof(Crawlspace2MP.QuestMod), Crawlspace2MP.PluginInfo.PLUGIN_NAME, Crawlspace2MP.PluginInfo.PLUGIN_VERSION, "mrbub")]
[assembly: MelonGame(null, null)]
[assembly: HarmonyDontPatchAll]

namespace Crawlspace2MP
{
    /// <summary>Entry point for the standalone Quest build (LemonLoader). The PC entry point is Plugin.Awake.</summary>
    public class QuestMod : MelonMod
    {
        private bool _started;
        private float _nextBeat;
        internal static string DataFolder => Path.Combine(MelonEnvironment.UserDataDirectory, "Crawlspace2MP");

        public override void OnInitializeMelon()
        {
            QuestSettings.Load();
            Plugin.Log = new QuestLog(DataFolder);
            TestMode.Detect();
            Plugin.VerboseLogging = QuestSettings.VerboseLogging || TestMode.Auto;
            QuestNativeOutput.Capture(DataFolder);
            Plugin.Log.LogInfo($"Crawlspace 2 Multiplayer v{PluginInfo.PLUGIN_VERSION} (Quest) loading...");
        }

        public override void OnUpdate()
        {
            if (_started)
            {
                QuestStartup.Update();
                ModBehaviour.UpdateAll();
                if (Time.realtimeSinceStartup >= _nextBeat)
                {
                    // Shows how far a session got when it ends without a goodbye.
                    _nextBeat = Time.realtimeSinceStartup + 10f;
                    Plugin.LogDebug($"[Quest] running t={Time.realtimeSinceStartup:F0}s fps={1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):F0} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
                }
                return;
            }
            _started = true;
            try
            {
                Plugin.LogDebug("[Quest] startup: checking game fields");
                Plugin.CheckGameFields();
                // Before the first scene, which already runs game code that the mod changes.
                Plugin.LogDebug("[Quest] startup: patches");
                PatchGame();
                QuestStartup.Begin();
                Plugin.LogDebug("[Quest] startup: manager");

                var manager = new GameObject("Crawlspace2MP_Manager");
                UnityEngine.Object.DontDestroyOnLoad(manager);
                manager.hideFlags = HideFlags.HideAndDontSave;
                ModBehaviour.Attach<MPManager>(manager);
                Plugin.Log.LogInfo("Multiplayer mod loaded!");
            }
            catch (Exception ex) { Plugin.Log.LogError($"Startup failed: {ex}"); }
        }

        // Patch one class at a time so a single failure is reported by name and does not disable the rest.
        private void PatchGame()
        {
            int applied = 0, failed = 0;
            foreach (var type in typeof(QuestMod).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try
                {
                    Plugin.LogDebug($"[Quest] Patching {type.Name}");
                    HarmonyInstance.CreateClassProcessor(type).Patch();
                    applied++;
                }
                catch (Exception ex)
                {
                    failed++;
                    Plugin.Log.LogError($"[Quest] Patch class {type.Name} failed: {ex}");
                }
            }
            Plugin.Log.LogInfo($"[Quest] {applied} patch classes applied, {failed} failed");
        }
    }

    /// <summary>Settings in UserData/MelonPreferences.cfg.</summary>
    public static class QuestSettings
    {
        public static bool VerboseLogging { get; private set; }
        private static MelonPreferences_Entry<string> _network, _color, _name;
        /// <summary>Online or Wifi. Empty picks the best one available.</summary>
        public static string Network
        {
            get => _network?.Value ?? "";
            set { if (_network == null) return; _network.Value = value; MelonPreferences.Save(); }
        }

        /// <summary>The name of a color. Empty picks a free one.</summary>
        public static string Color
        {
            get => _color?.Value ?? "";
            set { if (_color == null) return; _color.Value = value; MelonPreferences.Save(); }
        }

        /// <summary>What other players see. Empty makes one up.</summary>
        public static string Name
        {
            get => _name?.Value ?? "";
            set { if (_name == null) return; _name.Value = value; MelonPreferences.Save(); }
        }

        internal static void Load()
        {
            var category = MelonPreferences.CreateCategory("Crawlspace2MP");
            _name = category.CreateEntry("PlayerName", "", "Name shown to other players. The menu changes this");
            var verbose = category.CreateEntry("VerboseLogging", false, "Detailed diagnostic logging. Turn this on when reporting bugs");
            _network = category.CreateEntry("Network", "", "How to connect: Online or Wifi. The menu changes this");
            _color = category.CreateEntry("Color", "", "The color of your headset. The menu changes this");
            MelonPreferences.Save();
            VerboseLogging = verbose.Value;
        }
    }

    /// <summary>
    /// The PC build's logger calls, written to the loader log and to a file of our own that is flushed on
    /// every line, so the last lines before a crash survive.
    /// </summary>
    public sealed class QuestLog
    {
        private readonly object _lock = new object();
        private readonly StreamWriter _file;

        public QuestLog(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                foreach (var old in Directory.GetFiles(folder, "mp_*.log"))
                    if (File.GetLastWriteTime(old) < DateTime.Now.AddDays(-7)) File.Delete(old);
                _file = new StreamWriter(Path.Combine(folder, $"mp_{DateTime.Now:yyyyMMdd_HHmmss}.log")) { AutoFlush = true };
            }
            catch (Exception ex) { MelonLogger.Warning($"No separate log file: {ex.Message}"); }
        }

        public void LogInfo(object message) { MelonLogger.Msg(message); Write("INFO", message); }
        public void LogWarning(object message) { MelonLogger.Warning(message); Write("WARN", message); }
        public void LogError(object message) { if (TestMode.Auto) PlayerSync.TestCountError(message?.ToString()); MelonLogger.Error(message); Write("ERROR", message); }

        private void Write(string level, object message)
        {
            if (_file == null) return;
            lock (_lock) _file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}");
        }
    }
}
#endif
