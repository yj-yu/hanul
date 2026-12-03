using Hanul.Client.Story;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private bool _finishedAnnalsPending = true;
    private bool _finishedAnnalsWarning;
    private double _finishedAnnalsRetry;

    private void WatchFinishedAnnals(IReadOnlyList<CampaignEvent> fresh, double delta)
    {
        if (_run is not { Autoplay: false } run || _screenshotPath is not null || (World.Victor < 0 && !run.LineEnded))
        {
            return;
        }

        _finishedAnnalsPending |= fresh.Any(entry => entry.Kind switch
        {
            CampaignEventKind.SagaChosen => World.SagaBeats[entry.Value].KeepInAnnals,
            CampaignEventKind.SagaBeat => World.SagaBeats[entry.Value].AnnalsEcho is not null,
            _ => false,
        });
        if (!_finishedAnnalsPending || (_finishedAnnalsRetry -= delta) > 0)
        {
            return;
        }

        var (change, error) = AgeBook.RecordConclusion(run);
        if (error is not null)
        {
            if (!_finishedAnnalsWarning)
            {
                _menu?.Toast(Loc.F("천추사를 저장하지 못했다 ({0})", error), bad: true);
                _finishedAnnalsWarning = true;
            }

            _finishedAnnalsRetry = 5;
            return;
        }

        _finishedAnnalsPending = false;
        _finishedAnnalsWarning = false;
        _finishedAnnalsRetry = 0;
        if (change == AgeArchiveChange.Recorded)
        {
            _menu?.Toast(Loc.F("천추사에 {0}로 기록했다.", AgeText.AgeName(AgeBook.NumberOf(run))));
        }
        else if (change == AgeArchiveChange.Amended)
        {
            _menu?.Toast(Loc.T("천추사에 후일담을 덧붙였다."));
        }
    }
}
