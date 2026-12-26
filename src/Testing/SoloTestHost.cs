#if !QUEST
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crawlspace2MP
{
    /// <summary>
    /// Lets one developer play on the Quest with a single headset. The PC runs as a normal window without VR, hosts a
    /// game by itself, selects Night 1, and readies up as soon as someone else is ready.
    /// </summary>
    internal sealed class SoloTestHost
    {
        private readonly MPManager _manager;
        private const int Night = 2; // The calendar counts the tutorial as 1.
        private float _nextStep = 5f;
        private float _nextSceneLog;
        private bool _windowReady;

        public SoloTestHost(MPManager manager)
        {
            _manager = manager;
            Plugin.Log.LogWarning("[SoloTest] Started with -c2mphost: this PC only stands in as the host");
        }

        /// <summary>
        /// Call before Unity starts VR. With no headset connected the Oculus plugin fails while starting up and
        /// takes the game down with it, so in this mode VR is never started.
        /// </summary>
        public static void RunWithoutHeadset(Harmony harmony)
        {
            var skip = new HarmonyMethod(typeof(SoloTestHost), nameof(Skip));
            // Named with its assembly so that it is loaded now if Unity has not needed it yet.
            var settings = System.Type.GetType("UnityEngine.XR.Management.XRGeneralSettings, Unity.XR.Management");
            var startVr = settings != null ? AccessTools.Method(settings, "InitXRSDK") : null;
            if (startVr == null) Plugin.Log.LogError("[SoloTest] VR startup method not found; the game may crash without a headset");
            else harmony.Patch(startVr, prefix: skip);

            // The game pauses itself while no headset is in focus.
            harmony.Patch(AccessTools.Method(typeof(pausetest2), "Update"), prefix: skip);
            Plugin.Log.LogInfo("[SoloTest] VR startup and the headset-focus pause are disabled");
        }

        private static bool Skip() => false;

        /// <summary>Keeps simulating while another window has focus, at the headset's frame rate.</summary>
        internal static void SetUpWindow()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 72;
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        }

        public void Update()
        {
            if (Time.realtimeSinceStartup < _nextStep) return;
            _nextStep = Time.realtimeSinceStartup + 2f;
            if (!_windowReady)
            {
                _windowReady = true;
                SetUpWindow();
            }
            if (Time.realtimeSinceStartup >= _nextSceneLog)
            {
                _nextSceneLog = Time.realtimeSinceStartup + 20f;
                Plugin.Log.LogInfo($"[SoloTest] scene={SceneManager.GetActiveScene().name} hosting={_manager.IsRunning} connected={_manager.IsConnected} timeScale={Time.timeScale}");
            }
            if (SceneManager.GetActiveScene().name != "Home") return;

            if (!_manager.IsRunning)
            {
                Plugin.Log.LogInfo("[SoloTest] Hosting");
                // Start silent so that a first test exercises gameplay sync only. MIC in the menu turns it on.
                if (_manager.VoiceChat != null) _manager.VoiceChat.Enabled = false;
                _manager.HostGame(4, false);
                return;
            }
            if (!_manager.IsHost) return;
            // The host's Henry only hunts the host, who just stands here. This gives the other player their own.
            if (_manager.PlayerSync != null && !_manager.PlayerSync.IndividualHenryEnabled)
                _manager.PlayerSync.SetIndividualHenryEnabled(true);

            if (calenderControl.nightSelected != Night)
            {
                var calendar = Object.FindObjectOfType<calenderControl>();
                if (calendar == null) return;
                int before = calenderControl.nightSelected;
                if (before < Night) calendar.increaseValue(); else calendar.decreaseValue();
                if (calenderControl.nightSelected == before) return; // That night is not unlocked on this PC.
                Plugin.Log.LogInfo($"[SoloTest] Calendar is now at {calenderControl.nightSelected} (target {Night})");
                _nextStep = Time.realtimeSinceStartup + 0.2f;
                return;
            }

            var sync = _manager.PlayerSync;
            if (_manager.IsConnected && sync != null && !sync.IsLocalReadyForNight && sync.ReadyPlayerCount > 0)
            {
                Plugin.Log.LogInfo("[SoloTest] The other player is ready, readying up too");
                sync.SetLocalDoorReady(true);
            }
        }
    }

    /// <summary>Counts errors from the whole game during a test.</summary>
    internal sealed class TestErrorCounter : BepInEx.Logging.ILogListener
    {
        public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e)
        {
            if ((e.Level & (BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) != 0)
                PlayerSync.TestCountError($"[{e.Source.SourceName}] {e.Data}");
        }

        public void Dispose() { }
    }
}
#endif
