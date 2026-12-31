using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The portrait editor works on the original character draft and validation.</summary>
public partial class HeroSetupScene
{
    internal bool FindingHero => _tab != 0;
    internal string PhoneName => (FindingHero ? _residentName : _heroName)?.Text ?? "";
    internal string PhoneHome => (FindingHero ? _residentLife : _heroOrigin)?.Text ?? "";
    internal string PhoneDetails => (FindingHero ? _residentDetails : _choiceImpact)?.Text ?? "";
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
    internal void RollHero()
    {
        if (FindingHero)
        {
            if (PeopleCount > 0) _pick = _names.NextInt(PeopleCount);
        }
        else RandomizeAll();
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
