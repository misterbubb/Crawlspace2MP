using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Crawlspace2MP
{
    // In the game, Henry hunts one player: he speeds up when he is close, vanishes when the player gets away, and
    // leaves when the player is in the main room. With several players he does the same for all of them. He goes after
    // whoever is closest in the vents, and only vanishes once nobody is near him anymore.
    internal static class HenryHunt
    {
        private const float ChaseRange = 2.5f, CatchRange = 0.5f;   // As in the game
        private const float EscapeRange = 3f;                       // A bit more, because other players' positions arrive late
        private const float DoorRange = 1.5f, WatchedRange = 4f;
        private const int TicksUntilHeLeaves = 50;                  // A second in the main room

        private static readonly GameFieldRef Vanished = typeof(henryBrain).GameField("resetSwitch");
        private static readonly GameFieldRef Chasing = typeof(henryBrain).GameField("chaseSwitch");
        private static readonly GameFieldRef Distance = typeof(henryBrain).GameField("playerdist");
        private static readonly GameFieldRef RoomTicks = typeof(henryBrain).GameField("cooldownTimer");

        /// <summary>Catches, speeds up and vanishes. Replaces playerDistFuncStateControl.</summary>
        public static void Watch(henryBrain henry, PlayerSync sync)
        {
            var living = sync.GetRemotePlayerPositionsNonGhost();
            float mine = float.MaxValue;
            if (!sync.IsLocalGhost)
            {
                Vector3 me = henry.player.transform.position;
                mine = Vector3.Distance(me, henry.transform.position);
                living.Add(me);
            }
            if (living.Count == 0) return;

            // The game uses this to keep him away until he is far enough to show up again.
            Distance.SetValue(henry, Nearest(henry, living, out _));

            // Other players are caught in CheckSyncedMonsterKills.
            if (mine < CatchRange)
            {
                if ((bool)Vanished.GetValue(henry)) henry.setPosRandom();
                else henry.jsc.onDeathHenry();
            }

            float nearest = Nearest(henry, Prey(living), out _);
            float chased = sync.IndividualHenryEnabled ? mine : nearest;
            henry.agent.speed = henry.henrySpeed * (chased < ChaseRange ? 1.4f : 1f);
            if (chased < ChaseRange)
            {
                Chasing.SetValue(henry, true);
                return;
            }
            if (!(bool)Chasing.GetValue(henry) || nearest < EscapeRange) return;
            Chasing.SetValue(henry, false);
            Vanish(henry, $"everyone got away, the closest is {nearest:F1} m from him");
        }

        /// <summary>Decides where he goes. Replaces moveToPlayer.</summary>
        public static void Move(henryBrain henry, PlayerSync sync)
        {
            if ((bool)Vanished.GetValue(henry))
            {
                henry.moverandomposV2();
                return;
            }

            var living = sync.GetRemotePlayerPositionsNonGhost();
            var hunted = living;
            bool leaves;
            if (sync.IndividualHenryEnabled)
            {
                // This Henry only wants his own player. He also makes way when he waits right outside of the main room
                // while a teammate is in it, but not in front of somebody who is close to him.
                Vector3 me = henry.player.transform.position;
                bool teammateInRoom = living.Exists(position => MainRoom.Contains(position));
                living.Add(me);
                leaves = MainRoom.Contains(me) || (teammateInRoom && MainRoom.Contains(henry.transform.position, DoorRange) &&
                    Nearest(henry, Prey(living), out _) > WatchedRange);
                hunted = new List<Vector3> { me };
            }
            else
            {
                if (!sync.IsLocalGhost) living.Add(henry.player.transform.position);
                leaves = living.Count > 0 && living.TrueForAll(position => MainRoom.Contains(position));
            }
            if (hunted.Count == 0) return;

            if (leaves)
            {
                int ticks = (int)RoomTicks.GetValue(henry) + 1;
                if (ticks > TicksUntilHeLeaves)
                {
                    RoomTicks.SetValue(henry, 0);
                    Vanish(henry, "the main room is safe");
                    return;
                }
                RoomTicks.SetValue(henry, ticks);
            }
            Nearest(henry, Prey(hunted), out var target);
            henry.agent.SetDestination(target);
        }

        private static void Vanish(henryBrain henry, string reason)
        {
            henry.setPosRandom();
            Plugin.LogDebug($"[Henry] Vanished at {henry.transform.position}: {reason}");
        }

        /// <summary>The players in the vents, or everyone when they are all in the main room.</summary>
        private static List<Vector3> Prey(List<Vector3> living)
        {
            var outside = living.FindAll(position => !MainRoom.Contains(position));
            return outside.Count > 0 ? outside : living;
        }

        private static float Nearest(henryBrain henry, List<Vector3> positions, out Vector3 nearest)
        {
            nearest = henry.transform.position;
            float best = float.MaxValue;
            foreach (var position in positions)
            {
                float distance = Vector3.Distance(position, henry.transform.position);
                if (distance >= best) continue;
                best = distance;
                nearest = position;
            }
            return best;
        }

        /// <summary>False when the game's own code should run, which is only the case in single player.</summary>
        internal static bool TakesOver(out PlayerSync mover)
        {
            mover = null;
            var manager = MPManager.Instance;
            if (manager?.Network == null || !manager.Network.IsRunning || manager.PlayerSync == null) return false;
            var sync = manager.PlayerSync;
            // Either everyone moves their own Henry, or the host moves him for everyone, also as a ghost.
            if (sync.IndividualHenryEnabled ? !sync.IsLocalGhost : sync.ShouldControlMonsters) mover = sync;
            return true;
        }
    }

    [HarmonyPatch(typeof(henryBrain), "moveToPlayer")]
    public class HenryMovePatch
    {
        static bool Prefix(henryBrain __instance)
        {
            if (!HenryHunt.TakesOver(out var mover)) return true;
            if (mover != null) HenryHunt.Move(__instance, mover);
            return false;
        }
    }

    [HarmonyPatch(typeof(henryBrain), "playerDistFuncStateControl")]
    public class HenryWatchPatch
    {
        static bool Prefix(henryBrain __instance)
        {
            if (!HenryHunt.TakesOver(out var mover)) return true;
            if (mover != null) HenryHunt.Watch(__instance, mover);
            return false;
        }
    }
}
