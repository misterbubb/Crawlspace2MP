using System;
using System.Collections.Generic;
using System.Linq;

namespace Crawlspace2MP
{
    /// <summary>Implement this interface in a BepInEx plugin to add a selectable multiplayer mode.</summary>
    public interface IGameMode
    {
        /// <summary>Stable, lowercase identifier (for example: "example.survival").</summary>
        string Id { get; }
        /// <summary>Increment when the mode's network payload or synchronized rules change incompatibly.</summary>
        string ProtocolVersion { get; }
        string DisplayName { get; }
        string Description { get; }

        void OnEnabled(GameModeContext context);
        void OnDisabled(GameModeContext context);
        void OnUpdate(GameModeContext context);
        void OnSceneChanged(GameModeContext context, string previousScene, string currentScene);
        void OnPlayerDeath(GameModeContext context, int peerId, bool localPlayer, int deathType);
        void OnNightCompleted(GameModeContext context, int completedNight);
        void OnMessage(GameModeContext context, int senderPeerId, bool request, byte[] payload);
    }

    /// <summary>Convenience base class. Override only the callbacks your mode needs.</summary>
    public abstract class GameModeBase : IGameMode
    {
        public abstract string Id { get; }
        public abstract string ProtocolVersion { get; }
        public abstract string DisplayName { get; }
        public abstract string Description { get; }
        public virtual void OnEnabled(GameModeContext context) { }
        public virtual void OnDisabled(GameModeContext context) { }
        public virtual void OnUpdate(GameModeContext context) { }
        public virtual void OnSceneChanged(GameModeContext context, string previousScene, string currentScene) { }
        public virtual void OnPlayerDeath(GameModeContext context, int peerId, bool localPlayer, int deathType) { }
        public virtual void OnNightCompleted(GameModeContext context, int completedNight) { }
        public virtual void OnMessage(GameModeContext context, int senderPeerId, bool request, byte[] payload) { }
    }

    /// <summary>Read-only session information and safe multiplayer actions available to a game mode.</summary>
    public sealed class GameModeContext
    {
        private readonly Action<string> _setStatus;
        private readonly Action<byte[]> _sendToHost;
        private readonly Action<byte[]> _broadcast;

        internal GameModeContext(bool isHost, bool isConnected, int playerCount, string scene,
            Action<string> setStatus, Action<byte[]> sendToHost, Action<byte[]> broadcast)
        {
            IsHost = isHost;
            IsConnected = isConnected;
            PlayerCount = playerCount;
            ActiveScene = scene ?? string.Empty;
            _setStatus = setStatus;
            _sendToHost = sendToHost;
            _broadcast = broadcast;
        }

        public bool IsHost { get; }
        public bool IsConnected { get; }
        public int PlayerCount { get; }
        public string ActiveScene { get; }

        /// <summary>Set the multiplayer menu's status line. Keep messages short.</summary>
        public void SetStatus(string message) => _setStatus?.Invoke(message ?? string.Empty);

        /// <summary>Send a small request to the host. The host must validate all requested actions.</summary>
        public void SendRequestToHost(byte[] payload) => _sendToHost?.Invoke(payload);

        /// <summary>Send authoritative mode state to every peer. Host only.</summary>
        public void Broadcast(byte[] payload) => _broadcast?.Invoke(payload);
    }

    /// <summary>
    /// Public entry point for third-party game mode plugins. Every player must install compatible
    /// versions of a mode plugin before the host selects it.
    /// </summary>
    public static class GameModeAPI
    {
        public const int ApiVersion = 1;

        /// <summary>Register a mode during your plugin's Awake. Duplicate identifiers are rejected.</summary>
        public static bool Register(IGameMode mode) => GameModeRegistry.Register(mode);

        /// <summary>Available registered mode definitions, excluding the built-in Standard mode.</summary>
        public static IReadOnlyList<IGameMode> RegisteredModes => GameModeRegistry.GetModes();

        /// <summary>Ask the host to select a mode. This succeeds only for the host while in a lobby.</summary>
        public static bool SelectMode(string id) => MPManager.Instance?.PlayerSync?.SetActiveGameMode(id) ?? false;
    }

