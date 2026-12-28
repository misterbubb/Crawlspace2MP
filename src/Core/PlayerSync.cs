using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using GorillaLocomotion;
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
        private readonly HashSet<ulong> _remoteReadyPlayers = new HashSet<ulong>(); // From the host, by player ID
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
        public int ReadyPlayerCount => _network != null && _network.IsHost
            ? (_localReadyForNight ? 1 : 0) + _readyPeers.Count
            : _remoteReadyCount;
        public int ReadyPlayerTotal => _network != null && _network.IsHost
            ? (_network.ConnectedPeerCount + 1)
            : Mathf.Max(1, _remoteReadyTotal);
        public bool AllPlayersReadyForNight => ReadyPlayerTotal > 0 && ReadyPlayerCount >= ReadyPlayerTotal;

        private Dictionary<int, string> _peerVersions = new Dictionary<int, string>();
        private readonly Dictionary<int, Dictionary<string, string>> _peerGameModes = new Dictionary<int, Dictionary<string, string>>();

        private Dictionary<int, float> _peerPings = new Dictionary<int, float>(); // peer ID -> ms
        private Dictionary<int, float> _pendingPings = new Dictionary<int, float>(); // peer ID -> send time
        private float _lastPingTime = 0f;
        private const float PING_INTERVAL = 2f;
        public float AveragePing => _peerPings.Count > 0 ? GetAveragePing() : -1f;

        private float GetAveragePing()
        {
            if (_peerPings.Count == 0) return -1f;
            float total = 0f;
            foreach (var ping in _peerPings.Values) total += ping;
            return total / _peerPings.Count;
        }

        private Vector3 _levelSpawnPoint = Vector3.zero;
        private bool _spawnPointCaptured = false;

        private HashSet<int> _connectedPeerIds = new HashSet<int>();

        // Ghost state tracking
        private bool _localIsGhost = false;
        private bool _pendingHomeLoad = false; // Set when both players are ghosts, processed in Update
        private float _pendingHomeLoadTimer = 0f; // Delay before loading Home to let jumpscare finish
        public bool IsLocalGhost => _localIsGhost;
        public bool IsRemotePlayerGhost(int peerId) => _remotePlayers.TryGetValue(peerId, out var remote) && remote.IsGhost;
        public bool IsApplyingRemoteGauntletDeathCue => _applyingRemoteGauntletDeathCue;
        public bool IsDyingThisFrame { get; set; } // Set while the death patches run, so that the ghost patches let the jumpscare play
        public static bool IsGhostSceneReload = false;

        private Player _gorillaPlayer;
        private MoveTypeController _moveController;
        private HandControl _handControl;
        private Camera _mainCamera;
        private float _nextTrackingReferenceSearchTime;

        private Transform _ovrLeftHand;
        private Transform _ovrRightHand;
        private Transform _ovrHead;

        private float _syncInterval = 0.033f; // About 30 per second
        private float _lastSyncTime;

        private Flashlight _localFlashlight;
        private FlashlightControl _localFlashlightControl;
        private bool _lastFlashlightState = false;

        private string _lastScene = "";
        public static bool IsLoadingFromSync = false; // Prevent infinite loop

        // Calendar tracking (host only)
        private int _lastNightSelected = -1;

        private UnityEngine.Video.VideoPlayer _tvVideoPlayer;
        private float _lastTvSyncTime = 0f;
        private float _tvSyncInterval = 5f; // Sync TV every 5 seconds

        private paintingControl _paintingControl;
        private float _lastPaintingSyncTime = 0f;
        private float _paintingSyncInterval = 1f; // Sync paintings every second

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
        private readonly Dictionary<GameObject, Renderer[]> _entityRendererCache = new Dictionary<GameObject, Renderer[]>(UnityKey<GameObject>.Comparer);
        private readonly HashSet<Renderer> _ghostHiddenRenderers = new HashSet<Renderer>(UnityKey<Renderer>.Comparer);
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
        private readonly Dictionary<LeaveDoorControl, Vector3> _exitLabelOriginalLocalPositions = new Dictionary<LeaveDoorControl, Vector3>(UnityKey<LeaveDoorControl>.Comparer);

        // The lobby owner remains the sole monster authority, including while ghosted.
        // Lobby migration elects a replacement if the owner disconnects.
        public bool ShouldControlMonsters => _network != null && _network.IsHost;

        // Every player has their own battery. Only what is placed where is shared.
        private float _lastBatterySyncTime = 0f;
        private float _batterySyncInterval = 0.1f; // Sync battery 10 times per second
        private int _lastBatteryLocationID = -999;
        private bool _lastBatteryInBackpack = false;
        private float _lastBatteryCharge = -1f;
        private bool _lastLeftHolding = false;
        private bool _lastRightHolding = false;

        private Dictionary<int, RemoteBatteryState> _remoteBatteryStates = new Dictionary<int, RemoteBatteryState>();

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

        // Only one player at a time can use a puzzle or the crank.
        // Key: what is locked, such as "puzzle_1" or "crank"
        // Value: who holds it, -1 for the local player or a peer ID
        private static Dictionary<string, int> _interactionLocks = new Dictionary<string, int>();
        private static Dictionary<string, float> _lockTimestamps = new Dictionary<string, float>();
        private const float LOCK_TIMEOUT = 5.0f; // Seconds without a refresh until a lock is free. Generous, for slow connections
        private float _lastLockCleanupTime = 0f;
        private HashSet<string> _localActiveLocks = new HashSet<string>();

        // Scene load delay for clients (to match host fade timing)
        private float _sceneLoadDelayTimer = 0f;
        private const float SCENE_LOAD_DELAY = 0.5f; // Lets the fade begin

        // Check if an interaction is locked by another player
        public static bool IsLockedByOther(string interactionId)
        {
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                if (_lockTimestamps.TryGetValue(interactionId, out float timestamp))
                {
                    if (Time.time - timestamp > LOCK_TIMEOUT)
                    {
                        _interactionLocks.Remove(interactionId);
                        _lockTimestamps.Remove(interactionId);
                        return false;
                    }
                }
                return lockHolder != -1; // -1 is the local player
            }
            return false;
        }

        public void RefreshLock(string interactionId)
        {
            if (_interactionLocks.TryGetValue(interactionId, out int lockHolder))
            {
                if (lockHolder != -1)
                {
                    if (_lockTimestamps.TryGetValue(interactionId, out float timestamp))
                    {
                        if (Time.time - timestamp > LOCK_TIMEOUT)
                        {
                            // Expired
                            _interactionLocks[interactionId] = -1;
                            _lockTimestamps[interactionId] = Time.time;
                            _localActiveLocks.Add(interactionId);
                            SendInteractionLock(interactionId, true);
                            return;
                        }
                    }
                    return; // Held by someone else
                }
            }

            bool isNew = !_interactionLocks.ContainsKey(interactionId) || _interactionLocks[interactionId] != -1;
            _interactionLocks[interactionId] = -1;
            _lockTimestamps[interactionId] = Time.time;

            if (isNew)
            {
                _localActiveLocks.Add(interactionId);
                SendInteractionLock(interactionId, true);
            }
        }

        private void CleanupExpiredLocks()
        {
            if (Time.time - _lastLockCleanupTime < 1f) return;
            _lastLockCleanupTime = Time.time;

            var expiredLocks = new List<string>();
            foreach (var kvp in _lockTimestamps)
            {
                if (Time.time - kvp.Value > LOCK_TIMEOUT * 2)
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

        public void ClearAllLocks()
        {
            _interactionLocks.Clear();
            _lockTimestamps.Clear();
            _localActiveLocks.Clear();
        }

        private PuzzleMaster _puzzleMaster;
        private bool _puzzleInitSent = false;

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
        public bool CanEditModifiers => _network != null && _network.IsRunning && _network.IsHost &&
            SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase);

        public int ExitDoorAliveCount => _network != null && _network.IsHost ? CountAliveExitPlayers() : _sharedExitAliveCount;
        public int ExitDoorReadyCount => _network != null && _network.IsHost
            ? (!_cooperativeEscapeChargingEnabled && _sharedExitContribution >= (_leaveDoor != null ? _leaveDoor.doorLeaveRequiredTime : _sharedExitRequiredTime)
                ? CountAliveExitPlayers()
                : _cooperativeEscapeChargingEnabled ? CountReadyExitPlayers(GetExitDoorShareRequired()) : 0)
            : _sharedExitReadyCount;
        public int ExitDoorShareRequired => GetExitDoorShareRequired();

        private PacketWriter _writer = new PacketWriter(1024);
        private INetworkTransport _network;

        public void Initialize(INetworkTransport network)
        {
            _network = network;

            _network.OnPeerConnected += OnPeerConnected;
            _network.OnPeerDisconnected += OnPeerDisconnected;
            _network.OnDataReceived += OnDataReceived;
            _network.OnBecameHost += OnTransportBecameHost;

            SceneEvents.Loaded += OnSceneLoaded;
        }

        private void OnPeerConnected(int peerId)
        {
            _connectedPeerIds.Add(peerId);
            _readyPeers.Remove(peerId);

            if (!_remotePlayers.ContainsKey(peerId))
            {
                var remote = new RemotePlayer(peerId);
                _remotePlayers[peerId] = remote;
            }
            _remoteExitContributions[peerId] = 0;

            SendVersionCheck(peerId);

            // So that the new player sees the right batteries at once
            SendBatterySync();
            SendCrankSyncToPeer(peerId);
        }

        private void OnPeerDisconnected(int peerId)
        {
            RecordPeerLeft(peerId);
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
            _remoteBatteryStates.Remove(peerId);
            _remoteExitContributions.Remove(peerId);

            if (_remotePlayers.TryGetValue(peerId, out var remote))
            {
                remote.Destroy();
                _remotePlayers.Remove(peerId);
            }

            MPManager.Instance?.VoiceChat?.OnPeerDisconnected(peerId);

            if (_network != null && _network.IsHost && SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase))
            {
                SendReadyStatus();
                TryStartNightWhenReady();
            }

            // A ghost with nobody left to watch goes Home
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
            TrackNight(scene.name);
            GameModeRegistry.SceneChanged(CreateGameModeContext(), previousScene, scene.name);
            Plugin.LogDebug($"OnSceneLoaded: {scene.name}, IsGhost={_localIsGhost}");
            _exitDoorTransitionStarted = false;
            ClearDoorReadyState(broadcast: _network != null && _network.IsHost && scene.name.Equals("Home", StringComparison.OrdinalIgnoreCase));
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
            _lastVisibilityUpdateTime = 0f;
            bool preserveExitContributions = scene.name == _lastScene && IsLoadingFromSync && scene.name.Contains("Night");

            // Clean up minimap friend indicator
            MinimapFriendPatch.Cleanup();

            ClearAllLocks();

            _spawnPointCaptured = false;

            _hasHenryTarget = false;
            _hasHaroldTarget = false;
            _targetedKillCooldowns.Clear();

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

            if (scene.name == _lastScene && !IsLoadingFromSync)
            {
                // Unity destroys the remote players on every scene load
                if (_network != null && _network.IsRunning && _connectedPeerIds.Count > 0)
                {
                    foreach (var remote in _remotePlayers.Values)
                        remote.Destroy();
                    _remotePlayers.Clear();
                    _recreateRemotePlayersNextFrame = true;
                }
                return;
            }

            Plugin.LogDebug($"Scene loaded: {scene.name}");
            // Whenever the host goes somewhere by themselves, everyone follows. This matters most when the host is the
            // last one to die: the game sends them Home, and the ghosts would otherwise stay behind in the night.
            // (CheckSceneChange cannot do it, because _lastScene is already up to date by the time it runs.)
            bool announce = !IsLoadingFromSync && _network != null && _network.IsRunning && _network.IsHost && _connectedPeerIds.Count > 0;
            IsLoadingFromSync = false;
            _lastScene = scene.name;
            if (announce) SendSceneChange(scene.name);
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

            foreach (var remote in _remotePlayers.Values)
            {
                remote.Destroy();
            }
            _remotePlayers.Clear();

            _remoteBatteryStates.Clear();
            ClearRemoteCrankStates();
            _lastBatteryLocationID = -999;
            _lastBatteryInBackpack = false;
            _lastBatteryCharge = -1f;
            _lastLeftHolding = false;
            _lastRightHolding = false;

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

            ClearAllLocks();

            // _pendingPuzzleInit is kept on purpose. It can arrive before the scene has
            // loaded and is applied once PuzzleMaster exists.

            // Recreate the remote players after a short delay, once the
            // controller models can be found
            if (_network != null && _network != null && _network.IsRunning)
            {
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
            SceneEvents.Loaded -= OnSceneLoaded;
            if (_network != null)
            {
                _network.OnPeerConnected -= OnPeerConnected;
                _network.OnPeerDisconnected -= OnPeerDisconnected;
                _network.OnDataReceived -= OnDataReceived;
                _network.OnBecameHost -= OnTransportBecameHost;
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

            if (_network == null) return;

            RetryReadyRequestIfNeeded();
            UpdateColors();

            UpdateGauntletRestart();

            if (_network.IsRunning) UpdateEntityVisibility();

            // Exit contributions and player-count changes must keep updating for
            // ghosts too, even when their local VR tracking objects are absent.
            CheckExitDoorSync();

            if (_pendingMonsterAuthorityTransition) ActivateMonsterAuthority();

            // Lobby membership and the peer connection can come up in different
            // orders on the two peers. Retry the gameplay protocol handshake until
            // the remote peer's version packet is received.
            if (_network.IsRunning && Time.realtimeSinceStartup - _lastVersionCheckRetryTime >= 2f)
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

            if (_network.IsRunning && _network.IsConnected && Time.realtimeSinceStartup - _lastPingTime > PING_INTERVAL)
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
                            if (_network.IsHost)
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
                if (_sceneLoadDelayTimer > 0)
                {
                    _sceneLoadDelayTimer -= Time.deltaTime;
                    return;
                }

                string sceneToLoad = _pendingSceneLoad;
                _pendingSceneLoad = null;
                _sceneLoadDelayTimer = 0f;

                Plugin.LogDebug($"[Client] Following the host to {sceneToLoad}");
                try
                {
                    SceneManager.LoadScene(sceneToLoad);
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogError($"[Client] Could not load {sceneToLoad}: {ex}");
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

            // Keep moving the remote players even while the connection is interrupted
            foreach (var remote in _remotePlayers.Values)
            {
                remote.UpdateInterpolation();
            }

            // Host, or a client with someone to talk to
            if (!_network.IsRunning) return;
            if (!_network.IsHost && !_network.IsConnected && !_network.IsInLobby) return;

            // Capture spawn point early in the level (before player moves much)
            if (!_spawnPointCaptured && _updateCount > 10)
            {
                CaptureSpawnPoint();
            }

            if (_updateCount % 300 == 0)
            {
                Plugin.LogDebug($"PlayerSync.Update: remotePlayers={_remotePlayers.Count}, ping={AveragePing:F0}ms");
            }

            if (!HasUsableTrackingSource() && Time.realtimeSinceStartup >= _nextTrackingReferenceSearchTime)
            {
                _nextTrackingReferenceSearchTime = Time.realtimeSinceStartup + 1f;
                _gorillaPlayer = Player.Instance;
                _handControl = Object.FindObjectOfType<HandControl>();
                _moveController = Object.FindObjectOfType<MoveTypeController>();
                _mainCamera = Camera.main;

                if (CameraRig.TryFind(out var centerEye, out var leftAnchor, out var rightAnchor) &&
                    centerEye != null && leftAnchor != null && rightAnchor != null)
                {
                    _ovrHead = centerEye;
                    _ovrLeftHand = leftAnchor;
                    _ovrRightHand = rightAnchor;
                }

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

                Plugin.LogDebug($"[Tracking] Head={(_ovrHead != null ? _ovrHead.name : "NONE")}, LHand={(_ovrLeftHand != null ? _ovrLeftHand.name : "NONE")}, RHand={(_ovrRightHand != null ? _ovrRightHand.name : "NONE")}");
            }

            if (_gorillaPlayer == null && _handControl == null && _mainCamera == null)
                return;

            if (Time.time - _lastSyncTime >= _syncInterval)
            {
                SendPositionUpdate();
                _lastSyncTime = Time.time;
            }

            CheckFlashlightState();

            CheckSceneChange();

            CheckCalendarChange();

            CheckTvSync();

            CheckPaintingSync();

            CheckMonsterSync();

            CheckBatterySync();

            CheckCrankSync();

            CheckPuzzleInitSync();

            if (_pendingPuzzleInit != null && !_network.IsHost)
            {
                TryApplyPuzzleInit();
            }

            // Re-apply puzzle indicators for a few seconds after init to catch late resets
            ReapplyPuzzleIndicators();

            CheckEndSceneSync();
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
