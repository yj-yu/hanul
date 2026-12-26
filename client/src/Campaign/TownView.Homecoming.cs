using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    internal void OfferHomecoming(List<DoorChoice> choices, Army led)
    {
        if (_run is not { } run) return;
        int town = _region, strength = led.Strength, locals = run.World.Regions[town].Recruits;
        Add(false);
        Add(true);

        void Add(bool guard)
        {
            if (run.HomecomingAt(led.Id, town, guard) is not { } offer) return;
            int n = offer.Count, after = strength + (guard ? -n : n), watch = locals + (guard ? n : -n);
            string unit = Loc.Of(run.Content.GetUnit(offer.Unit).Names);
            string label = guard
                ? (Loc.IsEnglish ? $"Leave {n} on watch · {after} march" : $"{n}명을 향병으로 남긴다 · 출정 {after}명")
                : (Loc.IsEnglish ? $"Enlist {n} · {after} march" : $"장정 {n}명을 받는다 · 출정 {after}명");
            string hint = guard
                ? (Loc.IsEnglish ? $"{unit} · March before the daily refill to leave a militia." : $"{unit} · 자정 충원 전에 떠나야 향병이 남는다.")
                : (Loc.IsEnglish ? $"{unit} · {watch} locals left. Militia needs {CampaignWorld.MilitiaMinimum}."
                                 : $"{unit} 충원 · 장정 {watch}명 남음. 향병은 {CampaignWorld.MilitiaMinimum}명부터.");
            choices.Add(new DoorChoice(label, null, () =>
            {
                if (!run.TryMusterAtHome(led.Id, town, strength, locals, guard, offer))
                {
                    ClerkSays(Loc.IsEnglish ? "The muster has changed. Let me count again." : "인원이 달라졌소. 다시 세어 보겠소.");
                    return;
                }
                ClerkSays(guard
                    ? (Loc.IsEnglish ? $"All {watch} of us will hold the gate. Leave before midnight!" : $"우리 {watch}명이 문을 맡겠소. 자정 전에 떠나시오!")
                    : (Loc.IsEnglish ? $"{n} have taken their places. We march with {after}." : $"빈자리에 {n}명이 섰소. 이제 {after}명이오."));
                GameAudio.Play("bookFlip1", -8f, 100);
                run.Note(Loc.IsEnglish ? $"{run.RegionName(town)} · {after} marching, {watch} locals."
                                       : $"{run.RegionName(town)} · 출정 {after}명, 마을 장정 {watch}명");
            }, hint));
        }
    }
}
