using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>The words of the world clock: speed names, what it stops for, and the date as the time bar tells it.</summary>
public static class TimeText
{
    /// <summary>"느리게", "보통", "빠르게", "빨리감기" for the levels 1 to 4.</summary>
    public static string LevelName(int level) => level switch
    {
        1 => Loc.T("느리게"),
        2 => Loc.T("보통"),
        3 => Loc.T("빠르게"),
        _ => Loc.T("빨리감기"),
    };

    /// <summary>How long a day lasts at a level, for tooltips ("하루 14초").</summary>
    public static string DayLength(int level, WorldClock? clock = null)
    {
        double rate = clock?.RateFor(level) ?? WorldClock.RateOf(level);
        int seconds = (int)(CampaignWorld.TicksPerDay / rate);
        return seconds >= 60 ? Loc.F("하루 {0}분 {1}초", seconds / 60, seconds % 60) : Loc.F("하루 {0}초", seconds);
    }

    internal static string Duration(long ticks)
    {
        long minutes = (ticks * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        return minutes >= 60 ? Loc.F("{0}시간 {1}분", minutes / 60, minutes % 60) : Loc.F("{0}분", minutes);
    }

    internal static string JourneyDuration(long ticks)
    {
        long hours = (ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        if (ticks >= CampaignWorld.TicksPerDay)
            return hours % 24 == 0 ? Loc.F("{0}일", hours / 24) : Loc.F("{0}일 {1}시간", hours / 24, hours % 24);
        return ticks % CampaignWorld.TicksPerHour == 0 ? Loc.F("{0}시간", hours) : Duration(ticks);
    }

    /// <summary>The settings' name of what the clock stops for.</summary>
    public static string KindName(AutoPauseKind kind) => kind switch
    {
        AutoPauseKind.War => Loc.T("전쟁"),
        AutoPauseKind.Family => Loc.T("가족의 일"),
        AutoPauseKind.Offer => Loc.T("제안과 요구"),
        AutoPauseKind.Month => Loc.T("새 달 (내 장수 화면)"),
        AutoPauseKind.Season => Loc.T("계절이 바뀔 때"),
        AutoPauseKind.Year => Loc.T("새해"),
        AutoPauseKind.Discovery => Loc.T("발견과 명성"),
        AutoPauseKind.Danger => Loc.T("내 몸의 위험"),
        _ => string.Empty,
    };

    /// <summary>What the settings say each stop covers.</summary>
    public static string KindHint(AutoPauseKind kind) => kind switch
    {
        AutoPauseKind.War => Loc.T("우리 나라에 대한 선전포고, 성전, 권리 전쟁, 강화 요구, 우리 땅의 반란"),
        AutoPauseKind.Family => Loc.T("나와 가까운 가족의 출생, 죽음, 혼인, 성년, 대를 잇는 일"),
        AutoPauseKind.Offer => Loc.T("우리에게 온 화친, 동맹, 몸값 제안"),
        AutoPauseKind.Month => Loc.T("달이 바뀌면 내 장수 화면이 열린다"),
        AutoPauseKind.Season => Loc.T("봄, 여름, 가을, 겨울이 바뀔 때"),
        AutoPauseKind.Year => Loc.T("해가 바뀔 때"),
        AutoPauseKind.Discovery => Loc.T("새 대륙, 명소, 전승, 전설, 이름난 보물"),
        AutoPauseKind.Danger => Loc.T("사로잡힘, 체포, 도둑, 쓰러짐, 흉터, 내 고을의 괴수"),
        _ => string.Empty,
    };

    /// <summary>"난세 27년" — the age of strife and its year, the era every date of the saga is told in.</summary>
    public static string YearName(WorldDate date) => Loc.F("난세 {0}년", date.StrifeYear);

    /// <summary>"한가을" — the early, middle or late third of the season, which is a month; "3월" without a calendar.</summary>
    public static string MonthName(WorldDate date)
    {
        if (date.Season is null)
        {
            return Loc.F("{0}월", date.MonthOfYear + 1);
        }

        string part = date.SeasonPart switch
        {
            0 => Loc.C("month", "초"),
            1 => Loc.C("month", "한"),
            _ => Loc.C("month", "늦"),
        };
        return Loc.IsEnglish ? $"{part} {date.Season.Names.Local()}" : part + date.Season.Names.Local();
    }

    /// <summary>"한가을 14일" — the month and the day of the season; "14일" without a calendar.</summary>
    public static string DayName(WorldDate date) => date.Season is null
        ? Loc.F("{0}일째", date.Day + 1)
        : Loc.IsEnglish ? $"{MonthName(date)}, day {date.DayOfSeason}" : $"{MonthName(date)} {date.DayOfSeason}일";

    /// <summary>Never round a promised hour or a clock stopped at the end of a shift.</summary>
    public static string HourName(WorldDate date) => $"{date.Hour:00}:{date.Minute:00}";

    /// <summary>The part of the day the hour falls in (새벽, 아침, 낮, 저녁, 밤).</summary>
    public static string DayPart(int hour) => hour switch
    {
        < 5 => Loc.T("밤"),
        < 8 => Loc.T("새벽"),
        < 12 => Loc.T("아침"),
        < 17 => Loc.T("낮"),
        < 21 => Loc.T("저녁"),
        _ => Loc.T("밤"),
    };

    // The decision is saved for the entire leg. Stop advertising the high path
    // once the paths meet, even when resuming a save beyond the junction.
    internal static string? StonePath(CampaignWorld world, Character traveller) =>
        world.OnTideStones(traveller) && world.RecordedRoadProgress(traveller) is int progress
            && progress / 1000f < FieldView.TideFork.End
            ? Loc.IsEnglish ? "Stepping stones" : "돌길"
            : null;

    // Town-to-town flats share the sea's clock but the traveller is on foot.
    internal static string? ShoreStatus(CampaignWorld world, Character traveller)
    {
        if (!world.IsTidalCrossing(traveller)) return null;
        if (world.WaitingForTide(traveller)) return Loc.IsEnglish ? "Tide delay" : "밀물 대기";
        if (world.SeaRestUntil(traveller) != null) return Loc.IsEnglish ? "Resting ashore" : "갯길 휴식";
        return StonePath(world, traveller) ?? (Loc.IsEnglish ? "Shore path" : "갯길");
    }

    internal static string Sailing(CampaignWorld world, Character traveller)
    {
        int hours = world.TravelHoursLeft(traveller);
        if (ShoreStatus(world, traveller) is { } crossing)
            return $"{crossing}  {Loc.F("{0}시간 남음", hours)}";
        return world.SeaRestUntil(traveller) is not null
            ? Loc.F("선상 휴식 중, 항해 {0}시간 남음", hours)
            : Loc.F("항해 {0}시간 남음", hours);
    }

    /// <summary>Why time stands still, for the line under the speed buttons; empty while it flows.</summary>
    public static string HeldBy(WorldClock clock)
    {
        if (clock.Running)
        {
            return string.Empty;
        }

        if (clock.LastStop != AutoPauseKind.None)
        {
            return Loc.F("멈춤 ({0})", KindName(clock.LastStop));
        }

        ClockHold holds = clock.Holds;
        if ((holds & ClockHold.Battle) != 0)
        {
            return Loc.T("전투를 기다린다");
        }

        if ((holds & (ClockHold.Event | ClockHold.Encounter)) != 0)
        {
            return Loc.T("답을 기다린다");
        }

        if ((holds & ClockHold.HeroScreen) != 0)
        {
            return Loc.T("이 달의 일과를 짠다");
        }

        if ((holds & ClockHold.Story) != 0)
        {
            return Loc.T("이야기를 듣는다");
        }

        if ((holds & ClockHold.Menu) != 0)
        {
            return Loc.T("메뉴");
        }

        return Loc.T("잠시 멈춤");
    }
}
