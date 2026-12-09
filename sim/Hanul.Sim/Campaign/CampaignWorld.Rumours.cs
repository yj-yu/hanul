using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 살아 있는 소문: talk travels the way people do. Every couple of days a rumour reaches the regions next to where it
/// is told, surely along a road and only now and then over open country or sea; travellers and marching armies carry
/// the freshest talk one region ahead of them every day. The farther from where it started, the more it has swollen in
/// the telling (<see cref="TwistAt"/>), and swollen talk weighs more with whoever hears it. A rumour someone planted
/// (a 계책 ploy) works on every region it reaches, until somewhere a sharp mind sees through it: then it dies, and
/// sometimes the trail leads back to whoever planted it. The spreading itself draws from no random stream: whether talk
/// crosses open country is mixed from the rumour, the region and the day.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Talk this many days old or younger is what travellers carry ahead of them.</summary>
    public const int FreshTalkDays = 12;

    /// <summary>Percent chance each spreading that talk crosses a link without a road (open country, a strait).</summary>
    public const int OffRoadSpread = 50;

    /// <summary>The most a rumour can be twisted in the telling.</summary>
    public const int MaxTwist = 3;

    private const int SharedMemorialReputeReach = 2;

    /// <summary>The latest shared memorial for this person that the town has heard about from elsewhere.</summary>
    public Rumour? SharedMemorialHeardAt(int person, int town)
    {
        if (!HasTown(town))
            return null;
        for (int i = _rumours.Count - 1; i >= 0; i--)
        {
            Rumour rumour = _rumours[i];
            if (rumour.Kind == RumourKind.SharedMemorial && rumour.Subject == person && rumour.Region != town
                && !rumour.Debunked && Day - rumour.Day <= FreshTalkDays && rumour.Knows(town))
                return rumour;
        }
        return null;
    }

    private readonly List<int> _rumourFront = new();
    private int[] _rumourStamp = Array.Empty<int>();
    private int _rumourStampNow;

    /// <summary>How far the rumour has swollen by the time it is told in the region: 0 (as it happened) to <see cref="MaxTwist"/>.</summary>
    public int TwistAt(Rumour rumour, int region)
    {
        ArgumentNullException.ThrowIfNull(rumour);
        int hops = Hops(rumour.Region, region);
        return hops >= Unreachable ? MaxTwist : Math.Clamp(hops * rumour.Swell / 100, 0, MaxTwist);
    }

    /// <summary>Whether the news is good for whoever it is about (praise, victory), bad (slander, defeat), or neither (0).</summary>
    public static int RumourTone(RumourKind kind) => kind switch
    {
        RumourKind.Victory or RumourKind.Tournament or RumourKind.Legend or RumourKind.Conquest or RumourKind.Joined or RumourKind.Avenged
            or RumourKind.Cleared or RumourKind.Glory or RumourKind.Fortune or RumourKind.Praise or RumourKind.Wed or RumourKind.Sworn or RumourKind.ReliefDelivered or RumourKind.SharedMemorial => 1,
        RumourKind.Fell or RumourKind.Captured or RumourKind.Death or RumourKind.Feud or RumourKind.Spurned or RumourKind.Slander or RumourKind.Unrest
            or RumourKind.Provoke or RumourKind.Discord or RumourKind.Burned or RumourKind.Misled or RumourKind.Ambushed or RumourKind.Outlaws => -1,
        _ => 0,
    };

    /// <summary>A number mixed from the rumour, a region and a day; the same inputs always give the same number.</summary>
    private ulong RumourMix(int rumour, int region, int day)
    {
        ulong x = _soulSeed ^ ((ulong)(uint)rumour * 0x9E37_79B9_7F4A_7C15UL) ^ ((ulong)(uint)region * 0xC2B2_AE3D_27D4_EB4FUL) ^ ((ulong)(uint)day * 0x1656_67B1_9E37_79F9UL);
        x ^= x >> 33;
        x *= 0xFF51_AFD7_ED55_8CCDUL;
        x ^= x >> 33;
        x *= 0xC4CE_B9FE_1A85_EC53UL;
        x ^= x >> 33;
        return x;
    }

    /// <summary>Old talk is forgotten; the rest spreads a ring further every couple of days and rides ahead with travellers.</summary>
    private void SpreadRumours()
    {
        for (int i = _rumours.Count - 1; i >= 0; i--)
        {
            Rumour rumour = _rumours[i];
            int age = Day - rumour.Day;
            if (age > RumourDays || rumour.Debunked)
            {
                _rumours.RemoveAt(i);
            }
        }

        for (int i = 0; i < _rumours.Count; i++)
        {
            Rumour rumour = _rumours[i];
            int age = Day - rumour.Day;
            if (age > 0 && age % RumourSpreadDays == 0)
            {
                SpreadRing(rumour);
            }
        }

        CarryTalk();
        _rumours.RemoveAll(r => r.Debunked);
    }

    /// <summary>The rumour reaches every region next to one where it is told, as far as its news carries.</summary>
    private void SpreadRing(Rumour rumour)
    {
        if (_rumourStamp.Length != _regions.Length)
        {
            _rumourStamp = new int[_regions.Length];
            _rumourStampNow = 0;
        }

        _rumourStampNow++;
        _rumourFront.Clear();
        List<int> told = rumour.Regions;
        for (int i = 0; i < told.Count; i++)
        {
            int from = told[i];
            int[] links = _links[from];
            for (int k = 0; k < links.Length; k++)
            {
                int to = links[k];
                if (_rumourStamp[to] == _rumourStampNow || rumour.Knows(to) || Hops(rumour.Region, to) > rumour.MaxReach)
                {
                    continue;
                }

                if (!IsRoad(from, to) && (int)(RumourMix(rumour.Id, to, Day) % 100) >= OffRoadSpread)
                {
                    continue;
                }

                _rumourStamp[to] = _rumourStampNow;
                _rumourFront.Add(to);
            }
        }

        _rumourFront.Sort();
        for (int i = 0; i < _rumourFront.Count && !rumour.Debunked; i++)
        {
            TellRumour(rumour, _rumourFront[i]);
        }
    }

    /// <summary>Marching armies and people on a journey carry the fresh talk of where they stand one region ahead.</summary>
    private void CarryTalk()
    {
        if (_rumours.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive)
            {
                continue;
            }

            if (army.Node >= 0 && army.Path.Count > 0)
            {
                CarryTalk(army.Node, army.Path[0]);
            }
            else if (army.Node < 0 && army.EdgeFrom >= 0 && army.EdgeTo >= 0)
            {
                CarryTalk(army.EdgeFrom, army.EdgeTo);
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.TravelTo < 0)
            {
                continue;
            }

            int here = LocationOf(person);
            if (here < 0 || here == person.TravelTo)
            {
                continue;
            }

            int next = -1;
            int best = Hops(here, person.TravelTo);
            int[] links = _links[here];
            for (int k = 0; k < links.Length; k++)
            {
                int hops = Hops(links[k], person.TravelTo);
                if (hops < best)
                {
                    best = hops;
                    next = links[k];
                }
            }

            if (next >= 0)
            {
                CarryTalk(here, next);
            }
        }
    }

    private void CarryTalk(int from, int to)
    {
        if (from < 0 || to < 0 || from >= _regions.Length || to >= _regions.Length || from == to)
        {
            return;
        }

        for (int i = 0; i < _rumours.Count; i++)
        {
            Rumour rumour = _rumours[i];
            if (!rumour.Debunked && Day - rumour.Day <= FreshTalkDays && rumour.Knows(from) && !rumour.Knows(to) && Hops(rumour.Region, to) <= rumour.MaxReach + 1)
            {
                TellRumour(rumour, to);
            }
        }
    }

    /// <summary>The rumour is told in a new region: a planted one does its work there, unless it is seen through.</summary>
    private void TellRumour(Rumour rumour, int region)
    {
        if (!rumour.Tell(region))
        {
            return;
        }

        int hops = Hops(rumour.Region, region);
        rumour.Reach = Math.Max(rumour.Reach, Math.Min(hops, rumour.MaxReach + 1));
        if (rumour.Planted)
        {
            PloyReached(rumour, region);
        }
        else if (rumour.Kind == RumourKind.ReliefDelivered && !_sea[region]
            && CharacterById(rumour.Subject) is { IsAlive: true } courier)
        {
            AddRepute(courier, region, hops == 1 ? 10 : 4);
        }
        else if (rumour.Kind == RumourKind.SharedMemorial && HasTown(region) && hops is >= 1 and <= SharedMemorialReputeReach
            && CharacterById(rumour.Subject) is { IsAlive: true } patron)
        {
            AddRepute(patron, region, hops == 1 ? 3 : 1);
            HearSharedMemorial(patron, region, rumour);
        }
    }
}
