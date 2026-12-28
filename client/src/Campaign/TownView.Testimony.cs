using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A report alone cannot place anyone on the street. Both speakers must still be free here.
    internal bool CanMeetWitnesses(Testimony account)
    {
        return account.Stage != TestimonyStage.Closed && AtHearing(account)
            && World.TestimonyFor(HeroId) == account && Here(account.Witness) && Here(account.Listener);

        bool Here(int id) => World.CharacterById(id) is
            { Army: < 0, Follows: < 0, Post: CharacterPost.Courtier or CharacterPost.Governor } person
            && person.Faction == account.Faction && !World.IsHero(id) && person.IsAdultAt(World.Day, World.DaysPerYear)
            && StationaryTownOf(person) == account.Town && !World.IsOfficer(person) && !World.IsBusy(person)
            && !World.IsWorkingMarketShift(person) && World.MissionOf(id) is null;
    }
}

public partial class TownView
{
    private StreetPair? LocalTestimony(CampaignRun run)
    {
        if (!run.HeroMode || run.World.TestimonyFor(run.HeroId) is not { } account
            || account.Town != _region || !run.CanMeetWitnesses(account))
        {
            return null;
        }

        // The testimony came from a conversation in this town. Neither speaker walks in from the front.
        return new StreetPair(account.Witness, account.Listener, -1, Account: account);
    }

    private string? TestimonyGreeting(Npc npc, Testimony account)
    {
        if (npc.Talked != 0 || _run is not { } run || LocalTestimony(run)?.Account != account)
        {
            return null;
        }

        if (npc.Id == account.Witness)
        {
            return account.Meal switch
            {
                FieldKitchenChoice.Tend => Loc.F("죽이 식을까 봐 제가 뚜껑을 덮었어요. 그날 {0}명에게 죽을 쑨 일도, 어긴 약속도 다 말했죠.", account.Portions),
                FieldKitchenChoice.Share => Loc.F("{0} 장터에 쌀 {1}인분이 닿았지요. 그걸 나른 손으로 돌아온 병사를 셌어요.", run.RegionName(account.Region), account.Portions),
                _ => Loc.T("돌아오지 못한 이들 얘길 했어요. 그날 군량을 어찌 썼는지까지는 제 기억에 없어요."),
            };
        }

        if (npc.Id != account.Listener)
        {
            return null;
        }

        if (account.Stage == TestimonyStage.Heard)
        {
            if (account.Meal == FieldKitchenChoice.Share
                && run.World.SpouseVisitFor(run.HeroId) is { Broken: true } visit && visit.Friend == npc.Id
                && visit.From == account.Region && run.World.CharacterById(npc.Id)?.Spouse == visit.OtherVisitor)
            {
                return Loc.F("그날 제 짝이 배를 못 탄 곳이잖아요. 거기 쌀을 나눠 주셨다니, 저도 은 {0}을 보탰어요.", account.Silver);
            }
            if (account.Meal == FieldKitchenChoice.Tend && run.World.LetterFor(run.HeroId)?.Carer == npc.Id)
            {
                return Loc.F("저도 한밤에 다친 병사를 돌봐 봤지요. 제 은 {0}을 보탰어요. 남은 자리도 채워 볼까요?", account.Silver);
            }
            if (account.Meal == FieldKitchenChoice.Keep && run.World.LetterFor(run.HeroId) is { } letter
                && letter.From == account.Town && (npc.Id == letter.Carer || npc.Id == letter.Guest))
            {
                int other = npc.Id == letter.Carer ? letter.Guest : letter.Carer;
                int day = (account.Opened - 1) / CampaignWorld.TicksPerDay;
                if (run.World.SoulOf(npc.Id)?.Memories.Any(m => m.Kind == MemoryKind.PersonalSupportTurnedDown
                    && m.Other == other && day - m.Day is >= 0 and < 30) == true)
                {
                    return Loc.F("제가 손을 벌릴 땐 {0} 님도 고개를 저었어요. 오늘은 은 {1}냥만 낼게요.", run.PersonName(other), account.Silver);
                }
            }
            return Loc.F("제 주머니에서 은 {0}을 꺼냈어요. 이제 누가 밤새 저 자리를 지킬까요?", account.Silver);
        }

        return account.Stage switch
        {
            TestimonyStage.Serving => Loc.T("물은 제가 갈아 올게요. 저분이 눈을 뜰 때까지 손을 좀 잡아 주세요."),
            TestimonyStage.Kept => Loc.T("아까 손을 잡아 주신 분이 잠드셨어요. 이제 장정들을 다 보내도 되겠어요."),
            TestimonyStage.Supplied => Loc.T("장수님이 내주신 하루치로 일손을 구했어요. 먼저 온 분이 벌써 이불을 펴고 있네요."),
            TestimonyStage.Broken => Loc.T("빈자리에 찬 바람이 들더군요. 장수님이 나가신 뒤 제가 문을 닫았어요."),
            TestimonyStage.Local => Loc.F("제게 맡기셨으니 장정 {0}명은 여기 남길게요. 다친 이들 곁에도 사람이 필요해요.", account.Hands),
            TestimonyStage.Mustered when account.Diverted < account.Hands => Loc.F("사람을 다 못 구했어요. 아직 {0}자리가 비어 있어요.", account.Hands - account.Diverted),
            TestimonyStage.Mustered when account.Diverted > 0 => Loc.F("자정 점호에서 빠진 장정 {0}명은 여기서 젖은 붕대를 갈고 있어요.", account.Diverted),
            TestimonyStage.Mustered => Loc.T("오늘은 간병 때문에 점호에 빠진 이가 없어요. 이 명패들은 제가 거둘게요."),
            _ => null,
        };
    }
}