    internal static class GameModeRegistry
    {
        internal const string StandardId = "builtin.standard";
        internal const string GauntletId = "builtin.gauntlet";
        private static readonly Dictionary<string, IGameMode> Modes = new Dictionary<string, IGameMode>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> LoggedFailures = new HashSet<string>(StringComparer.Ordinal);
        private static string _activeId = StandardId;

        internal static bool Register(IGameMode mode)
        {
            if (mode == null || !IsValidId(mode.Id) || string.IsNullOrWhiteSpace(mode.ProtocolVersion) ||
                mode.ProtocolVersion.Length > 32 || string.IsNullOrWhiteSpace(mode.DisplayName) ||
                mode.DisplayName.Length > 48 || (mode.Description?.Length ?? 0) > 240)
            {
                Plugin.Log?.LogWarning("[GameModeAPI] Rejected mode: provide a valid ID and display name.");
                return false;
            }
            if (mode.Id.Equals(StandardId, StringComparison.OrdinalIgnoreCase) ||
                mode.Id.Equals(GauntletId, StringComparison.OrdinalIgnoreCase) || Modes.ContainsKey(mode.Id))
            {
                Plugin.Log?.LogWarning($"[GameModeAPI] Rejected duplicate or reserved mode ID '{mode.Id}'.");
                return false;
            }
            if (Modes.Count >= 128)
            {
                Plugin.Log?.LogWarning("[GameModeAPI] The 128-mode registration limit has been reached.");
                return false;
            }
            Modes.Add(mode.Id, mode);
            Plugin.Log?.LogInfo($"[GameModeAPI] Registered '{mode.DisplayName}' ({mode.Id}).");
            return true;
        }

        internal static IReadOnlyList<IGameMode> GetModes() => Modes.Values.OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
        internal static string ActiveId => _activeId;
        internal static bool Exists(string id) => id == StandardId || id == GauntletId || Modes.ContainsKey(id ?? string.Empty);
        internal static IGameMode Find(string id) => Modes.TryGetValue(id ?? string.Empty, out var mode) ? mode : null;

        internal static void SetActive(string id, GameModeContext context)
        {
            id = string.IsNullOrWhiteSpace(id) ? StandardId : id;
            if (string.Equals(_activeId, id, StringComparison.OrdinalIgnoreCase)) return;
            var previous = Find(_activeId);
            if (previous != null) Invoke(previous, "disable", () => previous.OnDisabled(context));
            _activeId = id;
            var current = Find(_activeId);
            if (current != null) Invoke(current, "enable", () => current.OnEnabled(context));
        }

        internal static void Update(GameModeContext context)
        {
            var mode = Find(_activeId);
            if (mode != null) Invoke(mode, "update", () => mode.OnUpdate(context));
        }

        internal static void SceneChanged(GameModeContext context, string previous, string current)
        {
            var mode = Find(_activeId);
            if (mode != null) Invoke(mode, "scene change", () => mode.OnSceneChanged(context, previous, current));
        }

        internal static void PlayerDeath(GameModeContext context, int peerId, bool local, int deathType)
        {
            var mode = Find(_activeId);
            if (mode != null) Invoke(mode, "player death", () => mode.OnPlayerDeath(context, peerId, local, deathType));
        }

        internal static void NightCompleted(GameModeContext context, int night)
        {
            var mode = Find(_activeId);
            if (mode != null) Invoke(mode, "night completion", () => mode.OnNightCompleted(context, night));
        }

        internal static void Message(GameModeContext context, int peerId, bool request, byte[] payload)
        {
            var mode = Find(_activeId);
            if (mode != null) Invoke(mode, "message", () => mode.OnMessage(context, peerId, request, payload));
        }

        private static bool IsValidId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '.' || c == '_' || c == '-')) return false;
            return true;
        }

        private static void Invoke(IGameMode mode, string callback, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                string key = mode.Id + ":" + callback;
                if (LoggedFailures.Add(key))
                    Plugin.Log?.LogError($"[GameModeAPI] '{mode.Id}' {callback} callback failed; suppressing repeats: {ex}");
            }
        }
    }
}
