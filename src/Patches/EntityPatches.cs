using HarmonyLib;
using UnityEngine;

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

    // The host decides which paintings are haunted
    [HarmonyPatch(typeof(paintingControl), "setEntityPainting")]
    public class PaintingEntitySpawnPatch
    {
        static bool Prefix()
        {
            if (MPManager.Instance?.PlayerSync != null &&
                MPManager.Instance.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false;
            }
            return true;
        }

        static void Postfix(paintingControl __instance)
        {
            if (MPManager.Instance?.PlayerSync != null &&
                MPManager.Instance.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                MPManager.Instance.PlayerSync?.SendPaintingEntityState(__instance);
            }
        }
    }

    // Everyone alive has their own painting timer. It depends on whether they
    // are in the main room, so a painting can get one player and not another.
    [HarmonyPatch(typeof(paintingControl), "timerControl")]
    public class PaintingTimerPatch
    {
        static bool Prefix(paintingControl __instance)
        {
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }

            return true;
        }
    }

    // The host decides when a painting is haunted
    [HarmonyPatch(typeof(paintingControl), "paintingTriggerTimer")]
    public class PaintingTriggerPatch
    {
        static bool Prefix()
        {
            if (MPManager.Instance?.PlayerSync != null &&
                MPManager.Instance.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false;
            }
            return true;
        }
    }

    // The host decides where the clown sits
    [HarmonyPatch(typeof(clownRandom), "randomizerV2")]
    public class ClownRandomizerPatch
    {
        static bool Prefix()
        {
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                !MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                return false;
            }
            return true;
        }

        static void Postfix(clownRandom __instance)
        {
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                MPManager.Instance.PlayerSync?.SendClownState(__instance);
            }
        }
    }

    // The clown only attacks while nobody looks at him. The host decides for everyone.
    [HarmonyPatch(typeof(clownRandom), "checkVisableClown")]
    public class ClownVisibilityPatch
    {
        static bool Prefix(clownRandom __instance)
        {
            var manager = MPManager.Instance;
            if (manager?.Network == null || !manager.Network.IsRunning) return true;
            if (!manager.PlayerSync.ShouldControlMonsters) return false;
            if (!manager.PlayerSync.AnotherPlayerSeesClown()) return true;

            __instance.clownTimer = 0;
            return false;
        }
    }

    // Everyone in the room has their own time until the clown gets them. He sits down again once the room is empty.
    [HarmonyPatch(typeof(clownRandom), "FixedUpdate")]
    public class ClownUpdatePatch
    {
        private static readonly GameFieldRef Attacking = typeof(clownRandom).GameField("clownAttackingSwitch");
        private static readonly GameFieldRef KillTimer = typeof(clownRandom).GameField("clownKillTimer");

        static bool Prefix(clownRandom __instance)
        {
            var manager = MPManager.Instance;
            if (manager?.Network == null || !manager.Network.IsRunning) return true;

            var sync = manager.PlayerSync;
            bool threatened = !sync.IsLocalGhost && InRoom(__instance.player.transform.position);
            if (sync.ShouldControlMonsters)
            {
                if (threatened) return true;

                __instance.changeOnComplete();
                if (!IsAttacking(__instance)) return false;
                KillTimer.SetValue(__instance, 0);
                if (!sync.GetRemotePlayerPositionsNonGhost().Exists(InRoom)) __instance.randomizerV2();
                return false;
            }

            if (!IsAttacking(__instance)) return false;
            if (!threatened)
            {
                EndAttack(__instance);
                return false;
            }

            int timer = (int)KillTimer.GetValue(__instance) + 1;
            if (timer >= __instance.clownTimeToKill)
            {
                __instance.JSC.onDeathClown();
                timer = 0;
            }
            KillTimer.SetValue(__instance, timer);
            return false;
        }

        internal static void EndAttack(clownRandom clown)
        {
            Attacking.SetValue(clown, false);
            KillTimer.SetValue(clown, 0);
        }

        private static bool IsAttacking(clownRandom clown) => (bool)Attacking.GetValue(clown);

        // The same limits as in the game.
        private static bool InRoom(Vector3 position) =>
            position.x > -6.4f && position.x < 0.1f && position.z > -3.9f && position.z < 2.7f;
    }

    // Tell the others when the clown attacks
    [HarmonyPatch(typeof(clownRandom), "clownStartAttack")]
    public class ClownAttackPatch
    {
        static void Postfix(clownRandom __instance)
        {
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsRunning &&
                MPManager.Instance.PlayerSync.ShouldControlMonsters)
            {
                MPManager.Instance.PlayerSync?.SendClownAttack();
            }
        }
    }

    // Flashes from every player count against Jeff
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(jeffBrain), "onFlash")]
#endif
    public class JeffFlashPatch
    {
        internal static void Postfix()
        {
            // This flash came from another player
            if (MPManager.Instance?.PlayerSync?.IsReceivingJeffFlash == true)
                return;

            // Ghosts can't help
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return;

            MPManager.Instance?.PlayerSync?.SendJeffFlash();
        }
    }

    // Everyone has their own Smile
    [HarmonyPatch(typeof(SmileBrain), "moveToPlayer")]
    public class SmileMovePatch
    {
        static bool Prefix(SmileBrain __instance)
        {
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return false;

            return true;
        }
    }

    // Ghosts can see in the dark, so they do not need the dark-room ambience.
    // Reset the volume after the game's room and battery logic has run.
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

    // Everyone has their own Sparky and has to cover their own ears. He starts for
    // all players at once.
    [HarmonyPatch(typeof(sparkyBrain), "playerDistFuncStateControl")]
    public class SparkyClientPatch
    {
        static bool Prefix(sparkyBrain __instance)
        {
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }

            return true;
        }
    }

    // Everyone has their own Jeff
    [HarmonyPatch(typeof(jeffBrain), "playerDistFuncStateControl")]
    public class JeffClientPatch
    {
        static bool Prefix(jeffBrain __instance)
        {
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }

            return true;
        }
    }

    // Harold follows the host, who also decides whom he gets
    [HarmonyPatch(typeof(mapEnBrain), "playerDistFunc")]
    public class HaroldClientPatch
    {
        static bool Prefix(mapEnBrain __instance)
        {
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning) return true;
            var ps = MPManager.Instance.PlayerSync;
            if (ps == null) return true;

            // A ghost still sees him on the minimap
            if (ps.IsLocalGhost)
            {
                // wanderMode keeps him moving, and CheckSyncedMonsterKills handles the kill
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

    // Only the host lets Harold wander
    [HarmonyPatch(typeof(mapEnBrain), "wanderMode")]
    public class HaroldWanderPatch
    {
        static bool Prefix(mapEnBrain __instance)
        {
            if (MPManager.Instance?.Network != null && MPManager.Instance.Network.IsRunning)
            {
                if (!MPManager.Instance.PlayerSync.ShouldControlMonsters)
                    return false;

                // Like the original, but for several players
                __instance.agent.speed = __instance.baseSpeed;

                // The battery of the closest living player
                float batteryCharge = BackpackControl.batteryCharge;
                bool hasAlivePlayer = !MPManager.Instance.PlayerSync.IsLocalGhost;

                if (MPManager.Instance.PlayerSync.IsLocalGhost)
                {
                    batteryCharge = MPManager.Instance.PlayerSync.GetRemoteBatteryCharge();
                    var remotePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                    hasAlivePlayer = remotePositions.Count > 0;
                }

                // With nobody alive he just wanders
                if (!hasAlivePlayer)
                {
                    var playerLockField = typeof(mapEnBrain).GameField("playerLock");
                    playerLockField?.SetValue(__instance, false);

                    if (Vector3.Distance(__instance.transform.position, __instance.agent.destination) < 0.1f)
                    {
                        __instance.setRandomPos();
                    }

                    return false;
                }

                var playerLockFieldRef = typeof(mapEnBrain).GameField("playerLock");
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

                return false;
            }
            return true;
        }
    }

    // Everyone has their own Smile
    [HarmonyPatch(typeof(SmileBrain), "playerDistFuncStateControl")]
    public class SmileClientPatch
    {
        static bool Prefix(SmileBrain __instance)
        {
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(EnemyDifMaster), "multiAttackTrigger")]
    public class EnemyDifMasterMultiAttackPatch
    {
        static bool Prefix()
        {
            // Ghosts set off no attacks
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
            // Ghosts set off no attacks
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
                return false;

            return true;
        }
    }

    // Attack triggers need no patches. MonsterSync carries the host's Sparky and Jeff states, which starts them on
    // every device, and each player's own EnemyDifMaster starts their Smile.
}