internal sealed partial class TownSpatialView
{
    private delegate void TableBox(float x, float y, float z, float width, float height, float depth, Color paint);
    private delegate void TablePot(float x, float y, float z, float bottom, float top, float height, Color paint, bool lit = false);

    // Bake the lantern, five duty tags and the meal into one unlit mesh. Leave the centre clear for
    // the hero and both speakers. The red ties mark hands needed from the muster, not casualty counts.
    private static void BuildTestimonyTable(Testimony account, TableBox box, TablePot pot)
    {
        var lacquer = new Color("#723935");
        var ink = new Color("#2f2638");
        var paper = new Color("#fff0bc");
        var jade = new Color("#45cdb4");
        var teal = new Color("#166164");
        var gold = new Color("#ffb44e");
        var red = new Color("#ed412d");
        const float left = -28, right = 27, back = -7;
        int hands = account.Stage == TestimonyStage.Mustered ? account.Diverted : account.Hands;

        // Gate lamp and the duty rack. Each slip has a stamped face and a matching silk tie.
        box(left, 0.2f, back, 20.6f, 0.9f, 6.4f, new Color("#21182a"));
        box(left, 1.1f, back, 20, 0.9f, 5.6f, lacquer);
        box(left, 1.65f, back, 20.4f, 0.3f, 6, new Color("#b87948"));
        foreach (int side in new[] { -1, 1 })
        {
            float post = left + side * 8.5f;
            box(post, 8, back, 1.2f, 16, 1.6f, lacquer);
            box(post, 2.4f, back, 2, 2.5f, 2.2f, gold);
            box(post, 16, back, 1.7f, 1.3f, 2.1f, gold);
        }
        box(left, 14.7f, back, 21, 1.5f, 2, ink);
        box(left, 14.7f, back + 1, 19, 0.4f, 0.2f, gold);
        for (int i = 0; i < CampaignWorld.ReliefPlaces; i++)
        {
            float x = left + (i - 2) * 3;
            Color tie = i < hands ? red : i < account.Hands ? ink : jade;
            box(x, 12.5f, back, 0.8f, 4, 1.1f, tie);
            box(x, 8.8f, back, 2.45f, 6, 1.1f, paper);
            box(x, 10.1f, back + 0.6f, 0.5f, 2, 0.18f, ink);
            box(x, 7.25f, back + 0.6f, 1.8f, 1.8f, 0.2f, tie);
            // Long loose tails and fastened horizontal bands also read without red/green contrast.
            if (i < hands)
                box(x, 4.4f, back, 1.3f, 4, 0.9f, tie);
            else
                box(x, 7.25f, back + 0.7f, 2.95f, 0.85f, 0.27f, tie);
        }
        pot(left, 15.5f, back, 4.2f, 3.4f, 1.8f, lacquer);
        pot(left, 17.3f, back, 3.1f, 3.8f, 3, gold);
        pot(left, 20.3f, back, 3.8f, 3.6f, 3.6f, paper);
        pot(left, 23.9f, back, 3.6f, 3.1f, 1.2f, gold);
        pot(left, 25.1f, back, 5, 1.2f, 2.5f, ink);
        pot(left, 27.6f, back, 1, 0.5f, 1.6f, gold);

        // A folded meal cloth holds what the witness remembers. A sealed chest says nothing about
        // how the rations were used when no such memory survives.
        box(right, 0.17f, back, 17, 0.82f, 12, new Color("#1e2836"));
        box(right, 0.7f, back, 16.5f, 0.25f, 11.6f, teal);
        box(right, 0.9f, back + 4.8f, 16.5f, 0.15f, 0.45f, jade);
        switch (account.Meal)
        {
            case FieldKitchenChoice.Tend:
                pot(right, 0.85f, back, 2.9f, 3, 1.5f, teal);
                pot(right, 2.35f, back, 3, 6.3f, 4, new Color("#488d92"));
                pot(right, 6.35f, back, 6.3f, 6.6f, 1.1f, new Color("#aeefe3"));
                pot(right, 7.45f, back, 5.6f, 5.6f, 0.3f, paper);
                box(right - 1, 7.9f, back, 1.7f, 0.35f, 1.8f, gold);
                box(right + 2, 7.9f, back + 1, 1, 0.3f, 1, teal);
                break;
            case FieldKitchenChoice.Share:
                pot(right, 0.85f, back, 3.8f, 6.7f, 4, new Color("#b56739"));
                pot(right, 4.85f, back, 6.7f, 4.9f, 5, new Color("#dc9555"));
                pot(right, 9.85f, back, 4.9f, 5.9f, 1.3f, lacquer);
                pot(right, 11.15f, back, 5, 2, 2.2f, paper);
                box(right, 5, back + 6.6f, 2.4f, 3.2f, 0.6f, red);
                break;
            default:
                box(right, 5, back, 12, 8.3f, 8, lacquer);
                box(right, 9.4f, back, 13.3f, 1.5f, 9, ink);
                foreach (int side in new[] { -1, 1 })
                {
                    box(right + side * 3.8f, 5.7f, back, 1.3f, 9.5f, 9.2f, gold);
                }
                box(right, 7.8f, back + 4.6f, 3.4f, 4.1f, 0.5f, paper);
                box(right, 7.8f, back + 5, 2.4f, 2.5f, 0.6f, red);
                break;
        }
    }
}
