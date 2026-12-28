using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct GuardMemory(int Battle, int Region, int Army, int Commander, ContentId Unit,
        int Survivors, int Wounded, bool AtWater, bool UnderAttack);

    internal void RecordGuardMemory(GuardMemory memory)
    {
        // Use the homecoming report's time. If another battle holds this map tick open,
        // the reunion already happened, even though the campaign has not advanced yet.
        var report = _unreadBattleReviews.FirstOrDefault(item =>
            item.BattleId == memory.Battle && item.Army == memory.Army && item.Commander == memory.Commander);
        if (report is not null && memory.Survivors > 0 && memory.Survivors <= report.Remaining
            && memory.Wounded >= 0 && memory.Wounded <= memory.Survivors)
        {
            var guard = new SavedGuardReturn(memory.Unit, memory.Survivors, memory.Wounded, memory.AtWater, memory.UnderAttack);
            var updated = report with { GuardReturn = guard };
            int recent = _recentBattleReviews.IndexOf(report);
            if (recent >= 0) _recentBattleReviews[recent] = updated;
            _unreadBattleReviews[_unreadBattleReviews.IndexOf(report)] = updated;
        }
        string reunion = (memory.AtWater, memory.UnderAttack) switch
        {
            (true, true) => "{0} 물가로 {1} 장수가 돌아가 맞서 싸우던 {2} 곁에 섰다.",
            (true, false) => "{0} 물가로 {1} 장수가 돌아가 {2} 곁에 섰다.",
            (false, true) => "{0}에서 {1} 장수가 맞서 싸우던 {2} 곁으로 돌아갔다.",
            _ => "{0}에서 {1} 장수가 뒤처진 {2} 곁으로 돌아갔다.",
        };
        string line = Loc.F(reunion, RegionName(memory.Region), PersonName(memory.Commander), Loc.Of(Content.GetUnit(memory.Unit).Names));
        string survivors = memory.Survivors == 0 ? Loc.T("살아남은 호위병은 없었다.")
            : memory.Wounded == 0 ? Loc.F("호위병 {0}명이 살아남았다.", memory.Survivors)
            : Loc.F("살아남은 호위병 {0}명 중 {1}명이 크게 다쳤다.", memory.Survivors, memory.Wounded);
        Chronicle.Add(report?.Tick ?? World.Tick, $"{line} {survivors}", ChronicleTopic.War, ChronicleWeight.Normal,
            ours: true, key: $"guard:{memory.Battle}", region: memory.Region, namedPeople: [memory.Commander]);
    }
}
