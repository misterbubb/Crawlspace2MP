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
        private void CheckBatterySync()
        {
            if (Time.time - _lastBatterySyncTime < _batterySyncInterval) return;
            _lastBatterySyncTime = Time.time;

            // Ghost players don't have a real battery - don't sync stale/reset state
            if (_localIsGhost) return;

            // Get current hand holding state
            var backpack = Object.FindObjectOfType<BackpackControl>();
            bool leftHolding = false;
            bool rightHolding = false;

            if (backpack != null)
            {
                var leftHoldingField = typeof(BackpackControl).GetField("leftHoldingBattery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var rightHoldingField = typeof(BackpackControl).GetField("rightHoldingBattery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (leftHoldingField != null)
                    leftHolding = (bool)leftHoldingField.GetValue(backpack);
                if (rightHoldingField != null)
                    rightHolding = (bool)rightHoldingField.GetValue(backpack);
            }

            // Check if battery state changed significantly
            bool locationChanged = BackpackControl.batteryLocationID != _lastBatteryLocationID;
            bool backpackChanged = BackpackControl.batteryIsInBackpack != _lastBatteryInBackpack;
            bool chargeChanged = Mathf.Abs(BackpackControl.batteryCharge - _lastBatteryCharge) > 2f;
            bool holdingChanged = leftHolding != _lastLeftHolding || rightHolding != _lastRightHolding;

            // Sync if anything changed
            if (locationChanged || backpackChanged || chargeChanged || holdingChanged)
            {
                _lastBatteryLocationID = BackpackControl.batteryLocationID;
                _lastBatteryInBackpack = BackpackControl.batteryIsInBackpack;
                _lastBatteryCharge = BackpackControl.batteryCharge;
                _lastLeftHolding = leftHolding;
                _lastRightHolding = rightHolding;
                SendBatterySync();
            }
        }

        private void SendBatterySync()
        {
            _writer.Reset();
            _writer.Put(MpPacketType.BatterySync);
            _writer.Put(BackpackControl.batteryCharge);
            _writer.Put(BackpackControl.batteryLocationID);
            _writer.Put(BackpackControl.batteryIsInBackpack);

            // Get which hand is holding the battery directly from BackpackControl
            var backpack = Object.FindObjectOfType<BackpackControl>();
            bool leftHolding = false;
            bool rightHolding = false;

            if (backpack != null)
            {
                // Access the private fields via reflection
                var leftHoldingField = typeof(BackpackControl).GetField("leftHoldingBattery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var rightHoldingField = typeof(BackpackControl).GetField("rightHoldingBattery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (leftHoldingField != null)
                    leftHolding = (bool)leftHoldingField.GetValue(backpack);
                if (rightHoldingField != null)
                    rightHolding = (bool)rightHoldingField.GetValue(backpack);
            }

            _writer.Put(leftHolding);
            _writer.Put(rightHolding);

            SendToAllPeers(true);
        }

        private void HandleBatterySync(int peerId, PacketReader reader)
        {
            float charge = reader.GetFloat();
            int locationID = reader.GetInt();
            bool inBackpack = reader.GetBool();
            bool leftHolding = reader.GetBool();
            bool rightHolding = reader.GetBool();

            Plugin.LogDebug($"[Battery] Peer {peerId}: charge={charge:F1}, loc={locationID}, backpack={inBackpack}, L={leftHolding}, R={rightHolding}");

            // Ignore battery updates from ghosts
            if (_remotePlayers.TryGetValue(peerId, out var remote) && remote.IsGhost)
                return;

            // Store battery state keyed by peer ID
            if (!_remoteBatteryStates.ContainsKey(peerId))
                _remoteBatteryStates[peerId] = new RemoteBatteryState();

            _remoteBatteryStates[peerId].Charge = charge;
            _remoteBatteryStates[peerId].LocationID = locationID;
            _remoteBatteryStates[peerId].InBackpack = inBackpack;
            _remoteBatteryStates[peerId].LeftHolding = leftHolding;
            _remoteBatteryStates[peerId].RightHolding = rightHolding;

            // Update remote player visual to show battery in hand
            if (remote != null)
                remote.SetBatteryState(leftHolding, rightHolding);
        }

        // Get remote player's battery state for UI display
        public RemoteBatteryState GetRemoteBatteryState(int peerId)
        {
            if (_remoteBatteryStates.TryGetValue(peerId, out var state))
                return state;
            return null;
        }

        // Get first remote player's battery charge (for simple 2-player UI)
        public float GetRemoteBatteryCharge()
        {
            foreach (var state in _remoteBatteryStates.Values)
            {
                return state.Charge;
            }
            return -1f; // No remote player
        }

        // Get first remote player's battery location ID
        public int GetRemoteBatteryLocationID()
        {
            foreach (var state in _remoteBatteryStates.Values)
            {
                return state.LocationID;
            }
            return 0; // No remote player
        }

        // Check if any remote player has battery at exit door (location 100)
        public bool IsRemoteBatteryAtExit()
        {
            foreach (var state in _remoteBatteryStates.Values)
            {
                if (state.LocationID == 100 && state.Charge >= 0.1f)
                    return true;
            }
            return false;
        }

        // Get first remote player's full battery state (for crank visual sync)
        // NOTE: For 2-player games this works fine. For 3+ players, use GetRemoteBatteryAtLocation()
        public RemoteBatteryState GetFirstRemoteBatteryState()
        {
            foreach (var state in _remoteBatteryStates.Values)
            {
                return state;
            }
            return null;
        }

        // Get remote battery state at a specific location (supports 3+ players)
        // Returns the first ALIVE remote player who has their battery at the specified location
        public RemoteBatteryState GetRemoteBatteryAtLocation(int locationID)
        {
            foreach (var kvp in _remoteBatteryStates)
            {
                // Skip ghost players - their battery doesn't exist anymore
                if (!_remotePlayers.TryGetValue(kvp.Key, out var remote) || remote.IsGhost)
                    continue;

                if (kvp.Value.LocationID == locationID)
                {
                    return kvp.Value;
                }
            }
            return null;
        }

        // Crank sync - so partner can see battery in crank, charge display, and crank rotation
        private Quaternion _lastCrankRotation = Quaternion.identity;

        private void CheckCrankSync()
        {
            // Ghost players don't interact with the crank
            if (_localIsGhost) return;

            // Find crank if not cached
            if (_crankControl == null)
            {
                _crankControl = Object.FindObjectOfType<crankControl>();
            }

            if (_crankControl == null) return;

            // Check if battery is in crank (location 1)
            bool hasBattery = BackpackControl.batteryLocationID == 1;
            float crankCharge = BackpackControl.batteryCharge;
            Quaternion crankRotation = _crankControl.transform.rotation;

            // Sync more frequently when actively charging (holdTimer > 0 means cranking)
            bool isCranking = crankControl.holdTimer > 0;
            float syncInterval = isCranking ? 0.05f : _crankSyncInterval; // 20 times/sec when cranking

            if (Time.time - _lastCrankSyncTime < syncInterval) return;
            _lastCrankSyncTime = Time.time;

            // Sync if battery state changed, charge changed, or rotation changed significantly while cranking
            bool chargeChanged = hasBattery && Mathf.Abs(crankCharge - _lastCrankCharge) > 0.1f;
            bool rotationChanged = isCranking && Quaternion.Angle(_lastCrankRotation, crankRotation) > 2f;

            if (hasBattery != _lastCrankHasBattery || chargeChanged || rotationChanged)
            {
                _lastCrankHasBattery = hasBattery;
                _lastCrankCharge = crankCharge;
                _lastCrankRotation = crankRotation;
                SendCrankSync(hasBattery, crankCharge, crankRotation);
            }
        }

        private void SendCrankSync(bool hasBattery, float charge, Quaternion rotation)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.CrankSync);
            _writer.Put(hasBattery);
            _writer.Put(charge);
            WriteQuaternion(_writer, rotation);
            SendToAllPeers(true);
        }

        private void SendCrankSyncToPeer(int peerId)
        {
            if (_localIsGhost || _steam == null || !_steam.IsRunning) return;
            if (_crankControl == null)
                _crankControl = Object.FindObjectOfType<crankControl>();
            if (_crankControl == null) return;

            _writer.Reset();
            _writer.Put(MpPacketType.CrankSync);
            _writer.Put(BackpackControl.batteryLocationID == 1);
            _writer.Put(BackpackControl.batteryCharge);
            WriteQuaternion(_writer, _crankControl.transform.rotation);
            _steam.SendTo(peerId, _writer.GetBytes(), true);
        }

        public bool RemoteHasBatteryInCrank =>
            _remoteCrankDisplayPeerId >= 0 &&
            _remoteCrankStates.TryGetValue(_remoteCrankDisplayPeerId, out var state) &&
            state.HasBattery;

        // Interpolated crank charge for smooth remote display
        private float _remoteCrankChargeTarget = 0f;
        private float _remoteCrankChargeDisplay = 0f;
        private Quaternion _remoteCrankRotTarget = Quaternion.identity;
        private Quaternion _remoteCrankRotDisplay = Quaternion.identity;

        /// <summary>Get the smoothly interpolated remote crank charge (0-55 range).</summary>
        public float RemoteCrankChargeDisplay => _remoteCrankChargeDisplay;

        /// <summary>Get the smoothly interpolated remote crank rotation.</summary>
        public Quaternion RemoteCrankRotationDisplay => _remoteCrankRotDisplay;

        /// <summary>Tick interpolation each frame. Called from Update or FixedUpdate.</summary>
        public void UpdateCrankInterpolation()
        {
            // Lerp charge toward target - fast enough to feel responsive, slow enough to be smooth
            _remoteCrankChargeDisplay = Mathf.Lerp(_remoteCrankChargeDisplay, _remoteCrankChargeTarget, Time.deltaTime * 15f);
            _remoteCrankRotDisplay = Quaternion.Slerp(_remoteCrankRotDisplay, _remoteCrankRotTarget, Time.deltaTime * 15f);
        }

        // Puzzle sync tracking
        private int _lastTotalCompletedPuzzles = -1;

        private void CheckPuzzleInitSync()
        {
            // Only host sends puzzle init
            if (!_steam.IsHost) return;

            // Ghost host should NOT re-send puzzle init — the client already has
            // the correct state and re-sending would wipe their in-progress puzzles
            if (_localIsGhost) return;

            // If we're a ghost and haven't restored puzzle state yet, don't send reset state
            // The restore happens a couple frames after scene load — wait for it
            if (_pendingGhostPuzzleRestore) return;

            // Find puzzle master
            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }

            if (_puzzleMaster == null) return;

            // Send initial puzzle state once
            if (!_puzzleInitSent)
            {
                SendPuzzleInit();
                _puzzleInitSent = true;
                _lastTotalCompletedPuzzles = PuzzleMaster.totalCompletedPuzzles;
            }

            // NOTE: We do NOT periodically re-sync puzzle state.
            // The initial SendPuzzleInit handles setup, and MpPacketType.PuzzleComplete
            // handles individual completions. Re-syncing caused double-counting
            // because the client would get both the init (setting the count) and
            // the complete packet (incrementing the count) for the same puzzle.
        }

        private void SendPuzzleInit()
        {
            if (_puzzleMaster == null) return;

            _writer.Reset();
            _writer.Put(MpPacketType.PuzzleInit);

            // Send which puzzles are active and their preset IDs
            // We need to use reflection to get the private ps1-ps9 bools and puzzlePresetID
            var pmType = typeof(PuzzleMaster);
            var pcType = typeof(PuzzleController);

            // Get puzzle active states
            bool[] activeStates = new bool[9];
            int[] presetIDs = new int[9];
            bool[] completedStates = new bool[9];

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            string[] psFields = { "ps1", "ps2", "ps3", "ps4", "ps5", "ps6", "ps7", "ps8", "ps9" };

            for (int i = 0; i < 9; i++)
            {
                // Get active state from PuzzleMaster
                var psField = pmType.GetField(psFields[i], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                activeStates[i] = (bool)psField.GetValue(_puzzleMaster);

                // Get preset ID and completion state from PuzzleController
                if (controllers[i] != null)
                {
                    var presetField = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    presetIDs[i] = (int)presetField.GetValue(controllers[i]);

                    var completedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    completedStates[i] = (bool)completedField.GetValue(controllers[i]);
                }
            }

            // Get PuzzleBlock type for reflection
            var pbType = typeof(PuzzleBlock);

            // Write data
            for (int i = 0; i < 9; i++)
            {
                _writer.Put(activeStates[i]);
                _writer.Put(presetIDs[i]);
                _writer.Put(completedStates[i]);

                // Send current block states for active puzzles
                if (controllers[i] != null && controllers[i].cubeList != null)
                {
                    _writer.Put(controllers[i].cubeList.Length);
                    foreach (var block in controllers[i].cubeList)
                    {
                        _writer.Put(block.blockIDValue);
                    }
                }
                else
                {
                    _writer.Put(0); // No blocks
                }
            }

            _writer.Put(PuzzleMaster.totalCompletedPuzzles);
            _writer.Put(PuzzleMaster.requiredPuzzles);

            SendToAllPeers(true);
            Plugin.LogDebug($"[Host] Sent puzzle init: required={PuzzleMaster.requiredPuzzles}, completed={PuzzleMaster.totalCompletedPuzzles}");
        }

        /// <summary>
        /// Save current puzzle state so it can be restored after ghost scene reload.
        /// Called before ReloadSceneAsGhost() to preserve progress.
        /// </summary>
        private void SavePuzzleStateForGhost()
        {
            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }
            if (_puzzleMaster == null)
            {
                Plugin.Log.LogWarning("[Ghost] Can't save puzzle state - PuzzleMaster not found");
                return;
            }

            var pmType = typeof(PuzzleMaster);
            var pcType = typeof(PuzzleController);

            bool[] activeStates = new bool[9];
            int[] presetIDs = new int[9];
            bool[] completedStates = new bool[9];
            int[][] blockStates = new int[9][];

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            string[] psFields = { "ps1", "ps2", "ps3", "ps4", "ps5", "ps6", "ps7", "ps8", "ps9" };

            for (int i = 0; i < 9; i++)
            {
                var psField = pmType.GetField(psFields[i], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                activeStates[i] = (bool)psField.GetValue(_puzzleMaster);

                if (controllers[i] != null)
                {
                    var presetField = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    presetIDs[i] = (int)presetField.GetValue(controllers[i]);

                    var completedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    completedStates[i] = (bool)completedField.GetValue(controllers[i]);

                    if (controllers[i].cubeList != null)
                    {
                        blockStates[i] = new int[controllers[i].cubeList.Length];
                        for (int j = 0; j < controllers[i].cubeList.Length; j++)
                        {
                            blockStates[i][j] = controllers[i].cubeList[j].blockIDValue;
                        }
                    }
                    else
                    {
                        blockStates[i] = new int[0];
                    }
                }
                else
                {
                    blockStates[i] = new int[0];
                }
            }

            _savedGhostPuzzleState = new PendingPuzzleInit
            {
                ActiveStates = activeStates,
                PresetIDs = presetIDs,
                CompletedStates = completedStates,
                BlockStates = blockStates,
                TotalCompleted = PuzzleMaster.totalCompletedPuzzles,
                RequiredPuzzles = PuzzleMaster.requiredPuzzles
            };

            Plugin.LogDebug($"[Ghost] Saved puzzle state: completed={PuzzleMaster.totalCompletedPuzzles}, required={PuzzleMaster.requiredPuzzles}");
        }

        /// <summary>
        /// Restore puzzle state after ghost scene reload.
        /// Called after PuzzleMaster.Start() has run and reset everything.
        /// </summary>
        public void RestoreGhostPuzzleState()
        {
            if (_savedGhostPuzzleState == null) return;

            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }
            if (_puzzleMaster == null)
            {
                Plugin.Log.LogWarning("[Ghost] Can't restore puzzle state - PuzzleMaster not found yet");
                return;
            }

            var pmType = typeof(PuzzleMaster);
            var pcType = typeof(PuzzleController);
            var saved = _savedGhostPuzzleState;

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            string[] psFields = { "ps1", "ps2", "ps3", "ps4", "ps5", "ps6", "ps7", "ps8", "ps9" };

            for (int i = 0; i < 9; i++)
            {
                var psField = pmType.GetField(psFields[i], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                psField?.SetValue(_puzzleMaster, saved.ActiveStates[i]);

                if (controllers[i] != null)
                {
                    var presetField = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    presetField?.SetValue(controllers[i], saved.PresetIDs[i]);

                    var completedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    completedField?.SetValue(controllers[i], saved.CompletedStates[i]);

                    if (saved.CompletedStates[i] || !saved.ActiveStates[i])
                    {
                        // Completed or inactive — fan on, map indicator on
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                    }
                    else
                    {
                        // Active, not completed — fan off, map indicator off
                        controllers[i].thisMapIndicator?.SetActive(false);
                    }

                    // Restore block states
                    if (saved.BlockStates[i] != null && controllers[i].cubeList != null)
                    {
                        int blockCount = Mathf.Min(saved.BlockStates[i].Length, controllers[i].cubeList.Length);
                        for (int j = 0; j < blockCount; j++)
                        {
                            controllers[i].cubeList[j].setThisID(saved.BlockStates[i][j]);
                        }
                    }
                }
            }

            PuzzleMaster.totalCompletedPuzzles = saved.TotalCompleted;
            PuzzleMaster.requiredPuzzles = saved.RequiredPuzzles;

            // Also restore the completed puzzle IDs tracking
            _lastTotalCompletedPuzzles = saved.TotalCompleted;

            // Repopulate _completedPuzzleIDs from saved state so we don't double-count
            _completedPuzzleIDs.Clear();
            for (int i = 0; i < 9; i++)
            {
                if (saved.CompletedStates[i] && saved.ActiveStates[i] && controllers[i] != null)
                {
                    _completedPuzzleIDs.Add(controllers[i].thisPuzzleID);
                }
            }

            Plugin.LogDebug($"[Ghost] Restored puzzle state: completed={saved.TotalCompleted}, required={saved.RequiredPuzzles}");

            // Start re-apply timer to catch any late PuzzleController resets
            _puzzleInitCompletedStates = saved.CompletedStates;
            _puzzleInitActiveStates = saved.ActiveStates;
            _puzzleInitReapplyTimer = PUZZLE_INIT_REAPPLY_DURATION;
            _puzzleInitApplied = true;

            _savedGhostPuzzleState = null;
        }

        private void HandlePuzzleInit(PacketReader reader)
        {
            // Only clients receive puzzle init
            if (_steam.IsHost) return;

            Plugin.LogDebug("[Client] Received puzzle init");

            // Only apply puzzle init once per scene — subsequent inits would
            // overwrite in-progress puzzle state and cause desync
            if (_puzzleInitApplied)
            {
                // Still need to read all data to not corrupt the stream
                for (int i = 0; i < 9; i++)
                {
                    reader.GetBool(); reader.GetInt(); reader.GetBool();
                    int bc = reader.GetInt();
                    ValidatePuzzleBlockCount(bc);
                    for (int j = 0; j < bc; j++) reader.GetInt();
                }
                reader.GetInt(); reader.GetInt();
                Plugin.LogDebug("[Client] Ignoring duplicate puzzle init (already applied)");
                return;
            }

            // Read all the data first (to not corrupt the stream)
            bool[] activeStates = new bool[9];
            int[] presetIDs = new int[9];
            bool[] completedStates = new bool[9];
            int[][] blockStates = new int[9][];

            for (int i = 0; i < 9; i++)
            {
                activeStates[i] = reader.GetBool();
                presetIDs[i] = reader.GetInt();
                completedStates[i] = reader.GetBool();

                // Read block states
                int blockCount = reader.GetInt();
                ValidatePuzzleBlockCount(blockCount);
                blockStates[i] = new int[blockCount];
                for (int j = 0; j < blockCount; j++)
                {
                    blockStates[i][j] = reader.GetInt();
                }
            }
            int totalCompleted = reader.GetInt();
            int requiredPuzzles = reader.GetInt();

            // Store for later application (in case we're not in the right scene yet)
            _pendingPuzzleInit = new PendingPuzzleInit
            {
                ActiveStates = activeStates,
                PresetIDs = presetIDs,
                CompletedStates = completedStates,
                BlockStates = blockStates,
                TotalCompleted = totalCompleted,
                RequiredPuzzles = requiredPuzzles
            };
            _puzzleInitStartWaited = false; // Reset frame delay for new data

            // Try to apply immediately
            TryApplyPuzzleInit();
        }

        private static void ValidatePuzzleBlockCount(int blockCount)
        {
            if (blockCount < 0 || blockCount > 256)
                throw new InvalidOperationException($"Invalid puzzle block count: {blockCount}");
        }

        private class PendingPuzzleInit
        {
            public bool[] ActiveStates;
            public int[] PresetIDs;
            public bool[] CompletedStates;
            public int[][] BlockStates;
            public int TotalCompleted;
            public int RequiredPuzzles;
        }

        private PendingPuzzleInit _pendingPuzzleInit = null;
        private bool _puzzleInitStartWaited = false;
        private bool _puzzleInitApplied = false;
        private float _puzzleInitReapplyTimer = 0f;
        private const float PUZZLE_INIT_REAPPLY_DURATION = 3f; // Re-apply for 3 seconds after init
        private bool[] _puzzleInitCompletedStates = null;
        private bool[] _puzzleInitActiveStates = null;
        public bool PuzzleInitApplied => _puzzleInitApplied || _pendingPuzzleInit != null;

        private void TryApplyPuzzleInit()
        {
            if (_pendingPuzzleInit == null) return;

            // Find puzzle master
            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }

            if (_puzzleMaster == null)
            {
                Plugin.Log.LogWarning("[Client] PuzzleMaster not found, will retry later");
                return;
            }

            // Wait one frame after finding PuzzleMaster to ensure Start() has run
            // Our PuzzleMasterStartPatch hides all map indicators in Start(),
            // so we need to apply AFTER that to avoid our state being overwritten
            if (!_puzzleInitStartWaited)
            {
                _puzzleInitStartWaited = true;
                return; // Try again next frame
            }

            var pmType = typeof(PuzzleMaster);
            var pcType = typeof(PuzzleController);

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            string[] psFields = { "ps1", "ps2", "ps3", "ps4", "ps5", "ps6", "ps7", "ps8", "ps9" };

            _isReceivingPuzzleBlock = true; // Prevent re-sending these changes

            for (int i = 0; i < 9; i++)
            {
                bool isActive = _pendingPuzzleInit.ActiveStates[i];
                int presetID = _pendingPuzzleInit.PresetIDs[i];
                bool isCompleted = _pendingPuzzleInit.CompletedStates[i];

                // Set active state
                var psField = pmType.GetField(psFields[i], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                psField?.SetValue(_puzzleMaster, isActive);

                // Set preset ID and configure puzzle
                if (controllers[i] != null)
                {
                    var presetField = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    presetField?.SetValue(controllers[i], presetID);

                    var completedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                    // Don't un-complete a puzzle the client actually completed during gameplay
                    // (tracked in _completedPuzzleIDs). But DO override the random init state.
                    bool completedDuringGameplay = controllers[i] != null && _completedPuzzleIDs.Contains(controllers[i].thisPuzzleID);
                    if (!completedDuringGameplay)
                        completedField?.SetValue(controllers[i], isCompleted);

                    if (isCompleted || completedDuringGameplay)
                    {
                        // Completed puzzle - fan on, map indicator on
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                    }
                    else if (!isActive)
                    {
                        // Inactive puzzle (not selected for this night) - mark as completed with fan on
                        // This matches what enableRest()/thisFan(2) does in the original game
                        completedField?.SetValue(controllers[i], true);
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                    }
                    else
                    {
                        // Active puzzle - not completed yet, needs to be solved
                        // Turn off fan and indicator (client's random init may have turned them on)
                        completedField?.SetValue(controllers[i], false);
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = false;
                        controllers[i].thisMapIndicator?.SetActive(false);
                    }

                    // Apply block states
                    int[] blockStates = _pendingPuzzleInit.BlockStates[i];
                    if (blockStates != null && controllers[i].cubeList != null)
                    {
                        int blockCount = Mathf.Min(blockStates.Length, controllers[i].cubeList.Length);
                        for (int j = 0; j < blockCount; j++)
                        {
                            controllers[i].cubeList[j].setThisID(blockStates[j]);
                        }
                    }
                }
            }

            _isReceivingPuzzleBlock = false;

            // Never decrease totalCompletedPuzzles — the client may have completed
            // puzzles that the host hasn't processed yet (race condition during ghost reload)
            if (_pendingPuzzleInit.TotalCompleted > PuzzleMaster.totalCompletedPuzzles)
                PuzzleMaster.totalCompletedPuzzles = _pendingPuzzleInit.TotalCompleted;
            PuzzleMaster.requiredPuzzles = _pendingPuzzleInit.RequiredPuzzles;

            // Mark all completed puzzles in _completedPuzzleIDs so HandlePuzzleComplete
            // won't double-count them if a MpPacketType.PuzzleComplete arrives for the same puzzle
            for (int j = 0; j < 9; j++)
            {
                if (_pendingPuzzleInit.CompletedStates[j] && controllers[j] != null)
                {
                    _completedPuzzleIDs.Add(controllers[j].thisPuzzleID);
                }
            }

            Plugin.LogDebug($"[Client] Applied puzzle init: completed={PuzzleMaster.totalCompletedPuzzles}, required={PuzzleMaster.requiredPuzzles}");

            // Apply visual state for any completions that arrived before PuzzleMaster was available
            // HandlePuzzleComplete increments the counter but can't set indicators if _puzzleMaster was null
            foreach (var completedId in _completedPuzzleIDs)
            {
                for (int k = 0; k < 9; k++)
                {
                    if (controllers[k] != null && controllers[k].thisPuzzleID == completedId)
                    {
                        var cField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (cField != null) cField.SetValue(controllers[k], true);
                        if (controllers[k].fanspin != null) controllers[k].fanspin.isOn = true;
                        controllers[k].thisMapIndicator?.SetActive(true);
                        break;
                    }
                }
            }

            // Clear pending init — save states for re-application
            _puzzleInitCompletedStates = _pendingPuzzleInit.CompletedStates;
            _puzzleInitActiveStates = _pendingPuzzleInit.ActiveStates;
            _pendingPuzzleInit = null;
            _puzzleInitApplied = true;
            _puzzleInitReapplyTimer = PUZZLE_INIT_REAPPLY_DURATION;
        }

        /// <summary>
        /// Re-applies map indicator and fan state for a few seconds after init.
        /// Catches any PuzzleController.Start() or FixedUpdate that runs late and resets state.
        /// </summary>
        private void ReapplyPuzzleIndicators()
        {
            if (_puzzleInitReapplyTimer <= 0f) return;
            _puzzleInitReapplyTimer -= Time.deltaTime;

            if (_puzzleMaster == null) return;
            if (_puzzleInitCompletedStates == null || _puzzleInitActiveStates == null) return;

            var pcType = typeof(PuzzleController);
            var completedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            for (int i = 0; i < 9; i++)
            {
                if (controllers[i] == null) continue;

                bool shouldBeCompleted = _puzzleInitCompletedStates[i] || !_puzzleInitActiveStates[i];

                if (shouldBeCompleted)
                {
                    bool currentCompleted = completedField != null && (bool)completedField.GetValue(controllers[i]);
                    bool indicatorActive = controllers[i].thisMapIndicator != null && controllers[i].thisMapIndicator.activeSelf;

                    // If state was reset by something, re-apply it
                    if (!currentCompleted || !indicatorActive)
                    {
                        if (completedField != null) completedField.SetValue(controllers[i], true);
                        if (controllers[i].fanspin != null) controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                        Plugin.LogDebug($"[PuzzleInit] Re-applied completed state for puzzle index {i} (something reset it)");
                    }
                }
            }
        }

        // Each living player contributes an equal share of the escape charge.

    }
}
