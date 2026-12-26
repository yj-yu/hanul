using System.Buffers.Binary;
using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private enum PulsePart { Heart, Ridge, Choir }
    private PulseVoice? _pulseHeart, _pulseRidge, _pulseChoir;

    // Pause with the scene tree, but keep singing while the campaign clock is stopped.
    // These three short samples belong to this field only, never to a saved world.
    private sealed partial class PulseVoice : AudioStreamPlayer
    {
        public bool Heart { get; init; }
        private float _level;

        public override void _Ready()
        {
            Finished += Silence;
            SetProcess(false);
        }

        public void Begin()
        {
            _level = float.NaN;
            Tune();
            Play();
            SetProcess(true);
        }

        public void Silence()
        {
            Stop();
            SetProcess(false);
        }

        public override void _Process(double delta) => Tune();

        private void Tune()
        {
            float level = Heart ? GameAudio.VolumeDb : GameAudio.MusicVolume;
            if (level == _level) return;
            _level = level;
            VolumeDb = level - 4f;
        }
    }

    private void PlayPulseSong(bool? answer)
    {
        StopPulseSong();
        if (!IsInsideTree() || GameOptions.MasterVolume == 0 ||
            (DisplayServer.GetName() == "headless" && AudioServer.GetDriverName() == "Dummy")) return;

        if (answer != true && GameOptions.EffectsVolume > 0)
            (_pulseHeart ??= MakePulseVoice(PulsePart.Heart)).Begin();
        if (answer == false || GameOptions.MusicVolume == 0) return;
        if (answer == true) (_pulseChoir ??= MakePulseVoice(PulsePart.Choir)).Begin();
        else (_pulseRidge ??= MakePulseVoice(PulsePart.Ridge)).Begin();
    }

    private PulseVoice MakePulseVoice(PulsePart part)
    {
        var player = new PulseVoice
        {
            Heart = part == PulsePart.Heart,
            Bus = "Master",
            ProcessMode = Node.ProcessModeEnum.Pausable,
            Stream = WeavePulseSong(part)
        };
        AddChild(player);
        return player;
    }

    private void StopPulseSong()
    {
        _pulseHeart?.Silence();
        _pulseRidge?.Silence();
        _pulseChoir?.Silence();
    }

    // Original D–F–A (down a sixth) call. Mono 16-bit PCM, at most 300 KiB
    // for all three parts together, half that on the low graphics path.
    private static AudioStreamWav WeavePulseSong(PulsePart part)
    {
        int rate = GameOptions.LowGraphics ? 8000 : 16000;
        float duration = part switch { PulsePart.Heart => 1f, PulsePart.Ridge => 2.6f, _ => 6f };
        float[] mix = new float[(int)(duration * rate)];
        const float d = 146.832f, f = 174.614f, a = 110f;

        if (part == PulsePart.Heart)
        {
            Thump(0.275f, 81f, 0.53f);
            Thump(0.615f, 95f, 0.39f);
        }
        else if (part == PulsePart.Ridge)
        {
            Call(0.79f, d * 2, 0.28f);
            Call(1.14f, f * 2, 0.23f);
            Call(1.56f, a * 2, 0.26f);
        }
        else
        {
            // A lone voice, then two more join just off the beat. Leave beat eight empty.
            Hum(0.00f, 0.82f, d, 0.29f);
            Hum(0.68f, 0.81f, f, 0.26f);
            Hum(1.33f, 1.13f, a, 0.25f);
            Hum(1.42f, 1.18f, d * 1.5f, 0.12f);
            Hum(2.32f, 2.93f, d * 0.5f, 0.16f);
            Hum(2.40f, 0.79f, d, 0.22f);
            Hum(2.45f, 0.81f, d * 2.006f, 0.10f);
            Hum(3.06f, 0.77f, f, 0.22f);
            Hum(3.14f, 0.77f, a * 1.994f, 0.13f);
            Hum(3.70f, 1.52f, a * 2, 0.16f);
            Hum(3.78f, 1.47f, d * 0.998f, 0.23f);
        }

        byte[] pcm = new byte[mix.Length * 2];
        for (int i = 0; i < mix.Length; ++i)
        {
            short sample = (short)(Math.Clamp(mix[i], -1f, 1f) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2 * i), sample);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = pcm };

        void Thump(float onset, float hz, float level)
        {
            int at = (int)(onset * rate);
            for (int i = 0; i < rate / 4; ++i)
            {
                float t = (float)i / rate;
                float envelope = Mathf.SmoothStep(0f, 0.032f, t) * MathF.Exp(-17f * t)
                    * (1f - Mathf.SmoothStep(0.19f, 0.25f, t));
                float p = MathF.Tau * (hz * t + 2f * (1f - MathF.Exp(-25f * t)));
                mix[at + i] += level * envelope * (MathF.Sin(p) + 0.44f * MathF.Sin(2f * p));
            }
        }

        void Call(float onset, float hz, float level)
        {
            // A weaker, slightly flat reflection arrives from the far hillside.
            for (int pass = 0; pass < 2; ++pass)
            {
                int at = (int)((onset + pass * 0.217f) * rate);
                for (int i = 0; i < rate * 0.8f; ++i)
                {
                    float t = (float)i / rate;
                    float decay = MathF.Exp(-5f * t);
                    float p = MathF.Tau * hz * (1f - pass * 0.004f) * t;
                    float envelope = Mathf.SmoothStep(0f, 0.035f, t) * (1f - Mathf.SmoothStep(0.53f, 0.8f, t));
                    mix[at + i] += level * envelope * decay * (MathF.Sin(p) + 0.32f * decay * MathF.Sin(2.02f * p));
                }
                level *= 0.32f;
            }
        }

        void Hum(float onset, float length, float hz, float level)
        {
            int at = (int)(onset * rate);
            for (int i = 0; i < (int)(rate * length); ++i)
            {
                float t = (float)i / rate;
                float breath = Mathf.SmoothStep(0f, 0.14f, t) * Mathf.SmoothStep(0f, length * 0.48f, length - t);
                float pitch = hz * t - 0.22f * (1f - MathF.Exp(-15f * t));
                float p = MathF.Tau * pitch + 0.11f * MathF.Sin(MathF.Tau * (4.3f + onset * 0.14f) * t);
                float tone = 0.68f * MathF.Sin(p) + 0.34f * MathF.Sin(2f * p) + 0.21f * MathF.Sin(3f * p)
                    + 0.08f * MathF.Sin(5f * p);
                mix[at + i] += level * breath * tone;
            }
        }
    }
}
