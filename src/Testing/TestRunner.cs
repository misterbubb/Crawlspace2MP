using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crawlspace2MP
{
    /// <summary>
    /// Plays a real online game between two devices by itself. The PC hosts and directs: it sends the other device one
    /// step at a time, asks both games what they see, compares the answers and writes a report. The other device only
    /// joins and does what it is told. Nobody has to touch either one.
    /// </summary>
    internal sealed class TestRunner
    {
        private const byte Ask = 0, Answer = 1;
        private readonly MPManager _manager;
        private readonly Stack<IEnumerator> _script = new Stack<IEnumerator>();
        private float _wakeAt = 5f;
        private PlayerSync _listeningTo;
        private bool _finished;

        // Director only
        private StreamWriter _report;
        private int _passed, _failed, _nextId;
        private readonly Dictionary<int, string> _answers = new Dictionary<int, string>();
        private Dictionary<string, string> _pc = new Dictionary<string, string>(), _quest = new Dictionary<string, string>();
        private string _answer;
        private bool _ok;

        internal static string ReportPath => Path.Combine(Plugin.SettingsFolder, "Crawlspace2MP-test-report.txt");

        private sealed class TestStopped : Exception { public TestStopped(string why) : base(why) { } }

        public TestRunner(MPManager manager)
        {
            _manager = manager;
            TestMode.Immortal = true;
            TestMode.RememberProgress();
#if QUEST
            _script.Push(Follow());
#else
            _report = new StreamWriter(ReportPath, false) { AutoFlush = true };
            Say($"Crawlspace2MP {PluginInfo.PLUGIN_VERSION} automatic test, {DateTime.Now:yyyy-MM-dd HH:mm}");
            SoloTestHost.SetUpWindow();
            _script.Push(Direct());
#endif
            Plugin.Log.LogWarning("[Test] Automatic test mode");
        }

        public void Update()
        {
            TestMode.ProtectProgress();
            Time.timeScale = 1f;
            Application.runInBackground = true;
            if (_listeningTo != _manager.PlayerSync)
            {
                _listeningTo = _manager.PlayerSync;
                _listeningTo.TestMessage += OnMessage;
            }
            _manager.PlayerSync?.TestTick();
            if (_finished || Time.realtimeSinceStartup < _wakeAt) return;
            _wakeAt = 0f;
            try
            {
                if (_script.Count == 0) { Finish(); return; }
                var step = _script.Peek();
                if (!step.MoveNext()) { _script.Pop(); return; }
                if (step.Current is IEnumerator inner) _script.Push(inner);
                else if (step.Current is float seconds) _wakeAt = Time.realtimeSinceStartup + seconds;
            }
            catch (Exception ex)
            {
                if (!(ex is TestStopped)) Plugin.Log.LogError($"[Test] {ex}");
                if (_report != null) { Fail("the test could go on", ex is TestStopped ? ex.Message : ex.ToString()); }
                Finish();
            }
        }

        private void Finish()
        {
            _finished = true;
            if (_report == null) return;
            Say($"RESULT: {_passed} passed, {_failed} failed");
            _report.Dispose();
            _report = null;
            _manager.Network?.Disconnect();
            Application.Quit();
        }

        // ------------------------------------------------------------------ the device that follows (Quest)

        private IEnumerator Follow()
        {
            while (true)
            {
                yield return 1f;
                if (_manager.IsRunning || _manager.IsJoining || SceneManager.GetActiveScene().name != "Home") continue;
                var game = _manager.Network.GetJoinableGames().FirstOrDefault(g => g.IsJoinable && g.Name == TestMode.HostName);
                if (game == null) continue;
                Plugin.Log.LogInfo($"[Test] Joining {game.Name}");
                _manager.JoinLobby(game.LobbyId);
                yield return 5f;
            }
        }

        private void OnMessage(int peerId, byte kind, int id, string text)
        {
            if (kind == Answer) { _answers[id] = text; return; }
            if (_report != null) return; // The director does not take orders.
            string answer;
            try { answer = _manager.PlayerSync.TestDo(text); }
            catch (Exception ex) { answer = "exception " + ex.GetType().Name + " " + ex.Message; Plugin.Log.LogError($"[Test] {text}: {ex}"); }
            if (text != "state") Plugin.Log.LogInfo($"[Test] {text} -> {answer}");
            _manager.PlayerSync.SendTestMessage(Answer, id, answer);
        }

        // ------------------------------------------------------------------ the director (PC)

        private void Say(string line)
        {
            Plugin.Log.LogInfo($"[Test] {line}");
            _report?.WriteLine(line);
        }

        private void Pass(string what, string detail = null) { _passed++; Say($"PASS  {what}{(detail == null ? "" : $"  ({detail})")}"); }
        private void Fail(string what, string detail = null) { _failed++; Say($"FAIL  {what}{(detail == null ? "" : $"  ({detail})")}"); }
        private void Check(bool good, string what, string detail = null) { if (good) Pass(what, detail); else Fail(what, detail); }
        private void Note(string what) => Say($"note  {what}");

        private static string Get(Dictionary<string, string> state, string key) => state.TryGetValue(key, out string value) ? value : "";
        private static float Num(Dictionary<string, string> state, string key) =>
            float.TryParse(Get(state, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : -1f;
        private static bool On(Dictionary<string, string> state, string key) => Get(state, key) == "1";

        private static float Apart(string a, string b)
        {
            var from = a.Split(' ');
            var to = b.Split(' ');
            if (from.Length != 3 || to.Length != 3) return 999f;
            float total = 0f;
            for (int i = 0; i < 3; i++)
            {
                float step = float.Parse(from[i], CultureInfo.InvariantCulture) - float.Parse(to[i], CultureInfo.InvariantCulture);
                total += step * step;
            }
            return Mathf.Sqrt(total);
        }

        private static string Meters(float distance) => distance >= 999f ? "unknown" : distance.ToString("F2", CultureInfo.InvariantCulture) + " m";

        private static Dictionary<string, string> Parse(string text)
        {
            var state = new Dictionary<string, string>();
            foreach (string pair in text.Split(';'))
            {
                int at = pair.IndexOf('=');
                if (at > 0) state[pair.Substring(0, at)] = pair.Substring(at + 1);
            }
            return state;
        }

        /// <summary>Has the Quest do something. The answer ends up in _answer.</summary>
        private IEnumerator Quest(string command, float patience = 12f)
        {
            int id = ++_nextId;
            float until = Time.realtimeSinceStartup + patience;
            _manager.PlayerSync.SendTestMessage(Ask, id, command);
            while (!_answers.TryGetValue(id, out _answer))
            {
                if (!_manager.IsConnected) throw new TestStopped($"the Quest disconnected during '{command}'");
                if (Time.realtimeSinceStartup > until) throw new TestStopped($"the Quest stopped answering during '{command}'");
                yield return 0f;
            }
            _answers.Remove(id);
            if (command != "state" && !_answer.StartsWith("ok")) Note($"Quest '{command}': {_answer}");
        }

        private string Pc(string command)
        {
            string answer = _manager.PlayerSync.TestDo(command);
            if (command != "state" && !answer.StartsWith("ok")) Note($"PC '{command}': {answer}");
            return answer;
        }

        private IEnumerator Look()
        {
            yield return Quest("state");
            _quest = Parse(_answer);
            _pc = Parse(Pc("state"));
        }

        /// <summary>Looks at both games until the condition holds. The outcome ends up in _ok.</summary>
        private IEnumerator Until(Func<bool> condition, float patience)
        {
            float until = Time.realtimeSinceStartup + patience;
            while (true)
            {
                yield return Look();
                _ok = condition();
                if (_ok || Time.realtimeSinceStartup > until) yield break;
                yield return 0.4f;
            }
        }

        private IEnumerator Both(string command)
        {
            Pc(command);
            yield return Quest(command);
        }

        private bool BothIn(string scene) => Get(_pc, "scene") == scene && Get(_quest, "scene") == scene;

        private IEnumerator Direct()
        {
            while (SceneManager.GetActiveScene().name != "Home")
            {
                if (Time.realtimeSinceStartup > 90f) throw new TestStopped($"the PC never reached Home (it is in '{SceneManager.GetActiveScene().name}')");
                yield return 1f;
            }
            yield return 2f;
            if (_manager.Network.Kind != TransportKind.Online) throw new TestStopped("online play is not available on this PC");
            _manager.VoiceChat.Enabled = false;
            _manager.HostGame(2, false);
            float until = Time.realtimeSinceStartup + 150f;
            while (!_manager.IsConnected)
            {
                if (Time.realtimeSinceStartup > until) throw new TestStopped("the Quest never joined");
                yield return 0.5f;
            }
            yield return 3f;
            yield return Until(() => BothIn("Home") && Get(_quest, "other") != "" && Get(_pc, "other") != "", 20f);
            Check(_ok, "Quest found and joined the PC's online game", $"ping {_manager.PlayerSync.AveragePing:F0} ms");
            if (Num(_pc, "errors") + Num(_quest, "errors") > 0)
                Note($"errors while starting: PC {Get(_pc, "errors")} {Get(_pc, "firstError")} Quest {Get(_quest, "errors")} {Get(_quest, "firstError")}");
            yield return Until(() => Get(_quest, "otherColor") != "" && Get(_pc, "otherColor") != "", 10f);
            string pcColor = Get(_pc, "color"), questColor = Get(_quest, "color");
            Check(_ok && pcColor != questColor && Get(_quest, "otherColor") == pcColor && Get(_pc, "otherColor") == questColor,
                "Each player has their own color and the other one sees it", $"PC {pcColor}, Quest {questColor}");
            Check(Num(_pc, "otherPaint") == 3 && Num(_quest, "otherPaint") == 3, "The color is on the helmet, lamp mount and headset",
                $"{Get(_pc, "otherPaint")} parts on PC, {Get(_quest, "otherPaint")} on Quest");
            yield return Both("forget");

            yield return OwnHenryNight();
            yield return QuestDiesNight();
            yield return PcDiesNight();
            yield return PcDiesLastNight();
            yield return EndingNight();
            foreach (int night in new[] { 6, 7 }) yield return QuickNight(night);
            yield return Voice();
            yield return RejoinCheck();
        }

        /// <summary>Both ready up at the door, as players do.</summary>
        private IEnumerator StartNight(int night, bool ownHenry)
        {
            Say("");
            Say($"--- Night {night} ({(ownHenry ? "everyone has their own Henry" : "one shared Henry")})");
            yield return Until(() => BothIn("Home"), 25f);
            if (!_ok) throw new TestStopped($"not both in Home before Night {night}: PC in {Get(_pc, "scene")}, Quest in {Get(_quest, "scene")}");
            yield return Both("immortal 1");
            yield return Both("forgive");
            yield return Both("charge 0");
            yield return Both("free");
            _manager.PlayerSync.SetIndividualHenryEnabled(ownHenry);
            // The calendar only offers unlocked nights, so set it directly.
            calenderControl.nightSelected = night + 1;
            yield return Until(() => (int)Num(_quest, "night") == night + 1 && On(_quest, "individual") == ownHenry, 10f);
            Check(_ok, "Quest shows the night and Henry setting the PC picked");
            yield return Quest("ready");
            yield return 1f;
            Pc("ready");
            string scene = "Night" + night;
            yield return Until(() => BothIn(scene), 40f);
            Check(_ok, "Both loaded the night", _ok ? null : $"PC in {Get(_pc, "scene")}, Quest in {Get(_quest, "scene")}");
            if (!_ok) throw new TestStopped($"Night {night} did not load on both");
            yield return 5f; // Everyone stands up and the first sync goes through.
            yield return Until(() => Get(_pc, "puzzles") == Get(_quest, "puzzles") && Get(_pc, "paintings") == Get(_quest, "paintings"), 8f);
            Check(Get(_pc, "puzzles") != "" && Get(_pc, "puzzles") == Get(_quest, "puzzles"), "Same puzzles and layouts", $"PC {Get(_pc, "puzzles")} | Quest {Get(_quest, "puzzles")}");
            Check(Get(_pc, "paintings") != "" && Get(_pc, "paintings") == Get(_quest, "paintings"), "Same painting numbers", $"PC {Get(_pc, "paintings")} | Quest {Get(_quest, "paintings")}");
            yield return SeeEachOther();
        }

        private IEnumerator SeeEachOther()
        {
            yield return Until(() => Apart(Get(_quest, "me"), Get(_pc, "other")) < 0.6f && Apart(Get(_pc, "me"), Get(_quest, "other")) < 0.6f, 6f);
            Check(_ok, "Each player is where the other sees them",
                $"off by {Meters(Apart(Get(_quest, "me"), Get(_pc, "other")))} on PC, {Meters(Apart(Get(_pc, "me"), Get(_quest, "other")))} on Quest");
        }

        /// <summary>Reports new errors since the last night. They do not always mean that something broke, but they need a look.</summary>
        private IEnumerator Wrap(int night)
        {
            yield return Look();
            int pc = (int)Num(_pc, "errors"), quest = (int)Num(_quest, "errors");
            Check(pc == 0 && quest == 0, $"No errors in Night {night}", pc + quest == 0 ? $"PC {Get(_pc, "fps")} fps, Quest {Get(_quest, "fps")} fps"
                : $"PC {pc}, Quest {quest}. First on PC: {Get(_pc, "firstError")} First on Quest: {Get(_quest, "firstError")}");
            yield return Both("forget");
        }

        private IEnumerator LeaveNight()
        {
            // The host going Home takes everyone along.
            SceneManager.LoadScene("Home");
            yield return Until(() => BothIn("Home"), 25f);
            Check(_ok, "Both went back to Home", _ok ? null : $"PC in {Get(_pc, "scene")}, Quest in {Get(_quest, "scene")}");
        }

        private IEnumerator OwnHenryNight()
        {
            yield return StartNight(1, true);

            // Henry
            yield return Quest("vent " + Get(_quest, "far"));
            yield return 1f;
            yield return SeeEachOther();
            string henryBefore = Get(_quest, "henry");
            float pictures = Num(_quest, "henryPictures");
            yield return Until(() => Apart(Get(_quest, "henry"), henryBefore) > 1f && Num(_quest, "henryPictures") > pictures + 5, 20f);
            Check(_ok, "The Quest player's Henry moves and flickers", $"moved {Meters(Apart(Get(_quest, "henry"), henryBefore))}, picture changed {Num(_quest, "henryPictures") - pictures} times, ai={Get(_quest, "henryAi")}");
            yield return Until(() => Apart(Get(_quest, "henry"), Get(_pc, "otherHenry")) < 2.5f, 8f);
            Check(_ok, "The PC sees the Quest player's Henry in the right place", $"off by {Meters(Apart(Get(_quest, "henry"), Get(_pc, "otherHenry")))}");

            // The PC player stays in the main room meanwhile, which must not keep this Henry away. He walks half a meter
            // per second through winding vents, so start him close. Distances in a straight line say little on the way.
            yield return Until(() => !On(_quest, "henryHiding"), 20f);
            yield return Quest("vent " + Get(_quest, "near"));
            yield return Look();
            float start = Time.realtimeSinceStartup, away = Apart(Get(_quest, "henry"), Get(_quest, "me"));
            yield return Until(() => !On(_quest, "henryHiding") && Apart(Get(_quest, "henry"), Get(_quest, "me")) < 2.4f, 150f);
            Check(_ok, "He hunts the Quest player down", $"from {Meters(away)} to {Meters(Apart(Get(_quest, "henry"), Get(_quest, "me")))} in {Time.realtimeSinceStartup - start:F0} s, hiding={Get(_quest, "henryHiding")}");

            yield return PaintingCheck();
            yield return FinishNight(questAlive: true);
            yield return Wrap(1);
        }

        /// <summary>Jeff comes for the Quest player, who then flashes him. He first shows up in Night 3.</summary>
        private IEnumerator JeffCheck()
        {
            yield return Quest("jeff");
            yield return Until(() => Num(_quest, "jeff") == 4, 100f);
            Check(_ok, "Jeff appears for the Quest player", _ok ? null : $"he stayed at step {Get(_quest, "jeff")} of 4");
            if (_ok)
            {
                float needed = Mathf.Max(1f, Num(_quest, "jeffNeeds")), pcFlashes = Num(_pc, "jeffFlashes");
                bool hit = true;
                for (int i = 0; i < needed && hit; i++)
                {
                    yield return Quest("flashjeff");
                    hit = _answer == "ok";
                    yield return 0.4f;
                }
                yield return Until(() => Num(_quest, "jeff") == 1, 6f);
                Check(_ok, "Flashing makes Jeff leave", $"{needed} flashes needed");
                if (Num(_pc, "jeff") != 4)
                    Check(Num(_pc, "jeffFlashes") == pcFlashes, "The flashes are not saved up for the PC's own Jeff", $"{pcFlashes} before, {Get(_pc, "jeffFlashes")} after");
            }
        }

        private bool Caught(Dictionary<string, string> state, string killer) => Get(state, "caught").Split(' ').Contains(killer);

        /// <summary>Sparky attacks everyone at once, but each player has their own and has to cover their own ears.</summary>
        private IEnumerator SparkyCheck()
        {
            yield return Look();
            yield return Quest("vent " + Get(_quest, "nearSparky"));
            Pc("vent " + Get(_pc, "nearSparky"));
            yield return Quest("ears 1");
            Pc("ears 0");
            yield return Both("forgive");
            Pc("sparky");
            yield return Until(() => Num(_quest, "sparky") == 2, 5f);
            Check(_ok, "Sparky's attack starts for the Quest player too");
            yield return Until(() => Num(_quest, "sparky") != 2 && Caught(_pc, "Sparky"), 40f);
            Check(Caught(_pc, "Sparky"), "Sparky gets the PC player, who did not cover their ears");
            Check(!Caught(_quest, "Sparky") && Num(_quest, "sparky") != 2, "Covering their ears saves the Quest player");

            yield return Until(() => Num(_quest, "sparky") == 1, 40f);
            yield return Quest("vent " + Get(_quest, "nearSparky"));
            yield return Quest("ears 0");
            yield return Quest("sparky");
            yield return Until(() => Caught(_quest, "Sparky"), 40f);
            Check(_ok, "Sparky gets the Quest player without covered ears", $"he is {Meters(Apart(Get(_quest, "sparkyAt"), Get(_quest, "me")))} away");
        }

        /// <summary>Harold wanders at random, so he is put next to each player instead of waiting for him.</summary>
        private IEnumerator HaroldCheck()
        {
            yield return Quest("vent " + Get(_quest, "far"));
            Pc("vent " + Get(_pc, "near"));
            yield return 1f;
            yield return Both("forgive");
            yield return Look();
            Pc("harold " + Get(_quest, "me"));
            yield return Until(() => Caught(_quest, "Harold"), 5f);
            Check(_ok, "Harold gets the Quest player when he reaches them");
            Pc("harold " + Get(_pc, "me"));
            yield return Until(() => Caught(_pc, "Harold"), 5f);
            Check(_ok, "Harold gets the PC player when he reaches them");
        }

        /// <summary>Everyone has their own Smile, so one player's must not hurt the other.</summary>
        private IEnumerator SmileCheck()
        {
            yield return Quest("vent " + Get(_quest, "far"));
            Pc("vent " + Get(_pc, "near"));
            yield return 1f;
            yield return Both("forgive");
            yield return Quest("smile");
            float start = Time.realtimeSinceStartup;
            yield return Until(() => Caught(_quest, "Smiley"), 20f);
            Check(_ok, "Smile chases the Quest player down", $"after {Time.realtimeSinceStartup - start:F1} s");
            Check(!Caught(_pc, "Smiley"), "The Quest player's Smile leaves the PC player alone");
            Pc("smile");
            yield return Until(() => Caught(_pc, "Smiley"), 20f);
            Check(_ok, "Smile chases the PC player down");
        }

        private IEnumerator ClownCheck()
        {
            Pc("room -1");
            yield return Quest("room 1");
            yield return Until(() => Num(_pc, "clown") >= 0 && Num(_pc, "clown") == Num(_quest, "clown"), 6f);
            Check(_ok, "The clown sits in the same place on both", $"PC {Get(_pc, "clown")} | Quest {Get(_quest, "clown")}");
            yield return Quest("watchclown 1");
            yield return Until(() => Num(_pc, "clownWatched") == 1, 4f);
            bool watched = _ok;
            Pc("clown chance");
            yield return Until(() => Num(_pc, "clown") < 0, 2f);
            Check(watched && !_ok, "The clown does not attack while the Quest player looks at him");
            yield return Quest("watchclown 0");
            yield return Both("forgive");
            Pc("clown");
            yield return Until(() => Num(_quest, "clown") < 0, 4f);
            Check(_ok, "The clown vanishes for the Quest player when he attacks");
            yield return Until(() => Caught(_pc, "Clown") && Caught(_quest, "Clown"), 25f);
            Check(_ok, "The clown gets everyone who stays in the room", $"PC {Caught(_pc, "Clown")} | Quest {Caught(_quest, "Clown")}");
            string away = "vent " + Get(_quest, "far");
            Pc(away);
            yield return Both("forgive");
            yield return Until(() => Caught(_quest, "Clown"), 25f);
            Check(_ok && Num(_quest, "clown") < 0, "The clown still gets the Quest player after the PC player has left the room");
            yield return Quest(away);
            yield return Until(() => Num(_pc, "clown") >= 0 && Num(_pc, "clown") == Num(_quest, "clown"), 8f);
            Check(_ok, "Leaving the room makes the clown sit down again", $"PC {Get(_pc, "clown")} | Quest {Get(_quest, "clown")}");
        }

        /// <summary>What happens when nobody flashes a haunted painting.</summary>
        private IEnumerator PaintingKillCheck()
        {
            Pc("room -1");
            yield return Quest("room 1");
            yield return Both("forgive");
            Pc("haunt");
            yield return Until(() => Caught(_pc, "Painting") && Caught(_quest, "Painting"), 25f);
            Check(_ok, "A painting nobody flashes gets everyone in the room", $"PC {Caught(_pc, "Painting")} | Quest {Caught(_quest, "Painting")}");
        }

        private IEnumerator PaintingCheck()
        {
            Pc("haunt");
            yield return Until(() => Get(_pc, "haunted").Contains("1") && Get(_pc, "haunted") == Get(_quest, "haunted"), 6f);
            Check(_ok, "A haunted painting shows on both", $"PC {Get(_pc, "haunted")} | Quest {Get(_quest, "haunted")}");
            if (!_ok) yield break;
            for (int i = 0; i < 14 && Get(_quest, "haunted").Contains("1"); i++)
            {
                yield return Quest("flashpainting");
                if (_answer != "ok") break;
                yield return 0.3f;
                yield return Look();
            }
            yield return Until(() => !Get(_pc, "haunted").Contains("1") && !Get(_quest, "haunted").Contains("1"), 5f);
            Check(_ok, "The Quest can flash it away for both", $"PC {Get(_pc, "haunted")} | Quest {Get(_quest, "haunted")}");
        }

        /// <summary>Solves everything, charges the exit door and walks out.</summary>
        private IEnumerator FinishNight(bool questAlive, string next = "Home")
        {
            Pc("room -1");
            if (questAlive) yield return Quest("room 1");
            for (int i = 0; i < 12; i++)
            {
                yield return Look();
                if (Num(_pc, "done") >= Num(_pc, "needed") && Num(_quest, "done") >= Num(_quest, "needed")) break;
                // Take turns, so that both directions are tested.
                if (questAlive && i % 2 == 1) yield return Quest("win"); else Pc("win");
                yield return 0.8f;
            }
            yield return Until(() => Num(_pc, "done") == Num(_pc, "needed") && Num(_quest, "done") == Num(_quest, "needed"), 6f);
            Check(_ok, "Solved puzzles count on both", $"PC {Get(_pc, "done")}/{Get(_pc, "needed")}, Quest {Get(_quest, "done")}/{Get(_quest, "needed")}");

            Pc("charge 1");
            if (questAlive) yield return Quest("charge 1");
            yield return 2f;
            yield return Look();
            string sign = Get(_quest, "sign");
            if (questAlive)
            {
                yield return Quest("room -0.5");
                yield return 1.5f;
                yield return Look();
                float drift = Apart(sign, Get(_quest, "sign"));
                Check(drift < 0.45f, "The exit door text stays on the door", $"moved {Meters(drift)} while the player moved 1.5 m");
            }
            yield return Until(() => On(_pc, "open") && On(_quest, "open"), 75f);
            Check(_ok, questAlive ? "The exit opens once both have charged their share" : "The exit opens for the one who is still alive",
                $"PC {Get(_pc, "share")}/{Get(_pc, "shareNeeded")} ready {Get(_pc, "readyAtDoor")}, Quest {Get(_quest, "share")}/{Get(_quest, "shareNeeded")} ready {Get(_quest, "readyAtDoor")}");
            if (!_ok) { yield return LeaveNight(); yield break; }
            if (questAlive) yield return Quest("exit"); else Pc("exit");
            yield return Until(() => BothIn(next), 25f);
            Check(_ok, $"{(questAlive ? "The Quest" : "The PC")} player leaving takes both to {next}", _ok ? null : $"PC in {Get(_pc, "scene")}, Quest in {Get(_quest, "scene")}");
            if (!_ok) yield return LeaveNight();
        }

        private IEnumerator SharedHenryCheck()
        {
            yield return Look();
            float pictures = Num(_quest, "henryPictures");
            yield return Until(() => Num(_quest, "henryPictures") > pictures + 5, 25f);
            Check(_ok, "The shared Henry flickers for the Quest player too", $"picture changed {Num(_quest, "henryPictures") - pictures} times");
            yield return Until(() => Apart(Get(_pc, "henry"), Get(_quest, "henry")) < 2.5f, 8f);
            Check(_ok, "The shared Henry is in the same place on both", $"off by {Meters(Apart(Get(_pc, "henry"), Get(_quest, "henry")))}");
            yield return Until(() => Apart(Get(_pc, "harold"), Get(_quest, "harold")) < 2.5f, 8f);
            Check(_ok, "Harold is in the same place on both", $"off by {Meters(Apart(Get(_pc, "harold"), Get(_quest, "harold")))}");
        }

        private IEnumerator QuestDiesNight()
        {
            yield return StartNight(2, false);
            Pc("vent " + Get(_pc, "far"));
            yield return SharedHenryCheck();

            yield return SparkyCheck();
            yield return HaroldCheck();

            yield return Quest("die sparky");
            yield return Until(() => On(_quest, "ghost") && On(_quest, "world") && !On(_quest, "static") && On(_pc, "otherGhost"), 20f);
            Check(_ok, "The Quest player dies and becomes a ghost", $"ghost={Get(_quest, "ghost")} world={Get(_quest, "world")} static={Get(_quest, "static")} pcKnows={Get(_pc, "otherGhost")}");
            yield return 8f;
            yield return Look();
            Check(BothIn("Night2"), "The Quest keeps running as a ghost", $"{Get(_quest, "fps")} fps");
            yield return FinishNight(questAlive: false);
            yield return Until(() => !On(_quest, "ghost") && !On(_pc, "otherGhost"), 10f);
            Check(_ok, "The ghost is alive again at Home");
            yield return Wrap(2);
        }

        private IEnumerator PcDiesNight()
        {
            yield return StartNight(3, false);
            yield return Quest("vent " + Get(_quest, "far"));
            yield return JeffCheck();
            yield return 1f;
            Pc("die harold");
            yield return Until(() => On(_pc, "ghost") && On(_quest, "otherGhost") && On(_pc, "world"), 20f);
            Check(_ok, "The PC player dies and becomes a ghost", $"ghost={Get(_pc, "ghost")} questKnows={Get(_quest, "otherGhost")}");

            string henryBefore = Get(_pc, "henry");
            yield return Until(() => Apart(Get(_pc, "henry"), henryBefore) > 1.5f, 20f);
            Check(_ok, "Henry keeps moving after the host dies", $"moved {Meters(Apart(Get(_pc, "henry"), henryBefore))}");
            yield return SharedHenryCheck();

            yield return Quest("room 0");
            yield return Until(() => On(_pc, "henryHiding"), 12f);
            Check(_ok, "Henry goes elsewhere when the last player is in the safe room");

            // Now a real death: no more protection, and Henry (or somebody else) has to come and get them.
            yield return Look();
            yield return Quest("vent " + Get(_quest, "near"));
            yield return Quest("immortal 0");
            float start = Time.realtimeSinceStartup;
            yield return Until(() => On(_quest, "ghost") || Get(_quest, "scene") == "Home", 150f);
            Check(_ok, "The monsters still catch the last player", _ok ? $"after {Time.realtimeSinceStartup - start:F0} s" : $"nobody came within 150 s, Henry is {Meters(Apart(Get(_quest, "me"), Get(_pc, "henry")))} away");
            if (!_ok) yield return Quest("die henry");
            yield return Until(() => BothIn("Home") && !On(_pc, "ghost") && !On(_quest, "ghost"), 35f);
            Check(_ok, "Everybody dead brings both Home alive", $"PC in {Get(_pc, "scene")} ghost={Get(_pc, "ghost")}, Quest in {Get(_quest, "scene")} ghost={Get(_quest, "ghost")}");
            if (!BothIn("Home")) yield return LeaveNight();
            yield return Wrap(3);
        }

        private IEnumerator PcDiesLastNight()
        {
            yield return StartNight(4, false);
            yield return SmileCheck();
            yield return ClownCheck();
            yield return Quest("die smile");
            yield return Until(() => On(_quest, "ghost") && On(_pc, "otherGhost"), 20f);
            Check(_ok, "The Quest player dies first");
            yield return 3f;
            Pc("die clown");
            yield return Until(() => BothIn("Home") && !On(_pc, "ghost") && !On(_quest, "ghost"), 25f);
            Check(_ok, "The host dying last brings both Home alive", $"PC in {Get(_pc, "scene")} ghost={Get(_pc, "ghost")}, Quest in {Get(_quest, "scene")} ghost={Get(_quest, "ghost")}");
            yield return Wrap(4);
        }

        private IEnumerator EndingNight()
        {
            yield return StartNight(5, false);
            yield return PaintingCheck();
            yield return PaintingKillCheck();
            yield return FinishNight(questAlive: true, next: "EndScene");
            if (BothIn("EndScene"))
            {
                yield return 3f;
                Pc("end");
                yield return Until(() => BothIn("Home"), 25f);
                Check(_ok, "Both come Home after the ending", $"PC in {Get(_pc, "scene")}, Quest in {Get(_quest, "scene")}");
            }
            yield return Wrap(5);
        }

        private IEnumerator QuickNight(int night)
        {
            yield return StartNight(night, false);
            yield return 5f;
            yield return PaintingCheck();
            yield return Wrap(night);
            yield return LeaveNight();
        }

        /// <summary>Connecting can fail only now and then, so once is not enough to know that it works.</summary>
        private IEnumerator RejoinCheck()
        {
            const int rounds = 6;
            Say("");
            Say($"--- Leaving and joining again, {rounds} times");
            int joined = 0;
            var seconds = new List<string>();
            for (int i = 0; i < rounds; i++)
            {
                yield return Quest("leave");
                float start = Time.realtimeSinceStartup;
                while (_manager.IsConnected && Time.realtimeSinceStartup < start + 15f) yield return 0.1f;
                if (_manager.IsConnected) { Fail("Leaving a game disconnects the Quest"); yield break; }

                // Being listed as connected proves one direction only. An answer proves both.
                start = Time.realtimeSinceStartup;
                bool answered = false;
                while (!answered && Time.realtimeSinceStartup < start + 75f)
                {
                    yield return 0.5f;
                    if (!_manager.IsConnected) continue;
                    int id = ++_nextId;
                    _manager.PlayerSync.SendTestMessage(Ask, id, "state");
                    yield return 0.5f;
                    answered = _answers.Remove(id);
                }
                if (!answered) break;
                joined++;
                seconds.Add((Time.realtimeSinceStartup - start).ToString("F0", CultureInfo.InvariantCulture));
                yield return 2f;
            }
            Check(joined == rounds, "The Quest can leave and join again every time", $"{joined} of {rounds}, seconds: {string.Join(" ", seconds)}");
        }

        /// <summary>Late, because the microphone has crashed the Quest before.</summary>
        private IEnumerator Voice()
        {
            Say("");
            Say("--- Voice");
            yield return Look();
            float pc = Num(_pc, "voice"), quest = Num(_quest, "voice"), pcOut = Num(_pc, "voiceOut"), questOut = Num(_quest, "voiceOut");
            yield return Both("voice 1");
            yield return 10f;
            yield return Look();
            Pass("The Quest survives its microphone being on");
            Check(Num(_pc, "voice") > pc + 50, "Voice from the Quest reaches the PC", $"{Num(_pc, "voice") - pc} packets of {Num(_quest, "voiceOut") - questOut}, loudest sound {Get(_quest, "mic")}");
            // The PC may have no microphone, which is not a failure of the mod.
            if (Num(_pc, "voiceOut") > 0)
                Check(Num(_quest, "voice") > quest + 50, "Voice from the PC reaches the Quest", $"{Num(_quest, "voice") - quest} packets of {Num(_pc, "voiceOut") - pcOut}, loudest sound {Get(_pc, "mic")}");
            else Note("the PC sent no voice, so it probably has no microphone");
            // Voice has to live through a scene change too.
            yield return StartNight(1, false);
            pc = Num(_pc, "voice");
            yield return 5f;
            yield return Look();
            Check(Num(_pc, "voice") > pc + 20, "Voice keeps working after loading a night", $"{Num(_pc, "voice") - pc} packets");
            yield return Wrap(1);
            yield return LeaveNight();
            yield return Both("voice 0");
        }
    }
}
