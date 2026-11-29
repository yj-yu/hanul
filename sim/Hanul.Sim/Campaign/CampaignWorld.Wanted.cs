using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How a wanted notice ended.</summary>
public enum WantedStatus : byte
{
    /// <summary>Still on the gate.</summary>
    Open,

    /// <summary>Someone brought the chief down and was paid.</summary>
    Claimed,

    /// <summary>The days ran out.</summary>
    Expired,

    /// <summary>The chief died or left the outlaw's life by other means.</summary>
    Lapsed,
}

/// <summary>A court's price on one outlaw chief's head.</summary>
public sealed class WantedPoster
{
    public int Id { get; init; }

    public int Court { get; init; }

    public int Target { get; init; }

    public ContentId Notice { get; init; }

    public int Reward { get; init; }

    public int PostedDay { get; init; }

    public int Days { get; init; }

    public WantedStatus Status { get; set; }
}

/// <summary>
/// 현상 수배: every <see cref="WantedEvery"/> days, on a day of its own, a court with silver to spare names the most
/// famous outlaw chief whose band stands on its land and nails a notice to the gate, offering a reward above the
/// band's plain bounty (its own and its culture's wording, from content). Whoever scatters the chief's band while the
/// notice is up collects the reward from the court on top of the plain bounty; a notice whose days run out comes down,
/// and one whose chief dies, is taken or no longer leads a band lapses. One open notice per chief per court.
/// Posting and claiming draw nothing from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>A court considers posting a notice every this many days.</summary>
    public const int WantedEvery = 15;

    /// <summary>Open notices a court keeps on its gate at most.</summary>
    public const int MaxWantedPerCourt = 3;

    /// <summary>A court posts only with this much silver beyond the reward.</summary>
    public const int WantedReserve = 80;

    /// <summary>Renown for bringing a wanted chief down.</summary>
    public const int WantedFame = 5;

    private readonly List<WantedPoster> _wanted = new();
    private int _nextWantedId;
    private WantedDef[]? _wantedDefs;

    /// <summary>The wanted notice wordings of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<WantedDef> WantedDefs => _wantedDefs ??= Content.Wanted.ToArray();

    /// <summary>Every notice ever posted, in the order posted.</summary>
    public IReadOnlyList<WantedPoster> WantedPosters => _wanted;

    /// <summary>The open notices, in the order posted.</summary>
    public List<WantedPoster> OpenWanted()
    {
        var open = new List<WantedPoster>();
        for (int i = 0; i < _wanted.Count; i++)
        {
            if (_wanted[i].Status == WantedStatus.Open)
            {
                open.Add(_wanted[i]);
            }
        }

        return open;
    }

    /// <summary>The open notices on a person, in the order posted.</summary>
    public List<WantedPoster> WantedFor(int person)
    {
        var open = new List<WantedPoster>();
        for (int i = 0; i < _wanted.Count; i++)
        {
            if (_wanted[i].Status == WantedStatus.Open && _wanted[i].Target == person)
            {
                open.Add(_wanted[i]);
            }
        }

        return open;
    }

    /// <summary>Index of a notice's wording in <see cref="WantedDefs"/>, or -1.</summary>
    public int WantedIndexOf(ContentId id)
    {
        for (int i = 0; i < WantedDefs.Count; i++)
        {
            if (WantedDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The wording the court nails up on the day: one its culture uses, picked by the day and the court; -1 for none.</summary>
    public int WantedNoticeFor(int faction, int day)
    {
        if (!ValidFaction(faction))
        {
            return -1;
        }

        var fits = new List<int>();
        for (int i = 0; i < WantedDefs.Count; i++)
        {
            if (WantedDefs[i].Cultures.Count == 0 || WantedDefs[i].Cultures.Contains(_factions[faction].Culture))
            {
                fits.Add(i);
            }
        }

        return fits.Count == 0 ? -1 : fits[((day / WantedEvery) + faction) % fits.Count];
    }

    /// <summary>The outlaw band a chief leads, or null.</summary>
    public Army? BandOfChief(int chief)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Outlaw && _armies[i].General == chief)
            {
                return _armies[i];
            }
        }

        return null;
    }

    /// <summary>Posts a notice now (the daily turn and tests use it); null when the court cannot pay or already has one up on the chief.</summary>
    internal WantedPoster? PostWanted(int faction, Army band)
    {
        int index = WantedNoticeFor(faction, Day);
        if (index < 0 || band.General < 0 || HasOpenWanted(faction, band.General))
        {
            return null;
        }

        WantedDef def = WantedDefs[index];
        int reward = BountyOf(band) * def.RewardPercent / 100;
        if (_factions[faction].Silver < reward + WantedReserve)
        {
            return null;
        }

        var poster = new WantedPoster
        {
            Id = _nextWantedId++, Court = faction, Target = band.General, Notice = def.Id, Reward = reward, PostedDay = Day, Days = def.Days,
            Status = WantedStatus.Open,
        };
        _wanted.Add(poster);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WantedPosted, CapitalOf(faction), band.Id, -1, faction, band.General, Value: index, Amount: reward));
        return poster;
    }

    private bool HasOpenWanted(int faction, int person)
    {
        for (int i = 0; i < _wanted.Count; i++)
        {
            if (_wanted[i].Status == WantedStatus.Open && _wanted[i].Court == faction && _wanted[i].Target == person)
            {
                return true;
            }
        }

        return false;
    }

    private int OpenWantedOf(int faction)
    {
        int count = 0;
        for (int i = 0; i < _wanted.Count; i++)
        {
            if (_wanted[i].Status == WantedStatus.Open && _wanted[i].Court == faction)
            {
                count++;
            }
        }

        return count;
    }

    private void WantedDaily()
    {
        if (WantedDefs.Count == 0)
        {
            return;
        }

        // Notices come down when their days run out or their chief is no longer an outlaw chief.
        for (int i = 0; i < _wanted.Count; i++)
        {
            WantedPoster poster = _wanted[i];
            if (poster.Status != WantedStatus.Open)
            {
                continue;
            }

            Character? target = CharacterById(poster.Target);
            if (target is null || !target.IsAlive || BandOfChief(poster.Target) is null)
            {
                poster.Status = WantedStatus.Lapsed;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.WantedLapsed, CapitalOf(poster.Court), -1, -1, poster.Court, poster.Target, Value: WantedIndexOf(poster.Notice), Amount: 1));
            }
            else if (Day - poster.PostedDay >= poster.Days)
            {
                poster.Status = WantedStatus.Expired;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.WantedLapsed, CapitalOf(poster.Court), -1, -1, poster.Court, poster.Target, Value: WantedIndexOf(poster.Notice), Amount: 0));
            }
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            if ((Day + (f * 5)) % WantedEvery != 0 || RulerOf(f) is null || CapitalOf(f) < 0 || OpenWantedOf(f) >= MaxWantedPerCourt)
            {
                continue;
            }

            // The most famous chief whose band stands on the court's land and has no notice from it yet.
            Army? pick = null;
            int pickFame = -1;
            for (int i = 0; i < _armies.Count; i++)
            {
                Army band = _armies[i];
                if (!band.IsAlive || !band.Outlaw || band.General < 0 || HasOpenWanted(f, band.General))
                {
                    continue;
                }

                int region = RegionOf(band);
                if (region < 0 || _regions[region].Owner != f)
                {
                    continue;
                }

                int fame = CharacterById(band.General)?.Fame ?? 0;
                if (fame > pickFame)
                {
                    pick = band;
                    pickFame = fame;
                }
            }

            if (pick is not null)
            {
                PostWanted(f, pick);
            }
        }
    }

    /// <summary>The chief's band was scattered by the general: every open notice on the chief is paid.</summary>
    internal void ClaimWanted(int chief, Character? claimant, int region)
    {
        for (int i = 0; i < _wanted.Count; i++)
        {
            WantedPoster poster = _wanted[i];
            if (poster.Status != WantedStatus.Open || poster.Target != chief)
            {
                continue;
            }

            if (claimant is null || !claimant.IsAlive || claimant.Id == chief)
            {
                continue;
            }

            int paid = Math.Min(poster.Reward, Math.Max(0, _factions[poster.Court].Silver));
            _factions[poster.Court].Silver -= paid;
            claimant.Silver += paid;
            claimant.Fame += WantedFame;
            poster.Status = WantedStatus.Claimed;
            if (RulerOf(poster.Court) is { } lord && lord.Id != claimant.Id)
            {
                lord.ChangeRelation(claimant.Id, 6);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WantedClaimed, region, -1, -1, poster.Court, claimant.Id, chief, Value: WantedIndexOf(poster.Notice), Amount: paid));
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteWantedHash(StateHasher hasher)
    {
        hasher.Add(_nextWantedId);
        hasher.Add(_wanted.Count);
        for (int i = 0; i < _wanted.Count; i++)
        {
            WantedPoster p = _wanted[i];
            hasher.Add(p.Id);
            hasher.Add(p.Court);
            hasher.Add(p.Target);
            hasher.Add(p.Notice.Value);
            hasher.Add(p.Reward);
            hasher.Add(p.PostedDay);
            hasher.Add(p.Days);
            hasher.Add((int)p.Status);
        }
    }

    private void SaveWanted(SimWriter writer)
    {
        writer.WriteInt32(_nextWantedId);
        writer.WriteInt32(_wanted.Count);
        for (int i = 0; i < _wanted.Count; i++)
        {
            WantedPoster p = _wanted[i];
            writer.WriteInt32(p.Id);
            writer.WriteInt32(p.Court);
            writer.WriteInt32(p.Target);
            writer.WriteString(p.Notice.Value);
            writer.WriteInt32(p.Reward);
            writer.WriteInt32(p.PostedDay);
            writer.WriteInt32(p.Days);
            writer.WriteInt32((int)p.Status);
        }
    }

    private void LoadWanted(SimReader reader)
    {
        _wanted.Clear();
        _nextWantedId = reader.ReadInt32();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int court = reader.ReadInt32();
            int target = reader.ReadInt32();
            var notice = ContentId.Parse(reader.ReadString());
            int reward = reader.ReadInt32();
            int posted = reader.ReadInt32();
            int days = reader.ReadInt32();
            var status = (WantedStatus)reader.ReadInt32();
            _wanted.Add(new WantedPoster { Id = id, Court = court, Target = target, Notice = notice, Reward = reward, PostedDay = posted, Days = days, Status = status });
        }
    }
}
