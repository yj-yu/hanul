using System;
using System.Collections.Generic;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>What a chronicle line is about, for the chronicle's filter tabs.</summary>
public enum ChronicleTopic
{
    /// <summary>Armies, battles, raids, outlaws and the sea.</summary>
    War,

    /// <summary>Courts and their dealings: offices, offers, schemes, marriages and wars of words.</summary>
    Court,

    /// <summary>Towns, manors, buildings, edicts, laws and trade.</summary>
    Realm,

    /// <summary>People's lives: births, deaths, meetings, oaths, feasts and the road.</summary>
    People,
}

/// <summary>How much a chronicle line matters: routine news folds away, major news is lit.</summary>
public enum ChronicleWeight
{
    /// <summary>Everyday news (talk, encounters, refused offers): shown dim and kept off the map's short log.</summary>
    Routine,

    /// <summary>Ordinary news.</summary>
    Normal,

    /// <summary>News that changes the world (a region taken, a war declared, a ruler dead): shown in gold.</summary>
    Major,
}

/// <summary>
/// One line of the chronicle. A line that happens again soon after (the same raid every night, a town's talk) is
/// not written twice: its <see cref="Count"/> grows and it moves to the newest place.
/// </summary>
public sealed class ChronicleEntry
{
    /// <summary>The tick it last happened, or -1 for a line read from an old save (its time is inside the text).</summary>
    public int Tick { get; internal set; }

    /// <summary>The tick it first happened.</summary>
    public int FirstTick { get; internal set; }

    /// <summary>What happened, without the date.</summary>
    public string Text { get; internal set; } = string.Empty;

    /// <summary>The words to show when it happened more than once, or null to keep <see cref="Text"/>.</summary>
    public string? Summary { get; internal set; }

    /// <summary>How many times it happened.</summary>
    public int Count { get; internal set; } = 1;

    /// <summary>What it is about.</summary>
    public ChronicleTopic Topic { get; init; }

    /// <summary>How much it matters.</summary>
    public ChronicleWeight Weight { get; init; }

    /// <summary>True when it touches the player's court, army or hero.</summary>
    public bool Ours { get; init; }

    /// <summary>The merge key: lines with the same key close together fold into one.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>The region it happened in (the latest one for a folded repeat), or -1: a click on the line looks there.</summary>
    public int Region { get; internal set; } = -1;

    /// <summary>People named in the displayed account of the event.</summary>
    public IReadOnlyList<int> NamedPeople { get; internal set; } = Array.Empty<int>();

    /// <summary>The words shown: the summary once it repeats, and a "×N" mark.</summary>
    public string Shown => Count > 1 ? $"{Summary ?? Text} ×{Count}" : Text;

    /// <summary>True when it should stand on the map's short log (routine news stays in the full chronicle).</summary>
    public bool Headline => Weight != ChronicleWeight.Routine;
}

/// <summary>
/// The chronicle's lines, folded so that repeats do not fill it: the client keeps one of these per run, the map's
/// short log shows its newest headlines and the full chronicle (Z) lists it by day with filters.
/// </summary>
public sealed class ChronicleBook
{
    /// <summary>How many lines are kept.</summary>
    public const int Length = 240;

    /// <summary>How far back (in lines) a repeat is looked for.</summary>
    private const int MergeReach = 12;

    private readonly List<ChronicleEntry> _entries = new();
    private int _version;

    /// <summary>The lines, oldest first.</summary>
    public IReadOnlyList<ChronicleEntry> Entries => _entries;

    /// <summary>Grows on every change, so views know when to redraw.</summary>
    public int Version => _version;

    /// <summary>
    /// Writes a line, or folds it into the same line written shortly before (same key, within
    /// <paramref name="window"/> ticks and the last few lines).
    /// </summary>
    public ChronicleEntry Add(int tick, string text, ChronicleTopic topic, ChronicleWeight weight, bool ours, string? key = null, string? summary = null, int window = 0, int region = -1, IReadOnlyList<int>? namedPeople = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        string k = key ?? text;
        _version++;
        for (int i = _entries.Count - 1; i >= 0 && i >= _entries.Count - MergeReach; i--)
        {
            ChronicleEntry old = _entries[i];
            if (old.Key == k && old.Tick >= 0 && tick - old.Tick <= window)
            {
                old.Count++;
                old.Tick = tick;
                old.Text = text;
                old.Summary = summary;
                old.Region = region >= 0 ? region : old.Region;
                old.NamedPeople = summary is null && namedPeople is not null ? namedPeople : Array.Empty<int>();
                _entries.RemoveAt(i);
                _entries.Add(old);
                return old;
            }
        }

        var entry = new ChronicleEntry
        {
            Tick = tick, FirstTick = tick, Text = text, Summary = summary, Topic = topic, Weight = weight,
            Ours = ours, Key = k, Region = region, NamedPeople = namedPeople ?? Array.Empty<int>(),
        };
        _entries.Add(entry);
        if (_entries.Count > Length)
        {
            _entries.RemoveRange(0, _entries.Count - Length);
        }

        return entry;
    }

