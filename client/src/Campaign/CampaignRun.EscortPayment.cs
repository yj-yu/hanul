using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Hero, int Region, int Passer)? _escortWait;

    internal int? WaitingForEscort => _escortWait?.Passer;
    internal int? EscortPaymentReceipt { get; private set; }

    internal bool WaitForEscortPayment(int passer)
    {
        if (World.PasserById(passer) is not { } caravan || caravan.Escort != HeroId || !CanWaitAtSettlement(caravan.To))
        {
            return false;
        }

        EscortPaymentReceipt = null;
        _escortWait = (HeroId, caravan.To, passer);
        Time.Resume();
        return true;
    }

    internal void CloseEscortPayment()
    {
        if (_escortWait is not null)
        {
            _escortWait = null;
            Time.Pause();
        }
        EscortPaymentReceipt = null;
    }

    private void CheckEscortPayment()
    {
        if (_escortWait is not { } wait)
        {
            return;
        }
        if (HeroId != wait.Hero || !CanWaitAtSettlement(wait.Region))
        {
            CloseEscortPayment();
            return;
        }

        CampaignEvent? paid = World.Events.FirstOrDefault(e => e.Kind == CampaignEventKind.EscortPaid
            && e.CharacterA == wait.Hero && e.Region == wait.Region && e.Value == wait.Passer);
        if (paid is null && World.PasserById(wait.Passer) is { } caravan && caravan.Escort == wait.Hero)
        {
            return;
        }

        CloseEscortPayment();
        EscortPaymentReceipt = paid?.Amount ?? 0;
    }
}
