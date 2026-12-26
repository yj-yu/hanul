using System.Linq;
using Hanul.Client.Campaign;
using Hanul.Shared.Actions;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    private (int Tick, ActionOption Option, int Request)? _streetOrder;

    private static string CompanyTerms(CampaignWorld world, Character actor, Character other)
    {
        int gift = world.HireFee(actor, other);
        int wage = other.Spouse == actor.Id || other.IsSwornTo(actor.Id) ? 0 : world.WageOf(actor, other);
        return Loc.IsEnglish ? $"If agreed · {gift} silver now · {wage} daily" : $"수락하면 은 {gift}푼 · 날마다 {wage}푼";
    }

    // A command may finish immediately when paused or at the next turn of
    // the simulation clock. Never infer assent from a successful submission.
    private void ResolveStreetOrder()
    {
        if (_streetOrder is not { } order || _run is not { } run || run.World.Tick <= order.Tick) return;
        _streetOrder = null;
        if (_street == null || order.Request != _orderRequest || _context?.Person is not { } other
            || order.Option.Person != other.Id || !other.IsAlive) return;

        var world = run.World;
        int actor = _context.Actor.Id;
        if (order.Option.Entry.Builtin?.Verb == "hire_companion")
        {
            _said!.Hide();
            if (run.InvitationAnswer(order.Tick, actor, other.Id) is { } reply)
            {
                _street.RespondInStreet(reply.Joined);
                SetReply($"“{reply.Words}”");
            }
            else SetReply(Loc.T("지금은 할 수 없다"));
            return;
        }

        var note = world.LifeNotes.LastOrDefault(n => n.Kind == LifeNoteKind.Interaction && n.Tick == order.Tick
            && n.Person == actor && n.Other == other.Id && n.Def == order.Option.Entry.Index);
        if (note == null) return;

        var def = world.InteractionList[note.Def];
        var news = run.HeardNews(note);
        string words = news?.Words ?? LifeText.Reply(run, def, note);
        var outcome = note.Success ? def.SuccessText : def.FailureText;
        string line = outcome == null ? "" : LifeText.Fill(run, outcome.Local(), other.Id, note.Region);
        _street.RespondInStreet(note.Success);
        _said!.Hide();
        if (words.Length == 0)
        {
            if (line.Length > 0) SetReply(line);
            return;
        }

        run.RememberConversation(actor, other.Id, other.Shown(), def.Names.Local(), words);
        if (news == null && line.Length > 0 && !line.StartsWith('"'))
        {
            _said.Text = line;
            _said.Show();
        }
        SetReply($"“{words}”");
        if (news != null)
        {
            run.RememberNews(other.Id, news);
            OfferNewsWalk();
        }
    }
}
