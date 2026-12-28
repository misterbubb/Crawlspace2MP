using System;

namespace Crawlspace2MP
{
    /// <summary>
    /// Makes a voice sound muffled behind walls and echo in the vents. It works on the samples themselves, because the
    /// Quest version of the game does not come with all of Unity's audio filters. One for each player who talks.
    /// </summary>
    internal sealed class VoiceEffect
    {
        private const float OpenHz = 6500f, MuffledHz = 750f, MuffledVolume = 0.6f;
        private const float RingTime = 0.55f;       // Seconds until the ringing of the metal has faded
        private const float RingDamping = 0.35f;
        private const float RepeatVolume = 0.32f;   // Of each echo from further down the vent, compared to the one before
        private const float Silence = 0.00002f;
        private static readonly float[] RingDelays = { 0.0133f, 0.0191f, 0.0269f, 0.0347f };

        private readonly int _rate;
        private readonly Delay[] _ring = new Delay[RingDelays.Length];
        private readonly Delay _repeat;
        private volatile float _targetMuffle, _targetEcho;
        private float _muffle, _echo, _low1, _low2, _tail;

        private sealed class Delay
        {
            public readonly float[] Samples;
            public readonly float Feedback;
            public int Position;
            public float Damped;

            public Delay(int length, float feedback)
            {
                Samples = new float[Math.Max(1, length)];
                Feedback = feedback;
            }

            public float Next(float input, float damping)
            {
                float output = Samples[Position];
                Damped = output + (Damped - output) * damping;
                Samples[Position] = input + Damped * Feedback;
                if (++Position == Samples.Length) Position = 0;
                return output;
            }
        }

        public VoiceEffect(int sampleRate)
        {
            _rate = sampleRate;
            for (int i = 0; i < _ring.Length; i++)
                _ring[i] = new Delay((int)(RingDelays[i] * sampleRate), (float)Math.Pow(10, -3 * RingDelays[i] / RingTime));
            _repeat = new Delay((int)(0.117f * sampleRate), RepeatVolume);
        }

        /// <summary>Both from 0 to 1. The sound moves there gradually.</summary>
        public void Set(float muffle, float echo)
        {
            _targetMuffle = muffle;
            _targetEcho = echo;
        }

        /// <summary>Runs on Unity's audio thread on PC.</summary>
        public void Process(float[] data)
        {
            float loudest = 0f;
            for (int i = 0; i < data.Length; i++) loudest = Math.Max(loudest, Math.Abs(data[i]));
            bool still = Math.Abs(_low1) < Silence && Math.Abs(_low2) < Silence;
            float step = data.Length / (0.12f * _rate);
            _muffle += (_targetMuffle - _muffle) * Math.Min(1f, step);
            _echo += (_targetEcho - _echo) * Math.Min(1f, step);
            if (loudest < Silence && _tail < Silence && still) return;

            float hertz = OpenHz * (float)Math.Pow(MuffledHz / OpenHz, _muffle);
            float follow = 1f - (float)Math.Exp(-2 * Math.PI * hertz / _rate);
            // An open voice is not filtered at all.
            float filtered = Math.Min(1f, _muffle * 5f);
            float volume = 1f + (MuffledVolume - 1f) * _muffle;
            float tail = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float voice = data[i];
                _low1 += (voice - _low1) * follow;
                _low2 += (_low1 - _low2) * follow;
                voice = (voice + (_low2 - voice) * filtered) * volume;

                float ring = 0f;
                for (int d = 0; d < _ring.Length; d++) ring += _ring[d].Next(voice, RingDamping);
                float wet = ring * 0.25f + _repeat.Next(voice + ring * 0.12f, 0.5f) * 0.55f;
                tail = Math.Max(tail, Math.Abs(wet));
                data[i] = voice * (1f - 0.25f * _echo) + wet * _echo;
            }
            _tail = tail;
            if (Math.Abs(_low1) < Silence) _low1 = 0f;
            if (Math.Abs(_low2) < Silence) _low2 = 0f;
        }

        public void Clear()
        {
            foreach (var delay in _ring) Reset(delay);
            Reset(_repeat);
            _low1 = _low2 = _tail = 0f;

            void Reset(Delay delay)
            {
                Array.Clear(delay.Samples, 0, delay.Samples.Length);
                delay.Damped = 0f;
            }
        }
    }
}
