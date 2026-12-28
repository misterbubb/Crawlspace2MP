using System;
using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    public class VoiceChat
    {
        public const byte PACKET_VOICE = 200;

        public bool Enabled { get; set; } = true;
        public bool PushToTalk { get; set; } = false;
        public float MicrophoneVolume { get; set; } = 1f;
        public float ReceiveGainDb { get; private set; } = 0f;
        public bool ReceiveMuted { get; private set; } = false;
        public float ReceiveVolume => ReceiveMuted ? 0f : Mathf.Pow(10f, Mathf.Clamp(ReceiveGainDb, -18f, 12f) / 20f);
        public string ReceiveGainLabel => ReceiveMuted ? "MUTE" :
            (ReceiveGainDb > 0f ? $"+{Mathf.RoundToInt(ReceiveGainDb)} dB" : $"{Mathf.RoundToInt(ReceiveGainDb)} dB");
        public float MaxDistance { get; set; } = 30f;
        public float MinDistance { get; set; } = 2f;

        private bool _isRecording = false;
        private INetworkTransport _network;
        private Dictionary<int, VoicePlayer> _voicePlayers = new Dictionary<int, VoicePlayer>();
        private readonly HashSet<int> _loggedVoicePeers = new HashSet<int>();
        private readonly HashSet<int> _loggedSuppressedGhostPeers = new HashSet<int>();
        private readonly HashSet<int> _suppressedAudioPeers = new HashSet<int>();
        private IVoiceBackend _backend;
        private float _nextListen;
        private PacketWriter _writer = new PacketWriter(1024 * 24);

        /// <summary>Players that this player does not want to hear, until the game is closed.</summary>
        private static readonly HashSet<ulong> MutedPlayers = new HashSet<ulong>();

        public bool IsMuted(ulong playerId) => MutedPlayers.Contains(playerId);

        public void SetMuted(ulong playerId, bool muted)
        {
            if (playerId == 0) return;
            if (!muted) MutedPlayers.Remove(playerId);
            else if (MutedPlayers.Add(playerId))
                foreach (var voice in _voicePlayers)
                    if (voice.Value != null && _network.GetPeerPlayerId(voice.Key) == playerId) voice.Value.ClearQueuedAudio();
        }

        public void StepReceiveGain(int direction)
        {
            if (direction == 0) return;
            if (direction > 0)
            {
                if (ReceiveMuted)
                {
                    ReceiveMuted = false;
                    ReceiveGainDb = -18f;
                }
                else
                    ReceiveGainDb = Mathf.Min(12f, ReceiveGainDb + 2f);
                return;
            }

            if (ReceiveMuted) return;
            if (ReceiveGainDb <= -18f)
                ReceiveMuted = true;
            else
                ReceiveGainDb = Mathf.Max(-18f, ReceiveGainDb - 2f);
        }

        public void Initialize(INetworkTransport network)
        {
            _network = network;
            _backend = new MicrophoneVoiceBackend();
        }

        public void Update()
        {
            if (_network == null || !_network.IsConnected) return;
            if (_backend.SampleRate == 0) return;
            UpdateRecording();
            UpdateVoicePlayerPositions();
        }

        private void UpdateRecording()
        {
            bool shouldRecord = Enabled && !PushToTalk;

            if (shouldRecord && !_isRecording)
            {
                _backend.SetRecording(true);
                _isRecording = true;
            }
            else if (!shouldRecord && _isRecording)
            {
                _backend.SetRecording(false);
                _isRecording = false;
            }

            if (_isRecording)
            {
                byte[] compressed = _backend.ReadChunk();
                if (compressed != null && compressed.Length > 0)
                {
                    _writer.Reset();
                    _writer.Put(PACKET_VOICE);
                    _writer.Put(MPManager.Instance?.PlayerSync?.IsLocalGhost ?? false);
                    _writer.Put(Mathf.Clamp(MicrophoneVolume, 0f, 2f));
                    _writer.Put(compressed.Length);
                    for (int i = 0; i < compressed.Length; i++)
                        _writer.Put(compressed[i]);
                    _network.SendToAll(_writer.GetBytes(), false);
                    PacketsSent++;
                }
            }
        }

        internal static int PacketsSent, PacketsReceived;

        public void OnVoiceDataReceived(int peerId, PacketReader reader)
        {
            PacketsReceived++;
            if (MutedPlayers.Contains(_network.GetPeerPlayerId(peerId))) return;
            if (_backend.SampleRate == 0) return;

            bool senderIsGhost = reader.GetBool();
            var playerSync = MPManager.Instance?.PlayerSync;
            if (senderIsGhost && playerSync != null && !playerSync.GhostVoiceToLivingEnabled && !playerSync.IsLocalGhost)
            {
                if (_suppressedAudioPeers.Add(peerId) && _voicePlayers.TryGetValue(peerId, out var mutedGhost) && mutedGhost != null)
                    mutedGhost.ClearQueuedAudio();
                if (_loggedSuppressedGhostPeers.Add(peerId))
                    Plugin.LogDebug($"[Voice] Suppressed ghost speech from peer {peerId} for living player (ghosts-only policy)");
                return;
            }

            float remoteMicrophoneVolume = Mathf.Clamp(reader.GetFloat(), 0f, 2f);
            int len = reader.GetInt();
            if (len <= 0 || len > 20000 || len > reader.AvailableBytes) return;
            byte[] compressed = reader.GetBytes(len);

            {
                byte[] pcm = _backend.Decode(compressed);
                if (pcm != null)
                {
                    if (!_voicePlayers.TryGetValue(peerId, out var vp))
                    {
                        vp = CreateVoicePlayer(peerId);
                        _voicePlayers[peerId] = vp;
                    }
                    if (vp != null)
                    {
                        vp.Volume = ReceiveVolume;
                        vp.QueueAudio(pcm, _backend.SampleRate, remoteMicrophoneVolume);
                        if (_loggedVoicePeers.Add(peerId))
                            Plugin.LogDebug($"[Voice] First decoded audio queued from peer {peerId}: mic={Mathf.RoundToInt(remoteMicrophoneVolume * 100f)}%, hear={ReceiveGainLabel}, pcmBytes={pcm.Length}");
                    }
                }
            }
        }

        private VoicePlayer CreateVoicePlayer(int peerId)
        {
            var go = new GameObject($"VoicePlayer_{peerId}");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var vp = ModBehaviour.Attach<VoicePlayer>(go);
            vp.PeerId = peerId;
            vp.MinDistance = MinDistance;
            vp.MaxDistance = MaxDistance;
            return vp;
        }

        private void UpdateVoicePlayerPositions()
        {
            var ps = MPManager.Instance?.PlayerSync;
            if (ps == null) return;

            bool listen = Time.realtimeSinceStartup >= _nextListen;
            if (listen) _nextListen = Time.realtimeSinceStartup + 0.12f;

            List<int> dead = null;
            foreach (var kvp in _voicePlayers)
            {
                if (kvp.Value == null || kvp.Value.gameObject == null)
                {
                    if (dead == null) dead = new List<int>();
                    dead.Add(kvp.Key);
                    continue;
                }
                if (!ps.GhostVoiceToLivingEnabled && !ps.IsLocalGhost && ps.IsRemotePlayerGhost(kvp.Key))
                {
                    if (_suppressedAudioPeers.Add(kvp.Key))
                        kvp.Value.ClearQueuedAudio();
                    continue;
                }
                _suppressedAudioPeers.Remove(kvp.Key);
                Vector3? pos = ps.GetRemotePlayerPosition(kvp.Key);
                if (pos.HasValue) kvp.Value.transform.position = pos.Value;
                kvp.Value.Volume = ReceiveVolume;
                if (listen) kvp.Value.Listen(pos, ps.IsRemotePlayerGhost(kvp.Key));
            }
            if (dead != null)
                foreach (int id in dead) _voicePlayers.Remove(id);
        }

        public void OnPeerDisconnected(int peerId)
        {
            _loggedVoicePeers.Remove(peerId);
            _loggedSuppressedGhostPeers.Remove(peerId);
            _suppressedAudioPeers.Remove(peerId);
            if (_voicePlayers.TryGetValue(peerId, out var vp))
            {
                if (vp != null && vp.gameObject != null)
                    UnityEngine.Object.Destroy(vp.gameObject);
                _voicePlayers.Remove(peerId);
            }
        }

        public void Cleanup()
        {
            if (_isRecording)
            {
                _backend.SetRecording(false);
                _isRecording = false;
            }
            foreach (var vp in _voicePlayers.Values)
                if (vp != null && vp.gameObject != null)
                    UnityEngine.Object.Destroy(vp.gameObject);
            _voicePlayers.Clear();
            _loggedVoicePeers.Clear();
            _loggedSuppressedGhostPeers.Clear();
            _suppressedAudioPeers.Clear();
        }
    }

    /// <summary>
    /// Plays voice audio at a 3D position with proper sample rate conversion.
    /// Uses a streaming ring buffer with resampling from the voice backend's rate to Unity's rate.
    /// </summary>
    public class VoicePlayer : ModBehaviour
    {
        public int PeerId { get; set; }
        public float Volume
        {
            get => _receiveVolume;
            set => _receiveVolume = Mathf.Clamp(value, 0f, 4f);
        }
        public float MinDistance { get; set; } = 2f;
        public float MaxDistance { get; set; } = 30f;

        private AudioSource _audioSource;
        private float _receiveVolume = 1f;

        private VoiceEffect _effect;

        // Holds samples that are already at the playback rate
        private float[] _ringBuffer;
        private volatile int _writePos = 0;
        private volatile int _readPos = 0;
        private volatile int _samplesAvailable = 0;
        private readonly object _lock = new object();

        private int _bufferSize;
        private int _outputRate;

        private float _resampleStep;
        private float _resampleFrac = 0f;

        private const int JITTER_MS = 20; // Milliseconds
        // Speech piles up while a night loads. Beyond the first limit, all but the newest part is skipped.
        private const int MaxQueuedMs = 280, KeepQueuedMs = 80;
        private int _jitterSamples;
        private bool _playing = false;
        private float _silenceTimer = 0f;

        protected override void Awake()
        {
#if QUEST
            _outputRate = MicrophoneVoiceBackend.Rate;
#else
            _outputRate = AudioSettings.outputSampleRate;
#endif
            _bufferSize = _outputRate * 2; // 2 seconds
            _ringBuffer = new float[_bufferSize];
            _jitterSamples = _outputRate * JITTER_MS / 1000;
            _effect = new VoiceEffect(_outputRate);

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.spatialBlend = 1f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
            _audioSource.minDistance = MinDistance;
            _audioSource.maxDistance = MaxDistance;
            _audioSource.loop = true;
            _audioSource.playOnAwake = false;
            _audioSource.volume = 1f;
            _audioSource.dopplerLevel = 0f;
            _audioSource.priority = 0;

#if QUEST
            // A streaming clip would call back into the mod from Unity's audio thread. On IL2CPP it is safer
            // to fill a looping clip from Update, slightly ahead of where it is playing.
            _audioSource.clip = AudioClip.Create($"Voice_{PeerId}", _outputRate * ClipSeconds, 1, _outputRate, false);
#else
            // A short clip keeps the delay low
            var clip = AudioClip.Create(
                $"Voice_{PeerId}", 1024, 1, _outputRate, true, OnAudioRead);
            _audioSource.clip = clip;
#endif
            _audioSource.Play();
        }

        /// <summary>
        /// Queue decoded speech (16-bit signed mono at the given sample rate).
        /// Resamples to Unity's output rate before storing in the ring buffer.
        /// </summary>
        public void QueueAudio(byte[] pcm, int inputRate, float inputVolume = 1f)
        {
            if (pcm == null || pcm.Length < 2) return;

            inputVolume = Mathf.Clamp(inputVolume, 0f, 2f);
            _resampleStep = (float)inputRate / _outputRate;
            int inputSamples = pcm.Length / 2;

            float[] input = new float[inputSamples];
            for (int i = 0; i < inputSamples; i++)
            {
                short s = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8));
                input[i] = Mathf.Clamp(s / 32768f * inputVolume, -1f, 1f);
            }

            lock (_lock)
            {
                while (_resampleFrac < inputSamples - 1)
                {
                    int idx = (int)_resampleFrac;
                    float frac = _resampleFrac - idx;

                    float sample;
                    if (idx + 1 < inputSamples)
                        sample = input[idx] * (1f - frac) + input[idx + 1] * frac;
                    else
                        sample = input[idx];

                    _ringBuffer[_writePos] = sample;
                    _writePos = (_writePos + 1) % _bufferSize;
                    if (_samplesAvailable < _bufferSize)
                        _samplesAvailable++;

                    _resampleFrac += _resampleStep;
                }
                // Carried over to the next packet
                _resampleFrac -= (int)_resampleFrac;
                if (_resampleFrac < 0) _resampleFrac = 0;

                if (_samplesAvailable > _outputRate * MaxQueuedMs / 1000)
                {
                    _samplesAvailable = _outputRate * KeepQueuedMs / 1000;
                    _readPos = (_writePos - _samplesAvailable + _bufferSize) % _bufferSize;
                }
            }

            _silenceTimer = 0f;
        }

        public void ClearQueuedAudio()
        {
            lock (_lock)
            {
                if (_ringBuffer != null) Array.Clear(_ringBuffer, 0, _ringBuffer.Length);
                _readPos = 0;
                _writePos = 0;
                _samplesAvailable = 0;
                _playing = false;
                _resampleFrac = 0f;
                _effect?.Clear();
            }
            _silenceTimer = 0f;
        }

        /// <summary>Works out how the walls and vents between the two players change the voice. Ghosts are heard clearly.</summary>
        internal void Listen(Vector3? speaker, bool ghost)
        {
            var ears = Camera.main;
            if (ears == null || !speaker.HasValue) return;
            var sound = ghost ? Vector2.zero : VoiceSurroundings.Between(speaker.Value, ears.transform.position);
            _effect.Set(sound.x, sound.y);
        }

        /// <summary>
        /// The next samples to play. Unity's audio thread asks for them on PC, and <see cref="FeedClip"/> on Quest.
        /// </summary>
        private void OnAudioRead(float[] data)
        {
            lock (_lock)
            {
                if (!_playing && _samplesAvailable >= _jitterSamples) _playing = true;
                for (int i = 0; i < data.Length; i++)
                {
                    if (_playing && _samplesAvailable > 0)
                    {
                        data[i] = _ringBuffer[_readPos];
                        _readPos = (_readPos + 1) % _bufferSize;
                        _samplesAvailable--;
                    }
                    else
                    {
                        data[i] = 0f;
                        _playing = false;
                    }
                }
                // Also without speech, so that an echo can fade out.
                _effect.Process(data);
            }
            for (int i = 0; i < data.Length; i++) data[i] = SoftLimit(data[i] * _receiveVolume);
        }

