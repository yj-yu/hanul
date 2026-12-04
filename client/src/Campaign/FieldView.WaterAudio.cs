using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const string WaterfallSound = "res://assets/audio/ambient/windpass-water.wav";
    private const float WaterfallReach = 186f;
    private AudioStreamPlayer2D? _waterfallAmbience;
    private bool _waterfallAudioLoaded;
    private float _waterfallGain;

    private void UpdateWaterfallAudio(CampaignRun run, float delta, bool onWay)
    {
        FieldSite? falls = null;
        float closest = WaterfallReach * WaterfallReach;
        if (!onWay && GameOptions.EffectsVolume > 0)
        {
            foreach (FieldSite site in _sites)
            {
                float distance = _hero.DistanceSquaredTo(site.Feet);
                if (site.Cascade && distance < closest && site.Shown(run, Peek))
                {
                    closest = distance;
                    falls = site;
                }
            }
        }

        float gain = falls is null ? 0f : 1f - Mathf.SmoothStep(24f, WaterfallReach, Mathf.Sqrt(closest));
        _waterfallGain = Mathf.MoveToward(_waterfallGain, gain, delta * 2.2f);
        if (_waterfallGain < 0.002f)
        {
            if (_waterfallAmbience is { Playing: true } silent)
            {
                silent.Stop();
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

        if (falls is not null)
        {
            float horizontal = FieldPoint(falls.Feet, -_camera).X - FieldPoint(_hero, -_camera).X;
            Vector2 centre = GetGlobalTransformWithCanvas().AffineInverse() * GetViewportRect().GetCenter();
            player.Position = centre + new Vector2(Mathf.Clamp(horizontal, -140f, 140f), 0f);
        }
        player.VolumeDb = GameAudio.VolumeDb - 13f + Mathf.LinearToDb(_waterfallGain);
        if (!player.Playing)
        {
            player.Play();
        }
    }

    private void StopWaterfallAudio()
    {
        _waterfallGain = 0f;
        _waterfallAmbience?.Stop();
    }
}
