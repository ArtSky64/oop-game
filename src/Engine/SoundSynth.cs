using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace SubZeroProtocol.Engine
{
    /// <summary>
    /// Procedural 16-bit PCM WAV synthesizer so the game has crisp horror audio with zero external assets.
    /// </summary>
    public class SoundSynth
    {
        private readonly Dictionary<string, SoundPlayer> _players = new Dictionary<string, SoundPlayer>();
        private readonly Dictionary<string, DateTime> _lastPlayed = new Dictionary<string, DateTime>();
        private readonly Random _rng = new Random(42);
        public bool Muted { get; set; }

        public SoundSynth()
        {
            BuildClip("gunshot", 0.16f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 28.0);
                float bang = ((float)_rng.NextDouble() * 2f - 1f) * 0.85f + (float)Math.Sin(2 * Math.PI * (140 - t * 500) * t) * 0.6f;
                return bang * env;
            });

            BuildClip("explosion", 0.45f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 7.5);
                float rumble = ((float)_rng.NextDouble() * 2f - 1f) * 0.9f + (float)Math.Sin(2 * Math.PI * (65 - t * 60) * t) * 0.7f;
                return rumble * env;
            });

            BuildClip("step", 0.06f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 55.0);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.25f * env;
            });

            BuildClip("splash", 0.14f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 16.0);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.45f * env;
            });

            BuildClip("door_creak", 0.18f, (t, dur) =>
            {
                float env = (1f - t / dur);
                float freq = 220f + (float)Math.Sin(t * 25f) * 40f;
                return (float)Math.Sin(2 * Math.PI * freq * t) * 0.3f * env;
            });

            BuildClip("door_hit", 0.12f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 24.0);
                return (float)Math.Sin(2 * Math.PI * 110f * t) * 0.7f * env;
            });

            BuildClip("door_break", 0.28f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 12.0);
                return (((float)_rng.NextDouble() * 2f - 1f) * 0.8f + (float)Math.Sin(2 * Math.PI * 95f * t) * 0.4f) * env;
            });

            BuildClip("barricade", 0.16f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 20.0);
                return (float)Math.Sin(2 * Math.PI * 180f * t) * 0.55f * env;
            });

            BuildClip("loot", 0.18f, (t, dur) =>
            {
                float env = 1f - t / dur;
                float f = t < 0.08f ? 520f : 780f;
                return (float)Math.Sin(2 * Math.PI * f * t) * 0.35f * env;
            });

            BuildClip("enemy_hit", 0.09f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 32.0);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.4f * env;
            });

            BuildClip("player_hit", 0.18f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 15.0);
                return (float)Math.Sin(2 * Math.PI * (180f - t * 300f) * t) * 0.7f * env;
            });

            BuildClip("siren_emp", 0.48f, (t, dur) =>
            {
                float env = (1f - t / dur);
                float freq = 950f - t * 1100f + (float)Math.Sin(t * 60f) * 90f;
                return (float)Math.Sin(2 * Math.PI * Math.Max(120f, freq) * t) * 0.5f * env;
            });

            BuildClip("amalgam_roar", 0.38f, (t, dur) =>
            {
                float env = (1f - t / dur * 0.7f);
                return ((float)Math.Sin(2 * Math.PI * (85f - t * 40f) * t) * 0.6f + ((float)_rng.NextDouble() * 2f - 1f) * 0.35f) * env;
            });

            BuildClip("lurker_hiss", 0.25f, (t, dur) =>
            {
                float env = (1f - t / dur);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.5f * env;
            });

            BuildClip("crawler_leap", 0.22f, (t, dur) =>
            {
                float env = (1f - t / dur);
                return (float)Math.Sin(2 * Math.PI * (420f + t * 800f) * t) * 0.45f * env;
            });

            BuildClip("spit", 0.14f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 20.0);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.45f * env;
            });

            BuildClip("spore_burst", 0.30f, (t, dur) =>
            {
                float env = (float)Math.Exp(-t * 9.0);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.65f * env;
            });

            BuildClip("flare", 0.20f, (t, dur) =>
            {
                float env = (1f - t / dur);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.35f * env;
            });

            BuildClip("valve_hiss", 0.30f, (t, dur) =>
            {
                float env = (1f - t / dur);
                return ((float)_rng.NextDouble() * 2f - 1f) * 0.4f * env;
            });

            BuildClip("elevator", 0.42f, (t, dur) =>
            {
                float env = (float)Math.Sin(Math.PI * t / dur);
                return (float)Math.Sin(2 * Math.PI * 130f * t) * 0.4f * env;
            });
        }

        private void BuildClip(string name, float durationSec, Func<float, float, float> sampleFn)
        {
            const int sampleRate = 22050;
            int numSamples = (int)(sampleRate * durationSec);
            byte[] wav = new byte[44 + numSamples * 2];

            // RIFF WAV header
            WriteAscii(wav, 0, "RIFF");
            WriteInt32(wav, 4, 36 + numSamples * 2);
            WriteAscii(wav, 8, "WAVE");
            WriteAscii(wav, 12, "fmt ");
            WriteInt32(wav, 16, 16);
            WriteInt16(wav, 20, 1); // PCM
            WriteInt16(wav, 22, 1); // Mono
            WriteInt32(wav, 24, sampleRate);
            WriteInt32(wav, 28, sampleRate * 2);
            WriteInt16(wav, 32, 2);
            WriteInt16(wav, 34, 16);
            WriteAscii(wav, 36, "data");
            WriteInt32(wav, 40, numSamples * 2);

            for (int i = 0; i < numSamples; i++)
            {
                float t = (float)i / sampleRate;
                float s = sampleFn(t, durationSec);
                if (s > 1f) s = 1f;
                if (s < -1f) s = -1f;
                short val = (short)(s * 24000f);
                wav[44 + i * 2] = (byte)(val & 0xFF);
                wav[44 + i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }

            try
            {
                MemoryStream ms = new MemoryStream(wav);
                SoundPlayer player = new SoundPlayer(ms);
                player.Load();
                _players[name] = player;
            }
            catch { }
        }

        public void Play(string name)
        {
            if (Muted) return;
            SoundPlayer player;
            if (!_players.TryGetValue(name, out player)) return;

            DateTime now = DateTime.UtcNow;
            DateTime last;
            if (_lastPlayed.TryGetValue(name, out last))
            {
                double minMs = (name == "step" || name == "splash") ? 180.0 : 60.0;
                if ((now - last).TotalMilliseconds < minMs) return;
            }
            _lastPlayed[name] = now;

            try
            {
                player.Play();
            }
            catch { }
        }

        private static void WriteAscii(byte[] buf, int offset, string text)
        {
            for (int i = 0; i < text.Length; i++) buf[offset + i] = (byte)text[i];
        }

        private static void WriteInt32(byte[] buf, int offset, int v)
        {
            buf[offset] = (byte)(v & 0xFF);
            buf[offset + 1] = (byte)((v >> 8) & 0xFF);
            buf[offset + 2] = (byte)((v >> 16) & 0xFF);
            buf[offset + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteInt16(byte[] buf, int offset, short v)
        {
            buf[offset] = (byte)(v & 0xFF);
            buf[offset + 1] = (byte)((v >> 8) & 0xFF);
        }
    }
}
