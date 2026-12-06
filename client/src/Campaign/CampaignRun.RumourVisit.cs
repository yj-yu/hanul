using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal SavedRumourVisit? RumourVisit { get; set; }
    private readonly List<SavedRumourNote> _rumourNotes = new();
    internal IReadOnlyList<SavedRumourNote> RumourNotes => _rumourNotes;

    internal SavedRumourNote? RumourNoteOf(int id)
    {
        foreach (SavedRumourNote note in _rumourNotes)
            if (note.Rumour == id)
                return note;
        return null;
    }

    internal int RumourAccountRegion(Rumour rumour, int here) =>
        RumourNoteOf(rumour.Id)?.HeardAt ?? here;

    internal bool CanReadRumour(Rumour rumour, Character hero, int here) =>
        !rumour.Debunked && (World.RumourKnownAt(rumour, here)
            || RumourNoteOf(rumour.Id) is { } note && note.Fits(World, hero, rumour));

    internal bool NoteRumour(Rumour rumour)
    {
        if (Hero is not { IsAlive: true } hero || _rumourNotes.Count >= SavedRumourNote.Limit
            || RumourNoteOf(rumour.Id).HasValue)
            return false;

        var note = new SavedRumourNote(rumour.Id, StationaryTownOf(hero));
        if (!note.Fits(World, hero, rumour))
            return false;

        _rumourNotes.Insert(0, note);
        return true;
    }

    internal void RemoveRumourNote(int id) => _rumourNotes.RemoveAll(note => note.Rumour == id);

    private void TrimRumourNotes()
    {
        if (_rumourNotes.Count == 0)
            return;
        if (Hero is not { IsAlive: true } hero)
            _rumourNotes.Clear();
        else
            _rumourNotes.RemoveAll(note => !World.Rumours.Any(rumour => note.Fits(World, hero, rumour)));
    }

    private void CheckRumourVisit()
    {
        TrimRumourNotes();
        if (RumourVisit is not { } visit)
            return;
        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour);
        if (Hero is not { IsAlive: true } hero || hero.Id != visit.Hero || rumour is null || rumour.Debunked
            || World.Day - rumour.Day > CampaignWorld.RumourDays
            || World.RumourReportOf(hero.Id, rumour.Id) is { Kind: MemoryKind.RumourCorroborated
                or MemoryKind.RumourCorrected or MemoryKind.RumourNamed }
            || World.RumourReportOf(hero.Id, rumour.Id) is { Kind: MemoryKind.RumourUnclear, Region: var region }
                && region != rumour.Region)
            RumourVisit = null;
    }

    internal Rumour? RumourVisitHere()
    {
        if (RumourVisit is not { } visit || Hero is not { IsAlive: true } hero || visit.Hero != hero.Id
            || StationaryTownOf(hero) != visit.Region || AwaitingBattle is not null || AutoResolvingBattle is not null)
            return null;

        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour);
        if (rumour is null || rumour.Debunked || World.Day - rumour.Day > CampaignWorld.RumourDays)
            return null;
        var report = World.RumourReportOf(hero.Id, rumour.Id);
        if (visit.Region == rumour.Region && report is { Kind: MemoryKind.RumourFabricated }
            || report is { Kind: MemoryKind.RumourFabricated, Region: var target } && target == visit.Region)
            return rumour;

        if (visit.Region == rumour.Region && report is { Kind: MemoryKind.RumourUnclear })
            return rumour.Regions.Any(town => World.CanCheckRumourWitness(hero, rumour, town)) ? rumour : null;

        var inquiry = visit.Region == rumour.Region ? RumourInquiryAction.Investigate : RumourInquiryAction.CheckWitness;
        return World.RumourInquiryObstacle(hero, rumour, inquiry) is null or "busy" or "silver" ? rumour : null;
    }
}
