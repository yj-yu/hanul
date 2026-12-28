using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct VeinOffer(int Site, int Hero, int Battle, int Battlefield, ContentId Unit,
        MapNote Flag, SpoilsShareQuote Jar, SpoilsShareQuote Purse);
    internal readonly record struct VeinReply(bool Song, int Kept, int Shared, bool Marked);

    private static readonly ContentId MountainHymn = ContentId.Parse("core:book/hymn_moeeomi");

    // The inscription is a bilingual travel memento, never a receipt for money or a soldier.
    // Removing or editing it hides the echo. Reading it cannot execute another division.
    private string Inscription(int site, bool song) =>
        BirdNote(site) + (song ? "  합창 (Chorus)" : "  정적 (Hush)");

    private bool AtVein(int site) => HeroMode && !Autoplay && Hero is { IsAlive: true, TravelTo: < 0 } hero
        && (uint)site < (uint)World.Sites.Count && World.Sites[site].Region == World.LocationOf(hero)
        && World.KindOf(World.Sites[site]).Id.Value == "core:sitekind/vein_altar" && World.RoomsOf(World.Sites[site]) == 0;

    internal bool? VeinMemory(int site)
    {
        if (!AtVein(site) || Explorer is not { } ex || ex.Sites[site] != SiteKnowledge.Visited) return null;
        int region = World.Sites[site].Region;
        if (ex.Notes.Find(n => n.Region == region) is not { Mark: MapMark.Flag } flag) return null;
        if (flag.Note == Inscription(site, true)) return true;
        if (flag.Note == Inscription(site, false)) return false;
        return null;
    }

    // A familiar unit, not an invented named companion. Require the actual victory and
    // its still unshared spoils. A later victory replaces the pool, even in the same town.
    internal VeinOffer? VeinAt(int site)
    {
        if (!AtVein(site) || Hero is not { } hero || Explorer is not { } ex
            || ex.Sites[site] is not (SiteKnowledge.Found or SiteKnowledge.Visited)
            || World.ArmyLedBy(hero.Id) is not { State: ArmyState.Idle, IsAlive: true } army
            || army.Node != World.Sites[site].Region || !CanShareArmySpoils(army)
            || World.SpoilsOf(army.Id) is not { } pool
            || ex.Notes.Find(n => n.Region == army.Node) is not { Mark: MapMark.Flag } flag
            || flag.Note != BirdNote(site) || Inscription(site, true).Length > Hanul.Sim.Campaign.People.Explorer.MaxNoteLength)
            return null;
        var report = _recentBattleReviews.LastOrDefault(r => r.Army == army.Id && r.WinningArmy == army.Id);
        if (report is null || report.Commander != hero.Id || !report.HasRecentGuardReturn(World.Tick)
            || report.Tick / CampaignWorld.TicksPerDay != pool.Day
            || report.GuardReturn is not { LedHome: true } guard || guard.Survivors <= guard.Wounded
            || !army.Squads.Any(s => s.Unit == guard.Unit && s.Count > 0 && s.Veterans > 0)) return null;

        SpoilsShareQuote? jar = null, purse = null;
        foreach (int i in World.RevelsFor(army))
        {
            switch (World.RevelDefs[i].Id.Value)
            {
                case "core:revel/hanmoe_makgeolli": jar = World.QuoteSpoilsShare(hero, i); break;
                case "core:revel/lions_share": purse = World.QuoteSpoilsShare(hero, i); break;
            }
        }
        if (jar is null || purse is null) return null;
        return new VeinOffer(site, hero.Id, report.BattleId, report.Region, guard.Unit, flag, jar.Value, purse.Value);
    }

    internal bool KnowsMountainHymn => World.HasRead(HeroId, World.BookIndex(MountainHymn));

    // The command already used by the army screen debits the pool and applies reactions.
    // Only its observed receipt can start the answer. A stale price cannot trigger a song.
    internal VeinReply? AnswerVein(VeinOffer shown, bool song)
    {
        if (!CanActAtTea || Explorer is not { } ex || ex.Sites[shown.Site] != SiteKnowledge.Visited
            || VeinAt(shown.Site) != shown || !KnowsMountainHymn
            || _simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer &&
                c is ShareSpoilsCommand or BuySpoilsRationsCommand or MarkMapCommand)) return null;
        var quote = song ? shown.Jar : shown.Purse;
        int tick = World.Tick, region = shown.Flag.Region;
        bool paid = false;
        void Receipt(CampaignEvent e)
        {
            if (e.Kind == CampaignEventKind.SpoilsShared && e.Tick == tick && e.ArmyA == quote.Pool.Army
                && e.CharacterA == shown.Hero && e.Value == quote.Revel && e.ArmyB == quote.Kept) paid = true;
        }
        Time.Pause();
        EventSeen += Receipt;
        try { OrderSpoilsShare(quote); }
        finally { EventSeen -= Receipt; }
        if (!paid) return null;

        string where = RegionName(region), field = RegionName(shown.Battlefield);
        string line = song
            ? Loc.F("{0} 맥 제단에서 {1} 승전 뒤 남은 전리품 중 은 {2}냥을 병사들에게 돌렸다. 찬가의 빈 줄을 고향 노래로 이었다.", where, field, quote.SoldiersShare)
            : Loc.F("{0} 맥 제단에서 {1} 승전 뒤 남은 전리품 중 은 {2}냥을 장수가 쥐었다. 병사들이 술독을 닫았다. 찬가의 한 줄은 비어 있었다.", where, field, quote.Kept);
        Chronicle.Add(tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            key: $"vein:{shown.Battle}:{shown.Site}", region: region, namedPeople: [shown.Hero]);

        bool marked = false;
        if (CanActAtTea && HeroId == shown.Hero && ex.Notes.Contains(shown.Flag)
            && !_simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer && c is MarkMapCommand))
        {
            MarkMap(region, MapMark.Flag, Inscription(shown.Site, song));
            marked = StepOnce() && VeinMemory(shown.Site) == song;
        }
        return new VeinReply(song, quote.Kept, quote.SoldiersShare, marked);
    }
}
