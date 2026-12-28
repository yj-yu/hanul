using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2? _ricePot;
    private Rect2 _potHint;
    private bool? _potVerse;
    private float _potSinging = -1;
    private bool PotSongPlaying => PotVisible && _potSinging >= 0 && _time - _potSinging < 7;


    private bool PotVisible => _ricePot != null && _grain == null && _vein == null && _teaBirds.Count == 0;

    private void LeaveRicePot()
    {
        if (_potSinging >= 0 && _vein == null) StopPulseSong();
        _potSinging = -1;
        _ricePot = null;
        _potHint = default;
    }

    private void ReturnToPot(CampaignRun run)
    {
        int days = run.World.GrainHearthDays(run.HeroId, _region);
        if (days <= 0 || _grain != null || _vein != null || _teaBirds.Count != 0)
        {
            LeaveRicePot();
            return;
        }
        if (_ricePot == null)
        {
            if (GrainPlaces(true) is not { } stops) return;
            _ricePot = stops.Fire;
            _potVerse = LocalVerse(run);
        }
        bool near = _hero.DistanceTo(_ricePot.Value) < 16;
        if (_potSinging < 0 && near && AcceptsWorldInput)
        {
            _potSinging = _time;
            // The rest at the altar is the children's turn to answer.
            PlayPulseSong(_potVerse == true ? true : null);
        }
        else if (_potSinging >= 0 && _hero.DistanceTo(_ricePot.Value) > 34)
        {
            StopPulseSong();
            _potSinging = -1;
        }
    }

    private bool ApproachRicePot(Vector2? pointer)
    {
        if (!PotVisible || _ricePot is not { } pot || _potSinging >= 0) return false;
        if (pointer is { } p && !_potHint.HasPoint(p) && (FieldPoint(pot, -_camera) + HearthOffset).DistanceTo(p) > 22)
            return false;
        if (pointer == null && GrainInvited) return false;
        WalkToFieldPoint(pot);
        return true;
    }

    private float GrainScale => SpatialActive ? Mathf.Clamp(_spatial!.FieldZoom, 0.85f, 1.4f) : 1;
    private Vector2 HearthOffset => new Vector2(30, -6) * GrainScale;

    private void DrawRicePot(Vector2 offset)
    {
        if (!PotVisible || _ricePot is not { } pot) return;
        float s = GrainScale;
        Vector2 fire = FieldPoint(pot, offset) + HearthOffset;
        DrawGrainHearth(fire, _time, true, s);
        _potHint = default;
        if (_potSinging < 0)
        {
            if (!GrainInvited && _hero.DistanceTo(pot) < 96)
                _potHint = BirdCaption(new Vector2(Width / 2, Height - 38), "Ctrl+E  " + Loc.T("아이들이 밥그릇을 두드린다"));
            return;
        }
        float age = _time - _potSinging;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (_potVerse != null && PotSongPlaying)
        {
            // Three moonbirds join in time with the three notes in the steam.
            for (int i = 0; i < 3; ++i)
            {
                float t = age - (_potVerse == true ? i * 0.67f : 0.79f + i * 0.38f);
                if (!still && t < 0) continue;
                float lift = still ? 1 : Mathf.SmoothStep(0, 1.2f, t);
                Vector2 start = new((i - 1) * 5, -10);
                Vector2 perch = new((i - 1) * 16, i == 1 ? -36 : -24);
                int pose = still || lift >= 1 ? 0 : Mathf.Sin(t * 25) > 0 ? 1 : 2;
                DrawTeaBird(fire + start.Lerp(perch, lift) * s, i == 2 ? Vector2.Left : Vector2.Right, s, pose);
            }
        }
        if (age < 7)
            BirdCaption(new Vector2(Width / 2, 54), _potVerse == true
                ? Loc.T("“그날 배운 노래예요. 밥 뜸 들 때 부르면 새들이 와요.”")
                : _potVerse == false ? Loc.T("“그날 아무도 안 불러서 우리가 지었어요. 들어 봐요!”")
                : Loc.T("“이 그릇은 비워 뒀어요. 성벽 위 아저씨가 아직 안 왔거든요.”"));
    }
}
