using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class ManorView
{
    private void AddFishStorageAction(ManorFishStorage? storage)
    {
        if (storage is not { Carried: > 0 } offer)
        {
            return;
        }

        string label = offer.Amount > 0 ? Loc.F("생선 {0}마리 보관", offer.Amount) : Loc.T("생선 보관");
        Button button = Action(label, offer.Amount > 0, () =>
        {
            _run!.StoreManorFish(offer);
            if (!_run.Time.Running)
            {
                _run.StepOnce();
            }
        });
        if (offer.Amount == 0)
        {
            button.TooltipText = Loc.T("식료품 곳간이 가득 찼다.");
        }
        else if (offer.Amount < offer.Carried)
        {
            button.TooltipText = Loc.F("남은 생선 {0}마리는 망태에 둔다.", offer.Carried - offer.Amount);
        }
    }
}
