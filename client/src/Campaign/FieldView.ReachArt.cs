using System.Buffers.Binary;
using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2 FlatReachFoot => (_townAt + new Vector2(96, 4) - _camera).Round();
    private Vector2 FlatReachMark => FlatReachFoot - Vector2.Down * (_reachSite == ReachSite.Tower ? 42 : 26);

    private void DrawFlatReach()
    {
        var foot = FlatReachFoot;
        bool tower = _reachSite == ReachSite.Tower;
        bool wild = _reachSite == ReachSite.WildWell;
        Color ink = new("#111423"), stone = new("#303a50"), face = new("#535977"), edge = new("#9896ac");
        Color vein = !_reachAwake ? edge : wild ? new("#ff8966") : tower ? new("#61ffde") : new("#ffe588");
        void Box(float x, float y, float w, float h, Color tint) =>
            DrawRect(new Rect2(foot + new Vector2(x, -y), w, h), tint);

        DrawDecorationContact(foot, 42);
        for (int i = 0; i < 3; i++)
        {
            int x = 24 - i * 3;
            Box(-x, 5 + i * 4, x * 2, 5, ink);
            Box(1 - x, 5 + i * 4, x * 2 - 2, 3, stone);
            Box(2 - x, 5 + i * 4, x * 2 - 8, 1, edge);
        }
        if (tower)
        {
            for (int i = 0; i < 4; i++)
            {
                int h = 13 + 13 * i, x = 14 - i * 2;
                Box(-x, h + 12, 2 * x, 13, ink);
                Box(1 - x, h + 11, x + 1, 11, stone);
                Box(1 - x, h + 11, 2, 11, face);
                Box(-x - 3, h + 14, x * 2 + 6, 3, ink);
                Box(-x - 2, h + 14, x + 5, 1, edge);
                Box(4, h + 14, x, 1, face);
            }
            Box(-5, 70, 10, 4, ink);
            Box(-3, 73, 6, 4, face);
            Box(-1, 78, 2, 7, vein);
        }
        else
        {
            for (int i = -2; i <= 2; i++)
            {
                int x = i * 8, height = 36 - Math.Abs(i) * 6 + (wild ? (i == 1 ? 13 : i * -3) : 0);
                Box(x - 4, height, 8, height - 11, ink);
                Box(x - 3, height, 5, height - 12, stone);
                Box(x - 3, height, 2, 8, face);
                Box(x - 2, height + 2, 4, 2, edge);
            }
            Box(-13, 14, 26, 2, vein);
        }
        var mark = FlatReachMark;
        if (_reachAwake) DrawFieldGlow(mark, 23, vein with { A = .44f });
        for (int y = -8; y <= 8; y++)
        {
            int x = (8 - Math.Abs(y)) * 3 / 4;
            DrawRect(new Rect2(mark + new Vector2(-x - 2, y), 2 * x + 5, 1), ink);
            DrawRect(new Rect2(mark + new Vector2(-x, y), 2 * x + 1, 1), vein);
            if (x > 1) DrawRect(new Rect2(mark + new Vector2(2 - x, y), 2 * x - 3, 1), stone);
        }
        Box(-1, (tower ? 42 : 26) + 3, 3, 7, _reachAwake ? Colors.White : edge);
    }

    private AudioStreamPlayer2D? _reachBell;
    private ReachSite _sounding;

    private void SoundReach()
    {
        if (GameOptions.EffectsVolume == 0 || GameOptions.MasterVolume == 0 || !IsInsideTree()
            || DisplayServer.GetName() == "headless") return;
        if (_reachBell == null)
        {
            _reachBell = new AudioStreamPlayer2D
            {
                Stream = StoneBell(), Attenuation = 0, MaxDistance = 480, PanningStrength = .85f,
            };
            AddChild(_reachBell);
        }
        _sounding = _reachSite;
        _reachBell.PitchScale = _reachSite switch { ReachSite.GreatWell => 1.25f, ReachSite.WildWell => .75f, _ => 1 };
        _reachBell.VolumeDb = GameAudio.VolumeDb - 9;
        _reachBell.Play();
    }

    private void UpdateReachSound()
    {
        if (_reachBell is not { Playing: true } bell) return;
        if (OnWay || _sounding != _reachSite || !_reachAwake || GameOptions.EffectsVolume == 0 || GameOptions.MasterVolume == 0)
        {
            bell.Stop();
            return;
        }
        Vector2 centre = GetGlobalTransformWithCanvas().AffineInverse() * GetViewportRect().GetCenter();
        Vector2 at = SpatialActive ? _spatial!.ReachSiteMark : FlatReachMark;
        if (at.IsFinite()) bell.Position = centre + Vector2.Right * Mathf.Clamp(at.X - centre.X, -165, 165);
        bell.VolumeDb = GameAudio.VolumeDb - 9 - Mathf.Clamp(_hero.DistanceTo(_gate) / 13, 0, 20);
    }

    // A struck stone and its quieter fifth. Generate once per field view.
    private static AudioStreamWav StoneBell()
    {
        const int rate = 22050;
        var pcm = new byte[rate * 3];
        static double Strike(double t, double hz)
        {
            if (t <= 0) return 0;
            double phase = t * Math.Tau * hz;
            return Math.Min(1, t * 110) * Math.Exp(-t * 4.5) *
                (Math.Sin(phase) + .29 * Math.Sin(phase * 2.03) + .12 * Math.Sin(phase * 4.28));
        }
        for (int i = 0; i < pcm.Length / 2; i++)
        {
            double t = (double)i / rate;
            var wave = (Strike(t, 392) + .63 * Strike(t - .31, 588)) * Math.Min(1, (1.5 - t) * 20);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), (short)(wave * 13800));
        }
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }
}