    /// <summary>Puts back lines from a save with their known locations.</summary>
    public void AddSaved(IReadOnlyList<string> lines, IReadOnlyDictionary<int, int>? locations,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? people)
    {
        ArgumentNullException.ThrowIfNull(lines);
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            int region = locations?.GetValueOrDefault(i, -1) ?? -1;
            _entries.Add(new ChronicleEntry
            {
                Tick = -1, FirstTick = -1, Text = line, Topic = ChronicleTopic.People,
                Weight = ChronicleWeight.Normal, Key = line, Region = region,
                NamedPeople = people?.GetValueOrDefault(i) ?? Array.Empty<int>(),
            });
        }

        _version++;
    }

    /// <summary>The newest <paramref name="count"/> headlines, oldest first.</summary>
    public List<ChronicleEntry> Headlines(int count)
    {
        var picked = new List<ChronicleEntry>(count);
        for (int i = _entries.Count - 1; i >= 0 && picked.Count < count; i--)
        {
            if (_entries[i].Headline)
            {
                picked.Add(_entries[i]);
            }
        }

        picked.Reverse();
        return picked;
    }

    /// <summary>How many routine lines came after the oldest of these headlines (folded out of the short log).</summary>
    public int RoutineSince(ChronicleEntry? oldest)
    {
        int n = 0;
        for (int i = _entries.Count - 1; i >= 0 && !ReferenceEquals(_entries[i], oldest); i--)
        {
            if (!_entries[i].Headline)
            {
                n += _entries[i].Count;
            }
        }

        return n;
    }
}

/// <summary>Sorts campaign events into the chronicle's topics and weights.</summary>
public static class ChronicleRules
{
    /// <summary>The topic of an event kind.</summary>
    public static ChronicleTopic TopicOf(CampaignEventKind kind)
    {
        switch (kind)
        {
            case CampaignEventKind.PersonalSupport or CampaignEventKind.PersonalFavorRepaid or CampaignEventKind.SharedHousePeaceMeal:
                return ChronicleTopic.People;
            case CampaignEventKind.CourtReferral or CampaignEventKind.MarriageRefused or CampaignEventKind.Marriage or CampaignEventKind.CharacterRecruited or CampaignEventKind.CharacterRefused
                or CampaignEventKind.CharacterLeft or CampaignEventKind.CharacterAppointed or CampaignEventKind.HeirNamed or CampaignEventKind.RulerSucceeded or CampaignEventKind.RegencyStarted or CampaignEventKind.HouseTieEchoed
                or CampaignEventKind.HousePeaceHonoredAtInheritance or CampaignEventKind.HousePeaceHonoredInFaith or CampaignEventKind.InheritedFaithAccordHonored or CampaignEventKind.HousePeaceHonoredAtMarriage
                or CampaignEventKind.TruceSigned or CampaignEventKind.WarDeclared or CampaignEventKind.PeaceOffered or CampaignEventKind.PeaceMade
                or CampaignEventKind.AllianceOffered or CampaignEventKind.AllianceFormed or CampaignEventKind.AllianceBroken or CampaignEventKind.GiftSent
                or CampaignEventKind.RansomOffered or CampaignEventKind.RansomPaid or CampaignEventKind.OfferRefused or CampaignEventKind.OfferLapsed
                or CampaignEventKind.Promoted or CampaignEventKind.FiefGranted or CampaignEventKind.FiefLost or CampaignEventKind.FiefInherited
                or CampaignEventKind.Murdered or CampaignEventKind.HookUsed or CampaignEventKind.SpymasterAppointed or CampaignEventKind.Revolt
                or CampaignEventKind.HouseRose or CampaignEventKind.SuccessorNamed or CampaignEventKind.Pardoned or CampaignEventKind.CharacterExecuted
                or CampaignEventKind.GovernorSubmitted:
                return ChronicleTopic.Court;
            case CampaignEventKind.ArmyRaised or CampaignEventKind.WagesUnpaid or CampaignEventKind.RebelsRose or CampaignEventKind.RegionDefected
                or CampaignEventKind.VictoryWon or CampaignEventKind.ManorSacked or CampaignEventKind.ManorMustered:
                return kind is CampaignEventKind.ManorSacked or CampaignEventKind.ManorMustered or CampaignEventKind.ArmyRaised ? ChronicleTopic.War : ChronicleTopic.Realm;
        }

        string name = kind.ToString();
        if (Has(name, "Fleet", "Naval", "Storm", "Battle", "Army", "Militia", "Raid", "Plunder", "Band", "Outlaw", "Contract", "Desert", "FieldRansom",
                "Mission", "Captured", "Escaped", "Released", "Fell", "CitySacked", "SeaRaided", "Nemesis", "Siege", "Wanted", "HolyWar"))
        {
            return ChronicleTopic.War;
        }

        if (Has(name, "Scheme", "Secret", "Claim", "Faction", "Legacy", "CourtEvent", "Minister", "Stress"))
        {
            return ChronicleTopic.Court;
        }

        if (Has(name, "Sea", "Continent", "Trade", "City", "Region", "Building", "Doctrine", "Edict", "Tax", "Affair", "Venture", "Merchant", "Hoard",
                "Manor", "Estate", "Commoner", "Reform", "Law", "Bloc", "Training", "Faith", "Heresy", "Converted", "Excommunicated", "Atoned", "Rite",
                "Pilgrimage", "Tradition", "AgeReached", "CultureAccepted"))
        {
            return ChronicleTopic.Realm;
        }

        return ChronicleTopic.People;
    }

