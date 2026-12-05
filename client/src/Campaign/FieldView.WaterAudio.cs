using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const string WaterfallSound = "res://assets/audio/ambient/windpass-water.wav";
    private const float WaterfallReach = 186f;
    private readonly List<FieldSite> _waterfallSites = new();
    private AudioStreamPlayer2D? _waterfallAmbience;
    private bool _waterfallAudioLoaded;
    private float _waterfallGain;
    private float _waterfallPan;
    private (Vector2 Position, float VolumeDb)? _waterfallMix;

    private void UpdateWaterfallAudio(CampaignRun run, float delta, bool onWay)
    {
        if (GameOptions.EffectsVolume == 0)
        {
            StopWaterfallAudio();
            return;
        }

        FieldSite? falls = null;
        float closest = WaterfallReach * WaterfallReach;
        if (!onWay)
        {
            foreach (FieldSite site in _waterfallSites)
            {
                float distance = _hero.DistanceSquaredTo(site.Feet);
                if (distance < closest && site.Shown(run, Peek))
                {
                    closest = distance;
                    falls = site;
                }
            }
        }

        float gain = falls is null ? 0f : 1f - Mathf.SmoothStep(24f, WaterfallReach, Mathf.Sqrt(closest));
        _waterfallGain = Mathf.MoveToward(_waterfallGain, gain, delta * 2.2f);
        bool playing = _waterfallAmbience is { Playing: true };
        if (!WaterfallAmbiencePolicy.ShouldPlay(_waterfallGain, playing))
        {
            // Keep accumulating the fade-in while below the start threshold.
            // Only stop a live voice; otherwise a small frame step could never start it.
            if (playing)
            {
                StopWaterfallAudio();
            }
            return;
        }

        if (!_waterfallAudioLoaded)
        {
            _waterfallAudioLoaded = true;
            if (Godot.FileAccess.FileExists(WaterfallSound) && AudioStreamWav.LoadFromFile(WaterfallSound) is { } loop)
            {
                loop.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                loop.LoopEnd = (int)Math.Round(loop.GetLength() * loop.MixRate);
                _waterfallAmbience = new AudioStreamPlayer2D
                {
                    Stream = loop,
                    Attenuation = 0f,
                    MaxDistance = 480f,
                    PanningStrength = 0.70f,
                };
                AddChild(_waterfallAmbience);
            }
        }
        if (_waterfallAmbience is not { } player)
        {
            return;
        }

        Vector2 centre = GetGlobalTransformWithCanvas().AffineInverse() * GetViewportRect().GetCenter();
        if (falls is not null)
        {
            float horizontal = FieldPoint(falls.Feet, -_camera).X - FieldPoint(_hero, -_camera).X;
            float targetPan = Mathf.Clamp(horizontal, -140f, 140f);
            _waterfallPan = _waterfallMix.HasValue ? Mathf.MoveToward(_waterfallPan, targetPan, delta * 380f) : targetPan;
        }

        Vector2 position = centre + new Vector2(_waterfallPan, 0f);
        float volume = GameAudio.VolumeDb - 13f + Mathf.LinearToDb(_waterfallGain);
        if (_waterfallMix?.Position != position)
        {
            player.Position = position;
        }
        if (_waterfallMix?.VolumeDb != volume)
        {
            player.VolumeDb = volume;
        }
        _waterfallMix = (position, volume);
        if (!player.Playing)
        {
            player.Play();
        }
    }

    private void StopWaterfallAudio()
    {
        _waterfallGain = 0f;
        _waterfallMix = null;
        if (_waterfallAmbience is { Playing: true } player)
        {
            player.Stop();
        }
    }
}
