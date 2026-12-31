using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>The portrait editor works on the original character draft and validation.</summary>
public partial class HeroSetupScene
{
    internal bool FindingHero => _tab != 0;
    internal string PhoneName => (FindingHero ? _residentName : _heroName)?.Text ?? "";
    internal string PhoneHome => Drafting && _origins.Count > 0
        ? _setup!.Factions[CampaignHandoff.DraftCourt].Names.Local() + "   " + _origins[0].Names.Local()
        : (FindingHero ? _residentLife : _heroOrigin)?.Text ?? "";
    internal string PhoneDetails => Drafting && _row is not (Row.TraitA or Row.TraitB or Row.Look or Row.Shape)
        ? Loc.T("나라의 첫 부대를 이끌 장수예요. 능력과 성격을 정하세요.")
        : (FindingHero ? _residentDetails : _choiceImpact)?.Text ?? "";
    internal string PhoneBudget => _budget?.Text ?? "";
    internal string PhoneCaption(int i) => _rowLabels[i].Text;
    internal string PhoneValue(int i) => _rowValues[i].Text;
    internal Texture2D? PhoneFace => FindingHero ? _residentFace?.Texture : (_portrait as TextureRect)?.Texture;
    internal int PeopleCount => _candidates.Count;
    internal int CurrentPerson => _pick;
    internal string PersonAt(int index) => _candidates[index].Shown();

    internal void FindHero(bool existing) => ShowTab(existing ? 1 : 0);
    internal void ChangeHero(int row, int delta)
    {
        _row = (Row)row;
        Adjust(delta);
    }
    // Keep the raw gallery indices as well as the traits. Reconstructing them from
    // an already rendered portrait would lose tone variants when switching back.
    internal sealed record Candidate(string Name, string Background, string Traits, Texture2D? Portrait,
        int[] Stats, Action Apply);

    internal Candidate CurrentDraft()
    {
        int culture = _culture, origin = _origin, age = _age, face = _face, tone = _tone;
        var sex = _sex;
        var (first, second) = (_traitA, _traitB);
        string given = _given, family = _family;
        int[] stats = [.. _abilities], look = [.. _lookPick];
        var rules = Current.NameRules;
        string name = rules.FamilyFirst ? family + rules.Separator + given : given + rules.Separator + family;
        string where = _origins.Count > 0 ? _origins[origin].Names.Local() : Current.Names.Local();
        return new(name.Trim(), Loc.F("{0}세", age) + "  " + where,
            PeopleText.Trait(first) + "  " + PeopleText.Trait(second), FacePreview(), stats, () =>
            {
                (_culture, _origin, _age, _sex) = (culture, origin, age, sex);
                (_given, _family, _traitA, _traitB) = (given, family, first, second);
                (_face, _tone) = (face, tone);
                stats.CopyTo(_abilities, 0);
                look.CopyTo(_lookPick, 0);
                RefreshOrigins();
            });
    }

    internal Candidate PreviewCandidate(Candidate original)
    {
        try
        {
            RandomizeAll();
            return CurrentDraft();
        }
        finally
        {
            // Back, a resize or a cancelled gesture keeps the editor unchanged.
            original.Apply();
        }
    }

    internal void ChooseCandidate(Candidate candidate)
    {
        candidate.Apply();
        Refresh();
    }

    internal void RollHero()
    {
        if (FindingHero)
        {
            if (PeopleCount > 0) _pick = _names.NextInt(PeopleCount);
        }
        else RandomizeAll();
        Refresh();
    }

    internal int AbilityPoints(int index) => _abilities[index];

    internal int[][] TrainingChoices() =>
        Enum.GetValues<Ability>().Select(focus => CommanderDraft.Train(focus, _names)).ToArray();

    internal void SelectTraining(int[] points)
    {
        points.CopyTo(_abilities, 0);
        GameAudio.Play("bookFlip2", -10f, 100);
        Refresh();
    }

    internal void ChangePortrait()
    {
        RollLooks();
        Refresh();
    }

    internal void PickHero(int id)
    {
        if (id < 0 || id >= PeopleCount) return;
        _pick = id;
        Refresh();
    }

    internal void RenameHero(int field, string name)
    {
        if (name.Length is 0 or > 16 || name.Any(c => char.IsControl(c) || char.IsSurrogate(c))) return;
        if (field == 0) _given = name; else _family = name;
        Refresh();
    }

    internal string? BeginJourney()
    {
        SetOut();
        return _settingOut ? null : _notice?.Text ?? "";
    }
}
