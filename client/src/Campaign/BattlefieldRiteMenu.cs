using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal static class BattlefieldRiteMenu
{
    public static void Open(DoorCard card, CampaignRun run, int region, int page = 0)
    {
        card.Open(() => Choices(card, run, region, page, -1));
    }

    private static (string, string, IReadOnlyList<DoorChoice>) Choices(DoorCard card, CampaignRun run, int region, int page, int rite)
    {
        CampaignWorld world = run.World;
        string title = Loc.T("싸움터 위령비");
        var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
        if (run.Hero is not { } hero || world.LocationOf(hero) != region || world.HauntOf(region) is not { } haunt)
            return (title, Loc.T("지금은 위령제를 지낼 수 없다"), new[] { close });
        if (haunt.Bloom > 0)
            return (title, Loc.F("위령제를 지낸 꽃밭이다 (앞으로 {0}일, 쉬는 군사의 사기가 오른다)", haunt.Bloom), new[] { close });
        if (haunt.Spirits < CampaignWorld.HauntedAt)
            return (title, Loc.F("원혼 {0}/{1}, 아직 잠잠한 싸움터입니다.", haunt.Spirits, CampaignWorld.MaxSpirits), new[] { close });

        if (rite >= 0 && world.RiteObstacle(hero, rite) is null)
        {
            var definition = world.RiteDefs[rite];
            var honors = new List<DoorChoice> { Dedication(false) };
            string body = $"{definition.Text.Local()}\n{Loc.F("은 {0}, 꽃 {1}일", world.RiteCost(region, rite), definition.Bloom)}";
            MemorialWitness[] sharedWitnesses = world.MemorialWitnesses(hero, ownArmyOnly: false).ToArray();
            int mourners = sharedWitnesses.Length;
            int repute = Math.Min(CampaignWorld.SharedMemorialRepute, CampaignWorld.MaxRepute - world.ReputeIn(hero.Id, region));
            body += "\n" + Loc.F("모두 기리면 고을 평판 +{0}", repute);
            if (mourners > 0)
                body += ", " + Loc.F("유족과 가까운 이들 {0}명 위로", mourners);
            if (world.CanHonorOwnArmy(hero) && world.ArmyLedBy(hero.Id) is { } army)
            {
                int excluded = world.MemorialWitnesses(hero, ownArmyOnly: true).Count(item => !item.Included);
                int morale = Math.Min(CampaignWorld.OwnArmyMemorialMorale, CampaignWorld.MaxMorale - army.Morale.FloorToInt());
                body += "\n" + Loc.F("우리 군만 기리면 사기 +{0}, 소외되는 이 {1}명", morale, excluded);
                honors.Add(Dedication(true));
            }
            if (world.HouseOf(hero) is not null && sharedWitnesses.Any(witness => witness.Family
                && world.CharacterById(witness.Person) is { House: >= 0 } mourner && mourner.House != hero.House))
            {
                body += "\n" + Loc.T("이 선택은 참석한 유족의 가문에도 전해집니다.");
            }
            honors.Add(new DoorChoice(Loc.T("예법 다시 고르기"), null, () => Open(card, run, region, page), KeepOpen: true));
            honors.Add(close);
            return (definition.Names.Local(), body, honors);

            DoorChoice Dedication(bool ownArmyOnly)
            {
                return new DoorChoice(ownArmyOnly ? Loc.T("우리 군의 전몰자를 기린다") : Loc.T("편을 가리지 않고 전몰자를 기린다"), null, () =>
                {
                    if (!run.MournField(region, rite, ownArmyOnly))
                        card.Notice(Loc.T("지금은 위령제를 지낼 수 없다"));
                }, ownArmyOnly ? null : Loc.T("위령제 소식이 이웃 고을에 닿으면 평판이 오르고, 오지 못한 유족도 그 일을 기억합니다."), KeepOpen: true);
            }
        }

        var choices = new List<DoorChoice>();
        IReadOnlyList<int> rites = world.RitesAt(region);
        const int pageSize = DoorCard.MaxChoices - 2;
        int pages = (rites.Count + pageSize - 1) / pageSize;
        foreach (int custom in rites.Skip(page * pageSize).Take(pageSize))
        {
            var definition = world.RiteDefs[custom];
            string? blocked = world.RiteObstacle(hero, custom) switch
            {
                null => null,
                "silver" => Loc.T("제물을 마련할 은이 모자란다"),
                _ => Loc.T("지금은 위령제를 지낼 수 없다"),
            };
            choices.Add(new DoorChoice(Loc.F("{0}, 은 {1}", definition.Names.Local(), world.RiteCost(region, custom)),
                blocked, () => card.Open(() => Choices(card, run, region, page, custom)), KeepOpen: true));
        }
        if (pages > 1)
            choices.Add(new DoorChoice(Loc.F("다른 예법 보기 ({0}/{1})", page + 1, pages), null,
                () => Open(card, run, region, (page + 1) % pages), KeepOpen: true));
        choices.Add(close);
        string spirits = Loc.F("원혼 {0}/{1}", haunt.Spirits, CampaignWorld.MaxSpirits);
        string effects = Loc.T("원혼이 맴도는 동안 이곳에서 쉬는 군사의 사기가 떨어진다. 위령제를 지내면 꽃이 피고 사기가 오른다.");
        return (title, $"{spirits}\n{effects}", choices);
    }
}

public partial class CampaignScene
{
    private DoorCard? _battlefieldRiteCard;

    private void OpenBattlefieldMemorial()
    {
        if (CampaignOverlayOpen || _run is not { Hero: { } hero, AwaitingBattle: null } run || _hudLayer is null)
            return;

        int region = World.LocationOf(hero);
        if (World.HauntOf(region) is null)
            return;

        if (_battlefieldRiteCard is null)
        {
            _battlefieldRiteCard = new DoorCard
            {
                Name = "BattlefieldRites", Position = new Vector2((ViewWidth - 320f) / 2, 50f),
                ZIndex = 9, BodyMaxHeight = 65, SelectedHintHeight = 25,
            };
            _hudLayer.AddChild(_battlefieldRiteCard);
        }
        _explorePanel?.DismissArrival();
        BattlefieldRiteMenu.Open(_battlefieldRiteCard, run, region);
    }
}
