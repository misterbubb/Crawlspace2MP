using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    // Sparky, Jeff and Smile: everyone has their own. The host's Sparky and Jeff only give the signal to attack.
    public partial class PlayerSync
    {
        private const int Attacks = 2, JeffShows = 4;   // Steps of the game's own monsters

        private EnemyDifMaster _attackTimer;
        private int _hostSparkyStep, _hostJeffStep;
        private Vector3 _jeffShownAt;
        private bool _jeffIsShown, _jeffMoveLogged;

        private void ResetOwnMonsters()
        {
            _attackTimer = null;
            _hostSparkyStep = _hostJeffStep = 0;
            _jeffIsShown = false;
        }

        /// <summary>
        /// Starts the attack of an own monster together with the host's. Only when the host's begins: it goes on for a
        /// while, and somebody who has already got rid of theirs must not get another one right away.
        /// </summary>
        private void FollowAttack(MonoBehaviour monster, GameFieldRef step, ref int hostStep, int newHostStep)
        {
            bool begins = newHostStep == Attacks && hostStep != Attacks;
            hostStep = newHostStep;
            if (!begins || monster == null || step == null || _localIsGhost) return;

            if (_attackTimer == null) _attackTimer = Object.FindObjectOfType<EnemyDifMaster>();
            // As in single player, nobody is attacked in the main room.
            bool safe = _attackTimer != null && _attackTimer.mtc != null && _attackTimer.mtc.isInMainRoom;
            if (safe || (int)step.GetValue(monster) != 1) return;
            step.SetValue(monster, Attacks);
            // Every device also counts down to attacks of its own, for when the host is in the main room.
            if (_attackTimer != null) typeof(EnemyDifMaster).GameField("attackTimerAll")?.SetValue(_attackTimer, 0);
            Plugin.LogDebug($"[Monsters] {monster.GetType().Name} attacks together with the host's");
        }

        private void UpdateOwnMonsters()
        {
            if (_jeff == null || _jeff.jeffBody == null) return;
            if (_localIsGhost)
            {
                // He is switched on in some scenes, and the code that hides him does not run for ghosts.
                if (_jeff.jeffBody.activeSelf) _jeff.jeffBody.SetActive(false);
                if (_jeff.jeffAudio != null) _jeff.jeffAudio.volume = 0f;
                return;
            }

            bool shown = _jeff.jeffBody.activeInHierarchy && JeffStep == JeffShows;
            if (shown && !_jeffIsShown)
            {
                _jeffShownAt = _jeff.transform.position;
                _jeffMoveLogged = false;
                Plugin.LogDebug($"[Monsters] Jeff shows up at {_jeffShownAt}");
            }
            else if (!shown && _jeffIsShown) Plugin.LogDebug("[Monsters] Jeff is gone");
            _jeffIsShown = shown;
            if (!shown) return;

            // The game only sets his speed to 0, and he slides on for a moment.
            NavMeshAgent agent = _jeff.agent;
            if (agent != null && agent.enabled) agent.velocity = Vector3.zero;
            float moved = Vector3.Distance(_jeff.transform.position, _jeffShownAt);
            if (moved < 0.5f || _jeffMoveLogged) return;
            _jeffMoveLogged = true;
            Plugin.Log.LogWarning($"[Monsters] Jeff moved {moved:F1} m while he was showing");
        }

        private int JeffStep => (int)(typeof(jeffBrain).GameField("currentState")?.GetValue(_jeff) ?? 0);

        /// <summary>Flashes of other players help against the own Jeff while he is there, and are not saved up for the next one.</summary>
        private void HandleJeffFlashPacket()
        {
            if (_jeff == null || _localIsGhost || JeffStep != JeffShows) return;
            _isReceivingJeffFlash = true;
            _jeff.onFlash();
            _isReceivingJeffFlash = false;
        }
    }
}
