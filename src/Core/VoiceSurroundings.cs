using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crawlspace2MP
{
    /// <summary>What is between two players, and what they are in: decides how a voice sounds.</summary>
    internal static class VoiceSurroundings
    {
        private const float Spread = 0.3f;          // Around a corner, some of the lines get through before others
        private const float FarAway = 12f;          // From here on, walls muffle as much as they can
        private const float SpeakerEcho = 0.75f, ListenerEcho = 0.35f;

        private static readonly Vector3[] Offsets =
        {
            Vector3.zero, new Vector3(Spread, 0f, 0f), new Vector3(-Spread, 0f, 0f), new Vector3(0f, 0f, Spread), new Vector3(0f, 0f, -Spread)
        };

        /// <summary>Muffle and echo, both from 0 to 1.</summary>
        public static Vector2 Between(Vector3 speaker, Vector3 listener)
        {
            float muffle = 0f;
            float distance = Vector3.Distance(speaker, listener);
            // What the player can climb on is what sound has to get through.
            var body = GorillaPlayer.Instance;
            if (body != null && distance > 0.8f)
            {
                int walls = body.locomotionEnabledLayers.value, blocked = 0;
                foreach (var offset in Offsets)
                    if (Physics.Linecast(listener, speaker + offset, walls, QueryTriggerInteraction.Ignore)) blocked++;
                muffle = (float)blocked / Offsets.Length * Mathf.Lerp(0.6f, 1f, distance / FarAway);
            }

            float echo = 0f;
            if (SceneManager.GetActiveScene().name.StartsWith("Night"))
            {
                if (!MainRoom.Contains(speaker)) echo = SpeakerEcho;
                else if (!MainRoom.Contains(listener)) echo = ListenerEcho;
                // From further away, more of what arrives has bounced off the metal.
                echo = Mathf.Clamp01(echo * Mathf.Lerp(0.8f, 1.3f, distance / FarAway));
            }
            return new Vector2(muffle, echo);
        }
    }
}
