using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    internal event Action<BanditHuntOffer, Action>? BanditHuntDepartureRequested;

    internal void OpenBanditHunts(CampaignRun run)
    {
        if (run.Hero is not { } hero || !run.World.BanditHuntOffers(hero).Any())
            return;

        StopRoadAdvice();
        _page = RoadPage;
        Open(run, prepare: () =>
        {
            ClearMapRoadDestination();
            _comparingPinnedStops = null;
            _filter!.Text = string.Empty;
        });
        _scroll!.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
    }

    private void AddBanditHunts(CampaignRun run, Character hero)
    {
        if (run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
            return;

        BanditHuntOffer[] offers = run.World.BanditHuntOffers(hero)
            .OrderBy(offer => offer.Road.TravelTicks).ThenBy(offer => offer.Way).ToArray();
        if (offers.Length == 0)
            return;

        Add(Loc.T("고을에 붙은 산적 현상금"), UiPalette.GoldHi);
        foreach (BanditHuntOffer offer in offers)
        {
            var entry = new VBoxContainer();
            _rows!.AddChild(entry);
            Add(Loc.F("{0} 방면, 현상금 은 {1}", run.RegionName(offer.Destination), offer.Silver),
                UiPalette.Cream, wrap: true, entry: entry);
            Add(Loc.F("{0}에서 건 현상금. 정면으로 맞설 때 승산 {1}%",
                    run.FactionName(offer.Court), offer.FightChance),
                UiPalette.CreamLo, wrap: true, entry: entry);
            Add(Loc.F("고을까지 이동 약 {0}, 길양식 은 {1}, 길세 은 {2}",
                    TimeText.JourneyDuration(offer.Road.TravelTicks), offer.Road.RationSilver, offer.Road.GateSilver),
                UiPalette.CreamLo, wrap: true, entry: entry);

            Button depart = HotkeyButtons.Make(Loc.T("이 길로 토벌하러 출발"), "map");
            depart.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            depart.Pressed += () =>
            {
                if (_run != run || !BookOpen || run.Hero != hero || run.World.QuoteBanditHunt(hero, offer.Way) != offer)
                {
                    Rebuild();
                    return;
                }

                BanditHuntDepartureRequested?.Invoke(offer, Close);
            };
            entry.AddChild(depart);
        }
        _rows!.AddChild(new HSeparator());
    }
}

public partial class CampaignScene
{
    private void DepartForBanditHunt(BanditHuntOffer offer, Action onDeparture) =>
        DepartRoad(offer.Destination, cliffPath: false, onDeparture, banditHunt: offer);
}
