#if QUEST
using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Crawlspace2MP
{
    // Replacements for the PC patches that cannot work on the IL2CPP build, for one of two reasons:
    //   1. The compiler inlined the method into its callers, so a hook installs but never runs:
    //      PuzzleBlock.setThisID, PuzzleController.setPuzzlePresetID, jeffBrain.onFlash,
    //      paintingControl.setAllPaintings (and the triggerAttack pair, whose patches do nothing).
    //   2. The compiled method is 8 to 12 bytes. A hook writes 12 to 16 bytes and would overwrite the
    //      beginning of the next function: PuzzleController.Start, VentAnimControl.OnTriggerStay,
    //      jumpscareController.Start.
    // paintingControl.setAllPaintings needs no replacement: the client's random paintings are replaced by
    // the host's once-a-second painting sync.

    internal static class QuestSession
    {
        public static bool Running => MPManager.Instance?.Network != null && MPManager.Instance.Network.IsRunning && MPManager.Instance.PlayerSync != null;
    }

    /// <summary>Per-scene bookkeeping, cleared when a scene loads and before its objects start.</summary>
    internal static class QuestSceneState
    {
        public static readonly HashSet<IntPtr> CompletedByFan = new HashSet<IntPtr>();
        public static readonly HashSet<IntPtr> Started = new HashSet<IntPtr>();

        static QuestSceneState() => SceneEvents.Loaded += (scene, mode) =>
        {
            CompletedByFan.Clear();
            Started.Clear();
            PuzzleBlockWatcher.Clear();
        };

        /// <summary>True the first time it is asked about an object in this scene.</summary>
        public static bool FirstTime(IntPtr pointer) => Started.Add(pointer);
    }

    // setPuzzlePresetID is inlined here. A client must keep its preset until the host sends the real one.
    [HarmonyPatch(typeof(PuzzleController), "thisFan")]
    internal static class QuestThisFanPatch
    {
        private static void Prefix(PuzzleController __instance, out int __state) => __state = __instance.puzzlePresetID;

        private static void Postfix(PuzzleController __instance, int input, int __state)
        {
            if (input != 1 && input != 3) QuestSceneState.CompletedByFan.Add(__instance.Pointer);
            if (input == 1 && QuestSession.Running && !MPManager.Instance.Network.IsHost) __instance.puzzlePresetID = __state;
        }
    }

    // PuzzleController.Start clears puzzleHasCompleted and jumps straight to resetBoard, so an object's first
    // resetBoard call is the end of its Start.
    [HarmonyPatch(typeof(PuzzleController), "resetBoard")]
    internal static class QuestPuzzleStartPatch
    {
        private static void Postfix(PuzzleController __instance)
        {
            if (!QuestSceneState.FirstTime(__instance.Pointer)) return;
            bool wasCompleted = false;
            if (QuestSession.Running)
            {
                bool isHost = MPManager.Instance.Network.IsHost;
                bool keepsState = !isHost || MPManager.Instance.PlayerSync.IsLocalGhost;
                wasCompleted = keepsState && QuestSceneState.CompletedByFan.Contains(__instance.Pointer);
            }
            PuzzleControllerStartPatch.Postfix(__instance, wasCompleted);
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "FixedUpdate")]
    internal static class QuestJumpscareStartPatch
    {
        private static void Prefix(jumpscareController __instance)
        {
            if (QuestSceneState.FirstTime(__instance.Pointer)) GhostJumpscareStartPatch.Postfix(__instance);
        }
    }

    // OnTriggerStay only sets timer1 to 10, and FixedUpdate counts it down. Seeing exactly 10 here means
    // something local touched the vent door since the last tick; doors opened by the network use 9.
    [HarmonyPatch(typeof(VentAnimControl), "FixedUpdate")]
    internal static class QuestVentDoorPatch
    {
        private static void Prefix(VentAnimControl __instance)
        {
            if (QuestSession.Running && __instance.timer1 == 10) VentDoorSyncPatch.Postfix(__instance, null);
        }
    }

    // onFlash is inlined into the flashlight raycast and only adds one to totalFlashes.
    [HarmonyPatch(typeof(flashlightRaycast), "shootRaycast")]
    internal static class QuestJeffFlashPatch
    {
        private static void Prefix(flashlightRaycast __instance, out int __state)
        {
            var jeff = __instance.jeffbrain;
            __state = jeff != null ? jeff.totalFlashes : -1;
        }

        private static void Postfix(flashlightRaycast __instance, int __state)
        {
            if (__state < 0 || !QuestSession.Running) return;
            var jeff = __instance.jeffbrain;
            if (jeff != null && jeff.totalFlashes > __state) JeffFlashPatch.Postfix();
        }
    }

    /// <summary>
    /// setThisID is inlined everywhere, so block changes cannot be observed as they happen. Compare the
    /// blocks of powered puzzles with the last known values after each step that can change them.
    /// </summary>
    internal static class PuzzleBlockWatcher
    {
        private static readonly Dictionary<IntPtr, int[]> Known = new Dictionary<IntPtr, int[]>();

        public static void Clear() => Known.Clear();

        public static void RemoteChange(PuzzleController puzzle, int block, int value)
        {
            if (Known.TryGetValue(puzzle.Pointer, out var values) && block < values.Length) values[block] = value;
        }

        public static void SendChanges(PuzzleController puzzle)
        {
            if (!QuestSession.Running) return;
            var sync = MPManager.Instance.PlayerSync;
            int id = puzzle.thisPuzzleID;
            bool local = !sync.IsLocalGhost && id == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;
            if (!local)
            {
                var remote = sync.GetRemoteBatteryAtLocation(id);
                if (remote == null || remote.Charge <= 0f)
                {
                    Known.Remove(puzzle.Pointer);
                    return;
                }
            }

            var blocks = puzzle.cubeList;
            if (blocks == null) return;
            bool first = !Known.TryGetValue(puzzle.Pointer, out var values) || values.Length != blocks.Length;
            if (first) Known[puzzle.Pointer] = values = new int[blocks.Length];
            for (int i = 0; i < values.Length; i++)
            {
                var block = blocks[i];
                if (block == null) continue;
                int current = block.blockIDValue;
                if (values[i] == current) continue;
                values[i] = current;
                if (!first) sync.SendPuzzleBlock(id, i, current);
            }
        }
    }

    [HarmonyPatch(typeof(PuzzleController), "FixedUpdate")]
    internal static class QuestPuzzleTickPatch
    {
        private static void Postfix(PuzzleController __instance) => PuzzleBlockWatcher.SendChanges(__instance);
    }

    [HarmonyPatch(typeof(PuzzleController), "inputCubeID")]
    internal static class QuestPuzzleTouchPatch
    {
        private static void Postfix(PuzzleController __instance) => PuzzleBlockWatcher.SendChanges(__instance);
    }
}
#endif
