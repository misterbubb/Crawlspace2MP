using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Steamworks;
using Steamworks.Data;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Crawlspace2MP
{
    [HarmonyPatch(typeof(PuzzleMaster), "Start")]
    public class PuzzleMasterStartPatch
    {
        static bool Prefix(PuzzleMaster __instance)
        {
            bool isInMultiplayer = MPManager.Instance?.Steam != null && MPManager.Instance.Steam.IsRunning;
            if (!isInMultiplayer) return true;
            
            bool isHost = MPManager.Instance.Steam.IsHost;
            bool isGhostHost = isHost && MPManager.Instance.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost;
            
            // Ghost host: skip Start() entirely — RestoreGhostPuzzleState will handle it
            if (isGhostHost)
            {
                PuzzleMaster.totalCompletedPuzzles = 0;
                PuzzleMaster.requiredPuzzles = __instance.totalPuzzlesThisNight;
                
                PuzzleController[] controllers = {
                    __instance.pCon1, __instance.pCon2, __instance.pCon3,
                    __instance.pCon4, __instance.pCon5, __instance.pCon6,
                    __instance.pCon7, __instance.pCon8, __instance.pCon9
                };
                foreach (var pc in controllers)
                {
                    if (pc != null && pc.thisMapIndicator != null)
                        pc.thisMapIndicator.SetActive(false);
                }
                
                Plugin.LogDebug("[Ghost Host] Skipping PuzzleMaster.Start() random init - will restore saved state");
                return false;
            }
            
            // Client AND normal host: let Start() run normally
            // Client gets its own random init (indicators set correctly by thisFan),
            // then TryApplyPuzzleInit overrides with host's actual state
            return true;
        }
    }
    
    // Protect puzzleHasCompleted across PuzzleController.Start() calls.
    // Start() does: puzzleHasCompleted = false; resetBoard();
    // We let resetBoard() run (initializes originCubeID, blockNumber, etc.) but
    // save/restore puzzleHasCompleted so completed state from thisFan(2) or
    // synced state isn't wiped if Start() runs after PuzzleMaster.Start().
    [HarmonyPatch(typeof(PuzzleController), "Start")]
    public class PuzzleControllerStartPatch
    {
        static void Prefix(PuzzleController __instance, out bool __state)
        {
            __state = false;
            if (MPManager.Instance?.PlayerSync == null) return;
            var steam = MPManager.Instance.Steam;
            if (steam == null || !steam.IsRunning) return;
            
            bool isClient = !steam.IsHost;
            bool isGhostHost = steam.IsHost && MPManager.Instance.PlayerSync.IsLocalGhost;
            
            if (isClient || isGhostHost)
            {
                // Save current puzzleHasCompleted before Start() resets it
                var completedField = typeof(PuzzleController).GetField("puzzleHasCompleted", 
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                __state = completedField != null && (bool)completedField.GetValue(__instance);
            }
        }
        
        static void Postfix(PuzzleController __instance, bool __state)
        {
            // Safety: set requiredCompletions to 4 as default so puzzles never auto-complete
            // loadPreset will override this with the correct value when the puzzle loads
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var rcField = typeof(PuzzleController).GetField("requiredCompletions", flags);
            if (rcField != null)
            {
                int rc = (int)rcField.GetValue(__instance);
                if (rc <= 0) rcField.SetValue(__instance, 4);
            }
            
            if (!__state) return; // Was false or not in multiplayer — nothing to restore
            
            // Restore puzzleHasCompleted that Start() just wiped
            var completedField = typeof(PuzzleController).GetField("puzzleHasCompleted", 
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            completedField?.SetValue(__instance, true);
            
            // Also re-apply fan and map indicator since resetBoard() may have cleared related state
            if (__instance.fanspin != null) __instance.fanspin.isOn = true;
            __instance.thisMapIndicator?.SetActive(true);
            
            Plugin.LogDebug($"[PuzzleControllerStartPatch] Restored completed state for puzzle {__instance.thisPuzzleID}");
        }
    }
    
    // Prevent client from generating random puzzle preset IDs - host will sync them
    [HarmonyPatch(typeof(PuzzleController), "setPuzzlePresetID")]
    public class PuzzlePresetPatch
    {
        static bool Prefix()
        {
            // Only skip on client - host needs to generate the random preset
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                !MPManager.Instance.Steam.IsHost)
            {
                return false;
            }
            return true;
        }
    }
    
    // Reset totalCompletions when a puzzle preset loads to prevent auto-win
    // from stale completion count carried over from a previous player or night
    [HarmonyPatch(typeof(PuzzleController), "loadPreset")]
    public class PuzzleLoadPresetPatch
    {
        static void Prefix(PuzzleController __instance, int presetID)
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            int oldTC = (int)typeof(PuzzleController).GetField("totalCompletions", flags).GetValue(__instance);
            int oldRC = (int)typeof(PuzzleController).GetField("requiredCompletions", flags).GetValue(__instance);
            Plugin.LogDebug($"[Puzzle] loadPreset: puzzle={__instance.thisPuzzleID}, presetID={presetID}, oldTC={oldTC}, oldRC={oldRC} -> resetting TC=0");
            
            var tcField = typeof(PuzzleController).GetField("totalCompletions", flags);
            if (tcField != null) tcField.SetValue(__instance, 0);
            var ocField = typeof(PuzzleController).GetField("originCubeID", flags);
            if (ocField != null) ocField.SetValue(__instance, -1);
        }
        
        static void Postfix(PuzzleController __instance, int presetID)
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var rcField = typeof(PuzzleController).GetField("requiredCompletions", flags);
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
    
    // Make puzzles work when EITHER player has battery in the slot
    // This prevents resetBoard() from being called when only remote player has battery there
    [HarmonyPatch(typeof(PuzzleController), "FixedUpdate")]
    public class PuzzleControllerUpdatePatch
    {
        static bool Prefix(PuzzleController __instance)
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync == null) return true; // Not in multiplayer
            
            var pcType = typeof(PuzzleController);
            
            // Ghost players don't have a real battery — ignore stale local battery state
            bool localIsGhost = playerSync.IsLocalGhost;
            
            // Check if local battery is in this puzzle slot
            bool localBatteryHere = !localIsGhost && __instance.thisPuzzleID == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;
            
            // If local battery is here, mostly let original run — but protect against presetID == 0
            if (localBatteryHere)
            {
                var presetIDField = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                int presetID = presetIDField != null ? (int)presetIDField.GetValue(__instance) : 0;
                
                // If preset hasn't been synced yet (client waiting for host init), hold timer2 below 5
                if (presetID == 0)
                {
                    var timer2Field = pcType.GetField("timer2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            // Check if remote player has battery in this puzzle's slot (skip ghosts)
            var remoteAtThisPuzzle = playerSync.GetRemoteBatteryAtLocation(__instance.thisPuzzleID);
            bool remoteBatteryHere = remoteAtThisPuzzle != null && remoteAtThisPuzzle.Charge > 0f;
            
            // If remote battery is here, keep puzzle active but skip original (which would reset it)
            if (remoteBatteryHere)
            {
                // DON'T run the timer/handColorID/clearTempTiles logic here.
                // The remote player is controlling this puzzle — block state comes via
                // PACKET_PUZZLE_BLOCK visual sync. Running the timer would erase their progress.
                
                // Keep the puzzle lit up
                __instance.setMats(1);
                
                // Handle timer2 for loadPreset (mirrors original exactly)
                var timer2Field2 = pcType.GetField("timer2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var puzzleCompletedField = pcType.GetField("puzzleHasCompleted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var presetIDField2 = pcType.GetField("puzzlePresetID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                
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
                            // Preset is ready, load it
                            __instance.loadPreset(presetID);
                        }
                        else
                        {
                            // Preset not synced yet - hold timer2 at 4 so we retry next frame
                            timer2 = 4;
                        }
                    }
                    
                    timer2Field2.SetValue(__instance, timer2);
                }
                
                return false; // Skip original - don't let it call resetBoard()
            }
            
            // Neither battery here - let original run (it will reset/turn off)
            return true;
        }
    }
    
    // Log puzzle completion state for diagnostics
    [HarmonyPatch(typeof(PuzzleController), "onComplete")]
    public class PuzzleOnCompletePatch
    {
        static void Prefix(PuzzleController __instance)
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            int tc = (int)typeof(PuzzleController).GetField("totalCompletions", flags).GetValue(__instance);
            int rc = (int)typeof(PuzzleController).GetField("requiredCompletions", flags).GetValue(__instance);
            int presetID = (int)typeof(PuzzleController).GetField("puzzlePresetID", flags).GetValue(__instance);
            bool completed = (bool)typeof(PuzzleController).GetField("puzzleHasCompleted", flags).GetValue(__instance);
            Plugin.LogDebug($"[Puzzle] onComplete: puzzle={__instance.thisPuzzleID}, totalCompletions={tc}+1, requiredCompletions={rc}, presetID={presetID}, alreadyCompleted={completed}");
            if (tc + 1 >= rc)
                Plugin.LogDebug($"[Puzzle] >>> WILL TRIGGER onWin! tc={tc}+1 >= rc={rc}");
        }
    }
    
    // Sync puzzle completion
    [HarmonyPatch(typeof(PuzzleController), "onWin")]
    public class PuzzleCompletePatch
    {
        // Prevent onWin from double-incrementing totalCompletedPuzzles
        // when we already counted this puzzle from a remote completion
        static bool Prefix(PuzzleController __instance)
        {
            if (MPManager.Instance?.PlayerSync == null) return true;
            
            // If this puzzle was already counted (remote player completed it while
            // our battery was also in the slot), skip the totalCompletedPuzzles++
            // that onWin() does — we already incremented it in HandlePuzzleComplete.
            // We still want the rest of onWin to run (set completed, fan, indicator, audio).
            if (MPManager.Instance.PlayerSync.IsPuzzleCompleted(__instance.thisPuzzleID))
            {
                // Run onWin logic manually WITHOUT the counter increment
                var pcType = typeof(PuzzleController);
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                pcType.GetField("puzzleHasCompleted", flags).SetValue(__instance, true);
                if (__instance.fanspin != null) __instance.fanspin.isOn = true;
                if (__instance.thisMapIndicator != null) __instance.thisMapIndicator.SetActive(true);
                if (__instance.winAudio != null) __instance.winAudio.Play();
                for (int i = 0; i < __instance.cubeList.Length; i++)
                    __instance.cubeList[i].setThisID(0);
                
                Plugin.LogDebug($"[Puzzle] onWin for puzzle {__instance.thisPuzzleID} — already counted, skipping counter increment");
                return false; // Skip original onWin (which would double-increment)
            }
            return true;
        }
        
        static void Postfix(PuzzleController __instance)
        {
            // Send puzzle completion to other players
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning)
            {
                // Don't re-send if we already know about this completion (received from remote)
                if (MPManager.Instance.PlayerSync.IsPuzzleCompleted(__instance.thisPuzzleID))
                    return;
                
                // Track that we completed this puzzle locally
                MPManager.Instance.PlayerSync.MarkPuzzleCompleted(__instance.thisPuzzleID);
                MPManager.Instance.PlayerSync.SendPuzzleComplete(__instance.thisPuzzleID);
            }
        }
    }
    
    // NOTE: Puzzle block visual sync has been REMOVED
    // Each player solves puzzles independently - only completion is synced
    // This prevents buggy visual sync where shapes appear in wrong positions
    
    // Sync clown nose honk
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
            
            // Ghosts can't honk
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            if (__instance.honkSound != null && __instance.honkSound.isPlaying && !__state)
            {
                if (MPManager.Instance?.Steam != null && 
                    MPManager.Instance.Steam.IsRunning)
                {
                    MPManager.Instance.PlayerSync.SendClownHonk();
                }
            }
        }
    }
    
    // Sync vent/crawl sounds so players can hear each other crawling
    [HarmonyPatch(typeof(ventSoundPlayer), "playRandomAudio")]
    public class VentSoundPatch
    {
        static void Postfix(ventSoundPlayer __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingVentSound == true)
                return;
            
            // Ghosts don't make vent sounds
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning)
            {
                Vector3 soundPos = __instance.spawnpos.position;
                MPManager.Instance.PlayerSync.SendVentSound(soundPos, 0);
            }
        }
    }
    
    // Sync crawling sounds to remote player
    [HarmonyPatch(typeof(crawlSoundContrl), "playTapSound")]
    public class CrawlSoundPatch
    {
        static void Postfix(crawlSoundContrl __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingVentSound == true)
                return;
            
            // Ghosts don't make crawl sounds
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning)
            {
                // Send the player's position so the remote player hears it in 3D
                Vector3 soundPos = __instance.transform.position;
                
                // Also send whether we're in main room so remote plays correct sound set
                bool inMainRoom = __instance.mtc != null && __instance.mtc.isInMainRoom;
                MPManager.Instance.PlayerSync.SendCrawlSound(soundPos, inMainRoom);
            }
        }
    }
    
    // Lock puzzle interaction - one player at a time per puzzle
    [HarmonyPatch(typeof(PuzzleBlock), "OnTriggerStay")]
    public class PuzzleBlockLockPatch
    {
        static bool Prefix(PuzzleBlock __instance)
        {
            // Only apply lock in multiplayer
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return true;
            
            // Get puzzle ID for this block
            int puzzleId = __instance.pcontrol.thisPuzzleID;
            string lockId = $"puzzle_{puzzleId}";
            
            // Check if another player has the lock
            if (PlayerSync.IsLockedByOther(lockId))
            {
                // Another player is using this puzzle - block our interaction
                return false;
            }
            
            // Try to acquire/refresh lock (will auto-release after timeout)
            MPManager.Instance.PlayerSync.RefreshLock(lockId);
            return true;
        }
    }
    
    // Sync puzzle block visual changes to the other player in real-time
    [HarmonyPatch(typeof(PuzzleBlock), "setThisID")]
    public class PuzzleBlockVisualSyncPatch
    {
        static void Postfix(PuzzleBlock __instance, int input)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return;
            
            // Don't re-send changes we received from the other player
            if (MPManager.Instance.PlayerSync.IsReceivingPuzzleBlock)
                return;
            
            // Send if EITHER player's battery is powering this puzzle
            if (__instance.pcontrol == null) return;
            int puzzleID = __instance.pcontrol.thisPuzzleID;
            
            // Ghost players don't have a battery
            bool localIsGhost = MPManager.Instance.PlayerSync.IsLocalGhost;
            bool localBatteryHere = !localIsGhost && puzzleID == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;
            var remoteAtPuzzle = MPManager.Instance.PlayerSync.GetRemoteBatteryAtLocation(puzzleID);
            bool remoteBatteryHere = remoteAtPuzzle != null && remoteAtPuzzle.Charge > 0f;
            
            if (!localBatteryHere && !remoteBatteryHere)
                return;
            
            MPManager.Instance.PlayerSync.SendPuzzleBlock(puzzleID, __instance.blockNumber, input);
        }
    }
    
    // NOTE: Crank lock removed - not needed since each player can only charge their own battery
    // The crank checks BackpackControl.batteryLocationID == 1 which is per-player
    
    // Override crank battery visual when remote player has battery in crank
    // Uses Prefix to SKIP the original method (which would zero out the display)
    // and instead show the smoothly interpolated remote charge value
    [HarmonyPatch(typeof(crankControl), "batteryScreenVisual")]
    public class CrankVisualSyncPatch
    {
        static bool Prefix(crankControl __instance)
        {
            // Not in multiplayer - let original run
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return true;
            
            // If LOCAL player has battery in crank, let the game handle it normally
            if (BackpackControl.batteryLocationID == 1)
                return true;
            
            // Check if a remote player has battery in crank
            if (!MPManager.Instance.PlayerSync.RemoteHasBatteryInCrank)
                return true; // No remote battery in crank, let original run (it will hide the display)
            
            // Remote player has battery in crank - we handle the display ourselves
            float smoothCharge = MPManager.Instance.PlayerSync.RemoteCrankChargeDisplay;
            
            if (__instance.batteryFill != null)
                __instance.batteryFill.fillAmount = smoothCharge / 55f;
            
            if (__instance.batteryIMG != null)
                __instance.batteryIMG.SetActive(true);
            
            // Also apply interpolated rotation to the crank handle
            __instance.transform.rotation = MPManager.Instance.PlayerSync.RemoteCrankRotationDisplay;
            
            return false; // Skip original - prevents it from zeroing out our display
        }
    }
    
    // When only a remote player has a battery at this station, synchronized rotation
    // owns the visual. Prevent local empty-hand input from fighting it every frame.
    [HarmonyPatch(typeof(crankControl), "moveCrank")]
    public class RemoteCrankInputIsolationPatch
    {
        static bool Prefix()
        {
            var steam = MPManager.Instance?.Steam;
            var sync = MPManager.Instance?.PlayerSync;
            if (steam == null || !steam.IsRunning || sync == null)
                return true;

            if (BackpackControl.batteryLocationID == 1)
                return true; // Preserve local control when the local battery is here.

            return !sync.RemoteHasBatteryInCrank;
        }
    }

    // Override battery zone visual when remote player has battery in that station
    // The game's visualSet() checks LOCAL battery location, but we need to show
    // the remote player's battery when THEY have it in that station
    [HarmonyPatch(typeof(batteryZoneCheck), "visualSet")]
    public class BatteryZoneVisualPatch
    {
        static void Postfix(batteryZoneCheck __instance)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return;
            
            if (BackpackControl.batteryLocationID == __instance.thisStationID)
                return;
            
            // Check if ANY remote player has battery at this station (supports 3+ players)
            var remoteState = MPManager.Instance.PlayerSync?.GetRemoteBatteryAtLocation(__instance.thisStationID);
            if (remoteState != null)
            {
                if (__instance.thisBatteryVisual != null)
                    __instance.thisBatteryVisual.SetActive(true);
            }
            else
            {
                // No remote player has battery here either - make sure it's hidden
                // (unless local player has it, which is handled above)
                if (__instance.thisBatteryVisual != null && BackpackControl.batteryLocationID != __instance.thisStationID)
                    __instance.thisBatteryVisual.SetActive(false);
            }
        }
    }
    
    // Sync vent door animations when a player triggers them
    [HarmonyPatch(typeof(VentAnimControl), "OnTriggerStay")]
    public class VentDoorSyncPatch
    {
        private static readonly System.Collections.Generic.Dictionary<int, float> _lastDiagnosticLog = new System.Collections.Generic.Dictionary<int, float>();

        static void Postfix(VentAnimControl __instance, Collider other)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return;

            // Keep enough context to identify trigger callbacks that occur while
            // nobody is near the vent, without flooding tester logs.
            int ventId = __instance.GetInstanceID();
            float now = Time.realtimeSinceStartup;
            if (!_lastDiagnosticLog.TryGetValue(ventId, out float lastLog) || now - lastLog >= 2f)
            {
                _lastDiagnosticLog[ventId] = now;
                var localPlayer = GorillaLocomotion.Player.Instance;
                float playerDistance = localPlayer != null
                    ? Vector3.Distance(localPlayer.transform.position, __instance.transform.position)
                    : -1f;
                string colliderName = other != null ? other.name : "<null>";
                int colliderLayer = other != null ? other.gameObject.layer : -1;
                string colliderTag = other != null ? other.tag : "<null>";
                Plugin.LogDebug($"[Vent] TriggerStay vent={ventId} collider='{colliderName}' tag='{colliderTag}' layer={colliderLayer} localPlayerDistance={playerDistance:F2} ghost={MPManager.Instance.PlayerSync?.IsLocalGhost ?? false}");
            }
            
            // Ghosts don't sync vent doors
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            // Send the vent door trigger to other players
            MPManager.Instance.PlayerSync.SendVentDoorTrigger(ventId, __instance.transform.position);
        }
    }
    
    // Block client from randomizing paintings - host controls which paintings are shown
    [HarmonyPatch(typeof(paintingControl), "setAllPaintings")]
    public class PaintingRandomBlockPatch
    {
        static bool Prefix()
        {
            var steam = MPManager.Instance?.Steam;
            if (steam != null && steam.IsInLobby && steam.IsConnected && !steam.IsHost)
            {
                return false; // Block client from randomizing
            }
            return true;
        }
    }
    
    // Block placing battery in ANY slot if remote player already has their battery there
    [HarmonyPatch(typeof(BackpackControl), "placeBatteryCheck")]
    public class BlockBatteryDoublePlacePatch
    {
        static bool Prefix()
        {
            // Only apply in multiplayer
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning)
                return true;
            
            // Get the current zone we're trying to place in
            int targetZone = batteryZoneCheck.batteryZoneIDGlobal;
            if (targetZone <= 0) return true; // Not in a valid zone
            
            // Allow crank (1) and exit door (100) - each player has independent batteries
            // and needs to use these stations. Only block puzzle stations (2-99) to prevent
            // two players from powering the same puzzle simultaneously.
            if (targetZone == 1 || targetZone >= 100) return true;
            
            // Check if ANY remote player has battery in this puzzle station (supports 3+ players)
            var remoteState = MPManager.Instance.PlayerSync.GetRemoteBatteryAtLocation(targetZone);
            if (remoteState != null)
            {
                Plugin.LogDebug($"[Battery] Blocked placement at zone {targetZone} — remote player has battery there (charge={remoteState.Charge:F1})");
                return false; // Block the placement - remote player already powering this puzzle
            }
            
            return true;
        }
    }
    
    // Sync end scene progress - client doesn't progress independently
    [HarmonyPatch(typeof(EndControl), "isLooking")]
    public class EndControlSyncPatch
    {
        static bool Prefix()
        {
            // Only host progresses the end scene
            var steam = MPManager.Instance?.Steam;
            if (steam != null && steam.IsRunning && !steam.IsHost)
            {
                return false; // Client doesn't progress - gets synced from host
            }
            return true;
        }
    }
    
    // Detect player death and notify partner
    // CRITICAL: Send death notifications IMMEDIATELY (when deathID == 0)
    // This ensures notifications are sent even if the game is paused (VR headset off)
    // The old code waited for deathID > 0, which happens in the coroutine AFTER WaitForSeconds
    // If the game is paused, the coroutine never completes and the notification never sends
    
    // CRITICAL: All death patches use Prefix (not Postfix) because the death coroutines
    // set deathID synchronously before the first yield. A Postfix would see deathID != 0
    // and never send the death notification. Prefix runs BEFORE the method, when deathID is still 0.
}
