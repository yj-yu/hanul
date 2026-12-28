using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int OpeningOutfitLimit = 6;
    private readonly record struct OpeningOutfit(ContentId Culture, string Role, bool Female);
    private (WeakReference<CampaignRun> Run, int Hero, int Region, Queue<OpeningOutfit> Outfits)? _openingResidents;

    private static string? CivilianRole(ContentId culture, string? trade, string? look) => trade switch
    {
        "smithy" => "smith",
        "market" => "merchant",
        "harbour" when culture.Name == "haein_tidecourt" => "harbourkeeper",
        "temple" => "monk",
        "tavern" => "innkeeper",
        RoomPractice => "trainee",
        _ => look,
    };

    // Use the survey's actual doors and local civilians. Choosing household
    // slots, assigning work and reserving a greeting all belong to Enter.
    private void CollectOpeningResidents(TownView layout, UnitSprites sprites)
    {
        _openingResidents = null;
        if (sprites.FolkLooks.Count == 0) return;
        var run = layout._run!;
        int region = layout._region;
        var outfits = new Queue<OpeningOutfit>(OpeningOutfitLimit);
        int residents = 0;
        foreach (var person in run.World.People)
        {
            if (person.Region != region || !layout.CanShowResident(person)) continue;
            if (++residents > ResidentSlots) break;
            if (person.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain)
                continue;
            bool female = person.Sex == Sex.Female;
            int look = sprites.FolkLookFor(female, person.Id);
            if ((uint)look >= (uint)sprites.FolkLooks.Count) continue;
            var art = sprites.FolkLooks[look];
            string? trade = run.World.IsWorkingMarketShift(person) ? "market" : null;
            if (CivilianRole(person.Culture, trade, art.Id) is { } role)
                Add(new(person.Culture, role, female || art.Sex == "female"));
            if (outfits.Count == OpeningOutfitLimit) break;
        }

        var culture = run.World.RegionData(region).Culture;
        foreach (var place in layout._placed)
        {
            if (outfits.Count == OpeningOutfitLimit) break;
            if (place.Door.HasValue && CivilianRole(culture, place.Venue, null) is { } role)
                Add(new(culture, role, false));
        }
        if (outfits.Count > 0)
            _openingResidents = (new(run), run.HeroId, region, outfits);

        void Add(OpeningOutfit outfit)
        {
            if (!outfits.Contains(outfit)) outfits.Enqueue(outfit);
        }
    }

    // Resolve one matched pair into the regular atlas per reading frame.
    // Skipping a page leaves the remaining costumes to normal on-demand loads.
    internal bool PrepareOpeningResidents(CampaignRun run, UnitSprites? sprites, int region)
    {
        if (_openingResidents is not { } pending) return true;
        if (pending.Region != region || pending.Hero != run.HeroId
            || !pending.Run.TryGetTarget(out var source) || source != run
            || sprites == null || Active || Visible || _run != null || !_streetReady
            || !TownSpatialView.ExplorationEnabled || run.World.Tick != 0 || !run.Time.PlayerPaused
            || run is not { HeroMode: true, Autoplay: false, RulesCourt: false, AwaitingBattle: null,
                HeroInCustody: false, Hero: { IsAlive: true, Army: < 0, Follows: < 0 } hero }
            || run.World.LocationOf(hero) != region || run.StationaryTownOf(hero) != region)
        {
            _openingResidents = null;
            return true;
        }

        var outfit = pending.Outfits.Dequeue();
        sprites.ForDirectionalFolk(outfit.Culture, outfit.Role, rear: false, female: outfit.Female);
        if (pending.Outfits.Count > 0) return false;
        _openingResidents = null;
        return true;
    }
}