    /// <summary>The weight of an event kind before asking whether it touches the player.</summary>
    public static ChronicleWeight WeightOf(CampaignEventKind kind) => kind switch
    {
        CampaignEventKind.RegionCaptured or CampaignEventKind.ArmyDestroyed or CampaignEventKind.RulerSucceeded or CampaignEventKind.WarDeclared
            or CampaignEventKind.PeaceMade or CampaignEventKind.AllianceFormed or CampaignEventKind.AllianceBroken or CampaignEventKind.VictoryWon
            or CampaignEventKind.Revolt or CampaignEventKind.RebelsRose or CampaignEventKind.RegionDefected
            or CampaignEventKind.ManorSacked or CampaignEventKind.NavalBattle or CampaignEventKind.ContinentSighted or CampaignEventKind.ClaimWon
            or CampaignEventKind.Murdered or CampaignEventKind.CharacterExecuted or CampaignEventKind.HeroLineEnded or CampaignEventKind.HeirSucceeded
            or CampaignEventKind.LegendWon or CampaignEventKind.MonsterSlain or CampaignEventKind.HouseRose or CampaignEventKind.LawEnacted
            or CampaignEventKind.MonsterAppeared or CampaignEventKind.TournamentHeld or CampaignEventKind.HolyWarCalled or CampaignEventKind.HeresyOutbreak
            or CampaignEventKind.Excommunicated or CampaignEventKind.AgeReached or CampaignEventKind.CultureAccepted => ChronicleWeight.Major,
        CampaignEventKind.BattleOpened or CampaignEventKind.SoulsMet or CampaignEventKind.PersonalSupport or CampaignEventKind.PersonalFavorRepaid or CampaignEventKind.Arrived or CampaignEventKind.OfferRefused
            or CampaignEventKind.OfferLapsed or CampaignEventKind.MarriageRefused or CampaignEventKind.CharacterRefused or CampaignEventKind.MissionPosted
            or CampaignEventKind.MissionWithdrawn or CampaignEventKind.MissionTaken or CampaignEventKind.OutlawsGathered or CampaignEventKind.RaidBegun
            or CampaignEventKind.RegionPlundered or CampaignEventKind.ArmyMerged or CampaignEventKind.ArmyStarving or CampaignEventKind.ArmyDisbanded
            or CampaignEventKind.CommonerArrived or CampaignEventKind.CommonerLeft or CampaignEventKind.CommonerDied or CampaignEventKind.EstateBuilt
            or CampaignEventKind.RegionDeveloped or CampaignEventKind.FeastToast or CampaignEventKind.CardsDrawn or CampaignEventKind.Slept
            or CampaignEventKind.WokeUp or CampaignEventKind.Lodged or CampaignEventKind.Dined or CampaignEventKind.TrailMealCooked or CampaignEventKind.Packed or CampaignEventKind.RoadMealGiven or CampaignEventKind.Camped or CampaignEventKind.RestedAfloat
            or CampaignEventKind.ShortRoadCamp or CampaignEventKind.RodePastBedtime
            or CampaignEventKind.Hungry or CampaignEventKind.Weary or CampaignEventKind.SpymasterAppointed or CampaignEventKind.CharacterRecruited
            or CampaignEventKind.CharacterAppointed or CampaignEventKind.WandererAppeared or CampaignEventKind.SoughtService
            or CampaignEventKind.OfficerJoined or CampaignEventKind.OfficerLeft or CampaignEventKind.TaxChanged or CampaignEventKind.MonsterLeft
            or CampaignEventKind.TrainingBegun or CampaignEventKind.WantedLapsed or CampaignEventKind.MilitiaRaised or CampaignEventKind.Promoted
            or CampaignEventKind.GiftSent or CampaignEventKind.BandGrew or CampaignEventKind.FleetSailed or CampaignEventKind.FleetLanded
            or CampaignEventKind.FleetHeld or CampaignEventKind.HoardReleased or CampaignEventKind.MerchantHouseFounded
            or CampaignEventKind.ClaimGained or CampaignEventKind.CharacterEscaped or CampaignEventKind.MissionDone or CampaignEventKind.GreatRite
            or CampaignEventKind.PilgrimageBegun or CampaignEventKind.PilgrimageDone or CampaignEventKind.TraditionDropped => ChronicleWeight.Routine,
        _ => ChronicleWeight.Normal,
    };

    private static bool Has(string name, params string[] parts)
    {
        foreach (string part in parts)
        {
            if (name.Contains(part, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
