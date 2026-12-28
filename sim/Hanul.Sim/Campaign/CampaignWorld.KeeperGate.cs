using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct KeeperGateOffer(int Hero, int Army, int Region, int Entry,
    int Host, int House, int Pattern, bool Kitchen)
{
    // Most significant knock first, 0 left / 1 right. A shared table echoes
    // the call. The watch across the threshold answers on the other ring.
    public int Answer => Kitchen ? Pattern : Pattern ^ 15;
}

public sealed record OpenKeeperGateCommand : SimCommand
{
    public required KeeperGateOffer Offer { get; init; }
    public required int Reply { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId ScrapedRoll = ContentId.Parse("core:saga/lh2_archive");
    private static readonly ContentId GateTestimony = ContentId.Parse("core:saga/lh3_adoption");

    // The subject, hearing, answer and subsequent annals belong to the existing
    // saga. Only the physical approach to the house is transient.
    public int KeeperHearing(int hero) => LatestHeroSagaEntry(BeatIndex(GateTestimony), hero);

    public KeeperGateOffer? KeeperGateFor(int hero)
    {
        if (ArchiveReceiptFor(hero) is not { } slip || SealCarriedBy(hero) is not { Served: true } seal ||
            BeatIndex(GateTestimony) < 0 || KeeperHearing(hero) >= 0) return null;
        int address = LatestHeroSagaEntry(BeatIndex(ScrapedRoll), hero);
        int region = seal.Offer.Archive;
        if (address < 0 || _sagaLog[address].Region != region || SagaChosen(address) != 1 ||
            !CanCarrySeal(hero, region, out var army) || army == null || army.Id != seal.Offer.Army ||
            CharacterById(hero) is not { } bearer || !AtRestForSaga(bearer)) return null;

        Character? host = null;
        int best = int.MinValue;
        foreach (var head in _people)
        {
            if (head.Post != CharacterPost.Courtier || head.Army >= 0 || head.Faction != _regions[region].Owner ||
                head.Id == hero || IsHero(head.Id) || head.Children > 0 || head.House == bearer.House ||
                HouseOf(head) is not { Heir: < 0 } house || house.Head != head.Id || IsRulingHouse(house) ||
                !head.IsAdultAt(Day, DaysPerYear) || !AtSealDesk(head, region)) continue;
            int trust = OpinionOf(head, bearer);
            int care = PersonalityOf(head).Compassion;
            if (trust < 0 || care < 20) continue;
            // Prefer a house that can actually offer succession. A witness
            // from another culture can open the record, never the bloodline.
            int score = (CanJoinSubjectHouse(bearer, head, region) ? 1000 : 0) + care + trust;
            if (score > best || (score == best && head.Id < host!.Id))
                (host, best) = (head, score);
        }
        if (host == null) return null;
        // A saved house / receipt pair always sounds the same. All patterns
        // use both rings, with no dependence on the simulation random stream.
        ReadOnlySpan<int> knocks = [0b0110, 0b1001, 0b0011, 0b1100, 0b0101, 0b1010];
        int key = (int)(((long)host.House + slip.Patron + slip.Strength) % knocks.Length);
        return new(hero, army.Id, region, address, host.Id, host.House, knocks[key], slip.Kitchen);
    }

    private bool OpenKeeperGate(OpenKeeperGateCommand command)
    {
        var q = command.Offer;
        if (HeroOf(command.PlayerId) != q.Hero || command.Reply != q.Answer || KeeperGateFor(q.Hero) != q)
            return false;
        var bearer = CharacterById(q.Hero)!;
        RecordSagaBeat(BeatIndex(GateTestimony), ServiceOf(bearer), bearer, q.Region, q.Host);
        SoulOf(q.Hero)?.Remember(new Memory(Day, MemoryKind.Met, q.Host, q.Region, 2));
        SoulOf(q.Host)?.Remember(new Memory(Day, MemoryKind.MetHero, q.Hero, q.Region, 2));
        return true;
    }

    // Only a public signature tells the sponsor whom to seek. Their existing
    // affections and personalities decide how the conversation actually goes.
    private void ReadKeeperNotice(SagaEntry entry)
    {
        if (ArchiveReceiptFor(entry.Hero) is not { } meal || meal.Patron == entry.Subject ||
            CharacterById(meal.Patron) is not { } donor || CharacterById(entry.Subject) is not { } host ||
            !Mingles(donor) || !Mingles(host) || !AtSealDesk(donor, entry.Region) || !AtSealDesk(host, entry.Region) ||
            donor.Faction != host.Faction || AtWar(donor.Faction, _regions[entry.Region].Owner) ||
            OpinionOf(donor, host) < 0 || PersonalityOf(donor).Compassion < 30) return;
        Meet(donor, host, entry.Region, forced: false);
    }

    public Conversation? KeeperConversation(int index)
    {
        if ((uint)index >= (uint)_sagaLog.Count || SagaChosen(index) != 0) return null;
        var entry = _sagaLog[index];
        if (_beatDefs[entry.Beat].Id != GateTestimony || ArchiveReceiptFor(entry.Hero) is not { } meal) return null;
        for (int i = _talks.Count - 1; i >= 0; i--)
        {
            var t = _talks[i];
            if (t.Day < entry.Day) break;
            if (t.Region == entry.Region && ((t.A == meal.Patron && t.B == entry.Subject) ||
                (t.B == meal.Patron && t.A == entry.Subject))) return t;
        }
        return null;
    }

    private bool KeeperWitnessOnly(SagaEntry entry) =>
        _beatDefs[entry.Beat].Id == GateTestimony && CharacterById(entry.Hero) is { } hero &&
        CharacterById(entry.Subject) is { } head && hero.Culture != head.Culture;

    private static readonly LocalizedText WitnessAtTheGate = new()
    {
        Ko = "{subjectTopic} 빗장을 반쯤 밀고 배급표를 등불에 비췄다. “이 그릇을 아직도 그리는군요.”\n\n문지기의 글씨는 두 줄이었다. ‘아궁이 곁에서 아기가 울었다. 안에서 문을 걸었다.’ 명을 내린 이와 아이를 안고 나간 이의 자리는 비어 있었다.\n\n“그날 못 먹인 한 그릇을 대대로 지어 왔소. 우리 집 성을 드릴 수는 없어도 내 이름은 빌려드리리다. 다만 아이들 이름은 덮어 주시오.”",
        En = "{subject} slides the bolt halfway and holds the tally to the light. “They still draw that bowl.”\n\nTwo lines in the keeper’s hand. A baby cried by the stove. I barred the gate from inside. Two names are missing. Who gave the order? Who carried the child out?\n\n“Every generation cooks the meal we never served that night. I cannot give you our surname, but you may use my name. Cover the children’s names, please.”"
    };
}
