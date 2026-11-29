using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

// The blood in the person view: aptitudes, the traits a person shows and carries, and what children with the pinned
// person (Q), or else the spouse, would be like.
public partial class CourtPanel
{
    private int _bloodPin = -1;

    private void PinBlood(CampaignWorld world)
    {
        Character? person = world.CharacterById(_mark);
        if (person is null)
        {
            Notice(Loc.T("사람을 골라 Q를 누르면 혼처를 견줄 기준이 된다"));
            return;
        }

        if (_bloodPin == person.Id)
        {
            _bloodPin = -1;
            Notice(Loc.T("혼처 견주기를 풀었다"));
        }
        else
        {
            _bloodPin = person.Id;
            Notice(Loc.F("{0} 기준: 다른 사람을 고르면 둘 사이 자식을 미리 본다", PeopleText.Subject(person.Shown())));
        }

        Refresh();
    }

    private void AppendBlood(StringBuilder text, CampaignWorld world, Character person)
    {
        text.Append(Loc.T("\n혈통: 자질 ")).Append(BloodText.Aptitudes(world, person));
        var shown = world.ShownBlood(person);
        if (shown.Count > 0)
        {
            text.Append(Loc.T(" · 선천 ")).Append(BloodText.Traits(world, shown));
        }

        var carried = world.CarriedBlood(person);
        if (carried.Count > 0)
        {
            text.Append(Loc.T(" · 보인자 ")).Append(BloodText.Traits(world, carried));
        }

        Character? partner = world.CharacterById(_bloodPin);
        string label = Loc.T("견준 혼처");
        if (partner is null || !partner.IsAlive || partner.Id == person.Id || partner.Sex == person.Sex)
        {
            partner = world.CharacterById(person.Spouse);
            label = Loc.T("자식 예측");
        }

        if (partner is not null && partner.Sex != person.Sex && world.AgeOf(person) >= Character.AdultAge)
        {
            text.Append("\n").Append(label).Append("(").Append(partner.Shown()).Append("): ").Append(BloodText.Forecast(world, world.Forecast(person, partner)));
        }
    }
}
