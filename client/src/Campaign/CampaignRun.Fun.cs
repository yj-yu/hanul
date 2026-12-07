using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Chronicle lines for the lighter side of the war: tournaments, festivals, scars and battle marks, nemeses,
/// oaths, legendary quests, monsters, court feasts, companions' stories and tavern cards.
/// </summary>
public sealed partial class CampaignRun
{
    internal string DojoCourseGains(CampaignEvent e)
    {
        string ability = e.Amount > 0 ? Loc.F("{0} +{1}", DojoAbilityName(e.Value), e.Amount) : string.Empty;
        if (e.DojoPractice is not { } practice)
            return ability;

        string study = Loc.F("{0} 수련 +{1}", World.SkillList[practice.Skill].Names.Local(), practice.Points);
        return ability.Length > 0 ? $"{ability}, {study}" : study;
    }

    private string? DescribeFun(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.TournamentAnnounced => Loc.F("{0} {1} {2}에서 무예 대회를 연다고 알렸다 (상금 은 {3})", when, PeopleText.Subject(FactionName(e.Faction)), where, e.Amount),
            CampaignEventKind.TournamentHeld => Loc.F("{0} {1} 무예 대회: {2} {3} 꺾고 우승했다 ({4}명 출전, 은 {5})", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(PersonName(e.CharacterB)), e.Value, e.Amount),
            CampaignEventKind.TournamentCancelled => Loc.F("{0} {1} {2}의 무예 대회를 거두었다", when, PeopleText.Subject(FactionName(e.Faction)), where),
            CampaignEventKind.CalmBroken => Loc.F("{0} 오랜 평온이 깨졌다: {1}에 산적이 일어났다 ({2}명)", when, where, e.Amount),
            CampaignEventKind.Scarred => Loc.F("{0} {1} {2}에서 {3} 얻었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(ScarName((Scar)e.Value))),
            CampaignEventKind.MarkEarned => Loc.F("{0} {1} 무훈 표식 '{2}'을(를) 얻었다", when, PeopleText.Subject(PersonName(e.CharacterA)), MarkName((BattleMark)e.Value)),
            CampaignEventKind.NemesisSworn => Loc.F("{0} {1} {2}에게 두 번 지고 숙적으로 삼았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.NemesisAvenged => Loc.F("{0} {1} {2}에서 숙적 {3} 끝내 꺾었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(PersonName(e.CharacterB))),
            CampaignEventKind.NemesisGone => Loc.F("{0} {1}의 숙적 {2} 죽어 원한이 끝났다", when, PersonName(e.CharacterA), PeopleText.Subject(PersonName(e.CharacterB))),
            CampaignEventKind.OathSworn => Loc.F("{0} {1} {2} 맹세했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(OathName(e.Value))),
            CampaignEventKind.OathKept => Loc.F("{0} {1} {2} 지켜 냈다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(OathName(e.Value))),
            CampaignEventKind.OathBroken => Loc.F("{0} {1} {2} 지키지 못했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(OathName(e.Value))),
            CampaignEventKind.OathReleased when World.Content.Oaths.ElementAtOrDefault(e.Value)?.Kind == OathKind.ReliefDelivery =>
                Loc.F("{0} 구호 의뢰가 거둬져 {1} {2}에서 풀려났다", when, PeopleText.Subject(PersonName(e.CharacterA)), OathName(e.Value)),
            CampaignEventKind.OathReleased => Loc.F("{0} {1} 숙적이 먼저 죽어 {2}에서 풀려났다", when, PeopleText.Subject(PersonName(e.CharacterA)), OathName(e.Value)),
            CampaignEventKind.LegendWon => e.Value >= 0
                ? Loc.F("{0} {1} 전설의 임무를 마치고 {2} 받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(ItemName(e.Value)))
                : Loc.F("{0} {1} 전설의 임무를 마치고 은 {2}을(를) 받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.MonsterAppeared => Loc.F("{0} {1}에 {2} 나타나 곳간을 노린다", when, where, PeopleText.Subject(MonsterName(e.Value))),
            CampaignEventKind.MonsterSlain => e.CharacterA >= 0
                ? Loc.F("{0} {1} {2}에서 {3} 쓰러뜨렸다 (현상금 은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(MonsterName(e.Value)), e.ArmyB)
                : Loc.F("{0} {1}의 군대가 {2}에서 {3} 쓰러뜨렸다", when, FactionName(e.Faction), where, PeopleText.Object(MonsterName(e.Value))),
            CampaignEventKind.MonsterHuntFailed => Loc.F("{0} {1} {2}에서 {3} 사냥하다 쫓겨났다. 괴수도 상처를 입었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(MonsterName(e.Value))),
            CampaignEventKind.MonsterLeft => Loc.F("{0} {1} {2}을(를) 떠났다", when, PeopleText.Subject(MonsterName(e.Value)), where),
            CampaignEventKind.FestivalKept when World.FestivalDefs[e.Value].Observance is not null =>
                Loc.F("{0} {1}에서 {2} 열렸다", when, where, PeopleText.Subject(FestivalName(e.Value))),
            CampaignEventKind.FestivalKept => Loc.F("{0} {1} {2}에서 {3} 열었다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(FestivalName(e.Value))),
            CampaignEventKind.FestivalContestWon => Loc.F("{0} {1} 겨루기에서 {2} 이겼다 (은 {3})", when, FestivalName(e.Value), PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.CardsWon => Loc.F("{0} {1} {2}의 주막에서 {3}에게 패 놀이로 이겼다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, RivalName(e.Value), e.Amount),
            CampaignEventKind.CardsLost => Loc.F("{0} {1} {2}의 주막에서 {3}에게 패 놀이로 졌다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, RivalName(e.Value), e.Amount),
            CampaignEventKind.CardsDrawn => Loc.F("{0} {1} {2}의 주막에서 {3}와(과) 패 놀이를 비겼다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, RivalName(e.Value)),
            CampaignEventKind.WantedPosted => Loc.F("{0} {1} {2}에게 {3} 내걸었다 (현상금 은 {4})", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), PeopleText.Object(WantedName(e.Value)), e.Amount),
            CampaignEventKind.WantedClaimed => Loc.F("{0} {1} 수배된 {2}의 무리를 흩고 {3}의 현상금을 받았다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), FactionName(e.Faction), e.Amount),
            CampaignEventKind.RoyalHuntHeld => Loc.F("{0} {1} {2}에서 {3} 쫓아 사냥을 나섰다 (말 탄 이 {4}명)", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(QuarryName(e.Value)), e.Amount),
            CampaignEventKind.HuntQuarryTaken => Loc.F("{0} {1} {2}의 사냥에서 {3} 잡았다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(QuarryName(e.Value)), e.Amount),
            CampaignEventKind.HuntAccident => Loc.F("{0} {1} {2}의 {3} 사냥에서 크게 혼이 났다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), QuarryName(e.Value)),
            CampaignEventKind.TrainingBegun => Loc.F("{0} {1} {2}의 {3}에 들어 {4}일 수련을 시작했다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, DojoName(e.Value), e.Amount),
            CampaignEventKind.TrainingCompleted => Loc.F("{0} {1} {2}의 {3}에서 수련을 마쳤다.", when,
                PeopleText.Subject(PersonName(e.CharacterA)), where, DojoName(e.Value))
                + (DojoCourseGains(e) is { Length: > 0 } gains ? $" ({gains})" : string.Empty),
            CampaignEventKind.TrainingAbandoned => Loc.F("{0} {1} {2}의 {3}에서 수련을 다 마치지 못하고 떠났다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, DojoName(e.Value)),
            CampaignEventKind.MapPieceFound => e.ArmyA == 1
                ? Loc.F("{0} {1} '{2}' 지도 조각을 샀다 ({3}장째)", when, PeopleText.Subject(PersonName(e.CharacterA)), TreasureName(e.Value), e.Amount)
                : Loc.F("{0} {1} 전리품에서 '{2}' 지도 조각을 찾았다 ({3}장째)", when, PeopleText.Subject(PersonName(e.CharacterA)), TreasureName(e.Value), e.Amount),
            CampaignEventKind.TreasureDug => Loc.F("{0} {1} {2}에서 '{3}' 보물을 캐냈다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, TreasureName(e.Value), e.Amount),
            CampaignEventKind.HallChallengeWon => Loc.F("{0} {1} {2}의 {3} 사범을 꺾고 간판을 가져왔다 ({4} 대 {5}, 은 {6})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, DojoName(e.Value), e.ArmyA, e.ArmyB, e.Amount),
            CampaignEventKind.HallChallengeLost => Loc.F("{0} {1} {2}의 {3} 사범에게 졌다 ({4} 대 {5})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, DojoName(e.Value), e.ArmyA, e.ArmyB),
            CampaignEventKind.MapPieceWonAtCards => Loc.F("{0} {1} 패 놀이에서 {2}에게서 '{3}' 지도 조각을 따냈다 ({4}장째)", when, PeopleText.Subject(PersonName(e.CharacterA)), RivalName(e.ArmyA), TreasureName(e.Value), e.Amount),
            CampaignEventKind.MapPieceLostAtCards => Loc.F("{0} {1} 패 놀이에서 {2}에게 '{3}' 지도 조각을 잃었다 ({4}장 남음)", when, PeopleText.Subject(PersonName(e.CharacterA)), RivalName(e.ArmyA), TreasureName(e.Value), e.Amount),
            CampaignEventKind.RoosterBought => Loc.F("{0} {1} {2} 투계판에서 {3} 싸움닭을 샀다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, FowlName(e.Value), e.Amount),
            CampaignEventKind.CockfightWon => Loc.F("{0} {1}의 {2} 싸움닭이 {3} 투계판의 우두머리 닭을 꺾었다 (은 {4} 땀)", when, PersonName(e.CharacterA), FowlName(e.Value), where, e.Amount),
            CampaignEventKind.CockfightLost => Loc.F("{0} {1}의 {2} 싸움닭이 {3} 투계판에서 지고 말았다 (은 {4} 잃음)", when, PersonName(e.CharacterA), FowlName(e.Value), where, e.Amount),
            CampaignEventKind.RoosterDied => Loc.F("{0} {1}의 {2} 싸움닭이 상처를 이기지 못하고 죽었다 ({3}번 이겼다)", when, PersonName(e.CharacterA), FowlName(e.Value), e.Amount),
            CampaignEventKind.WrestlingWon => e.ArmyB == 1
                ? Loc.F("{0} {1} 씨름판에서 {2} {3}대 {4}로 넘기고 천하장사에 올랐다 (황소 값 은 {5})", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(WrestlerName(e.Value)), e.ArmyA, 3 - e.ArmyA, e.Amount)
                : Loc.F("{0} {1} 씨름판에서 {2} {3}대 {4}로 넘기고 황소를 탔다 (은 {5})", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(WrestlerName(e.Value)), e.ArmyA, 3 - e.ArmyA, e.Amount),
            CampaignEventKind.WrestlingLost => Loc.F("{0} {1} 씨름판에서 {2}에게 모래판에 메다꽂혔다", when, PeopleText.Subject(PersonName(e.CharacterA)), WrestlerName(e.Value)),
            CampaignEventKind.RoosterHatched => Loc.F("{0} {1}의 싸움닭들이 {2} 병아리를 깠다 (한계 힘 {3}, 이긴 닭의 {4}대)", when, PersonName(e.CharacterA), FowlName(e.Value), e.ArmyB, e.Amount),
            CampaignEventKind.KindnessDone => Loc.F("{0} {1} {2}에서 '{3}' 선행을 베풀었다 (고을의 은혜 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, KindnessName(e.Value), e.ArmyB),
            CampaignEventKind.VolunteersCame => Loc.F("{0} 은혜를 입은 {1} 사람들이 {2}의 군에 의병 {3}명으로 달려왔다 (사기 +{4})", when, where, PersonName(e.CharacterA), e.Amount, e.ArmyB),
            CampaignEventKind.SpoilsTaken => Loc.F("{0} {1} {2}에서 이기고 전리품 은 {3}을 거두었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.ArmyRationsBoughtWithSpoils => Loc.F("{0} {1} {2} 장터에서 전리품 은 {3}로 군량을 샀다.", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.SpoilsShared => Loc.F("{0} {1} '{2}' 풍습으로 전리품을 나누었다 (장수 몫 은 {3}, 사기 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), RevelName(e.Value), e.ArmyB, e.Amount >= 0 ? "+" + e.Amount : e.Amount.ToString()),
            CampaignEventKind.FieldHaunted => Loc.F("{0} {1} 싸움터에 원혼이 맴돈다 (원혼 {2}, 그곳에서 쉬는 군사의 사기가 날마다 꺾인다)", when, where, e.Amount),
            CampaignEventKind.RiteHeld when e.ArmyA >= 0 => Loc.F("{0} {1} {2}에서 자기 군의 전몰자를 기렸다 (은 {3})", when,
                PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.RiteHeld => Loc.F("{0} {1} {2}에서 '{3}' 위령제를 지내 원혼을 달랬다 (원혼 {4}, 은 {5}, 싸움터에 꽃이 핀다)", when, PeopleText.Subject(PersonName(e.CharacterA)), where, RiteName(e.Value), e.ArmyB, e.Amount),
            CampaignEventKind.ProclamationRead => e.ArmyB > 0
                ? Loc.F("{0} {1} 군사 앞에서 '{2}' 격문을 읽었다 (사기 +{3}, 자원병 {4}명)", when, PeopleText.Subject(PersonName(e.CharacterA)), ProclamationName(e.Value), e.Amount, e.ArmyB)
                : Loc.F("{0} {1} 군사 앞에서 '{2}' 격문을 읽었다 (사기 +{3})", when, PeopleText.Subject(PersonName(e.CharacterA)), ProclamationName(e.Value), e.Amount),
            CampaignEventKind.CampGameHeld => Loc.F("{0} {1} 진영에서 놀이판을 열었다: {2} (사기 +{3}, 피로 -{4})", when, PeopleText.Subject(PersonName(e.CharacterA)), CampGameName(e.Value), e.Amount, e.ArmyB),
            CampaignEventKind.PoemWon => Loc.F("{0} {1} {2} 궁정 시회에서 '{3}' 시로 장원을 했다 ({4} 대 {5}, 은 {6})", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), PoemName(e.Value), e.ArmyA, e.ArmyB, e.Amount),
            CampaignEventKind.PoemLost => Loc.F("{0} {1} {2} 궁정 시회에서 '{3}' 시를 읊었으나 궁정 시인들에게 밀렸다 ({4} 대 {5})", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), PoemName(e.Value), e.ArmyA, e.ArmyB),
            CampaignEventKind.RaceBetPlaced => Loc.F("{0} {1} {2}의 다음 말 경주 {3}번 말에 은 {4}을 걸었다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), e.Value + 1, e.Amount),
            CampaignEventKind.RaceBetWon => Loc.F("{0} {1}의 말 경주에서 {2} 건 {3}번 말이 이겨 은 {4}을 받았다", when, FactionName(e.Faction), PeopleText.Subject(PersonName(e.CharacterA)), e.Value + 1, e.Amount),
            CampaignEventKind.RaceBetLost => Loc.F("{0} {1}의 말 경주에서 {2} 건 {3}번 말이 져 은 {4}을 잃었다", when, FactionName(e.Faction), PeopleText.Subject(PersonName(e.CharacterA)), e.Value + 1, e.Amount),
            CampaignEventKind.FortuneTold => Loc.F("{0} {1}의 점쟁이가 {2}에게 '{3}' 점괘를 읽어 주었다 ({4}일)", when, where, PersonName(e.CharacterA), OmenName(e.Value), e.Amount),
            CampaignEventKind.HorseBought => Loc.F("{0} {1} {2} 혈통의 말을 샀다 (은 {3})", when, PeopleText.Subject(PersonName(e.CharacterA)), BreedName(e.Value), e.Amount),
            CampaignEventKind.FoalBorn => Loc.F("{0} {1}의 마구간에서 {2} 혈통의 망아지가 태어났다 (값어치 {3})", when, PersonName(e.CharacterA), BreedName(e.Value), e.Amount),
            CampaignEventKind.HorseRaceRun => e.Value == 1
                ? Loc.F("{0} {1} {3}에서 열린 {2}의 말 경주에서 이겼다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), where, e.Amount)
                : Loc.F("{0} {1} {2}의 말 경주에서 {3}등으로 들어왔다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), e.Value, e.Amount),
            CampaignEventKind.WantedLapsed => e.Amount > 0
                ? Loc.F("{0} {1} {2}에 대한 수배를 거두었다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA))
                : Loc.F("{0} {1}의 {2} 수배 방이 아무도 받지 못한 채 내려졌다", when, FactionName(e.Faction), PersonName(e.CharacterA)),
            CampaignEventKind.LegendTold => Loc.F("{0} {1}에서 {2}에 관한 전설 '{3}'이(가) 돌기 시작했다", when, where, PersonName(e.CharacterA), LegendName(e.Value)),
            CampaignEventKind.LegendDisplaced => Loc.F("{0} {1}에서는 이제 {2}의 '{3}'을(를) 이야기한다 ({4}의 '{5}'은(는) 잊혔다)", when, where, PersonName(e.CharacterA), LegendName(e.Value), PersonName(e.CharacterB), LegendName(e.Amount)),
            CampaignEventKind.LegendComplete => Loc.F("{0} {1}의 전설 '{2}'이(가) {3}고을에 다 퍼졌다", when, PersonName(e.CharacterA), LegendName(e.Value), e.Amount),
            CampaignEventKind.StoryTold => Loc.F("{0} {1} {2}에게 사연을 털어놓았다: {3}", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), StoryName(e.Value)),
            CampaignEventKind.StoryKept => Loc.F("{0} {1} {2}의 사연 '{3}'을(를) 함께 풀었다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), StoryName(e.Value), e.Amount),
            CampaignEventKind.StoryFailed => Loc.F("{0} {1} {2}의 사연 '{3}'을(를) 도왔으나 뜻을 이루지 못했다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), StoryName(e.Value), e.Amount),
            CampaignEventKind.StorySpurned => e.Amount > 0
                ? Loc.F("{0} {1} {2}의 사연을 외면했다. {2}은(는) 떠났다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA))
                : Loc.F("{0} {1} {2}의 사연을 외면했다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA)),
            CampaignEventKind.FeastHeld => e.CharacterB >= 0
                ? Loc.F("{0} {1} {2}에서 {3} 열었다 (은 {4}). 상석에는 {5} 앉았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(FeastName(e.Value)), e.Amount, PeopleText.Subject(PersonName(e.CharacterB)))
                : Loc.F("{0} {1} {2}에서 {3} 열었다 (은 {4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(FeastName(e.Value)), e.Amount),
            CampaignEventKind.FeastSnubbed => Loc.F("{0} {1} 상석을 {2}에게 빼앗기고 토라졌다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.FeastToast => e.Amount > 0
                ? Loc.F("{0} {1}의 건배사가 좌중을 울렸다: \"{2}\"", when, PersonName(e.CharacterA), FeastToast(e.Value))
                : Loc.F("{0} {1}의 건배사가 싸늘하게 식었다: \"{2}\"", when, PersonName(e.CharacterA), FeastToast(e.Value)),
            CampaignEventKind.FeastIncident => Loc.F("{0} {1}의 연회에서 {2}: {3}", when, PersonName(e.CharacterB), PersonName(e.CharacterA), IncidentName(e.Value)),
            _ => null,
        };
    }

    private string MonsterName(int index) =>
        index >= 0 && index < World.MonsterDefs.Count ? World.MonsterDefs[index].Names.Local() : Loc.T("괴수");

    private string RivalName(int index) =>
        index >= 0 && index < World.CardRivalDefs.Count ? World.CardRivalDefs[index].Names.Local() : Loc.T("노름꾼");

    private string TreasureName(int index) =>
        index >= 0 && index < World.TreasureDefs.Count ? World.TreasureDefs[index].Names.Local() : Loc.T("보물");

    private string DojoName(int index) =>
        index >= 0 && index < World.DojoDefs.Count ? World.DojoDefs[index].Names.Local() : Loc.T("도장");

    private string PoemName(int index) =>
        index >= 0 && index < World.PoemDefs.Count ? World.PoemDefs[index].Names.Local() : Loc.T("시");

    private string KindnessName(int index) =>
        index >= 0 && index < World.KindnessDefs.Count ? World.KindnessDefs[index].Names.Local() : Loc.T("선행");

    private string RiteName(int index) =>
        index >= 0 && index < World.RiteDefs.Count ? World.RiteDefs[index].Names.Local() : Loc.T("위령제");

    private string RevelName(int index) =>
        index >= 0 && index < World.RevelDefs.Count ? World.RevelDefs[index].Names.Local() : Loc.T("승전 잔치");

    private string ProclamationName(int index) =>
        index >= 0 && index < World.ProclamationDefs.Count ? World.ProclamationDefs[index].Names.Local() : Loc.T("격문");

    private string CampGameName(int index) =>
        index >= 0 && index < World.CampGameDefs.Count ? World.CampGameDefs[index].Names.Local() : Loc.T("진중 놀이");

    private string WrestlerName(int index) =>
        index >= 0 && index < World.WrestlerDefs.Count ? World.WrestlerDefs[index].Names.Local() : Loc.T("장사");

    private string FowlName(int index) =>
        index >= 0 && index < World.FowlDefs.Count ? World.FowlDefs[index].Names.Local() : Loc.T("토종");

    private string DojoAbilityName(int index) =>
        index >= 0 && index < World.DojoDefs.Count ? LifeText.AbilityName(World.DojoDefs[index].Ability) : Loc.T("능력");

    private string QuarryName(int index) =>
        index >= 0 && index < World.QuarryDefs.Count ? World.QuarryDefs[index].Names.Local() : Loc.T("사냥감");

    private string OmenName(int index) =>
        index >= 0 && index < World.OmenDefs.Count ? World.OmenDefs[index].Names.Local() : Loc.T("점괘");

    private string BreedName(int index) =>
        index >= 0 && index < World.BreedDefs.Count ? World.BreedDefs[index].Names.Local() : Loc.T("알 수 없는");

    private string WantedName(int index) =>
        index >= 0 && index < World.WantedDefs.Count ? World.WantedDefs[index].Names.Local() : Loc.T("수배 방");

    private string LegendName(int index) =>
        index >= 0 && index < World.LegendDefs.Count ? World.LegendDefs[index].Names.Local() : Loc.T("전설");

    private string StoryName(int index) =>
        index >= 0 && index < World.StoryDefs.Count ? World.StoryDefs[index].Names.Local() : Loc.T("옛 사연");

    private string FeastName(int index) =>
        index >= 0 && index < World.FeastDefs.Count ? World.FeastDefs[index].Names.Local() : Loc.T("연회");

    private string FeastToast(int index) =>
        index >= 0 && index < World.FeastDefs.Count ? World.FeastDefs[index].Toast.Local() : Loc.T("우리를 위하여!");

    private string IncidentName(int index) =>
        index >= 0 && index < World.FeastIncidentDefs.Count ? World.FeastIncidentDefs[index].Names.Local() : Loc.T("작은 소동");

    private string FestivalName(int index) =>
        index >= 0 && index < World.FestivalDefs.Count ? World.FestivalDefs[index].Names.Local() : Loc.T("축제");

    private string OathName(int index) =>
        World.Content.Oaths.ElementAtOrDefault(index) is { } oath ? oath.Names.Local() : Loc.T("맹세");

    private static string ScarName(Scar scar) => scar switch
    {
        Scar.LostEye => Loc.T("외눈"),
        Scar.Lame => Loc.T("절름발이"),
        Scar.MaimedHand => Loc.T("잘린 손가락"),
        _ => Loc.T("칼자국"),
    };

    private static string MarkName(BattleMark mark) => mark switch
    {
        BattleMark.Veteran => Loc.T("백전노장"),
        BattleMark.Unbeaten => Loc.T("상승장군"),
        BattleMark.Hardened => Loc.T("단련된 몸"),
        _ => Loc.T("대회 우승자"),
    };
}
