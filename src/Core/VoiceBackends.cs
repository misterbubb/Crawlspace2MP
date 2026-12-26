using System;
using UnityEngine;
#if !QUEST
using Steamworks;
#endif

namespace Crawlspace2MP
{
    /// <summary>Captures, encodes and decodes speech. Everyone in a lobby uses the same backend.</summary>
    internal interface IVoiceBackend
    {
        /// <summary>Sample rate of decoded audio, or 0 while the backend is not ready.</summary>
        int SampleRate { get; }
        void SetRecording(bool recording);
        /// <summary>The next encoded chunk of local speech, or null when there is nothing to send.</summary>
        byte[] ReadChunk();
        /// <summary>Decodes a received chunk to 16-bit mono PCM, or null when it is not valid.</summary>
        byte[] Decode(byte[] chunk);
    }

#if !QUEST
    /// <summary>Steam Voice, used in Steam lobbies.</summary>
    internal sealed class SteamVoiceBackend : IVoiceBackend
    {
        private int _sampleRate;

        public int SampleRate
        {
            get
            {
                if (_sampleRate == 0 && SteamClient.IsValid)
                {
                    try
                    {
                        _sampleRate = (int)SteamUser.OptimalSampleRate;
                        if (_sampleRate == 0) _sampleRate = 24000;
                        Plugin.LogDebug($"[Voice] Steam rate={_sampleRate}, Unity rate={AudioSettings.outputSampleRate}");
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogError($"[Voice] Sample rate error: {ex.Message}");
                        _sampleRate = 24000;
                    }
                }
                return _sampleRate;
            }
        }

        public void SetRecording(bool recording) => SteamUser.VoiceRecord = recording;
        public byte[] ReadChunk() => SteamUser.HasVoiceData ? SteamUser.ReadVoiceDataBytes() : null;

        public byte[] Decode(byte[] chunk)
        {
            using (var ms = new System.IO.MemoryStream())
                return SteamUser.DecompressVoice(chunk, ms) > 0 ? ms.ToArray() : null;
        }
    }
#endif

    /// <summary>
    /// Unity microphone plus ADPCM, used where Steam is not available. The microphone records into a looping
    /// clip and is left running for the rest of the game once it has started: on Quest, stopping and
    /// destroying a recording was the last thing the diagnostics probe did before a native crash.
    /// </summary>
    internal sealed class MicrophoneVoiceBackend : IVoiceBackend
    {
        public const int Rate = 16000;
        private const int ChunkSamples = Rate / 25; // 40 ms
        private const float OpenLevel = 0.012f;
        private const int HangoverChunks = 10;

        private static AudioClip _clip;
        private static float _nextStartAttempt;
        private bool _recording;
        private int _readPosition;
        private int _hangover;
        private readonly float[] _block = new float[ChunkSamples];
#if QUEST
        private static QuestFloats _gameBlock;
        private const string Guard = "microphone";
        private const int ChunksUntilProven = 250; // 10 seconds
        private static int _chunksRead;
        private static bool _askedPermission, _gaveUp;
#endif
        /// <summary>Loudest sample recorded so far, 0 to 1. Tells a silent microphone from a quiet room in tests.</summary>
        internal static float Loudest;

        public int SampleRate => Rate;

        public void SetRecording(bool recording)
        {
            _recording = recording;
            if (recording && _clip != null) _readPosition = Microphone.GetPosition(null);
        }

        public byte[] ReadChunk()
        {
            if (!_recording || !EnsureStarted()) return null;
            int available = Microphone.GetPosition(null) - _readPosition;
            if (available < 0) available += _clip.samples;
            if (available < ChunkSamples) return null;
            if (available > Rate / 2)
            {
                // A scene load stalled us. Skip to the present instead of sending old speech.
                _readPosition = Microphone.GetPosition(null);
                return null;
            }

#if QUEST
            if (_gameBlock == null) _gameBlock = new QuestFloats(ChunkSamples);
            _gameBlock.Read(_clip, _readPosition, _block);
            if (++_chunksRead == ChunksUntilProven) CrashGuard.Leave(Guard);
#else
            _clip.GetData(_block, _readPosition);
#endif
            _readPosition = (_readPosition + ChunkSamples) % _clip.samples;

            var pcm = new short[ChunkSamples];
            float energy = 0f;
            for (int i = 0; i < ChunkSamples; i++)
            {
                float sample = _block[i];
                energy += sample * sample;
                if (sample > Loudest) Loudest = sample;
                pcm[i] = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
            }
            // A test has nobody talking, so it sends whatever the microphone hears.
            if (Mathf.Sqrt(energy / ChunkSamples) >= OpenLevel || TestMode.Auto) _hangover = HangoverChunks;
            else if (_hangover-- <= 0) { _hangover = 0; return null; }
            return Adpcm.Encode(pcm);
        }

