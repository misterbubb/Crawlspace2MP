using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public partial class PlayerSync
    {
        private void CheckBatterySync()
        {
            if (Time.time - _lastBatterySyncTime < _batterySyncInterval) return;
            _lastBatterySyncTime = Time.time;

            // A ghost has no battery, so its state means nothing
            if (_localIsGhost) return;

            var backpack = Object.FindObjectOfType<BackpackControl>();
            bool leftHolding = false;
            bool rightHolding = false;

            if (backpack != null)
            {
                var leftHoldingField = typeof(BackpackControl).GameField("leftHoldingBattery");
                var rightHoldingField = typeof(BackpackControl).GameField("rightHoldingBattery");

                if (leftHoldingField != null)
                    leftHolding = (bool)leftHoldingField.GetValue(backpack);
                if (rightHoldingField != null)
                    rightHolding = (bool)rightHoldingField.GetValue(backpack);
            }

            bool locationChanged = BackpackControl.batteryLocationID != _lastBatteryLocationID;
            bool backpackChanged = BackpackControl.batteryIsInBackpack != _lastBatteryInBackpack;
            bool chargeChanged = Mathf.Abs(BackpackControl.batteryCharge - _lastBatteryCharge) > 2f;
            bool holdingChanged = leftHolding != _lastLeftHolding || rightHolding != _lastRightHolding;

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

            var backpack = Object.FindObjectOfType<BackpackControl>();
            bool leftHolding = false;
            bool rightHolding = false;

            if (backpack != null)
            {
                var leftHoldingField = typeof(BackpackControl).GameField("leftHoldingBattery");
                var rightHoldingField = typeof(BackpackControl).GameField("rightHoldingBattery");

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

            // Ghosts have no battery
            if (_remotePlayers.TryGetValue(peerId, out var remote) && remote.IsGhost)
                return;

            if (!_remoteBatteryStates.ContainsKey(peerId))
                _remoteBatteryStates[peerId] = new RemoteBatteryState();

            _remoteBatteryStates[peerId].Charge = charge;
            _remoteBatteryStates[peerId].LocationID = locationID;
            _remoteBatteryStates[peerId].InBackpack = inBackpack;
            _remoteBatteryStates[peerId].LeftHolding = leftHolding;
            _remoteBatteryStates[peerId].RightHolding = rightHolding;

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

        // The first living player whose battery is at the given location
        public RemoteBatteryState GetRemoteBatteryAtLocation(int locationID)
        {
            foreach (var kvp in _remoteBatteryStates)
            {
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
            if (_localIsGhost || _network == null || !_network.IsRunning) return;
            if (_crankControl == null)
                _crankControl = Object.FindObjectOfType<crankControl>();
            if (_crankControl == null) return;

            _writer.Reset();
            _writer.Put(MpPacketType.CrankSync);
            _writer.Put(BackpackControl.batteryLocationID == 1);
            _writer.Put(BackpackControl.batteryCharge);
            WriteQuaternion(_writer, _crankControl.transform.rotation);
            _network.SendTo(peerId, _writer.GetBytes(), true);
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

        private void CheckPuzzleInitSync()
        {
            // Only host sends puzzle init
            if (!_network.IsHost) return;

            // A ghost host must not send this again: the others already have the
            // right state, and it would wipe the puzzles they are working on
            if (_localIsGhost) return;

            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }

            if (_puzzleMaster == null) return;

            if (!_puzzleInitSent)
            {
                SendPuzzleInit();
                _puzzleInitSent = true;
            }

            // The puzzle state is deliberately not sent again. Completions arrive as
            // MpPacketType.PuzzleComplete, and a client that got both would count
            // the same puzzle twice.
        }

        private void SendPuzzleInit()
        {
            if (_puzzleMaster == null) return;

            _writer.Reset();
            _writer.Put(MpPacketType.PuzzleInit);

            // Send which puzzles are active and their preset IDs
            var pmType = typeof(PuzzleMaster);
            var pcType = typeof(PuzzleController);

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
                var psField = pmType.GameField(psFields[i]);
                activeStates[i] = (bool)psField.GetValue(_puzzleMaster);

                if (controllers[i] != null)
                {
                    var presetField = pcType.GameField("puzzlePresetID");
                    presetIDs[i] = (int)presetField.GetValue(controllers[i]);

                    var completedField = pcType.GameField("puzzleHasCompleted");
                    completedStates[i] = (bool)completedField.GetValue(controllers[i]);
                }
            }

            var pbType = typeof(PuzzleBlock);

            for (int i = 0; i < 9; i++)
            {
                _writer.Put(activeStates[i]);
                _writer.Put(presetIDs[i]);
                _writer.Put(completedStates[i]);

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

        private void HandlePuzzleInit(PacketReader reader)
        {
            // Only clients receive puzzle init
            if (_network.IsHost) return;

            Plugin.LogDebug("[Client] Received puzzle init");

            // Only the first one counts in each scene. Another would overwrite puzzles in
            // progress. It is read anyway to keep the stream in order.
            if (_puzzleInitApplied)
            {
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

        private void TryApplyPuzzleInit()
        {
            if (_pendingPuzzleInit == null) return;

            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }

            if (_puzzleMaster == null)
            {
                Plugin.Log.LogWarning("[Client] PuzzleMaster not found, will retry later");
                return;
            }

            // Give Start() one frame to run. PuzzleMasterStartPatch hides all map indicators
            // there, which would undo what is set here.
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

                var psField = pmType.GameField(psFields[i]);
                psField?.SetValue(_puzzleMaster, isActive);

                if (controllers[i] != null)
                {
                    var presetField = pcType.GameField("puzzlePresetID");
                    presetField?.SetValue(controllers[i], presetID);

                    var completedField = pcType.GameField("puzzleHasCompleted");

                    // Don't undo a puzzle the client has completed (see _completedPuzzleIDs),
                    // but do replace the random state it started with.
                    bool completedDuringGameplay = controllers[i] != null && _completedPuzzleIDs.Contains(controllers[i].thisPuzzleID);
                    if (!completedDuringGameplay)
                        completedField?.SetValue(controllers[i], isCompleted);

                    if (isCompleted || completedDuringGameplay)
                    {
                        // Completed: fan and map indicator on
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                    }
                    else if (!isActive)
                    {
                        // Not part of this night: marked as completed with the fan on,
                        // like enableRest() and thisFan(2) in the game
                        completedField?.SetValue(controllers[i], true);
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = true;
                        controllers[i].thisMapIndicator?.SetActive(true);
                    }
                    else
                    {
                        // Still to be solved: fan and indicator off, whatever the
                        // random start state was
                        completedField?.SetValue(controllers[i], false);
                        if (controllers[i].fanspin != null)
                            controllers[i].fanspin.isOn = false;
                        controllers[i].thisMapIndicator?.SetActive(false);
                    }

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

            // Never decrease the count. After a ghost reload, the client may have
            // completed puzzles that the host has not processed yet.
            if (_pendingPuzzleInit.TotalCompleted > PuzzleMaster.totalCompletedPuzzles)
                PuzzleMaster.totalCompletedPuzzles = _pendingPuzzleInit.TotalCompleted;
            PuzzleMaster.requiredPuzzles = _pendingPuzzleInit.RequiredPuzzles;

            // Remember these, so that a late MpPacketType.PuzzleComplete does not
            // count the same puzzle again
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
                        var cField = pcType.GameField("puzzleHasCompleted");
                        if (cField != null) cField.SetValue(controllers[k], true);
                        if (controllers[k].fanspin != null) controllers[k].fanspin.isOn = true;
                        controllers[k].thisMapIndicator?.SetActive(true);
                        break;
                    }
                }
            }

            // Keep the states in case they have to be applied again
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
            var completedField = pcType.GameField("puzzleHasCompleted");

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
