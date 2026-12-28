using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    // What the automatic test can see and do on one device. See TestRunner for the test itself.
    public partial class PlayerSync
    {
        private Vector3? _testPin;
        private bool _testCharging;
        private bool _testWatchesClown;
        private float _testLeaveAt = float.MaxValue;
        private string _testPicture, _testScene;
        private int _testPictureChanges, _testFrames;
        private float _testFramesSince;
        internal static int TestErrors;
        internal static string TestFirstError = "";
        internal event Action<int, byte, int, string> TestMessage;

        internal static void TestCountError(string message)
        {
            if (TestErrors++ == 0) TestFirstError = Clean(message);
        }

        private static string Clean(string text)
        {
            text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace(';', ',').Replace('=', ':');
            return text.Length > 220 ? text.Substring(0, 220) : text;
        }

        internal void SendTestMessage(byte kind, int id, string text)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.AutoTest);
            _writer.Put(kind);
            _writer.Put(id);
            _writer.Put(text);
            SendToAllPeers(true);
        }

        private void HandleTestMessage(int peerId, PacketReader reader)
        {
            if (!TestMode.Auto) return;
            byte kind = reader.GetByte();
            int id = reader.GetInt();
            TestMessage?.Invoke(peerId, kind, id, reader.GetString());
        }

        /// <summary>Runs every frame during a test.</summary>
        internal void TestTick()
        {
            if (Time.realtimeSinceStartup > _testLeaveAt)
            {
                _testLeaveAt = float.MaxValue;
                MPManager.Instance.DisconnectFromLobby();
                return;
            }
            _testFrames++;
            string scene = SceneManager.GetActiveScene().name;
            if (scene != _testScene)
            {
                _testScene = scene;
                _testPin = null;
                _testCharging = false;
                _testWatchesClown = false;
            }
            if (_henry != null && _henry.sparkyJS != null && _henry.sparkyJS.sharedMaterial != null)
            {
                string picture = _henry.sparkyJS.sharedMaterial.name;
                if (picture != _testPicture) { _testPicture = picture; _testPictureChanges++; }
            }
            if (_testPin.HasValue && Camera.main != null && Vector3.Distance(Camera.main.transform.position, _testPin.Value) > 0.15f)
                TestMoveCameraTo(_testPin.Value);
            if (_testCharging && !_localIsGhost)
            {
                BackpackControl.batteryIsInBackpack = false;
                BackpackControl.batteryLocationID = 100;
                BackpackControl.batteryCharge = 50f;
            }
        }

        private void TestMoveCameraTo(Vector3 target)
        {
            var player = GorillaPlayer.Instance ?? Object.FindObjectOfType<GorillaPlayer>();
            if (player == null || Camera.main == null) return;
            TeleportLocalPlayer(player.transform.position + (target - Camera.main.transform.position));
        }

        private PuzzleController[] TestPuzzles()
        {
            var master = Object.FindObjectOfType<PuzzleMaster>();
            return master == null ? new PuzzleController[0] : new[] { master.pCon1, master.pCon2, master.pCon3, master.pCon4,
                master.pCon5, master.pCon6, master.pCon7, master.pCon8, master.pCon9 };
        }

        private static T Read<T>(object target, string field, T fallback)
        {
            if (target == null) return fallback;
            var found = target.GetType().GameField(field);
            return found == null ? fallback : (T)found.GetValue(target);
        }

        /// <summary>Does one step and answers with a word or two. "state" answers with everything the test compares.</summary>
        internal string TestDo(string command)
        {
            var parts = command.Split(' ');
            switch (parts[0])
            {
                case "state":
                    return TestState();
                case "ready":
                    return SetLocalDoorReady(true) ? "ok" : "refused";
                case "immortal":
                    TestMode.Immortal = parts[1] == "1";
                    return "ok";
                case "vent":
                {
                    // Crawling, with the head at the given place, and kept there.
                    var target = new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3]));
                    var movement = Object.FindObjectOfType<MoveTypeController>();
                    if (movement != null) movement.debugSwitch = false;
                    _testPin = target;
                    TestMoveCameraTo(target);
                    return "ok";
                }
                case "room":
                {
                    // Standing in the main room, moved sideways by the given distance.
                    _testPin = null;
                    var movement = Object.FindObjectOfType<MoveTypeController>();
                    if (movement == null) return "no movement controller";
                    movement.debugSwitch = true;
                    var middle = new Vector3((movement.standminX + movement.standmaxX) / 2f, 0f, (movement.standminZ + movement.standmaxZ) / 2f);
                    middle.x += Number(parts[1]);
                    var camera = Camera.main;
                    middle.y = camera != null ? Mathf.Clamp(camera.transform.position.y, 0.6f, 2f) : 1.5f;
                    _testPin = middle;
                    TestMoveCameraTo(middle);
                    return "ok";
                }
                case "free":
                    _testPin = null;
                    return "ok";
                case "win":
                {
                    foreach (var puzzle in TestPuzzles())
                    {
                        if (puzzle == null || Read(puzzle, "puzzleHasCompleted", true)) continue;
                        puzzle.onWin();
                        return $"ok puzzle {puzzle.thisPuzzleID}";
                    }
                    return "none left";
                }
                case "charge":
                    _testCharging = parts[1] == "1";
                    return "ok";
                case "haunt":
                {
                    var paintings = Object.FindObjectOfType<paintingControl>();
                    if (paintings == null) return "no paintings";
                    paintings.setEntityPainting();
                    return "ok";
                }
                case "flashpainting":
                    return TestFlashPainting();
                case "jeff":
                    FindMonsters();
                    if (_jeff == null) return "no Jeff";
                    typeof(jeffBrain).GameField("currentState").SetValue(_jeff, 2);
                    return "ok";
                case "flashjeff":
                {
                    FindMonsters();
                    if (_jeff == null) return "no Jeff";
                    foreach (var collider in _jeff.GetComponentsInChildren<Collider>(false))
                        if (collider.gameObject.name == "jeffHitbox")
                            return TestFlash(collider, () => Read(_jeff, "totalFlashes", 0)) ? "ok" : "the flashlight missed Jeff";
                    return "Jeff is not showing";
                }
                case "forgive":
                    TestMode.CaughtBy.Clear();
                    return "ok";
                case "ears":
                {
                    // The game sets this from where the hands are, which means nothing while nobody wears the headset.
                    var ears = Object.FindObjectOfType<earMaster>();
                    if (ears != null) ears.enabled = false;
                    earMaster.isCoveringEars = parts[1] == "1";
                    return "ok";
                }
                case "sparky":
                    FindMonsters();
                    if (_sparky == null) return "no Sparky";
                    typeof(sparkyBrain).GameField("currentState").SetValue(_sparky, 2);
                    return "ok";
                case "smile":
                    FindMonsters();
                    if (_smile == null) return "no Smile";
                    _smile.onTrigger();
                    return "ok";
                case "clown":
                    FindMonsters();
                    if (_clown == null) return "no clown";
                    if (parts.Length == 1)
                    {
                        _clown.clownStartAttack();
                        return "ok";
                    }
                    // His next chance to attack, which he takes unless somebody is looking.
                    int odds = _clown.clownHideOdds;
                    _clown.clownHideOdds = -1;
                    _clown.clownTimer = _clown.clownHideRate;
                    _clown.checkVisableClown();
                    _clown.clownHideOdds = odds;
                    return "ok";
                case "watchclown":
                    _testWatchesClown = parts[1] == "1";
                    return "ok";
                case "harold":
                    FindMonsters();
                    if (_harold == null || _harold.agent == null) return "no Harold";
                    return _harold.agent.Warp(new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3]))) ? "ok" : "he cannot stand there";
                case "die":
                {
                    var controller = Object.FindObjectOfType<jumpscareController>();
                    if (controller == null) return "no jumpscare controller";
                    _testPin = null;
                    _testCharging = false;
                    TestMode.Immortal = false;
                    switch (parts[1])
                    {
                        case "clown": controller.onDeathClown(); break;
                        case "harold": controller.onDeathHarold(); break;
                        case "sparky": controller.onDeathSparky(); break;
                        case "henry": controller.onDeathHenry(); break;
                        case "smile": controller.onDeathSmiley(); break;
                        default: controller.onDeathJeff(); break;
                    }
                    return "ok";
                }
                case "exit":
                {
                    var door = Object.FindObjectOfType<sceneLeave>();
                    // The door's trigger is switched off until everybody has charged, as in a normal game.
                    if (door == null) return "the exit is closed";
                    typeof(sceneLeave).GetMethod("OnTriggerEnter", System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Invoke(door, new object[] { null });
                    return "ok";
                }
                case "end":
                {
                    // Skips to the end of the ending.
                    var ending = Object.FindObjectOfType<EndControl>();
                    if (ending == null) return "no ending here";
                    ending.imageID = 7;
                    return "ok";
                }
                case "forget":
                    TestErrors = 0;
                    TestFirstError = "";
                    return "ok";
                case "leave":
                    // Not at once, so that the answer still gets out.
                    _testLeaveAt = Time.realtimeSinceStartup + 0.5f;
                    return "ok";
                case "voice":
                    MPManager.Instance.VoiceChat.Enabled = parts[1] == "1";
                    return "ok";
                default:
                    return $"unknown command {parts[0]}";
            }
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
        internal static string Text(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F2}", v.x, v.y, v.z);

        /// <summary>Shines the game's own flashlight check at a hitbox from close by, on each side until one side hits.</summary>
        private static bool TestFlash(Collider target, Func<int> counter)
        {
            var light = Object.FindObjectOfType<flashlightRaycast>();
            if (light == null || light.cam == null) return false;
            var realCamera = light.cam;
            var probe = new GameObject("MPTestLight");
            try
            {
                light.cam = probe;
                int before = counter();
                Vector3 middle = target.bounds.center;
                float distance = target.bounds.extents.magnitude + 0.15f;
                for (int side = 0; side < 12; side++)
                {
                    probe.transform.position = middle + Quaternion.Euler(0f, side * 30f, 0f) * Vector3.forward * distance;
                    probe.transform.LookAt(middle);
                    light.shootRaycast();
                    if (counter() != before) return true;
                }
                return false;
            }
            finally
            {
                light.cam = realCamera;
                Object.Destroy(probe);
            }
        }

        private static readonly string[] TestPaintings = { "tall1", "tall2", "tall3", "square1", "square2", "square3" };

        private string TestFlashPainting()
        {
            var paintings = Object.FindObjectOfType<paintingControl>();
            string haunted = TestHaunted(paintings);
            int which = haunted.IndexOf('1');
            if (which < 0) return "nothing is haunted here";
            foreach (var collider in Object.FindObjectsOfType<Collider>())
            {
                if (collider.gameObject.name != TestPaintings[which]) continue;
                // A flash either adds to the count or, on the last one, resets it to 0.
                return TestFlash(collider, () => Read(paintings, "flashesRequired", 0) * 100 + (TestHaunted(paintings) == haunted ? 0 : 1))
                    ? "ok" : $"the flashlight missed {TestPaintings[which]}";
            }
            return $"no hitbox for {TestPaintings[which]}";
        }

        private static string TestHaunted(paintingControl paintings)
        {
            if (paintings == null) return "";
            var text = new StringBuilder();
            foreach (string name in new[] { "Tall1", "Tall2", "Tall3", "Square1", "Square2", "Square3" })
                text.Append(Read(paintings, "boolpainting" + name, false) ? '1' : '0');
            return text.ToString();
        }

        private string TestState()
        {
            FindMonsters();
            var state = new List<string>();
            void Add(string key, object value) => state.Add($"{key}={Convert.ToString(value, CultureInfo.InvariantCulture)}");
            void Flag(string key, bool value) => Add(key, value ? 1 : 0);

            Add("scene", SceneManager.GetActiveScene().name);
            Flag("ghost", _localIsGhost);
            Add("night", calenderControl.nightSelected);
            Flag("individual", _individualHenryEnabled);
            Add("color", LocalColor.Name);
            if (Camera.main != null) Add("me", Text(Camera.main.transform.position));
            var other = _remotePlayers.Values.FirstOrDefault();
            if (other != null)
            {
                if (other.Head != null) Add("other", Text(other.Head.transform.position));
                Flag("otherGhost", other.IsGhost);
                Add("otherColor", other.ColorName);
                Add("otherPaint", other.PaintedParts);
            }

            var puzzles = TestPuzzles();
            if (puzzles.Length > 0)
            {
                Add("done", PuzzleMaster.totalCompletedPuzzles);
                Add("needed", PuzzleMaster.requiredPuzzles);
                // Finished and unused puzzles keep whatever layout number each device made up, so leave those out.
                Add("puzzles", string.Join(" ", puzzles.Select(p => p == null ? "?" : Read(p, "puzzleHasCompleted", true) ? "-" : Read(p, "puzzlePresetID", 0).ToString())));
            }
            var paintings = Object.FindObjectOfType<paintingControl>();
            if (paintings != null)
            {
                Add("paintings", $"{paintings.intpaintingTall1} {paintings.intpaintingTall2} {paintings.intpaintingTall3} {paintings.intpaintingSquare1} {paintings.intpaintingSquare2} {paintings.intpaintingSquare3}");
                Add("haunted", TestHaunted(paintings));
            }
            if (_henry != null)
            {
                Add("henry", Text(_henry.transform.position));
                Flag("henryAi", _henry.enabled && _henry.gameObject.activeInHierarchy);
                Flag("henryHiding", ReadHenryBool(_henry, "resetSwitch"));
                Add("henryPictures", _testPictureChanges);
                // Vents to park a player in: far from Henry, and as near as he can still start hunting from.
                Add("far", TestSpotNear(_henry.transform.position, float.MaxValue));
                Add("near", TestSpotNear(_henry.transform.position));
            }
            var copy = _individualHenryReplicas.Values.FirstOrDefault();
            if (copy != null) Add("otherHenry", Text(copy.transform.position));
            if (_harold != null) Add("harold", Text(_harold.transform.position));
            if (_jeff != null)
            {
                Add("jeff", Read(_jeff, "currentState", 0));
                Add("jeffFlashes", Read(_jeff, "totalFlashes", 0));
                Add("jeffNeeds", _jeff.requiredFlashes);
            }
            if (_leaveDoor != null)
            {
                Flag("open", _leaveDoor.canLeave);
                Flag("doorTrigger", _leaveDoor.doorLeaveHitbox != null && _leaveDoor.doorLeaveHitbox.activeInHierarchy);
                Add("share", _localExitContribution);
                Add("shareNeeded", ExitDoorShareRequired);
                Add("readyAtDoor", $"{ExitDoorReadyCount}/{ExitDoorAliveCount}");
                if (_leaveDoor.puzzleCount != null) Add("sign", Text(_leaveDoor.puzzleCount.transform.position));
            }
            var scare = Object.FindObjectOfType<jumpscareController>();
            if (scare != null)
            {
                Flag("world", scare.worldMaster == null || scare.worldMaster.activeSelf);
                Flag("static", scare.staticScreen != null && scare.staticScreen.activeSelf);
            }
            if (_sparky != null)
            {
                Add("sparky", Read(_sparky, "currentState", 0));
                Add("sparkyAt", Text(_sparky.transform.position));
                if (_henry != null) Add("nearSparky", TestSpotNear(_sparky.transform.position));
            }
            if (_clown != null)
                Add("clown", Array.FindIndex(new[] { _clown.clown1, _clown.clown2, _clown.clown3, _clown.clown4, _clown.clown5, _clown.clown6, _clown.clown7 },
                    place => place != null && place.activeSelf));
            Add("clownWatched", AnotherPlayerSeesClown() ? 1 : 0);
            Add("caught", string.Join(" ", TestMode.CaughtBy));
            Add("voice", VoiceChat.PacketsReceived);
            Add("voiceOut", VoiceChat.PacketsSent);
            Add("mic", MicrophoneVoiceBackend.Loudest.ToString("F3", CultureInfo.InvariantCulture));
            float now = Time.realtimeSinceStartup;
            if (now > _testFramesSince) Add("fps", Mathf.RoundToInt(_testFrames / (now - _testFramesSince)));
            _testFrames = 0;
            _testFramesSince = now;
            Add("errors", TestErrors);
            if (TestErrors > 0) Add("firstError", TestFirstError);
            return string.Join(";", state);
        }

        /// <summary>The closest place in the vents that is at least that far from the monster, or else the farthest one.</summary>
        private string TestSpotNear(Vector3 monster, float atLeast = 7f)
        {
            var spots = new List<Vector3>();
            if (_henry.navPoints != null)
                for (int i = 0; i < _henry.navPoints.Length; i++)
                    if (_henry.navPoints[i] != null && !TestInRoom(_henry.navPoints[i].position)) spots.Add(_henry.navPoints[i].position);
            if (spots.Count == 0) return "";
            spots.Sort((a, b) => Vector3.Distance(a, monster).CompareTo(Vector3.Distance(b, monster)));
            int found = spots.FindIndex(spot => Vector3.Distance(spot, monster) >= atLeast);
            return Text(spots[found < 0 ? spots.Count - 1 : found]);
        }

        private static bool TestInRoom(Vector3 position) =>
            position.x > -7.8f && position.x < 1.5f && position.z > -5.3f && position.z < 4.1f;
    }
}