        public byte[] Decode(byte[] chunk)
        {
            short[] pcm = Adpcm.Decode(chunk);
            if (pcm == null) return null;
            var bytes = new byte[pcm.Length * 2];
            Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private bool EnsureStarted()
        {
            if (_clip != null) return true;
#if QUEST
            if (_gaveUp) return false;
#endif
            if (Time.realtimeSinceStartup < _nextStartAttempt) return false;
            _nextStartAttempt = Time.realtimeSinceStartup + 2f;
#if QUEST
            const string permission = "android.permission.RECORD_AUDIO";
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
            {
                // Ask once. Somebody who says no can still listen, and can allow it later in the headset's settings.
                if (_askedPermission) return false;
                _askedPermission = true;
                Plugin.Log.LogInfo("[Voice] Asking for microphone permission");
                UnityEngine.Android.Permission.RequestUserPermission(permission);
                return false;
            }
            if (!CrashGuard.Enter(Guard)) { _gaveUp = true; return false; }
#endif
            Plugin.Log.LogInfo("[Voice] Starting microphone");
            _clip = Microphone.Start(null, true, 1, Rate);
            if (_clip == null)
            {
                Plugin.Log.LogWarning("[Voice] The microphone could not be started");
#if QUEST
                CrashGuard.Leave(Guard);
#endif
                return false;
            }
#if QUEST
            // Keep the clip alive on the game's side too; nothing else there references it.
            _clip.hideFlags = HideFlags.HideAndDontSave;
#endif
            _readPosition = 0;
            Plugin.Log.LogInfo($"[Voice] Microphone running at {_clip.frequency} Hz, {_clip.channels} channel(s)");
            return true;
        }
    }

    /// <summary>
    /// IMA ADPCM, 4 bits per sample. Every chunk carries its own starting state, so a lost packet costs
    /// only itself. A 40 ms chunk at 16 kHz is 324 bytes.
    /// </summary>
    internal static class Adpcm
    {
        private static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8 };
        private static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
            130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166,
            1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845,
            8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };

        public static byte[] Encode(short[] pcm)
        {
            int predictor = pcm.Length > 0 ? pcm[0] : 0;
            int index = StartIndex(pcm);
            var output = new byte[4 + (pcm.Length + 1) / 2];
            output[0] = (byte)predictor;
            output[1] = (byte)(predictor >> 8);
            output[2] = (byte)index;
            for (int i = 0; i < pcm.Length; i++)
            {
                int step = StepTable[index];
                int difference = pcm[i] - predictor;
                int code = 0;
                if (difference < 0) { code = 8; difference = -difference; }
                if (difference >= step) { code |= 4; difference -= step; }
                if (difference >= step >> 1) { code |= 2; difference -= step >> 1; }
                if (difference >= step >> 2) code |= 1;
                Advance(code, ref predictor, ref index);
                output[4 + i / 2] |= (byte)((i & 1) == 0 ? code : code << 4);
            }
            return output;
        }

        public static short[] Decode(byte[] chunk)
        {
            if (chunk == null || chunk.Length < 5 || chunk.Length > 8192 || chunk[2] >= StepTable.Length) return null;
            int predictor = (short)(chunk[0] | (chunk[1] << 8));
            int index = chunk[2];
            var pcm = new short[(chunk.Length - 4) * 2];
            for (int i = 0; i < pcm.Length; i++)
            {
                int code = (i & 1) == 0 ? chunk[4 + i / 2] & 15 : chunk[4 + i / 2] >> 4;
                Advance(code, ref predictor, ref index);
                pcm[i] = (short)predictor;
            }
            return pcm;
        }

        // Start near the chunk's real slope so its first milliseconds are not muffled.
        private static int StartIndex(short[] pcm)
        {
            int count = Math.Min(pcm.Length - 1, 32), sum = 0;
            if (count <= 0) return 0;
            for (int i = 0; i < count; i++) sum += Math.Abs(pcm[i + 1] - pcm[i]);
            int average = sum / count, index = 0;
            while (index < StepTable.Length - 1 && StepTable[index] < average) index++;
            return index;
        }

        private static void Advance(int code, ref int predictor, ref int index)
        {
            int step = StepTable[index];
            int delta = step >> 3;
            if ((code & 4) != 0) delta += step;
            if ((code & 2) != 0) delta += step >> 1;
            if ((code & 1) != 0) delta += step >> 2;
            predictor += (code & 8) != 0 ? -delta : delta;
            predictor = Math.Max(short.MinValue, Math.Min(short.MaxValue, predictor));
            index = Math.Max(0, Math.Min(StepTable.Length - 1, index + IndexTable[code & 7]));
        }
    }
}
