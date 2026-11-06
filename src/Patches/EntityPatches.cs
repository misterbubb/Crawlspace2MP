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
    [HarmonyPatch(typeof(paintingControl), "onPaintingFlash")]
    public class PaintingFlashPatch
    {
        static void Postfix(int paintingID)
        {
            if (MPManager.Instance?.PlayerSync?.IsReceivingPaintingFlash == true)
                return;
            
            // Ghosts can't interact with paintings
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            MPManager.Instance?.PlayerSync?.SendPaintingFlash(paintingID);
        }
    }
    
    // Disable painting entity spawning on client - host controls when entities appear
    [HarmonyPatch(typeof(paintingControl), "setEntityPainting")]
    public class PaintingEntitySpawnPatch
    {
        static bool Prefix()
        {
            // Only controller should spawn painting entities
            if (MPManager.Instance?.PlayerSync != null && 
                MPManager.Instance.Steam != null &&
                MPManager.Instance.Steam.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false; // Skip on client - host will sync entity state
            }
            return true;
        }
        
        static void Postfix(paintingControl __instance)
        {
            // After controller spawns entity, sync the state to client
            if (MPManager.Instance?.PlayerSync != null && 
                MPManager.Instance.Steam != null &&
                MPManager.Instance.Steam.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                // Send painting entity state
                MPManager.Instance.PlayerSync?.SendPaintingEntityState(__instance);
            }
        }
    }
    
    // Disable painting timer/death logic on client - host controls it
    // Painting death timer - runs on BOTH players
    // Entity state is synced from host, but each player checks their own room position
    // This way paintings can kill the client even if the host isn't in the main room
    [HarmonyPatch(typeof(paintingControl), "timerControl")]
    public class PaintingTimerPatch
    {
        static bool Prefix(paintingControl __instance)
        {
            // Ghosts don't have painting death timers
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // Let it run for everyone alive - each player has their own death timer
            // based on their own isInMainRoom state
            return true;
        }
    }
    
    // Painting kills are LOCAL per player - each player's own timerControl() handles
    // their death based on whether THEY are in the main room. No need to sync kills.
    // Previously this sent painting death to the other player, causing double-kills.
    [HarmonyPatch(typeof(paintingControl), "killPlayer")]
    public class PaintingKillSyncPatch
    {
        static void Postfix(paintingControl __instance)
        {
            // No-op: painting deaths are independent per player.
            // Each player's timerControl() counts their own death timer
            // based on their own isInMainRoom state.
        }
    }
    
    // Disable painting trigger timer on client
    [HarmonyPatch(typeof(paintingControl), "paintingTriggerTimer")]
    public class PaintingTriggerPatch
    {
        static bool Prefix()
        {
            // Only controller should trigger painting entities
            if (MPManager.Instance?.PlayerSync != null && 
                MPManager.Instance.Steam != null &&
                MPManager.Instance.Steam.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false; // Skip on client when host is controlling
            }
            return true;
        }
    }
    
    // Disable clown randomizer on client - controller (host or takeover) controls which clown is visible
    [HarmonyPatch(typeof(clownRandom), "randomizerV2")]
    public class ClownRandomizerPatch
    {
        static bool Prefix()
        {
            // Only controller should randomize clown position
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false; // Skip on non-controller - controller will sync
            }
            return true;
        }
        
        static void Postfix(clownRandom __instance)
        {
            // After controller randomizes, sync to other player
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                MPManager.Instance.PlayerSync?.SendClownState(__instance);
            }
        }
    }
    
    // Disable clown visibility check on non-controller - controller handles attack state
    [HarmonyPatch(typeof(clownRandom), "checkVisableClown")]
    public class ClownVisibilityPatch
    {
        static bool Prefix()
        {
            // Only controller should check visibility and trigger attacks
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false; // Skip on non-controller
            }
            return true;
        }
    }
    
    // Clown FixedUpdate: controller handles AI logic, but client still needs kill timer
    [HarmonyPatch(typeof(clownRandom), "FixedUpdate")]
    public class ClownUpdatePatch
    {
        static bool Prefix(clownRandom __instance)
        {
            // Ghosts can't die
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // Controller runs everything normally
            if (MPManager.Instance?.Steam == null || 
                !MPManager.Instance.Steam.IsRunning ||
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return true;
            }
            
            // Non-controller: block AI logic but run kill timer
            var attackField = typeof(clownRandom).GetField("clownAttackingSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            bool isAttacking = attackField != null ? (bool)attackField.GetValue(__instance) : false;
            
            if (isAttacking)
            {
                var killTimerField = typeof(clownRandom).GetField("clownKillTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                int killTimer = killTimerField != null ? (int)killTimerField.GetValue(__instance) : 0;
                killTimer++;
                killTimerField?.SetValue(__instance, killTimer);
                
                if (killTimer >= __instance.clownTimeToKill)
                {
                    __instance.JSC.onDeathClown();
                    killTimerField?.SetValue(__instance, 0);
                }
                
                // Room bounds check - if player leaves room, reset attack
                if (!(__instance.player.transform.position.x > -6.4f) || 
                    !(__instance.player.transform.position.x < 0.1f) || 
                    !(__instance.player.transform.position.z > -3.9f) || 
                    !(__instance.player.transform.position.z < 2.7f))
                {
                    killTimerField?.SetValue(__instance, 0);
                    attackField?.SetValue(__instance, false);
                }
            }
            
            return false; // Block the rest (changeOnComplete, etc.)
        }
    }
    
    // Sync clown attack start
    [HarmonyPatch(typeof(clownRandom), "clownStartAttack")]
    public class ClownAttackPatch
    {
        static void Postfix(clownRandom __instance)
        {
            // After controller starts attack, sync to other player
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                MPManager.Instance.PlayerSync?.SendClownAttack();
            }
        }
    }
    
    // Sync Jeff flashes between players
    [HarmonyPatch(typeof(jeffBrain), "onFlash")]
    public class JeffFlashPatch
    {
        static void Postfix()
        {
            // Don't re-send if we're receiving a flash from network
            if (MPManager.Instance?.PlayerSync?.IsReceivingJeffFlash == true)
                return;
            
            // Ghosts can't help defeat Jeff
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;
            
            MPManager.Instance?.PlayerSync?.SendJeffFlash();
        }
    }
    
    // Helper to get closest player position (local or remote)
    public static class MultiplayerTargeting
    {
        public static Vector3 GetClosestPlayerPosition(Vector3 monsterPos, GameObject localPlayer)
        {
            Vector3 closestPos = monsterPos; // Default to monster pos if no valid targets
            float closestDist = float.MaxValue;
            
            // Check local player
            if (localPlayer != null)
            {
                Vector3 localPos = localPlayer.transform.position;
                float localDist = Vector3.Distance(monsterPos, localPos);
                if (localDist < closestDist)
                {
                    closestDist = localDist;
                    closestPos = localPos;
                }
            }
            
            // Check remote players
            if (MPManager.Instance?.PlayerSync != null)
            {
                var remotePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                foreach (var remotePos in remotePositions)
                {
                    float dist = Vector3.Distance(monsterPos, remotePos);
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        closestPos = remotePos;
                    }
                }
            }
            
            // If no valid targets found, return local player pos anyway (monster needs somewhere to go)
            if (closestDist == float.MaxValue && localPlayer != null)
            {
                return localPlayer.transform.position;
            }
            
            return closestPos;
        }
        
        public static float GetClosestPlayerDistance(Vector3 monsterPos, GameObject localPlayer)
        {
            Vector3 closest = GetClosestPlayerPosition(monsterPos, localPlayer);
            return Vector3.Distance(monsterPos, closest);
        }
    }
    
    // SPARKY: Triggers synced, runs LOCALLY - each player has their own Sparky chasing them
    [HarmonyPatch(typeof(sparkyBrain), "huntMode")]
    public class SparkyHuntPatch
    {
        static bool Prefix(sparkyBrain __instance)
        {
            // Let Sparky run locally - each player's Sparky chases THEM
            // State is synced so they trigger at the same time
            return true;
        }
    }
    
    // SPARKY: Runs locally
    [HarmonyPatch(typeof(sparkyBrain), "wanderMode")]
    public class SparkyWanderPatch
    {
        static bool Prefix()
        {
            // Let Sparky wander locally
            return true;
        }
    }
    
    // JEFF: Triggers synced, runs LOCALLY - each player has their own Jeff near them
    [HarmonyPatch(typeof(jeffBrain), "huntMode")]
    public class JeffHuntPatch
    {
        static bool Prefix(jeffBrain __instance)
        {
            // Let Jeff run locally - each player's Jeff teleports near THEM
            // State is synced so they trigger at the same time
            return true;
        }
    }
    
    // JEFF: Runs locally
    [HarmonyPatch(typeof(jeffBrain), "wanderMode")]
    public class JeffWanderPatch
    {
        static bool Prefix()
        {
            // Let Jeff wander locally
            return true;
        }
    }
    
    // HENRY: SYNCED - Block AI on client, host controls position
    [HarmonyPatch(typeof(henryBrain), "moveToPlayer")]
    public class HenryMovePatch
    {
        static bool Prefix(henryBrain __instance)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning) return true;
            var sync = MPManager.Instance.PlayerSync;
            if (sync != null && sync.IndividualHenryEnabled)
                return !sync.IsLocalGhost;
            if (!sync.ShouldControlMonsters) return false;
            
            // If we're a ghost, redirect Henry to the nearest alive player
            if (MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                var positions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                if (positions.Count > 0)
                {
                    // Find closest alive player
                    Vector3 closest = positions[0];
                    float closestDist = Vector3.Distance(__instance.transform.position, closest);
                    for (int i = 1; i < positions.Count; i++)
                    {
                        float d = Vector3.Distance(__instance.transform.position, positions[i]);
                        if (d < closestDist) { closestDist = d; closest = positions[i]; }
                    }
                    
                    var resetField = typeof(henryBrain).GetField("resetSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    bool resetSwitch = resetField != null ? (bool)resetField.GetValue(__instance) : false;
                    
                    if (resetSwitch)
                    {
                        // In reset mode — move to random position at high speed
                        __instance.agent.speed = __instance.henrySpeed * 15f;
                        if (Vector3.Distance(__instance.transform.position, __instance.agent.destination) < 0.5f && closestDist > 5f)
                            resetField?.SetValue(__instance, false);
                    }
                    else
                    {
                        __instance.agent.SetDestination(closest);
                    }
                }
                return false; // Skip original — we handled it
            }
            
            return true;
        }
    }
    
    // HENRY: Fix camping behavior - use closest player position for bounds check
    [HarmonyPatch(typeof(henryBrain), "outOfBoundCheck")]
    public class HenryBoundsCheckPatch
    {
        static bool Prefix(henryBrain __instance)
        {
            // Only controller runs this
            if (MPManager.Instance?.Steam != null && MPManager.Instance.Steam.IsRunning)
            {
                if (MPManager.Instance.PlayerSync?.IndividualHenryEnabled == true)
                {
                    var individualSync = MPManager.Instance.PlayerSync;
                    if (individualSync == null || individualSync.IsLocalGhost || __instance.player == null)
                        return false;

                    // Vanilla only checks Henry's assigned player. In individual
                    // mode, a different teammate can reach the vent/main-room
                    // transition while this Henry camps there. Let any living
                    // player entering the main room trigger this Henry's normal
                    // relocation so its owner syncs the reset to every client.
                    bool anyLivingPlayerInMainRoom = IsInMainRoom(__instance.player.transform.position);
                    if (!anyLivingPlayerInMainRoom)
                    {
                        foreach (var remotePosition in individualSync.GetRemotePlayerPositionsNonGhost())
                        {
                            if (!IsInMainRoom(remotePosition)) continue;
                            anyLivingPlayerInMainRoom = true;
                            break;
                        }
                    }

                    if (anyLivingPlayerInMainRoom)
                    {
                        var cooldownField = typeof(henryBrain).GetField("cooldownTimer",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        int cooldownTimer = cooldownField != null ? (int)cooldownField.GetValue(__instance) : 0;
                        if (cooldownTimer > 50)
                        {
                            cooldownField?.SetValue(__instance, 0);
                            __instance.setPosRandom();
                            Plugin.Log.LogDebug("[Henry] Individual Henry relocated after a living player reached the main room");
                        }
                        else
                        {
                            cooldownField?.SetValue(__instance, cooldownTimer + 1);
                        }
                    }
                    return false; // Use the multiplayer-aware reset check above.
                }
                if (!MPManager.Instance.PlayerSync.ShouldControlMonsters)
                    return false;
            }
            
            // In multiplayer, Henry should only reset if ALL players are in the main room
            // Original game resets when the single player enters main room
            // With multiplayer, if one player is still in the vents, Henry should keep chasing
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && MPManager.Instance.Steam.IsRunning)
            {
                // Check local player position
                Vector3 localPos = __instance.player.transform.position;
                bool localInMainRoom = localPos.x > -6.8f && localPos.x < 0.5f && 
                                       localPos.z > -4.3f && localPos.z < 3.1f;
                
                // Check if any remote player is NOT in the main room (and alive)
                var remotePositions = playerSync.GetRemotePlayerPositionsNonGhost();
                bool anyRemoteOutsideMainRoom = false;
                foreach (var pos in remotePositions)
                {
                    bool inMainRoom = pos.x > -6.8f && pos.x < 0.5f && 
                                      pos.z > -4.3f && pos.z < 3.1f;
                    if (!inMainRoom)
                    {
                        anyRemoteOutsideMainRoom = true;
                        break;
                    }
                }
                
                // Only reset Henry if ALL alive players are in the main room
                // If local player is in main room but a remote player is in the vents, don't reset
                if (localInMainRoom && !anyRemoteOutsideMainRoom)
                {
                    var cooldownField = typeof(henryBrain).GetField("cooldownTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    int cooldownTimer = cooldownField != null ? (int)cooldownField.GetValue(__instance) : 0;
                    
                    if (cooldownTimer > 50)
                    {
                        cooldownField?.SetValue(__instance, 0);
                        __instance.setPosRandom();
                        return false;
                    }
                    cooldownField?.SetValue(__instance, cooldownTimer + 1);
                }
                
                return false; // We handled it
            }
            
            return true; // Not in multiplayer, run original
        }

        private static bool IsInMainRoom(Vector3 position)
        {
            return position.x > -6.8f && position.x < 0.5f &&
                   position.z > -4.3f && position.z < 3.1f;
        }
    }
    
    // SMILE: Triggers synced, runs LOCALLY - each player has their own Smile chasing them
    [HarmonyPatch(typeof(SmileBrain), "moveToPlayer")]
    public class SmileMovePatch
    {
        static bool Prefix(SmileBrain __instance)
        {
            // Ghosts don't get chased
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return false;
            
            return true;
        }
    }

    // Keep Smile's trigger spawn inside a distance it can plausibly cover during its chase.
    // The original scene value can place it so far away that the chase expires before it arrives.
    [HarmonyPatch(typeof(SmileBrain), "onTrigger")]
    public class SmileSpawnDistancePatch
    {
        static void Prefix(SmileBrain __instance)
        {
            if (__instance == null) return;

            float chaseFrames = Mathf.Max(1, __instance.chaseTimeMax);
            float speedPerFrame = Mathf.Abs(__instance.smileSpeed);
            // Smile doubles speed while fewer than 60 chase frames remain.
            float reachableDistance = speedPerFrame * (chaseFrames + Mathf.Min(chaseFrames, 60f));
            int maxSpawnDistance = Mathf.Clamp(Mathf.FloorToInt(reachableDistance * 0.75f), 1, 6);
            int safeSpawnDistance = Mathf.Clamp(__instance.tpDistance, 1, maxSpawnDistance);

            if (__instance.tpDistance != safeSpawnDistance)
            {
                Plugin.Log?.LogWarning($"[Smile] Capping spawn distance from {__instance.tpDistance} to {safeSpawnDistance}; chase reach is about {reachableDistance:F1} units.");
                __instance.tpDistance = safeSpawnDistance;
            }
        }
    }

    // Ghost vision removes the need for the living player's dark-room ambience.
    // Reset volume after the game's room/battery logic has run each physics tick.
    [HarmonyPatch(typeof(MoveTypeController), "isInRoomConstant")]
    public class GhostAmbiencePatch
    {
        static void Postfix(MoveTypeController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsLocalGhost != true) return;
            if (__instance.ambiance != null)
                __instance.ambiance.volume = 0f;
        }
    }

    // The low-power scare sound can be queued just before a player becomes a ghost.
    // Cancel pending playback and block any later checks/playback while ghosted.
    [HarmonyPatch(typeof(OutOfPowerSoundControl), "checkPower")]
    public class GhostOutOfPowerCheckPatch
    {
        static bool Prefix(OutOfPowerSoundControl __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsLocalGhost != true) return true;

            __instance.CancelInvoke("playAudioOne");
            if (__instance.noPower != null)
            {
                __instance.noPower.Stop();
                __instance.noPower.volume = 0f;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(OutOfPowerSoundControl), "playAudioOne")]
    public class GhostOutOfPowerPlaybackPatch
    {
        static bool Prefix(OutOfPowerSoundControl __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsLocalGhost != true) return true;

            if (__instance.noPower != null)
            {
                __instance.noPower.Stop();
                __instance.noPower.volume = 0f;
            }
            return false;
        }
    }
    
    // SPARKY: Runs locally - each player has their own Sparky chasing THEM
    // Triggers are synced so both players' Sparkys start at the same time
    // Each player must cover THEIR OWN ears to survive THEIR Sparky
    [HarmonyPatch(typeof(sparkyBrain), "playerDistFuncStateControl")]
    public class SparkyClientPatch
    {
        static bool Prefix(sparkyBrain __instance)
        {
            // Ghosts can't die again
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // Let Sparky run completely locally - game handles ear covering for local player
            return true;
        }
    }
    
    // JEFF: Runs locally
    [HarmonyPatch(typeof(jeffBrain), "playerDistFuncStateControl")]
    public class JeffClientPatch
    {
        static bool Prefix(jeffBrain __instance)
        {
            // Ghosts can't die again
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // Let Jeff run locally - each player has their own Jeff
            return true;
        }
    }
    
    // HENRY: SYNCED - Block AI logic on client but keep death check
    [HarmonyPatch(typeof(henryBrain), "playerDistFuncStateControl")]
    public class HenryClientPatch
    {
        static bool Prefix(henryBrain __instance)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning) return true;
            var ps = MPManager.Instance.PlayerSync;
            if (ps == null) return true;

            if (ps.IndividualHenryEnabled)
                return !ps.IsLocalGhost; // Run the locally owned Henry; remote replicas have AI disabled.
            
            // Non-controller: block everything
            if (!ps.ShouldControlMonsters) return false;
            
            // Ghost host: run AI logic but target alive players, skip local kill
            if (ps.IsLocalGhost)
            {
                var positions = ps.GetRemotePlayerPositionsNonGhost();
                if (positions.Count == 0) return false; // No alive players
                
                // Find closest alive player
                Vector3 closest = positions[0];
                float closestDist = Vector3.Distance(__instance.transform.position, closest);
                for (int i = 1; i < positions.Count; i++)
                {
                    float d = Vector3.Distance(__instance.transform.position, positions[i]);
                    if (d < closestDist) { closestDist = d; closest = positions[i]; }
                }
                
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var resetField = typeof(henryBrain).GetField("resetSwitch", flags);
                bool resetSwitch = resetField != null ? (bool)resetField.GetValue(__instance) : false;
                
                // Update playerdist for the AI state machine
                var distField = typeof(henryBrain).GetField("playerdist", flags);
                distField?.SetValue(__instance, closestDist);
                
                // Kill check — send targeted kill to the closest alive player (not local ghost)
                if (closestDist < 0.5f && !resetSwitch)
                {
                    // Don't kill locally — CheckSyncedMonsterKills handles remote kills
                }
                else if (closestDist < 0.5f && resetSwitch)
                {
                    __instance.setRandomPos();
                }
                
                // Chase/reset logic
                if (closestDist < 2.5f)
                {
                    __instance.agent.speed = __instance.henrySpeed * 1.4f;
                    var chaseField = typeof(henryBrain).GetField("chaseSwitch", flags);
                    chaseField?.SetValue(__instance, true);
                }
                else
                {
                    __instance.agent.speed = __instance.henrySpeed;
                    var chaseField = typeof(henryBrain).GetField("chaseSwitch", flags);
                    bool chaseSwitch = chaseField != null ? (bool)chaseField.GetValue(__instance) : false;
                    if (chaseSwitch)
                    {
                        __instance.setRandomPos();
                        chaseField?.SetValue(__instance, false);
                    }
                }
                
                return false; // Skip original
            }
            
            return true; // Normal host — run original
        }
    }
    
    // HAROLD: SYNCED - Block AI on client, host handles kills via targeted packet
    [HarmonyPatch(typeof(mapEnBrain), "playerDistFunc")]
    public class HaroldClientPatch
    {
        static bool Prefix(mapEnBrain __instance)
        {
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning) return true;
            var ps = MPManager.Instance.PlayerSync;
            if (ps == null) return true;
            
            // Ghosts: skip local kill check but still do minimap for alive players
            if (ps.IsLocalGhost)
            {
                // Harold still wanders (wanderMode runs separately)
                // Just skip the kill check — CheckSyncedMonsterKills handles remote kills
                // Do minimap for alive players
                var positions = ps.GetRemotePlayerPositionsNonGhost();
                if (positions.Count > 0)
                {
                    float closestDist = float.MaxValue;
                    foreach (var pos in positions)
                    {
                        float d = Vector3.Distance(pos, __instance.transform.position);
                        if (d < closestDist) closestDist = d;
                    }
                    if (closestDist < __instance.minimapViewDist)
                        __instance.mmc.setMapIconPosEnemy();
                }
                return false;
            }
            
            // Non-controller: block AI, keep minimap/haptics
            if (!ps.ShouldControlMonsters)
            {
                if (__instance.player != null)
                {
                    float dist = Vector3.Distance(__instance.player.transform.position, __instance.transform.position);
                    if (dist < __instance.minimapViewDist)
                    {
                        __instance.mmc.setMapIconPosEnemy();
                        if (dist < __instance.minimapViewDist / 2f)
                        {
                            __instance.hapticTriggerFunc();
                        }
                    }
                }
                return false;
            }
            return true;
        }
    }
    
    // HAROLD: SYNCED - Block wander on client
    [HarmonyPatch(typeof(mapEnBrain), "wanderMode")]
    public class HaroldWanderPatch
    {
        static bool Prefix(mapEnBrain __instance)
        {
            // Only controller runs Harold AI - client receives position sync
            if (MPManager.Instance?.Steam != null && MPManager.Instance.Steam.IsRunning)
            {
                if (!MPManager.Instance.PlayerSync.ShouldControlMonsters)
                    return false; // Block on non-controller
                
                // Custom wander logic that accounts for multiplayer
                __instance.agent.speed = __instance.baseSpeed;
                
                // Get battery charge from closest ALIVE player
                float batteryCharge = BackpackControl.batteryCharge; // Default to local
                bool hasAlivePlayer = !MPManager.Instance.PlayerSync.IsLocalGhost;
                
                // If local player is ghost, check remote players
                if (MPManager.Instance.PlayerSync.IsLocalGhost)
                {
                    batteryCharge = MPManager.Instance.PlayerSync.GetRemoteBatteryCharge();
                    // Check if any remote player is alive (non-ghost)
                    var remotePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                    hasAlivePlayer = remotePositions.Count > 0;
                }
                
                // If no alive players, keep wandering (don't lock)
                if (!hasAlivePlayer)
                {
                    var playerLockField = typeof(mapEnBrain).GetField("playerLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    playerLockField?.SetValue(__instance, false);
                    
                    // Keep moving to random positions
                    if (Vector3.Distance(__instance.transform.position, __instance.agent.destination) < 0.1f)
                    {
                        __instance.setRandomPos();
                    }
                    
                    return false; // Skip original method
                }
                
                // Access playerLock field via reflection
                var playerLockFieldRef = typeof(mapEnBrain).GetField("playerLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool playerLock = playerLockFieldRef != null ? (bool)playerLockFieldRef.GetValue(__instance) : false;
                
                if (batteryCharge <= 0.2f)
                {
                    playerLockFieldRef?.SetValue(__instance, true);
                }
                else if (playerLock)
                {
                    playerLockFieldRef?.SetValue(__instance, false);
                    __instance.setRandomPos();
                }
                
                if (Vector3.Distance(__instance.transform.position, __instance.agent.destination) < 0.1f)
                {
                    __instance.setRandomPos();
                }
                
                return false; // Skip original method
            }
            return true;
        }
    }
    
    // SMILE: Runs locally
    [HarmonyPatch(typeof(SmileBrain), "playerDistFuncStateControl")]
    public class SmileClientPatch
    {
        static bool Prefix(SmileBrain __instance)
        {
            // Ghosts can't die again
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // Let Smile run locally - each player has their own Smile
            return true;
        }
    }
    
    [HarmonyPatch(typeof(EnemyDifMaster), "multiAttackTrigger")]
    public class EnemyDifMasterMultiAttackPatch
    {
        static bool Prefix()
        {
            // Ghosts don't trigger monster attacks
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return false;
            
            return true;
        }
    }
    
    [HarmonyPatch(typeof(EnemyDifMaster), "attackTrigger")]
    public class EnemyDifMasterAttackPatch
    {
        static bool Prefix()
        {
            // Ghosts don't trigger monster attacks
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return false;
            
            return true;
        }
    }
    
    // Sync Sparky trigger from controller to non-controller
    [HarmonyPatch(typeof(sparkyBrain), "triggerAttack")]
    public class SparkyTriggerSyncPatch
    {
        static void Postfix(sparkyBrain __instance)
        {
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                MPManager.Instance.PlayerSync != null &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                // Controller triggered Sparky - sync to other players
                // The state sync will pick up currentState == 2 and apply it
                // No extra packet needed - the 10Hz monster sync handles it
            }
        }
    }
    
    // Sync Jeff trigger from controller to non-controller
    [HarmonyPatch(typeof(jeffBrain), "triggerAttack")]
    public class JeffTriggerSyncPatch
    {
        static void Postfix(jeffBrain __instance)
        {
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsRunning &&
                MPManager.Instance.PlayerSync != null &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                // Controller triggered Jeff - sync to other players
                // The state sync will pick up currentState == 2 and apply it
                // No extra packet needed - the 10Hz monster sync handles it
            }
        }
    }
    
    // SMILE: Fully independent per player (like Sparky) - NO sync needed
    // Each player's EnemyDifMaster triggers Smile locally via attackTrigger()
    // Removed SmileTriggerPatch - was causing infinite trigger spam
    
    // Prevent client from running random puzzle initialization - host will sync the puzzle state
    // On client, let PuzzleMaster.Start() run normally so all puzzles are properly
    // initialized (enableRest/thisFan sets up indicators, fans, presets correctly).
    // The host's puzzle init will override which puzzles are active and their preset IDs.
    // On ghost host, skip Start() so we can restore saved state instead.
}
