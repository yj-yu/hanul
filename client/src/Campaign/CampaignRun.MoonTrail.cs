using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct MoonRoute(int Site, int Next, MapNote? Flag, bool Revisit = false);

    // Map notes participate in the world hash. Keep the inscription readable in both
    // languages and independent of which language the player picked for this session.
    private string BirdNote(int siteId)
    {
        Site site = World.Sites[siteId];
        var names = World.LandmarkOf(site)?.Names ?? World.KindOf(site).Names;
        string title = $"{names.Ko} ({names.En})";
        var sisters = World.SitesIn(site.Region).Where(i => World.Sites[i].Kind == site.Kind).ToArray();
        string suffix = sisters.Length > 1 ? $" {Array.IndexOf(sisters, siteId) + 1}" : "";
        int room = Hanul.Sim.Campaign.People.Explorer.MaxNoteLength - suffix.Length;
        if (title.Length > room)
            title = title[..(char.IsHighSurrogate(title[room - 1]) ? room - 1 : room)];
        return title + suffix;
    }

    // Prefer a bird the player chose. An ordinary unmarked hermitage only calls
    // if the hero has actually heard of it, even after the arrival turns Rumoured into Found.
    internal MoonRoute? MoonTrailFrom(int here)
    {
        if (Autoplay || Hero is not { IsAlive: true, TravelTo: < 0 } hero
            || Explorer is not { } ex || World.LocationOf(hero) != here || World.IsSea(here)) return null;
        bool Waiting(int id) => (uint)id < (uint)ex.Sites.Length && ex.Sites[id] is SiteKnowledge.Rumoured or SiteKnowledge.Found;
        // A song stays at its altar. It never redirects a march from a different region.
        if (ex.Notes.Find(n => n.Region == here && n.Mark == MapMark.Flag) is { } local)
            foreach (int id in World.SitesIn(here))
                if (ex.Sites[id] == SiteKnowledge.Visited && (VeinMemory(id) != null
                    || KnowsMountainHymn && VeinAt(id) != null))
                    return new MoonRoute(id, here, local, true);
        for (int i = ex.Journal.Count - 1; i >= 0; i--)
        {
            var entry = ex.Journal[i];
            if (entry.Kind != JournalKind.Rumour || !Waiting(entry.Site)) continue;
            if (ex.Notes.Count != 0 && ex.Notes.Find(n => n.Region == entry.Region && n.Mark == MapMark.Flag) is { } pin
                && pin.Note == BirdNote(entry.Site)) return Route(entry.Site, pin);
        }
        // A map flag outlives the rolling travel journal.
        foreach (var pin in ex.Notes)
            if (pin.Mark == MapMark.Flag)
                foreach (int id in World.SitesIn(pin.Region))
                    if (Waiting(id) && BirdNote(id) == pin.Note) return Route(id, pin);
        for (int i = ex.Journal.Count - 1; i >= 0; i--)
        {
            var entry = ex.Journal[i];
            if (entry.Kind == JournalKind.Rumour && Waiting(entry.Site)
                && World.KindOf(World.Sites[entry.Site]).Id.Value == "core:sitekind/hermit_cell")
                return Route(entry.Site, null);
        }
        return null;

        MoonRoute? Route(int site, MapNote? flag)
        {
            int goal = World.Sites[site].Region;
            if (goal == here)
                return ex.Sites[site] == SiteKnowledge.Found ? new MoonRoute(site, here, flag) : null;
            if (World.ArmyById(hero.Army) is { } band)
            {
                if (!Commands(band) || band.State != ArmyState.Idle || band.Node != here
                    || World.FindPath(band, here, goal) is not { Count: > 0 } path
                    || path.Any(id => ex.Regions[id] == RegionKnowledge.Unknown)) return null;
                return new MoonRoute(site, path[0], flag);
            }

            // Rumours from tea reach up to three links away. Do not point into unknown country.
            var seen = new HashSet<int> { here };
            var queue = new Queue<(int At, int First, int Depth)>();
            queue.Enqueue((here, -1, 0));
            while (queue.TryDequeue(out var step))
            {
                foreach (int link in World.TravelLinksOf(step.At))
                {
                    if (ex.Regions[link] == RegionKnowledge.Unknown || !seen.Add(link)) continue;
                    int next = step.Depth == 0 ? link : step.First;
                    if (link == goal) return new MoonRoute(site, next, flag);
                    if (step.Depth < 2) queue.Enqueue((link, next, step.Depth + 1));
                }
            }
            return null;
        }
    }

    internal bool CanActAtTea => AwaitingBattle is null && !FightingElsewhere && AutoResolvingBattle is null
        && World.PendingBattles.Count == 0 && Hero is { IsAlive: true, TravelTo: < 0 } && !Autoplay;

    // Only the visit's own, newly recorded rumours get birds. Do not re-roll RevealNear
    // or infer gifts from the last couple of lines in a loaded journal.
    internal int[]? VisitWithBird(int id)
    {
        if (!CanActAtTea || Explorer is not { } ex || ex.Sites[id] != SiteKnowledge.Found
            || World.ExploreObstacle(Hero!, id) != null || World.RoomsOf(World.Sites[id]) != 0
            || _simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer && c is ExploreSiteCommand))
            return null;
        long revision = ex.JournalRevision;
        Time.Pause();
        ExploreSite(id);
        if (!StepOnce() || ex.Sites[id] != SiteKnowledge.Visited) return null;
        var fresh = ex.Journal.Skip(ex.FirstUnreadJournalIndex(revision)).ToList();
        int visit = fresh.FindIndex(e => e.Kind == JournalKind.Visited && e.Site == id);
        if (visit < 0 || World.KindOf(World.Sites[id]).Id.Value != "core:sitekind/hermit_cell") return [];
        var sites = new List<int>(2);
        for (int i = visit - 1; i >= 0 && sites.Count < 2 && fresh[i].Kind == JournalKind.Rumour; --i)
            if (CanSendBird(fresh[i].Site)) sites.Insert(0, fresh[i].Site);
        return sites.ToArray();
    }

    private bool CanSendBird(int id) => Explorer is { } ex && ex.Sites[id] == SiteKnowledge.Rumoured
        && ex.Notes.Count < Hanul.Sim.Campaign.People.Explorer.MaxNotes
        && !ex.Notes.Exists(n => n.Region == World.Sites[id].Region);

    internal bool SendTeaBird(int from, int to)
    {
        if (!CanActAtTea || Explorer is not { } ex || ex.Sites[from] != SiteKnowledge.Visited
            || World.LocationOf(Hero!) != World.Sites[from].Region || !CanSendBird(to)
            || _simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer && c is MarkMapCommand))
            return false;

        string note = BirdNote(to);
        int there = World.Sites[to].Region;
        Time.Pause();
        MarkMap(there, MapMark.Flag, note);
        if (!StepOnce() || !ex.Notes.Contains(new MapNote(there, MapMark.Flag, note))) return false;
        string line = Loc.F("{0}에서 차를 마신 {1}의 손끝을 떠나 달새가 날았다. 지도에 {2} 가는 길이 남았다.",
            SiteName(from), PersonName(HeroId), SiteName(to));
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            key: $"tea-bird:{from}:{to}", region: there, namedPeople: [HeroId]);
        return true;
    }
}
