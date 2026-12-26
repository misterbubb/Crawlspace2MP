using System;
using System.Collections.Generic;
using System.IO;

namespace Crawlspace2MP
{
    /// <summary>Which ways to connect this device has, which one to start with, and how to make each of them.</summary>
    internal static class Transports
    {
        private const string OnlineGuard = "online";
        private static readonly List<TransportKind> _available = new List<TransportKind>();
        private static double _guardUntil = -1;
#if !QUEST
        private static SteamTransport _steam;
#endif
#if EOS
        private static EosConfig _eos;
#endif

        public static IReadOnlyList<TransportKind> Available => _available;

        public static void Detect()
        {
            _available.Clear();
#if EOS
            _eos = EosConfig.Load(Plugin.SettingsFolder, out string problem);
            if (_eos != null) problem = EosLibrary.Problem();
            if (problem == null)
            {
                Plugin.Log.LogInfo($"[EOS] Online play is ready, set up by {(_eos.BuiltIn ? "this build" : EosConfig.FileName)}");
                _available.Add(TransportKind.Online);
            }
            else
            {
                Plugin.Log.LogInfo($"[EOS] Online play is not set up: {problem}");
                WriteTemplate();
            }
#endif
#if !QUEST
            _available.Add(TransportKind.Steam);
#endif
            _available.Add(TransportKind.Wifi);
        }

        /// <summary>The player's last choice if this device still has it, or else the first one available.</summary>
        public static TransportKind Startup()
        {
            var kind = _available[0];
#if !QUEST
            // Launched from a Steam invite.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "+connect_lobby") >= 0) return TransportKind.Steam;
#endif
            if (TestMode.Any)
            {
                // Always online when it is available, whatever is chosen in the menu or happened last time.
                CrashGuard.Leave(OnlineGuard);
            }
            else if (Enum.TryParse(Plugin.SavedNetwork, true, out TransportKind saved) && _available.Contains(saved)) kind = saved;
            return kind == TransportKind.Online && CrashGuard.Crashed(OnlineGuard) ? After(kind) : kind;
        }

        public static TransportKind After(TransportKind kind) => _available[(_available.IndexOf(kind) + 1) % _available.Count];

        /// <summary>The player picked this one in the menu, so it also gets another chance after a crash.</summary>
        public static void Chosen(TransportKind kind)
        {
            Plugin.SavedNetwork = kind.ToString();
            if (kind == TransportKind.Online) CrashGuard.Leave(OnlineGuard);
        }

        /// <summary>Epic's library is about to be loaded, the part that could take the game down.</summary>
        public static void OnlineStarting()
        {
            CrashGuard.Mark(OnlineGuard);
            _guardUntil = Now + 15;
        }

        /// <summary>Clears the crash marker once online play has been running for a while.</summary>
        public static void Update(INetworkTransport active)
        {
#if !QUEST
            if (active.Kind != TransportKind.Steam) _steam?.UpdateInactive();
#endif
            if (_guardUntil < 0) return;
            // Signed in means that all the risky steps are over. Closing the game now is not a crash.
            bool signedIn = active.Kind == TransportKind.Online && active.LocalPlayerId != 0;
            if (!signedIn && Now < _guardUntil) return;
            _guardUntil = -1;
            CrashGuard.Leave(OnlineGuard);
        }

        private static double Now => UnityEngine.Time.realtimeSinceStartup;

        public static INetworkTransport Create(TransportKind kind)
        {
            switch (kind)
            {
#if EOS
                case TransportKind.Online:
                    return new EosTransport(EosSdkBackend.Get(_eos), PlayerName(), PluginInfo.PLUGIN_VERSION);
#endif
#if !QUEST
                case TransportKind.Steam:
                    return _steam ?? (_steam = new SteamTransport());
#endif
                default:
                    return new LanTransport(PlayerName(), PluginInfo.PLUGIN_VERSION);
            }
        }

        /// <summary>Lets go of a transport that is being replaced. Steam stays, because it can only start once.</summary>
        public static void Release(INetworkTransport transport)
        {
            if (transport is LanTransport lan) lan.Dispose();
            else if (transport is EosTransport eos) eos.Dispose();
        }

        private static string PlayerName()
        {
#if QUEST
            return QuestSettings.PlayerName;
#else
            if (TestMode.Auto) return TestMode.HostName;
            if (_steam == null) _steam = new SteamTransport();
            string name = _steam.Initialize() ? _steam.GetPlayerName() : "";
            return string.IsNullOrEmpty(name) || name == "Unknown" ? "PC Player" : name;
#endif
        }

#if EOS
        private static void WriteTemplate()
        {
            string path = Path.Combine(Plugin.SettingsFolder, EosConfig.FileName);
            try { if (_eos == null && !File.Exists(path)) File.WriteAllText(path, EosConfig.Template); }
            catch (Exception ex) { Plugin.LogDebug($"[EOS] No settings template: {ex.Message}"); }
        }
#endif
    }
}
