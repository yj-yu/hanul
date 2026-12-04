using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private DoorCard? _memorialCard;
    private int? _ageMemorialRiteSite;
    private Node3D? _memorialModel;
    private Vector2? _memorialPlace;
    private Vector2 _memorialModelPlace;
    private Haunt? _fieldHaunt;
    private bool _memorialModelBloom;

    private bool MemorialOpen => _memorialCard is { IsOpen: true };

    private bool NearMemorial => _memorialPlace is { } at && _hero.DistanceSquaredTo(at) < Reach * Reach;

    private void UpdateMemorial(CampaignWorld world, Character hero)
    {
        Haunt? haunt = !_sea && _way < 0 && hero.TravelTo < 0 && world.LocationOf(hero) == _region
            ? world.HauntOf(_region) : null;
        if (_ageMemorialRiteSite is int site && !CanOpenAgeMemorial(world, hero, site))
        {
            _memorialCard?.Close();
        }

        if (haunt is not { Bloom: > 0 } && haunt is not { Spirits: >= CampaignWorld.HauntedAt })
        {
            _fieldHaunt = null;
            _memorialPlace = null;
            if (_ageMemorialRiteSite is null)
            {
                _memorialCard?.Close();
            }
            return;
        }

        if (_fieldHaunt?.Region != haunt.Region)
        {
            _memorialPlace = FindQuietFieldPlace(17, 64f);
            if (_ageMemorialRiteSite is null)
            {
                _memorialCard?.Close();
            }
        }
        _fieldHaunt = haunt;
    }

    private Vector2? FindQuietFieldPlace(int salt, float firstRadius)
    {
        var openGround = new Rect2(36f, 44f, FieldWidth - 72f, FieldHeight - 88f);
        uint seed = TownGround.Hash(_region, salt, _run!.World.Seed);
        for (int ring = 0; ring < 3; ring++)
        {
            for (int step = 0; step < 12; step++)
            {
                float angle = (step + seed % 12) * Mathf.Tau / 12f;
                Vector2 point = _gate + Vector2.FromAngle(angle) * (firstRadius + ring * 27f);
                if (openGround.HasPoint(point) && point.DistanceSquaredTo(_townAt) > 97f * 97f &&
                    Walkable(point) && !NearRoad(point, 20f) && !_solid.Exists(wall => wall.Grow(14f).HasPoint(point)) &&
                    !_sites.Exists(site => site.Feet.DistanceSquaredTo(point) < 48f * 48f))
                {
                    return point;
                }
            }
        }

        return null;
    }

    private bool ClickMemorial(Vector2 at)
    {
        if (_memorialPlace is not { } place || place.DistanceSquaredTo(at) > 20f * 20f)
        {
            return false;
        }
        CancelFieldWalk();
        if (NearMemorial)
        {
            OpenMemorial();
        }
        else
        {
            WalkToFieldPoint(place, OpenMemorial, approach: true);
        }
        return true;
    }

    private void OpenMemorial()
    {
        if (!NearMemorial || _fieldHaunt is null)
        {
            return;
        }
        CancelFieldWalk();
        DoorCard card = MemorialCard();
        card.Position = new Vector2(card.Position.X, 12f);
        card.Open(MemorialChoices);
    }

    private DoorCard MemorialCard()
    {
        if (_memorialCard is null)
        {
            _memorialCard = new DoorCard { Position = new Vector2((Width - 320f) * 0.5f, 12f), ZIndex = 5 };
            _memorialCard.Closed += () => _ageMemorialRiteSite = null;
            AddChild(_memorialCard);
        }
        return _memorialCard;
    }

    private static bool CanOpenAgeMemorial(CampaignWorld world, Character hero, int site) =>
        world.MemorialRiteObstacle(hero, site) switch
        {
            null => true,
            "honored" => !world.MemorialTendedBy(hero, site),
            _ => false,
        };

    private void OpenAgeMemorialRite(int site)
    {
        CloseCard();
        CancelFieldWalk();
        _ageMemorialRiteSite = site;
        DoorCard card = MemorialCard();
        card.Position = new Vector2(card.Position.X, 48f);
        card.Open(() => AgeMemorialChoices(site));
    }

    private (string, string, IReadOnlyList<DoorChoice>) AgeMemorialChoices(int site)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        var choices = new List<DoorChoice>();
        if (world.MemorialPrayerOf(hero, site) is null)
        {
            choices.Add(new(Loc.T("말없이 곁에 머문다"), null, () => run.HonorMemorial(site),
                Loc.F("스트레스 {0} 감소", CampaignWorld.SilentMemorialCalm), KeepOpen: !world.MemorialTendedBy(hero, site)));
            choices.Add(new(Loc.T("내 믿음의 예법으로 기린다"),
                world.MemorialRiteObstacle(hero, site, prayer: true) == "faith" ? Loc.T("따르는 신앙이 없다.") : null,
                () => run.HonorMemorial(site, prayer: true),
                Loc.F("스트레스 {0} 감소, 신앙심 +{1}", CampaignWorld.PrayerMemorialCalm, CampaignWorld.PrayerMemorialPiety),
                KeepOpen: !world.MemorialTendedBy(hero, site)));
        }

        if (!world.MemorialTendedBy(hero, site))
        {
            choices.Add(new(Loc.T("물과 헝겊을 사서 돌을 닦는다"),
                world.MemorialRiteObstacle(hero, site, tend: true) == "personalSilver" ? Loc.T("소지금이 부족하다.") : null,
                () => run.HonorMemorial(site, tend: true),
                Loc.F("소지금 {0}푼, 고을 평판 +{1}", CampaignWorld.MemorialCareSilver, CampaignWorld.MemorialCareRepute),
                KeepOpen: world.MemorialPrayerOf(hero, site) is null));
        }

        choices.Add(new(Loc.T("닫기"), null, () => { }));
        return (ExploreText.SiteName(world, world.Sites[site]), "", choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) MemorialChoices()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        Haunt? haunt = world.HauntOf(_region);
        var choices = new List<DoorChoice>();
        if (haunt is { Spirits: >= CampaignWorld.HauntedAt, Bloom: 0 })
        {
            foreach (int rite in world.RitesAt(_region).Take(DoorCard.MaxChoices - 1))
            {
                var def = world.RiteDefs[rite];
                string? blocked = world.RiteObstacle(hero, rite) switch
                {
                    null => null,
                    "silver" => Loc.T("제물을 마련할 은이 모자란다"),
                    _ => Loc.T("지금은 위령제를 지낼 수 없다"),
                };
                choices.Add(new DoorChoice(Loc.F("{0}, 은 {1}", def.Names.Local(), world.RiteCost(_region, rite)),
                    blocked, () => run.MournField(rite), Loc.F("꽃 {0}일", def.Bloom)));
            }
        }

        choices.Add(new DoorChoice(Loc.T("닫기"), null, () => { }));
        string body = haunt is { Bloom: > 0 }
            ? Loc.F("위령제를 지낸 꽃밭이다 (앞으로 {0}일, 쉬는 군사의 사기가 오른다)", haunt.Bloom)
            : Loc.T("원혼이 맴도는 동안 이곳에서 쉬는 군사의 사기가 떨어진다. 위령제를 지내면 꽃이 피고 사기가 오른다.");
        return (Loc.T("싸움터 위령비"), body, choices);
    }

    private void StageMemorial(TownSpatialView spatial)
    {
        bool bloom = _fieldHaunt is { Bloom: > 0 };
        if (_memorialPlace is { } at && _memorialModel is not null &&
            _memorialModelPlace == at && _memorialModelBloom == bloom)
        {
            return;
        }

        if (_memorialModel is { } old)
        {
            old.QueueFree();
            _memorialModel = null;
        }

        if (_memorialPlace is { } place)
        {
            _memorialModel = spatial.AddFieldMemorial(place, bloom);
            _memorialModelPlace = place;
            _memorialModelBloom = bloom;
        }
    }

    private void DrawFlatMemorial(Vector2 offset)
    {
        if (_memorialPlace is not { } at || !InView(at, 30f))
        {
            return;
        }
        Vector2 p = at + offset;
        DrawEllipse(p, new Vector2(18f, 8f), new Color("#4f5846"));
        DrawRect(new Rect2(p + new Vector2(-7f, -5f), new Vector2(14f, 7f)), new Color("#77796a"));
        DrawRect(new Rect2(p + new Vector2(-3f, -14f), new Vector2(6f, 12f)), new Color("#9d9d87"));
        if (_fieldHaunt is { Bloom: > 0 })
        {
            for (int i = 0; i < 18; i++)
            {
                Vector2 petal = p + Vector2.FromAngle(i * 2.39996f) * (8f + i * 0.61f) * new Vector2(1.4f, 0.62f);
                DrawRect(new Rect2(petal, new Vector2(2f, 1f)), new Color((i & 1) == 0 ? "#ead8a9" : "#d09887"));
            }
        }
    }
}
