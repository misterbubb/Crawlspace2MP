using HarmonyLib;
using UnityEngine;

namespace Crawlspace2MP
{
    // PuzzleController.Start() resets puzzleHasCompleted. Let it run, but keep a completed
    // puzzle completed when it runs after PuzzleMaster.Start() or after the state has arrived.
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(PuzzleController), "Start")]
#endif
    public class PuzzleControllerStartPatch
    {
        internal static void Prefix(PuzzleController __instance, out bool __state)
        {
            __state = false;
            if (MPManager.Instance?.PlayerSync == null) return;
            var network = MPManager.Instance.Network;
            if (network == null || !network.IsRunning) return;

            bool isClient = !network.IsHost;
            bool isGhostHost = network.IsHost && MPManager.Instance.PlayerSync.IsLocalGhost;

            if (isClient || isGhostHost)
            {
                var completedField = typeof(PuzzleController).GameField("puzzleHasCompleted");
                __state = completedField != null && (bool)completedField.GetValue(__instance);
            }
        }

        internal static void Postfix(PuzzleController __instance, bool __state)
        {
            // Without a value here a puzzle would complete itself. loadPreset sets the real one.
            var rcField = typeof(PuzzleController).GameField("requiredCompletions");
            if (rcField != null)
            {
                int rc = (int)rcField.GetValue(__instance);
                if (rc <= 0) rcField.SetValue(__instance, 4);
            }

            if (!__state) return; // Nothing to restore

            var completedField = typeof(PuzzleController).GameField("puzzleHasCompleted");
            completedField?.SetValue(__instance, true);

            // resetBoard() may have cleared these as well
            if (__instance.fanspin != null) __instance.fanspin.isOn = true;
            __instance.thisMapIndicator?.SetActive(true);

            Plugin.LogDebug($"[PuzzleControllerStartPatch] Restored completed state for puzzle {__instance.thisPuzzleID}");
        }
    }

    // The host picks the puzzle presets
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(PuzzleController), "setPuzzlePresetID")]
#endif
    public class PuzzlePresetPatch
    {
        static bool Prefix()
        {
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                !MPManager.Instance.Network.IsHost)
            {
                return false;
            }
            return true;
        }
    }

    // Completions left over from another player or night would win the puzzle at once
    [HarmonyPatch(typeof(PuzzleController), "loadPreset")]
    public class PuzzleLoadPresetPatch
    {
        static void Prefix(PuzzleController __instance, int presetID)
        {
            int oldTC = (int)typeof(PuzzleController).GameField("totalCompletions").GetValue(__instance);
            int oldRC = (int)typeof(PuzzleController).GameField("requiredCompletions").GetValue(__instance);
            Plugin.LogDebug($"[Puzzle] loadPreset: puzzle={__instance.thisPuzzleID}, presetID={presetID}, oldTC={oldTC}, oldRC={oldRC} -> resetting TC=0");

            var tcField = typeof(PuzzleController).GameField("totalCompletions");
            if (tcField != null) tcField.SetValue(__instance, 0);
            var ocField = typeof(PuzzleController).GameField("originCubeID");
            if (ocField != null) ocField.SetValue(__instance, -1);
        }

        static void Postfix(PuzzleController __instance, int presetID)
        {
            var rcField = typeof(PuzzleController).GameField("requiredCompletions");
            if (rcField != null)
            {
                int rc = (int)rcField.GetValue(__instance);
                if (rc <= 0)
                {
                    rcField.SetValue(__instance, 4);
                    Plugin.LogDebug($"[Puzzle] loadPreset Postfix: requiredCompletions was {rc} for preset {presetID}, forced to 4");
                }
            }
        }
    }

    // A puzzle runs when anyone's battery is in it. Otherwise resetBoard() would clear
    // the board of a player who is using somebody else's battery.
    [HarmonyPatch(typeof(PuzzleController), "FixedUpdate")]
    public class PuzzleControllerUpdatePatch
    {
        static bool Prefix(PuzzleController __instance)
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync == null) return true;

            var pcType = typeof(PuzzleController);

            // A ghost has no battery
            bool localIsGhost = playerSync.IsLocalGhost;

            // Local battery: the original does the work, but not before the preset has arrived.
            bool localBatteryHere = !localIsGhost && __instance.thisPuzzleID == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;

            if (localBatteryHere)
            {
                var presetIDField = pcType.GameField("puzzlePresetID");
                int presetID = presetIDField != null ? (int)presetIDField.GetValue(__instance) : 0;

                // Below 5, timer2 does not load one
                if (presetID == 0)
                {
                    var timer2Field = pcType.GameField("timer2");
                    if (timer2Field != null)
                    {
                        int timer2 = (int)timer2Field.GetValue(__instance);
                        if (timer2 >= 3)
                        {
                            timer2Field.SetValue(__instance, 3);
                        }
                    }
                }

                return true;
            }

            // Another player's battery: keep the puzzle on without the original, which would reset it.
            var remoteAtThisPuzzle = playerSync.GetRemoteBatteryAtLocation(__instance.thisPuzzleID);
            bool remoteBatteryHere = remoteAtThisPuzzle != null && remoteAtThisPuzzle.Charge > 0f;

            if (remoteBatteryHere)
            {
                // That player is solving it, and their blocks arrive as MpPacketType.PuzzleBlock.
                // Running the timer here would erase them.

                __instance.setMats(1);

                // timer2 as in the original
                var timer2Field2 = pcType.GameField("timer2");
                var puzzleCompletedField = pcType.GameField("puzzleHasCompleted");
                var presetIDField2 = pcType.GameField("puzzlePresetID");

                if (timer2Field2 != null && puzzleCompletedField != null && presetIDField2 != null)
                {
                    int timer2 = (int)timer2Field2.GetValue(__instance);
                    bool completed = (bool)puzzleCompletedField.GetValue(__instance);
                    int presetID = (int)presetIDField2.GetValue(__instance);

                    timer2++;

                    if (timer2 == 5 && !completed)
                    {
                        if (presetID > 0)
                        {
                            __instance.loadPreset(presetID);
                        }
                        else
                        {
                            // No preset yet: hold timer2 at 4 and look again next frame
                            timer2 = 4;
                        }
                    }

                    timer2Field2.SetValue(__instance, timer2);
                }

                return false;
            }

            // No battery: the original turns the puzzle off
            return true;
        }
    }

    [HarmonyPatch(typeof(PuzzleController), "onComplete")]
    public class PuzzleOnCompletePatch
    {
        static void Prefix(PuzzleController __instance)
        {
            int tc = (int)typeof(PuzzleController).GameField("totalCompletions").GetValue(__instance);
            int rc = (int)typeof(PuzzleController).GameField("requiredCompletions").GetValue(__instance);
            int presetID = (int)typeof(PuzzleController).GameField("puzzlePresetID").GetValue(__instance);
            bool completed = (bool)typeof(PuzzleController).GameField("puzzleHasCompleted").GetValue(__instance);
            Plugin.LogDebug($"[Puzzle] onComplete: puzzle={__instance.thisPuzzleID}, totalCompletions={tc}+1, requiredCompletions={rc}, presetID={presetID}, alreadyCompleted={completed}");
            if (tc + 1 >= rc)
                Plugin.LogDebug($"[Puzzle] Last pair connected ({tc} + 1 of {rc})");
        }
    }

    [HarmonyPatch(typeof(PuzzleController), "onWin")]
    public class PuzzleCompletePatch
    {
        // A completed puzzle counts only once, even when two players had a battery in it
        static bool Prefix(PuzzleController __instance)
        {
            if (MPManager.Instance?.PlayerSync == null) return true;

            // Already counted in HandlePuzzleComplete. Do the rest of onWin()
            // without the counter.
            if (MPManager.Instance.PlayerSync.IsPuzzleCompleted(__instance.thisPuzzleID))
            {
                var pcType = typeof(PuzzleController);
                pcType.GameField("puzzleHasCompleted").SetValue(__instance, true);
                if (__instance.fanspin != null) __instance.fanspin.isOn = true;
                if (__instance.thisMapIndicator != null) __instance.thisMapIndicator.SetActive(true);
                if (__instance.winAudio != null) __instance.winAudio.Play();
                for (int i = 0; i < __instance.cubeList.Length; i++)
                    __instance.cubeList[i].setThisID(0);

                Plugin.LogDebug($"[Puzzle] onWin for puzzle {__instance.thisPuzzleID} — already counted, skipping counter increment");
                return false;
            }
            return true;
        }

        static void Postfix(PuzzleController __instance)
        {
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning)
            {
                // Not if this came from another player
                if (MPManager.Instance.PlayerSync.IsPuzzleCompleted(__instance.thisPuzzleID))
                    return;

                MPManager.Instance.PlayerSync.MarkPuzzleCompleted(__instance.thisPuzzleID);
                MPManager.Instance.PlayerSync.SendPuzzleComplete(__instance.thisPuzzleID);
            }
        }
    }

    // The clown's nose
    [HarmonyPatch(typeof(clownNose), "checkHonk")]
    public class ClownHonkPatch
    {
        static void Prefix(clownNose __instance, out bool __state)
        {
            __state = __instance.honkSound != null && __instance.honkSound.isPlaying;
        }

        static void Postfix(clownNose __instance, bool __state)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingHonk == true)
                return;

            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;

            if (__instance.honkSound != null && __instance.honkSound.isPlaying && !__state)
            {
                if (MPManager.Instance?.Network != null &&
                    MPManager.Instance.Network.IsRunning)
                {
                    MPManager.Instance.PlayerSync.SendClownHonk();
                }
            }
        }
    }

    // Players hear each other crawl
    [HarmonyPatch(typeof(ventSoundPlayer), "playRandomAudio")]
    public class VentSoundPatch
    {
        static void Postfix(ventSoundPlayer __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingVentSound == true)
                return;

            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;

            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning)
            {
                Vector3 soundPos = __instance.spawnpos.position;
                MPManager.Instance.PlayerSync.SendVentSound(soundPos, 0);
            }
        }
    }

    [HarmonyPatch(typeof(crawlSoundContrl), "playTapSound")]
    public class CrawlSoundPatch
    {
        static void Postfix(crawlSoundContrl __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingVentSound == true)
                return;

            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;

            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning)
            {
                // Position, to hear it in 3D
                Vector3 soundPos = __instance.transform.position;

                // The main room has its own sounds
                bool inMainRoom = __instance.mtc != null && __instance.mtc.isInMainRoom;
                MPManager.Instance.PlayerSync.SendCrawlSound(soundPos, inMainRoom);
            }
        }
    }

    // One player at a time per puzzle
    [HarmonyPatch(typeof(PuzzleBlock), "OnTriggerStay")]
    public class PuzzleBlockLockPatch
    {
        static bool Prefix(PuzzleBlock __instance)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return true;

            int puzzleId = __instance.pcontrol.thisPuzzleID;
            string lockId = $"puzzle_{puzzleId}";

            if (PlayerSync.IsLockedByOther(lockId))
            {
                return false;
            }

            MPManager.Instance.PlayerSync.RefreshLock(lockId);
            return true;
        }
    }

    // Show puzzle blocks to the other players
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(PuzzleBlock), "setThisID")]
#endif
    public class PuzzleBlockVisualSyncPatch
    {
        static void Postfix(PuzzleBlock __instance, int input)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return;

            // This change came from another player
            if (MPManager.Instance.PlayerSync.IsReceivingPuzzleBlock)
                return;

            // With anyone's battery in this puzzle
            if (__instance.pcontrol == null) return;
            int puzzleID = __instance.pcontrol.thisPuzzleID;

            // Ghosts have no battery
            bool localIsGhost = MPManager.Instance.PlayerSync.IsLocalGhost;
            bool localBatteryHere = !localIsGhost && puzzleID == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;
            var remoteAtPuzzle = MPManager.Instance.PlayerSync.GetRemoteBatteryAtLocation(puzzleID);
            bool remoteBatteryHere = remoteAtPuzzle != null && remoteAtPuzzle.Charge > 0f;

            if (!localBatteryHere && !remoteBatteryHere)
                return;

            MPManager.Instance.PlayerSync.SendPuzzleBlock(puzzleID, __instance.blockNumber, input);
        }
    }

    // Shows another player's battery in the crank with its charge. The original would
    // clear the display.
    [HarmonyPatch(typeof(crankControl), "batteryScreenVisual")]
    public class CrankVisualSyncPatch
    {
        static bool Prefix(crankControl __instance)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return true;

            // The player's own battery: the game does it
            if (BackpackControl.batteryLocationID == 1)
                return true;

            if (!MPManager.Instance.PlayerSync.RemoteHasBatteryInCrank)
                return true;

            float smoothCharge = MPManager.Instance.PlayerSync.RemoteCrankChargeDisplay;

            if (__instance.batteryFill != null)
                __instance.batteryFill.fillAmount = smoothCharge / 55f;

            if (__instance.batteryIMG != null)
                __instance.batteryIMG.SetActive(true);

            __instance.transform.rotation = MPManager.Instance.PlayerSync.RemoteCrankRotationDisplay;

            return false;
        }
    }

    // When only a remote player has a battery at this station, synchronized rotation
    // owns the visual. Prevent local empty-hand input from fighting it every frame.
    [HarmonyPatch(typeof(crankControl), "moveCrank")]
    public class RemoteCrankInputIsolationPatch
    {
        static bool Prefix()
        {
            var network = MPManager.Instance?.Network;
            var sync = MPManager.Instance?.PlayerSync;
            if (network == null || !network.IsRunning || sync == null)
                return true;

            if (BackpackControl.batteryLocationID == 1)
                return true;

            return !sync.RemoteHasBatteryInCrank;
        }
    }

    // Shows another player's battery in a station. visualSet() only knows the local one.
    [HarmonyPatch(typeof(batteryZoneCheck), "visualSet")]
    public class BatteryZoneVisualPatch
    {
        static void Postfix(batteryZoneCheck __instance)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return;

            if (BackpackControl.batteryLocationID == __instance.thisStationID)
                return;

            var remoteState = MPManager.Instance.PlayerSync?.GetRemoteBatteryAtLocation(__instance.thisStationID);
            if (remoteState != null)
            {
                if (__instance.thisBatteryVisual != null)
                    __instance.thisBatteryVisual.SetActive(true);
            }
            else
            {
                // Nobody has one here
                if (__instance.thisBatteryVisual != null && BackpackControl.batteryLocationID != __instance.thisStationID)
                    __instance.thisBatteryVisual.SetActive(false);
            }
        }
    }

    // Vent doors open for everyone
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(VentAnimControl), "OnTriggerStay")]
#endif
    public class VentDoorSyncPatch
    {
        private static readonly System.Collections.Generic.Dictionary<int, float> _lastDiagnosticLog = new System.Collections.Generic.Dictionary<int, float>();

        internal static void Postfix(VentAnimControl __instance, Collider other)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return;

            // Enough detail to tell which trigger opened a door while nobody
            // was near it, without flooding the log.
            int ventId = __instance.GetInstanceID();
            float now = Time.realtimeSinceStartup;
            if (!_lastDiagnosticLog.TryGetValue(ventId, out float lastLog) || now - lastLog >= 2f)
            {
                _lastDiagnosticLog[ventId] = now;
                var localPlayer = GorillaPlayer.Instance;
                float playerDistance = localPlayer != null
                    ? Vector3.Distance(localPlayer.transform.position, __instance.transform.position)
                    : -1f;
                string colliderName = other != null ? other.name : "<null>";
                int colliderLayer = other != null ? other.gameObject.layer : -1;
                string colliderTag = other != null ? other.tag : "<null>";
                Plugin.LogDebug($"[Vent] TriggerStay vent={ventId} collider='{colliderName}' tag='{colliderTag}' layer={colliderLayer} localPlayerDistance={playerDistance:F2} ghost={MPManager.Instance.PlayerSync?.IsLocalGhost ?? false}");
            }

            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;

            MPManager.Instance.PlayerSync.SendVentDoorTrigger(ventId, __instance.transform.position);
        }
    }

    // The host picks the paintings
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(paintingControl), "setAllPaintings")]
#endif
    public class PaintingRandomBlockPatch
    {
        static bool Prefix()
        {
            var network = MPManager.Instance?.Network;
            if (network != null && network.IsInLobby && network.IsConnected && !network.IsHost)
            {
                return false;
            }
            return true;
        }
    }

    // One battery per puzzle
    [HarmonyPatch(typeof(BackpackControl), "placeBatteryCheck")]
    public class BlockBatteryDoublePlacePatch
    {
        static bool Prefix()
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning)
                return true;

            int targetZone = batteryZoneCheck.batteryZoneIDGlobal;
            if (targetZone <= 0) return true;

            // The crank (1) and the exit door (100) are for everyone. A puzzle (2-99) runs on
            // one battery at a time.
            if (targetZone == 1 || targetZone >= 100) return true;

            var remoteState = MPManager.Instance.PlayerSync.GetRemoteBatteryAtLocation(targetZone);
            if (remoteState != null)
            {
                Plugin.LogDebug($"[Battery] Blocked placement at zone {targetZone} — remote player has battery there (charge={remoteState.Charge:F1})");
                return false;
            }

            return true;
        }
    }

    // The host moves the end scene along
    [HarmonyPatch(typeof(EndControl), "isLooking")]
    public class EndControlSyncPatch
    {
        static bool Prefix()
        {
            var network = MPManager.Instance?.Network;
            if (network != null && network.IsRunning && !network.IsHost)
            {
                return false;
            }
            return true;
        }
    }
}
