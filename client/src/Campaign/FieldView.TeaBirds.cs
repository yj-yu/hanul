using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class TeaBird(int site, Vector2 feet)
    {
        public readonly int Site = site;
        public readonly Vector2 Feet = feet;
        public Rect2 Label;
    }

    private readonly List<TeaBird> _teaBirds = new();
    private Vector2 _teapot;
    private int _teaHouse;
    private bool _retryPerch;
    private float _teaStart;

    private bool InvitedToTea(int id) => _moonRoute is { Flag: null } route && route.Site == id
        && route.Next == _region && _sung == _moonStones.Count
        && _run?.Hero is { } hero && _run.World.ExploreObstacle(hero, id) is null;


    private bool DrinkMoonTea(int site)
    {
        if (_run is not { } run || _moonRoute is not { } route || route.Site != site
            || route.Next != _region || _sung < _moonStones.Count || run.World.RoomsOf(run.World.Sites[site]) != 0)
            return false;
        if (run.VisitWithBird(site) is not { } leads)
        {
            Toast(Loc.T("잠시 뒤에 다시 찾아오게."));
            return true;
        }
        _moonRoute = null;
        _moonStones.Clear();
        _teaHouse = site;
        _teapot = _hero;
        _teaStart = _time;
        _retryPerch = false;
        for (int i = 0; i < leads.Length; i++)
        {
            // Try the two sides of the tea mat, then the forward arc. Never perch inside a wall.
            float side = i == 0 ? -1 : 1;
            foreach (float angle in new[] { 0.25f, 0.75f, -0.15f, 1.2f, -0.65f })
            {
                Vector2 p = _hero + new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle)) * 42;
                if (Walkable(p) && CanWalkStraight(_hero, p))
                {
                    _teaBirds.Add(new TeaBird(leads[i], p));
                    break;
                }
            }
        }
        if (_teaBirds.Count == 0)
        {
            if (!CardOpen && _nearSite?.Id == site) OpenCard(_nearSite);
            else RefreshCard();
        }
        else
        {
            CloseCard();
            GameAudio.Play("open_001", -6f, 200);
        }
        return true;
    }

    private void ChooseBird(int index)
    {
        if (_run is not { } run) return;
        CancelFieldWalk();
        if (!run.CanActAtTea)
        {
            Toast(Loc.T("잠시 뒤에 다시 찾아오게."));
            return;
        }
        int id = _teaBirds[index].Site;
        if (!run.SendTeaBird(_teaHouse, id))
        {
            _teaBirds.Clear();
            Toast(Loc.T("새가 날아갔다. 들은 이야기는 여행 일지에 남았다."));
            return;
        }
        ResetMoonTrail();
        GameAudio.Play("bong_001", -4f, 120);
        Toast(Loc.F("달새가 지도에 길을 남겼다. {0}", ExploreText.SiteName(run.World, run.World.Sites[id])));
    }

    private void DrawMoonWords()
    {
        if (LocalFieldHero == null || _run is not { } run || _walkTo != null) return;
        if (_teaBirds.Count != 0)
        {
            for (int i = 0; i < _teaBirds.Count; i++)
            {
                TeaBird bird = _teaBirds[i];
                Vector2 p = FieldPoint(bird.Feet, -_camera);
                string title = ExploreText.SiteName(run.World, run.World.Sites[bird.Site]);
                float x = p.X < Width / 2f ? p.X - 44f : p.X + 44f;
                bird.Label = BirdCaption(new Vector2(x, p.Y + 21f), $"{i + 1}  {title}");
            }
            BirdCaption(new Vector2(Width / 2f, Height - 15f), Loc.T("찻김에서 달새가 날아올랐다. 따라갈 새를 고르게.   Esc  놓아주기"));
        }
        else if (_moonRoute is { } goal && _sung < _moonStones.Count)
        {
            string destination = goal.Next == _region ? ExploreText.SiteName(run.World, run.World.Sites[goal.Site])
                : run.RegionName(goal.Next);
            BirdCaption(new Vector2(Width / 2f, Height - 15f), "Shift+E   " + Loc.F("달새를 따라  {0}", destination));
        }
    }

    private static Vector2 BirdCaptionSize(string words)
    {
        Font font = PixelFont.Small;
        int size = PixelFont.SmallSize;
        float width = Mathf.Min(Width - 12, Mathf.Ceil(font.GetStringSize(words, fontSize: size).X) + 14);
        float height = Mathf.Ceil(font.GetHeight(size)) + 8;
        return new Vector2(width, height);
    }

    private static Rect2 BirdCaptionBox(Vector2 centre, Vector2 size) =>
        new(new Vector2(Mathf.Clamp(centre.X - size.X / 2, 5, Width - size.X - 5),
            Mathf.Clamp(centre.Y - size.Y / 2, FieldHeaderHeight, Height - size.Y - 3)).Round(), size);

    private Rect2 BirdCaption(Vector2 centre, string words) =>
        PaintBirdCaption(BirdCaptionBox(centre, BirdCaptionSize(words)), words);

    private Rect2 PaintBirdCaption(Rect2 box, string words)
    {
        Font font = PixelFont.Small;
        int size = PixelFont.SmallSize;
        DrawRect(box, UiTheme.JourneyInk);
        DrawRect(box, UiTheme.JourneyBrass, filled: false);
        DrawString(font, box.Position + new Vector2(5, font.GetAscent(size) + 4), words,
            HorizontalAlignment.Center, box.Size.X - 10, size, UiPalette.GoldHi);
        return box;
    }
}
