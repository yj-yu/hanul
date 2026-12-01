
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private DoorCard? _huntCard;
    private Monster? _fieldMonster;
    private Vector2? _huntPlace;
    private Texture2D? _huntArt;

    private bool HuntOpen => _huntCard is { IsOpen: true };
    private bool NearHunt => _huntPlace is { } at && _hero.DistanceSquaredTo(at) < Reach * Reach;

    private void UpdateFieldHunt(CampaignWorld world, Character hero)
    {
        Monster? monster = !_sea && _way < 0 && world.LocationOf(hero) == _region ? world.MonsterIn(_region) : null;
        if (monster == _fieldMonster)
        {
            if (hero.TravelTo >= 0)
            {
                _huntCard?.Close();
            }
            return;
        }

        ResetFieldHunt();
        if (monster is null)
        {
            return;
        }

        _fieldMonster = monster;
        _huntPlace = FindQuietFieldPlace(monster.Id + 104, 130f);
        _huntArt = Bestiary.Shared.Monster(monster.Kind, _sprites, monster.Id);
    }

    private void ResetFieldHunt()
    {
        _fieldMonster = null;
        _huntPlace = null;
        _huntArt = null;
        _huntCard?.Close();
    }

    private bool ClickHunt(Vector2 at, Vector2 pointer)
    {
        if (_huntPlace is not { } feet)
        {
            return false;
        }

        Vector2 size = _huntArt?.GetSize() ?? new Vector2(40f, 32f);
        Vector2 anchor = new(0f, -size.Y * 0.5f);
        bool clicked = SpatialActive
            ? _spatial!.TrySpritePixel(pointer, feet, size, anchor, out _, out _)
            : new Rect2(feet + new Vector2(-size.X * 0.5f, -size.Y), size).Grow(5f).HasPoint(at);
        if (!clicked && feet.DistanceSquaredTo(at) > 12f * 12f)
        {
            return false;
        }

        if (NearHunt)
        {
            OpenHunt();
        }
        else
        {
            WalkToFieldPoint(feet, OpenHunt, approach: true);
        }
        return true;
    }

    private void OpenHunt()
    {
        if (!NearHunt || _fieldMonster is not { } monster || _run?.Hero is not { TravelTo: < 0 })
        {
            return;
        }

        if (_huntCard is null)
        {
            _huntCard = new DoorCard { Position = new Vector2((Width - 320f) * 0.5f, 12f), ZIndex = 5 };
            AddChild(_huntCard);
        }
        CancelFieldWalk();
        _moving = false;
        _huntCard.Open(() => HuntChoices(monster));
    }

    private (string, string, IReadOnlyList<DoorChoice>) HuntChoices(Monster monster)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        var def = world.DefOf(monster);
        string description = def.Description?.Local() ?? string.Empty;
        string bounty = Loc.F("현상금 은 {0} · 실패하면 긴장 +{1}, 괴수는 상처를 입음",
            world.HuntBounty(monster), CampaignWorld.HuntFailStress);
        string body = description.Length == 0 ? bounty : description + "\n" + bounty;
        return (def.Names.Local(), body, new[]
        {
            Choice(Loc.T("곧장 사냥한다"), bait: false),
            Choice(Loc.T("먹이를 놓고 매복한다"), bait: true),
            new DoorChoice(Loc.T("물러난다"), null, () => { }),
        });

        DoorChoice Choice(string label, bool bait)
        {
            string? blocked = world.LairHuntObstacle(hero, monster, bait) switch
            {
                null => null,
                "ration" => Loc.T("미끼로 놓을 식량이 없다"),
                "state" => Loc.T("지금은 사냥할 수 없다"),
                _ => Loc.T("괴수가 자리를 떠났다"),
            };
            int won = world.WinningHuntRolls(hero, monster, bait);
            int percent = (100 * won + CampaignWorld.HuntLuck / 2) / (CampaignWorld.HuntLuck + 1);
            string hint = bait ? Loc.F("식량 1 · 성공 {0}%", percent) : Loc.F("성공 {0}%", percent);
            return new DoorChoice(label, blocked, () =>
            {
                if (world.LairHuntObstacle(hero, monster, bait) is null)
                {
                    run.HuntMonster(monster.Id, bait);
                    GameAudio.Play("metalClick", -6f, 120);
                }
            }, hint);
        }
    }

    private void DrawFlatHunt(Vector2 feet, Vector2 offset)
    {
        if (!InView(feet, 44f))
        {
            return;
        }

        Vector2 at = feet + offset;
        DrawEllipse(at - new Vector2(0f, 1f), new Vector2(13f, 4f), Shadow);
        if (_huntArt is { } art)
        {
            Vector2 size = art.GetSize();
            DrawTexture(art, (at - new Vector2(size.X * 0.5f, size.Y)).Round());
        }
        else
        {
            DrawSitePiece("lair", at, Colors.White);
        }
    }

    private void StageSettledMonster(TownSpatialView view, Color tint)
    {
        if (_huntPlace is not { } feet)
        {
            return;
        }

        if (_huntArt is { } art)
        {
            Vector2 size = art.GetSize();
            view.AddSprite(art, new Rect2(Vector2.Zero, size), feet, new Vector2(0f, -size.Y * 0.5f), tint);
        }
        else if (_art is { } sites && sites.Has("lair"))
        {
            TownPiece den = sites.Get("lair");
            view.AddSprite(sites.Sheet, den.Source, feet, new Vector2(0f, den.Source.Size.Y * 0.5f - den.Feet), tint);
        }
    }
}
