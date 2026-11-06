using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using GorillaLocomotion;
using TMPro;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public partial class PlayerSync
    {
        private const int VIS_HENRY = 1 << 0;
        private const int VIS_HAROLD = 1 << 1;
        private const int VIS_SPARKY = 1 << 2;
        private const int VIS_JEFF = 1 << 3;
        private const int VIS_SMILE = 1 << 4;
        private const int VIS_CLOWN = 1 << 5;
        private const int VIS_PAINTING_TALL_1 = 1 << 6;
        private const int VIS_PAINTING_TALL_2 = 1 << 7;
        private const int VIS_PAINTING_TALL_3 = 1 << 8;
        private const int VIS_PAINTING_SQUARE_1 = 1 << 9;
        private const int VIS_PAINTING_SQUARE_2 = 1 << 10;
        private const int VIS_PAINTING_SQUARE_3 = 1 << 11;

        private Dictionary<int, RemotePlayer> _remotePlayers = new Dictionary<int, RemotePlayer>();
        private readonly HashSet<int> _readyPeers = new HashSet<int>();
        private bool _localReadyForNight;
        private bool _localReadyConfirmed;
        private float _lastReadyRequestTime;
        private int _remoteReadyCount;
        private int _remoteReadyTotal = 1;
        private int _remoteReadyNight = -1;
        private bool _nightStartRequested;
        private bool _exitDoorTransitionStarted;
        public bool IsLocalReadyForNight => _localReadyForNight;
        public bool IsLocalReadyConfirmed => _localReadyConfirmed;
        public int ReadyPlayerCount => _steam != null && _steam.IsHost
            ? (_localReadyForNight ? 1 : 0) + _readyPeers.Count
            : _remoteReadyCount;
        public int ReadyPlayerTotal => _steam != null && _steam.IsHost
            ? (_steam.ConnectedPeerCount + 1)
            : Mathf.Max(1, _remoteReadyTotal);
        public bool AllPlayersReadyForNight => ReadyPlayerTotal > 0 && ReadyPlayerCount >= ReadyPlayerTotal;

        // Ear state is per peer: any one living player covering their ears can block Sparky.
        private readonly Dictionary<int, bool> _remotePlayersCoveringEars = new Dictionary<int, bool>();
        public bool IsAnyPlayerCoveringEars
        {
            get
            {
                if (earMaster.isCoveringEars) return true;
                foreach (bool isCovering in _remotePlayersCoveringEars.Values)
                    if (isCovering) return true;
                return false;
            }
        }

        // Version checking
        private Dictionary<int, string> _peerVersions = new Dictionary<int, string>();
        private readonly Dictionary<int, Dictionary<string, string>> _peerGameModes = new Dictionary<int, Dictionary<string, string>>();
        public event Action<int, string> OnVersionMismatch;  // peerId, theirVersion

        // Ping tracking
        private Dictionary<int, float> _peerPings = new Dictionary<int, float>();  // peerId -> ping in ms
        private Dictionary<int, float> _pendingPings = new Dictionary<int, float>();  // peerId -> send time
        private float _lastPingTime = 0f;
        private const float PING_INTERVAL = 2f;  // Ping every 2 seconds
        public float GetPing(int peerId) => _peerPings.TryGetValue(peerId, out float ping) ? ping : -1f;
        public float AveragePing => _peerPings.Count > 0 ? GetAveragePing() : -1f;

        private float GetAveragePing()
        {
            if (_peerPings.Count == 0) return -1f;
            float total = 0f;
            foreach (var ping in _peerPings.Values) total += ping;
            return total / _peerPings.Count;
        }

        // Spawn point tracking (for potential future use)
        private Vector3 _levelSpawnPoint = Vector3.zero;
        private Quaternion _levelSpawnRotation = Quaternion.identity;
        private bool _spawnPointCaptured = false;

        // Track connected peer IDs separately (survives scene changes)
        private HashSet<int> _connectedPeerIds = new HashSet<int>();

        // Ghost state tracking
        private bool _localIsGhost = false;
        private bool _pendingGhostTeleport = false;
        private bool _pendingHomeLoad = false; // Set when both players are ghosts, processed in Update
        private float _pendingHomeLoadTimer = 0f; // Delay before loading Home to let jumpscare finish
        private string _ghostSceneToReload = null;
        public bool IsLocalGhost => _localIsGhost;
        public bool IsRemotePlayerGhost(int peerId) => _remotePlayers.TryGetValue(peerId, out var remote) && remote.IsGhost;
        public bool IsApplyingRemoteGauntletDeathCue => _applyingRemoteGauntletDeathCue;
        public bool IsDyingThisFrame { get; set; } // Set during death Prefix, prevents ghost block from cancelling the jumpscare
        public static bool IsGhostSceneReload = false; // Prevent normal death flow

        // Cached references
        private Player _gorillaPlayer;
        private MoveTypeController _moveController;
        private HandControl _handControl;
        private Camera _mainCamera;
        private Transform _playerTransform;
        private float _nextTrackingReferenceSearchTime;

        // OVR tracking
        private Transform _ovrLeftHand;
        private Transform _ovrRightHand;
        private Transform _ovrHead;

        private float _syncInterval = 0.033f; // ~30 updates per second for smoother movement
        private float _lastSyncTime;

        // Flashlight tracking
        private Flashlight _localFlashlight;
        private FlashlightControl _localFlashlightControl;
        private bool _lastFlashlightState = false;

        // Scene tracking
        private string _lastScene = "";
        public static bool IsLoadingFromSync = false; // Prevent infinite loop

        // Calendar tracking (host only)
        private int _lastNightSelected = -1;

        // TV sync tracking
        private UnityEngine.Video.VideoPlayer _tvVideoPlayer;
        private float _lastTvSyncTime = 0f;
        private float _tvSyncInterval = 5f; // Sync TV every 5 seconds

        // Painting sync tracking
        private paintingControl _paintingControl;
        private float _lastPaintingSyncTime = 0f;
        private float _paintingSyncInterval = 1f; // Sync paintings every second

        // Monster sync tracking
        private sparkyBrain _sparky;
        private jeffBrain _jeff;
        private SmileBrain _smile;
        private henryBrain _henry;
        private mapEnBrain _harold;
        private clownRandom _clown;
        private float _lastMonsterSyncTime = 0f;
        private float _lastVersionCheckRetryTime = 0f;
        private float _monsterSyncInterval = 0.05f; // 20 Hz snapshots; keep remote kill checks responsive
        private int _monsterSyncSequence;
        private int _lastMonsterSyncSequence;
        private int _monsterSyncSenderPeerId = -1;
        private bool _hasMonsterSyncSequence;
        private Vector3 _targetHenryPosition;
        private Quaternion _targetHenryRotation;
        private Vector3 _targetHaroldPosition;
        private Quaternion _targetHaroldRotation;
        private bool _hasHenryTarget;
        private bool _hasHaroldTarget;
        private readonly Dictionary<int, float> _targetedKillCooldowns = new Dictionary<int, float>();
        private readonly Dictionary<int, RemoteCrankState> _remoteCrankStates = new Dictionary<int, RemoteCrankState>();
        private int _remoteCrankDisplayPeerId = -1;
        private volatile bool _pendingMonsterAuthorityTransition;

        private sealed class PeerEntityVisibility
        {
            public int Mask;
            public float UpdatedAt;
            public readonly HashSet<ulong> VisibleHenryOwners = new HashSet<ulong>();
        }

        private readonly Dictionary<int, PeerEntityVisibility> _peerEntityVisibility = new Dictionary<int, PeerEntityVisibility>();
        private readonly Dictionary<GameObject, Renderer[]> _entityRendererCache = new Dictionary<GameObject, Renderer[]>();
        private readonly HashSet<Renderer> _ghostHiddenRenderers = new HashSet<Renderer>();
        private int _lastLocalVisibilityMask = -1;
        private int _lastGhostAppliedMask = -1;
        private int _lastGhostPaintingState = int.MinValue;
        private int _authoritativeGhostVisibilityMask;
        private readonly HashSet<ulong> _authoritativeVisibleHenryOwners = new HashSet<ulong>();
        private float _lastVisibilityUpdateTime;
        private const float ENTITY_VISIBILITY_INTERVAL = 0.1f;
        private const float ENTITY_VISIBILITY_TIMEOUT = 0.75f;

        private sealed class HenryNetworkState
        {
            public int Sequence;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool Resetting;
            public bool Chasing;
            public int Image;
            public float UpdatedAt;
        }

        private sealed class RemoteCrankState
        {
            public bool HasBattery;
            public float Charge;
            public Quaternion Rotation;
        }

        private readonly Dictionary<ulong, HenryNetworkState> _individualHenryStates = new Dictionary<ulong, HenryNetworkState>();
        private readonly Dictionary<ulong, henryBrain> _individualHenryReplicas = new Dictionary<ulong, henryBrain>();
        private readonly Dictionary<ulong, bool[]> _individualHenryRendererDefaults = new Dictionary<ulong, bool[]>();
        private readonly HashSet<ulong> _individualHenryHidden = new HashSet<ulong>();
        private readonly Dictionary<ulong, int> _individualHenryDisplayedImages = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, int> _individualHenrySequences = new Dictionary<ulong, int>();
        private int _individualHenrySequence;
        private float _lastIndividualHenryManageTime;
        private float _lastIndividualHenrySyncTime;
        private const float INDIVIDUAL_HENRY_SYNC_INTERVAL = 0.05f;
        private bool _applyingRemoteGauntletDeathCue;
        private readonly Dictionary<LeaveDoorControl, Vector3> _exitLabelOriginalLocalPositions = new Dictionary<LeaveDoorControl, Vector3>();

        // The lobby owner remains the sole monster authority, including while ghosted.
        // Steam lobby migration elects a replacement if the owner disconnects.
        public bool ShouldControlMonsters => _steam != null && _steam.IsHost;

        // Battery sync tracking - SEPARATE batteries per player
        // Each player has their own battery state, but we sync slot placements
        private float _lastBatterySyncTime = 0f;
        private float _batterySyncInterval = 0.1f; // Sync battery 10 times per second
        private int _lastBatteryLocationID = -999;
        private bool _lastBatteryInBackpack = false;
        private float _lastBatteryCharge = -1f;
        private bool _lastLeftHolding = false;
        private bool _lastRightHolding = false;

        // Remote player battery states (for display purposes)
        private Dictionary<int, RemoteBatteryState> _remoteBatteryStates = new Dictionary<int, RemoteBatteryState>();

        // Crank sync tracking
        private crankControl _crankControl;
        private float _lastCrankSyncTime = 0f;
        private float _crankSyncInterval = 0.2f; // Sync crank 5 times per second
        private float _lastCrankCharge = -1f;
        private bool _lastCrankHasBattery = false;

        public class RemoteBatteryState
        {
            public float Charge;
            public int LocationID;
            public bool InBackpack;
            public bool LeftHolding;
            public bool RightHolding;
        }

        // Interaction locking - one player at a time
        // Key: interaction type (e.g., "puzzle_1", "crank")
        // Value: peer ID who has the lock (-1 = local player, 0+ = remote peer)
        private static Dictionary<string, int> _interactionLocks = new Dictionary<string, int>();
        private static Dictionary<string, float> _lockTimestamps = new Dictionary<string, float>(); // When lock was last refreshed
        private const float LOCK_TIMEOUT = 5.0f; // Lock expires after 5 seconds without refresh (increased for international play)
        private float _lastLockCleanupTime = 0f;
        private HashSet<string> _localActiveLocks = new HashSet<string>();

        // Scene load delay for clients (to match host fade timing)
        private float _sceneLoadDelayTimer = 0f;
        private const float SCENE_LOAD_DELAY = 0.5f; // Half second delay to let fade start

        // Check if an interaction is locked by another player
        public static bool IsLockedByOther(string interactionId)
        {
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                // Check if lock has expired
                if (_lockTimestamps.TryGetValue(interactionId, out float timestamp))
                {
                    if (Time.time - timestamp > LOCK_TIMEOUT)
                    {
                        // Lock expired, remove it
                        _interactionLocks.Remove(interactionId);
                        _lockTimestamps.Remove(interactionId);
                        return false;
                    }
                }
                return lockHolder != -1; // -1 means we hold it
            }
            return false;
        }

        // Check if we hold a lock
        public static bool IsLockedByUs(string interactionId)
        {
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                return lockHolder == -1;
            }
            return false;
        }

        // Refresh a lock (acquire if not held, refresh timestamp if held by us)
        public void RefreshLock(string interactionId)
        {
            // Check if someone else has it (and it hasn't expired)
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                if (lockHolder != -1)
                {
                    // Check if their lock expired
                    if (_lockTimestamps.TryGetValue(interactionId, out float timestamp))
                    {
                        if (Time.time - timestamp > LOCK_TIMEOUT)
                        {
                            // Their lock expired, we can take it
                            _interactionLocks[interactionId] = -1;
                            _lockTimestamps[interactionId] = Time.time;
                            _localActiveLocks.Add(interactionId);
                            SendInteractionLock(interactionId, true);
                            return;
                        }
                    }
                    return; // Someone else has it, can't refresh
                }
            }

            // We have it or no one has it - refresh/acquire
            bool isNew = !_interactionLocks.ContainsKey(interactionId) || _interactionLocks[interactionId] != -1;
            _interactionLocks[interactionId] = -1;
            _lockTimestamps[interactionId] = Time.time;

            if (isNew)
            {
                _localActiveLocks.Add(interactionId);
                SendInteractionLock(interactionId, true);
            }
        }

        // Try to acquire a lock (returns true if successful)
        public bool TryAcquireLock(string interactionId)
        {
            if (IsLockedByOther(interactionId))
                return false;

            RefreshLock(interactionId);
            return true;
        }

        // Release a lock
        public void ReleaseLock(string interactionId)
        {
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                if (lockHolder == -1) // Only release if we hold it
                {
                    _interactionLocks.Remove(interactionId);
                    _lockTimestamps.Remove(interactionId);
                    _localActiveLocks.Remove(interactionId);
                    SendInteractionLock(interactionId, false);
                }
            }
        }

        // Clean up expired locks periodically
        private void CleanupExpiredLocks()
        {
            if (Time.time - _lastLockCleanupTime < 1f) return;
            _lastLockCleanupTime = Time.time;

            var expiredLocks = new List<string>();
            foreach (var kvp in _lockTimestamps)
            {
                if (Time.time - kvp.Value > LOCK_TIMEOUT * 2) // Give extra time before cleanup
                {
                    expiredLocks.Add(kvp.Key);
                }
            }

            foreach (var lockId in expiredLocks)
            {
                _interactionLocks.Remove(lockId);
                _lockTimestamps.Remove(lockId);
                _localActiveLocks.Remove(lockId);
            }
        }

        // Clear all locks (on disconnect/scene change)
        public void ClearAllLocks()
        {
            _interactionLocks.Clear();
            _lockTimestamps.Clear();
            _localActiveLocks.Clear();
        }

        // Puzzle sync tracking
        private PuzzleMaster _puzzleMaster;
        private bool _puzzleInitSent = false;

        // Saved puzzle state for ghost reload (host only)
        // When the host dies and reloads the scene as a ghost, PuzzleMaster.Start() resets everything.
        // We save the state before reload and restore it after, so the client's progress isn't wiped.
        private PendingPuzzleInit _savedGhostPuzzleState = null;

        // Exit door progress sync
        private LeaveDoorControl _leaveDoor;
        private int _localExitContribution = 0;
        private int _lastSentExitContribution = -1;
        private readonly Dictionary<int, int> _remoteExitContributions = new Dictionary<int, int>();
        private int _sharedExitAliveCount = 1;
        private int _sharedExitReadyCount = 0;
        private int _sharedExitRequiredTime = 0;
        private int _sharedExitContribution = 0;
        private int _lastBroadcastExitAliveCount = -1;
        private int _lastBroadcastExitReadyCount = -1;
        private int _lastBroadcastExitRequiredTime = -1;
        private int _lastBroadcastSharedExitContribution = -1;
        private float _lastDoorSyncTime = 0f;

        private bool _cooperativeEscapeChargingEnabled = true;
        private bool _individualHenryEnabled = false;
        private bool _gauntletEnabled = false;
        private string _activeGameModeId = GameModeRegistry.StandardId;
        private bool _gauntletWipeOnAnyDeath = false;
        private bool _ghostVoiceToLivingEnabled = true;
        private int _gauntletNightsCompleted = 1;
        private bool _gauntletWipeInProgress = false;
        private int _gauntletRestartPhase = 0;
        private float _gauntletRestartTimer = 0f;
        private bool _gauntletProgressSnapshotValid = false;
        private bool _gauntletHadProgressKey = false;
        private int _gauntletSavedNightsCompleted = 0;
        public bool CooperativeEscapeChargingEnabled => _cooperativeEscapeChargingEnabled;
        public bool IndividualHenryEnabled => _individualHenryEnabled;
        public bool GauntletEnabled => _gauntletEnabled;
        public string ActiveGameModeId => _activeGameModeId;
        public bool GauntletWipeOnAnyDeath => _gauntletWipeOnAnyDeath;
        public bool GhostVoiceToLivingEnabled => _ghostVoiceToLivingEnabled;
        public bool GauntletWipeInProgress => _gauntletWipeInProgress;
        public bool CanEditModifiers => _steam != null && _steam.IsRunning && _steam.IsHost &&
            SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase);

        public int LocalExitContribution => _localExitContribution;
        public int ExitDoorAliveCount => _steam != null && _steam.IsHost ? CountAliveExitPlayers() : _sharedExitAliveCount;
        public int ExitDoorReadyCount => _steam != null && _steam.IsHost
            ? (!_cooperativeEscapeChargingEnabled && _sharedExitContribution >= (_leaveDoor != null ? _leaveDoor.doorLeaveRequiredTime : _sharedExitRequiredTime)
                ? CountAliveExitPlayers()
                : _cooperativeEscapeChargingEnabled ? CountReadyExitPlayers(GetExitDoorShareRequired()) : 0)
            : _sharedExitReadyCount;
        public int ExitDoorShareRequired => GetExitDoorShareRequired();

        private PacketWriter _writer = new PacketWriter(1024);
        private INetworkTransport _steam;

        public void Initialize(INetworkTransport steam)
        {
            _steam = steam;

            // Subscribe to Steam events
            _steam.OnPeerConnected += OnPeerConnected;
            _steam.OnPeerDisconnected += OnPeerDisconnected;
            _steam.OnDataReceived += OnDataReceived;
            _steam.OnBecameHost += OnTransportBecameHost;

            // Listen for scene loads
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnPeerConnected(int peerId)
        {
            _connectedPeerIds.Add(peerId);
            _readyPeers.Remove(peerId);

            // Create remote player for this peer
            if (!_remotePlayers.ContainsKey(peerId))
            {
                var remote = new RemotePlayer(peerId);
                _remotePlayers[peerId] = remote;
            }
            _remoteExitContributions[peerId] = 0;

            // Send our version to the new peer
            SendVersionCheck(peerId);

            // Send our current battery state to the new peer
            // This ensures they see correct battery visuals immediately
            SendBatterySync();
            SendCrankSyncToPeer(peerId);
        }

        private void OnPeerDisconnected(int peerId)
        {
            _connectedPeerIds.Remove(peerId);
            _readyPeers.Remove(peerId);
            _peerVersions.Remove(peerId);
            _peerGameModes.Remove(peerId);
            _peerPings.Remove(peerId);
            _pendingPings.Remove(peerId);
            _targetedKillCooldowns.Remove(peerId);
            _remoteCrankStates.Remove(peerId);
            RefreshRemoteCrankDisplay();
            _peerEntityVisibility.Remove(peerId);
            _remotePlayersCoveringEars.Remove(peerId);
            _remoteBatteryStates.Remove(peerId);
            _remoteExitContributions.Remove(peerId);

            if (_remotePlayers.TryGetValue(peerId, out var remote))
            {
                remote.Destroy();
                _remotePlayers.Remove(peerId);
            }

            MPManager.Instance?.VoiceChat?.OnPeerDisconnected(peerId);

            // Stop spectate if we were receiving from this peer
            MPManager.Instance?.Spectate?.StopReceiving();
            MPManager.Instance?.Spectate?.StopSending();

            if (_steam != null && _steam.IsHost && SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase))
            {
                SendReadyStatus();
                TryStartNightWhenReady();
            }

            // If we're a ghost and no one is left, go Home
            if (_localIsGhost && _remotePlayers.Count == 0)
            {
                string scene = SceneManager.GetActiveScene().name;
                if (scene.Contains("Night") && !_pendingHomeLoad)
                {
                    _pendingHomeLoad = true;
                    _pendingHomeLoadTimer = 1.0f;
                }
            }
        }

        private void OnTransportBecameHost()
        {
            _pendingMonsterAuthorityTransition = true;
        }

        private void ActivateMonsterAuthority()
        {
            _pendingMonsterAuthorityTransition = false;
            _monsterSyncSequence = 0;
            _hasHenryTarget = false;
            _hasHaroldTarget = false;
            _hasMonsterSyncSequence = false;
            _targetedKillCooldowns.Clear();
            _authoritativeGhostVisibilityMask = 0;
            _authoritativeVisibleHenryOwners.Clear();
            _peerEntityVisibility.Clear();
            FindMonsters();
            EnableMonsterAgent(_henry != null ? _henry.GetComponent<NavMeshAgent>() : null);
            EnableMonsterAgent(_harold != null ? _harold.GetComponent<NavMeshAgent>() : null);
            EnableMonsterAgent(_sparky != null ? _sparky.GetComponent<NavMeshAgent>() : null);
            EnableMonsterAgent(_jeff != null ? _jeff.GetComponent<NavMeshAgent>() : null);
            EnableMonsterAgent(_smile != null ? _smile.GetComponent<NavMeshAgent>() : null);
            SendModifierSettings();
            Plugin.LogDebug("[MonsterSync] Lobby owner became monster authority");
        }

        private static void EnableMonsterAgent(NavMeshAgent agent)
        {
            if (agent == null) return;
            Vector3 position = agent.transform.position;
            agent.enabled = true;
            if (agent.isOnNavMesh) agent.Warp(position);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            string previousScene = _lastScene;
            GameModeRegistry.SceneChanged(CreateGameModeContext(), previousScene, scene.name);
            Plugin.LogDebug($"OnSceneLoaded: {scene.name}, IsGhost={_localIsGhost}");
            _exitDoorTransitionStarted = false;
            ClearDoorReadyState(broadcast: _steam != null && _steam.IsHost && scene.name.Equals("Home", StringComparison.OrdinalIgnoreCase));
            if (scene.name.Equals("Night1", StringComparison.OrdinalIgnoreCase) && _gauntletWipeInProgress)
            {
                _gauntletWipeInProgress = false;
                _gauntletRestartPhase = 0;
                _gauntletRestartTimer = 0f;
            }
            RestoreGhostEntityRenderers();
            _entityRendererCache.Clear();
            _peerEntityVisibility.Clear();
            _authoritativeGhostVisibilityMask = 0;
            _authoritativeVisibleHenryOwners.Clear();
            _lastLocalVisibilityMask = -1;
            _lastVisibilityUpdateTime = 0f;
            bool preserveExitContributions = scene.name == _lastScene && IsLoadingFromSync && scene.name.Contains("Night");

            // Clean up minimap friend indicator
            MinimapFriendPatch.Cleanup();

            // Clear all interaction locks on scene change
            ClearAllLocks();

            // Reset spawn point tracking on scene change
            _spawnPointCaptured = false;

            _hasHenryTarget = false;
            _hasHaroldTarget = false;
            _targetedKillCooldowns.Clear();

            // Handle ghost scene reload
            if (_localIsGhost && _pendingGhostTeleport && scene.name.Contains("Night"))
            {
                Plugin.LogDebug("[Ghost] Scene loaded as ghost, preparing teleport");
                HandleGhostSceneLoaded();
            }

            // Reset ghost state when entering Home (normal exit or disconnect)
            if (scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase))
            {
                if (_localIsGhost)
                {
                    Plugin.LogDebug("[Ghost] Entered Home, resetting ghost state");
                    ResetGhostState();
                }
                _pendingPuzzleInit = null; // Clear stale puzzle data when leaving a Night level
            }

            // Stop spectate when leaving a Night level or entering Home
            if (scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase) ||
                !scene.name.Contains("Night"))
            {
                MPManager.Instance?.Spectate?.StopSending();
                MPManager.Instance?.Spectate?.StopReceiving();
            }

            // Only process if this is actually a new scene
            if (scene.name == _lastScene && !IsLoadingFromSync)
            {
                // Still need to recreate remote players — Unity destroys all GameObjects on scene load
                if (_steam != null && _steam.IsRunning && _connectedPeerIds.Count > 0)
                {
                    foreach (var remote in _remotePlayers.Values)
                        remote.Destroy();
                    _remotePlayers.Clear();
                    _recreateRemotePlayersNextFrame = true;
                }
                return;
            }

            Plugin.LogDebug($"Scene loaded: {scene.name}");
            IsLoadingFromSync = false;
            _lastScene = scene.name;
            _individualHenryReplicas.Clear();
            _individualHenryStates.Clear();
            _individualHenryRendererDefaults.Clear();
            _individualHenryHidden.Clear();
            _individualHenryDisplayedImages.Clear();
            _individualHenrySequences.Clear();
            _ventDoorTimers.Clear();
            _ventDoorReceiveTimers.Clear();
            _ventDoorSendLogTimers.Clear();
            _ventDoorReceiveLogTimers.Clear();
            _exitLabelOriginalLocalPositions.Clear();
            _lastIndividualHenryManageTime = 0f;
            _lastIndividualHenrySyncTime = 0f;

            // Destroy old remote player visuals (they're invalid in new scene)
            foreach (var remote in _remotePlayers.Values)
            {
                remote.Destroy();
            }
            _remotePlayers.Clear();

            // Clear remote battery states
            _remoteBatteryStates.Clear();
            ClearRemoteCrankStates();
            _lastBatteryLocationID = -999;
            _lastBatteryInBackpack = false;
            _lastBatteryCharge = -1f;
            _lastLeftHolding = false;
            _lastRightHolding = false;

            // Reset puzzle sync state for new scene
            _puzzleMaster = null;
            _puzzleInitSent = false;
            _puzzleInitStartWaited = false;
            _puzzleInitApplied = false;
            _puzzleInitReapplyTimer = 0f;
            _puzzleInitCompletedStates = null;
            _puzzleInitActiveStates = null;
            _completedPuzzleIDs.Clear();

            if (!preserveExitContributions)
            {
                _localExitContribution = 0;
                _lastSentExitContribution = -1;
                _remoteExitContributions.Clear();
                foreach (var peerId in _connectedPeerIds)
                    _remoteExitContributions[peerId] = 0;
                _sharedExitAliveCount = 1;
                _sharedExitReadyCount = 0;
                _sharedExitRequiredTime = 0;
                _sharedExitContribution = 0;
            }
            _lastBroadcastExitAliveCount = -1;
            _lastBroadcastExitReadyCount = -1;
            _lastBroadcastExitRequiredTime = -1;
            _lastBroadcastSharedExitContribution = -1;
            _lastDoorSyncTime = 0f;

            // Clear interaction locks
            ClearAllLocks();

            // NOTE: Do NOT clear _pendingPuzzleInit here - it may have arrived before the scene loaded
            // and we need it to be applied once PuzzleMaster is available in the new scene

            // Recreate remote players for any connected peers after a short delay
            // (need to wait for scene to fully load so we can find controller models)
            if (_steam != null && _steam != null && _steam.IsRunning)
            {
                // Use a coroutine-like approach with Update counter
                _recreateRemotePlayersNextFrame = true;
            }
        }

        private bool _recreateRemotePlayersNextFrame = false;

        public void Cleanup()
        {
            GameModeRegistry.SetActive(GameModeRegistry.StandardId, CreateGameModeContext());
            _activeGameModeId = GameModeRegistry.StandardId;
            RestoreGauntletProgressSnapshot();
            ClearDoorReadyState(broadcast: false);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_steam != null)
            {
                _steam.OnPeerConnected -= OnPeerConnected;
                _steam.OnPeerDisconnected -= OnPeerDisconnected;
                _steam.OnDataReceived -= OnDataReceived;
                _steam.OnBecameHost -= OnTransportBecameHost;
            }
            ClearRemotePlayers();
            ClearAllLocks();
            ResetGhostState();
            foreach (var replica in _individualHenryReplicas.Values)
                if (replica != null) Object.Destroy(replica.gameObject);
            _individualHenryReplicas.Clear();
            _individualHenryStates.Clear();
            _individualHenryRendererDefaults.Clear();
            _individualHenryHidden.Clear();
            _individualHenryDisplayedImages.Clear();
            _individualHenrySequences.Clear();
            _ventDoorTimers.Clear();
            _ventDoorReceiveTimers.Clear();
            _ventDoorSendLogTimers.Clear();
            _ventDoorReceiveLogTimers.Clear();
            _exitLabelOriginalLocalPositions.Clear();
            if (_henry != null)
            {
                if (!_henry.gameObject.activeSelf) _henry.gameObject.SetActive(true);
                _henry.enabled = true;
                var agent = _henry.agent != null ? _henry.agent : _henry.GetComponent<NavMeshAgent>();
                if (agent != null) agent.enabled = true;
            }
            _connectedPeerIds.Clear();
            _peerVersions.Clear();
            _peerGameModes.Clear();
            _remoteBatteryStates.Clear();
            ClearRemoteCrankStates();
            _remotePlayersCoveringEars.Clear();
            _pendingPuzzleInit = null;
            _cooperativeEscapeChargingEnabled = true;
            _individualHenryEnabled = false;
            _gauntletEnabled = false;
            _gauntletWipeOnAnyDeath = false;
            _ghostVoiceToLivingEnabled = true;
            _gauntletNightsCompleted = 1;
            _gauntletWipeInProgress = false;
            _gauntletRestartPhase = 0;
            _gauntletRestartTimer = 0f;
            ApplyGauntletCalendarState();
            ResetExitDoorProgress();
            Plugin.LogDebug("PlayerSync cleaned up");
        }
        private int _updateCount = 0;

        public void Update()
        {
            _updateCount++;

            GameModeRegistry.Update(CreateGameModeContext());

            if (_steam == null) return;

            RetryReadyRequestIfNeeded();

            UpdateGauntletRestart();

            if (_steam.IsRunning) UpdateEntityVisibility();

            // Exit contributions and player-count changes must keep updating for
            // ghosts too, even when their local VR tracking objects are absent.
            CheckExitDoorSync();

            if (_pendingMonsterAuthorityTransition) ActivateMonsterAuthority();

            // Lobby membership and the Steam P2P session can come up in different
            // orders on the two peers. Retry the gameplay protocol handshake until
            // the remote peer's version packet is received.
            if (_steam.IsRunning && Time.realtimeSinceStartup - _lastVersionCheckRetryTime >= 2f)
            {
                _lastVersionCheckRetryTime = Time.realtimeSinceStartup;
                foreach (var peerId in _connectedPeerIds)
                {
                    if (!_peerVersions.ContainsKey(peerId))
                        SendVersionCheck(peerId, true);
                }
            }

            UpdateSyncedMonsterInterpolation();
            UpdateIndividualHenryMode();

            // Smooth crank charge interpolation every frame
            UpdateCrankInterpolation();

            // Clear the dying flag from previous frame
            IsDyingThisFrame = false;

            // Send pings periodically to measure latency
            if (_steam.IsRunning && _steam.IsConnected && Time.realtimeSinceStartup - _lastPingTime > PING_INTERVAL)
            {
                _lastPingTime = Time.realtimeSinceStartup;
                SendPingToAll();
            }

            // Process the host's all-dead transition after the jumpscare. Once this
            // transition is scheduled, do not re-check remote ghost flags: clients
            // may clear their ghost state while following the host back to Home.
            if (_pendingHomeLoad)
            {
                _pendingHomeLoadTimer -= Time.deltaTime;
                if (_pendingHomeLoadTimer <= 0f)
                {
                    _pendingHomeLoad = false;
                    if (_localIsGhost)
                    {
                        string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                        if (currentScene.Contains("Night"))
                        {
                            Plugin.Log.LogInfo("[Ghost] Returning the group to Home after the all-dead transition");
                            if (_steam.IsHost)
                                SendSceneChange("Home");
                            ResetGhostState();
                            IsLoadingFromSync = true;
                            UnityEngine.SceneManagement.SceneManager.LoadScene("Home");
                            return;
                        }
                    }
                }
            }

            // Process pending scene load with fade delay (deferred from network callback)
            if (_pendingSceneLoad != null)
            {
                // Add a small delay before loading to let any fade effects start
                if (_sceneLoadDelayTimer > 0)
                {
                    _sceneLoadDelayTimer -= Time.deltaTime;
                    return; // Wait for delay
                }

                string sceneToLoad = _pendingSceneLoad;
                _pendingSceneLoad = null;
                _sceneLoadDelayTimer = 0f;

                Plugin.LogDebug($"[Client] EXECUTING DEFERRED SCENE LOAD: {sceneToLoad}");
                try
                {
                    // Try to trigger fade effect before loading
                    TriggerClientFade();

                    SceneManager.LoadScene(sceneToLoad);
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogError($"[Client] SceneManager.LoadScene FAILED: {ex}");
                }
            }

            // Recreate remote players after scene load (delayed by one frame)
            if (_recreateRemotePlayersNextFrame)
            {
                _recreateRemotePlayersNextFrame = false;
                RecreateRemotePlayers();
            }

            // Update ghost teleport if pending
            UpdateGhostTeleport();

            // Ghost fall-through-map recovery (only after the delayed teleport has fired)
            if (_localIsGhost && _spawnPointCaptured && _ghostTeleportDelay <= 0f)
            {
                var cam = _mainCamera != null ? _mainCamera : Camera.main;
                if (cam != null && cam.transform.position.y < -5f)
                {
                    Plugin.LogDebug($"[Ghost] Fell through map (Y={cam.transform.position.y:F1}), re-teleporting to spawn");
                    TeleportLocalPlayer(_levelSpawnPoint);
                }
            }

            // Process pending ghost puzzle state restore (after PuzzleMaster.Start() has run)
            if (_pendingGhostPuzzleRestore)
            {
                _ghostPuzzleRestoreFrames--;
                if (_ghostPuzzleRestoreFrames <= 0)
                {
                    _pendingGhostPuzzleRestore = false;
                    RestoreGhostPuzzleState();
                }
            }

            // ALWAYS update remote player visuals (interpolation + hand upgrade retries)
            // This must happen even if networking is temporarily disconnected
            foreach (var remote in _remotePlayers.Values)
            {
                remote.UpdateInterpolation();
            }

            // Skip if not in a valid networking state
            // We need to be running AND either be the host OR be connected to peers
            if (!_steam.IsRunning) return;
            if (!_steam.IsHost && !_steam.IsConnected && !_steam.IsInLobby) return;

            // Capture spawn point early in the level (before player moves much)
            if (!_spawnPointCaptured && _updateCount > 10)
            {
                CaptureSpawnPoint();
            }

            // Log every 5 seconds (debug only)
            if (_updateCount % 300 == 0)
            {
                Plugin.LogDebug($"PlayerSync.Update: remotePlayers={_remotePlayers.Count}, ping={AveragePing:F0}ms");
            }

            // Cache references if needed
            if (!HasUsableTrackingSource() && Time.realtimeSinceStartup >= _nextTrackingReferenceSearchTime)
            {
                _nextTrackingReferenceSearchTime = Time.realtimeSinceStartup + 1f;
                _gorillaPlayer = Player.Instance;
                _handControl = Object.FindObjectOfType<HandControl>();
                _moveController = Object.FindObjectOfType<MoveTypeController>();
                _mainCamera = Camera.main;

                // Try to find OVRCameraRig for hand tracking
                foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>())
                {
                    var type = mb.GetType();
                    if (type.Name == "OVRCameraRig")
                    {
                        var centerEye = type.GetProperty("centerEyeAnchor")?.GetValue(mb) as Transform;
                        var leftHand = type.GetProperty("leftHandAnchor")?.GetValue(mb) as Transform;
                        var rightHand = type.GetProperty("rightHandAnchor")?.GetValue(mb) as Transform;

                        if (centerEye != null && leftHand != null && rightHand != null)
                        {
                            _ovrHead = centerEye;
                            _ovrLeftHand = leftHand;
                            _ovrRightHand = rightHand;
                        }
                        break;
                    }
                }

                // Try BackpackControl for hand references
                if (_ovrLeftHand == null || _ovrRightHand == null)
                {
                    var backpack = Object.FindObjectOfType<BackpackControl>();
                    if (backpack != null)
                    {
                        if (backpack.leftHand != null)
                            _ovrLeftHand = backpack.leftHand.transform;
                        if (backpack.rightHand != null)
                            _ovrRightHand = backpack.rightHand.transform;
                        if (backpack.cam != null && _ovrHead == null)
                            _ovrHead = backpack.cam.transform;
                    }
                }

                // Try XR controllers directly
                if (_ovrLeftHand == null || _ovrRightHand == null)
                {
                    var controllers = Object.FindObjectsOfType<UnityEngine.XR.Interaction.Toolkit.ActionBasedController>();
                    foreach (var controller in controllers)
                    {
                        string nameLower = controller.gameObject.name.ToLower();
                        if (nameLower.Contains("left") && _ovrLeftHand == null)
                            _ovrLeftHand = controller.transform;
                        else if (nameLower.Contains("right") && _ovrRightHand == null)
                            _ovrRightHand = controller.transform;
                    }
                }

                // Try crankControl for hand references
                if (_ovrLeftHand == null || _ovrRightHand == null)
                {
                    var crank = Object.FindObjectOfType<crankControl>();
                    if (crank != null)
                    {
                        if (crank.handLeft != null && _ovrLeftHand == null)
                            _ovrLeftHand = crank.handLeft.transform;
                        if (crank.handRight != null && _ovrRightHand == null)
                            _ovrRightHand = crank.handRight.transform;
                    }
                }

                // Log final tracking results (one line)
                Plugin.LogDebug($"[Tracking] Head={(_ovrHead != null ? _ovrHead.name : "NONE")}, LHand={(_ovrLeftHand != null ? _ovrLeftHand.name : "NONE")}, RHand={(_ovrRightHand != null ? _ovrRightHand.name : "NONE")}");

                if (_gorillaPlayer != null)
                    _playerTransform = _gorillaPlayer.transform;
            }

            // Need at least one reference to sync
            if (_gorillaPlayer == null && _handControl == null && _mainCamera == null)
                return;

            // Send position updates
            if (Time.time - _lastSyncTime >= _syncInterval)
            {
                SendPositionUpdate();
                _lastSyncTime = Time.time;
            }

            // Check flashlight state changes
            CheckFlashlightState();

            // Check scene changes (host only sends)
            CheckSceneChange();

            // Check calendar changes (host only)
            CheckCalendarChange();

            // Check TV sync (host only)
            CheckTvSync();

            // Check painting sync (host only)
            CheckPaintingSync();

            // Monster sync - only for SYNCED monsters (Henry, Harold, Smile, Clown)
            // Jeff and Sparky run locally per player
            CheckMonsterSync();

            // Check battery sync (shared battery - host authoritative)
            CheckBatterySync();

            // Check crank sync (so partner can see battery in crank and charge display)
            CheckCrankSync();

            // Check puzzle init sync (host only, once per scene)
            CheckPuzzleInitSync();

            // Try to apply pending puzzle init (client only)
            if (_pendingPuzzleInit != null && !_steam.IsHost)
            {
                TryApplyPuzzleInit();
            }

            // Re-apply puzzle indicators for a few seconds after init to catch late resets
            ReapplyPuzzleIndicators();

            // Check end scene progress sync (host only)
            CheckEndSceneSync();

            // Check ear covering sync from every player.
            CheckEarCoveringSync();

            // Clean up expired interaction locks
            CleanupExpiredLocks();
        }

        private bool HasUsableTrackingSource()
        {
            return _mainCamera != null ||
                (_ovrHead != null && _ovrLeftHand != null && _ovrRightHand != null) ||
                (_gorillaPlayer != null && _gorillaPlayer.headCollider != null &&
                    _gorillaPlayer.leftHandTransform != null && _gorillaPlayer.rightHandTransform != null) ||
                (_handControl != null && _handControl.Head != null &&
                    _handControl.LTarget != null && _handControl.RTarget != null);
        }

    }
}