#if QUEST
        // The clip plays in a loop by itself, also while the game stands still to load a night. So that it cannot repeat
        // what was said, everything that has been played is wiped, and the loop is longer than loading takes.
        private const int ClipSeconds = 10;
        private const int FeedBlock = 160;          // 10 ms
        private const int FeedAheadMs = 90;
        private readonly VoiceLoop _loop = new VoiceLoop(MicrophoneVoiceBackend.Rate * ClipSeconds, FeedBlock, MicrophoneVoiceBackend.Rate * FeedAheadMs / 1000);
        private readonly float[] _feed = new float[FeedBlock];
        private static readonly float[] Nothing = new float[FeedBlock];
        private static QuestFloats _gameFeed;

        private void FeedClip()
        {
            var clip = _audioSource != null ? _audioSource.clip : null;
            if (clip == null) return;
            if (_gameFeed == null) _gameFeed = new QuestFloats(FeedBlock);
            int play = _audioSource.timeSamples;
            while (_loop.NextToWipe(play, out int old)) _gameFeed.Write(clip, old, Nothing);
            while (_loop.NextToFill(play, out int next))
            {
                OnAudioRead(_feed);
                _gameFeed.Write(clip, next, _feed);
            }
        }
#endif

        private static float SoftLimit(float sample)
        {
            const float knee = 0.95f;
            const float kneeWidth = 0.05f;
            float magnitude = Mathf.Abs(sample);
            if (magnitude <= knee) return sample;

            float over = magnitude - knee;
            float limited = knee + kneeWidth * (over / (over + kneeWidth));
            return sample < 0f ? -limited : limited;
        }

        protected override void Update()
        {
            if (_audioSource != null)
            {
                _audioSource.minDistance = MinDistance;
                _audioSource.maxDistance = MaxDistance;
            }
#if QUEST
            FeedClip();
#endif

            // After a second of silence, start fresh instead of playing old audio
            _silenceTimer += Time.deltaTime;
            if (_silenceTimer > 1f)
            {
                lock (_lock)
                {
                    _samplesAvailable = 0;
                    _readPos = _writePos;
                    _playing = false;
                }
            }
        }

        protected override void OnDestroy()
        {
            if (_audioSource != null)
            {
                _audioSource.Stop();
                if (_audioSource.clip != null) Destroy(_audioSource.clip);
            }
        }
    }
}
