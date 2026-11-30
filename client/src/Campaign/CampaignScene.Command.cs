using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Shared.Sense;

namespace Hanul.Client.Campaign;

/// <summary>The scene's side of the command bar: building it, opening it, and doing what the chosen line points at.</summary>
public partial class CampaignScene
{
    private CommandBar? _commandBar;

    private void BuildCommandBar(CanvasLayer layer)
    {
        _commandBar = new CommandBar();
        layer.AddChild(_commandBar);
        _commandBar.Chosen += TakeCommand;
    }

    private void OpenCommandBar()
    {
        if (_run is null || _commandBar is null)
        {
            return;
        }

        _actionMenu?.Close();
        _commandBar.Open(_run);
    }

    private void TakeCommand(CommandHit hit)
    {
        if (_run is null)
        {
            return;
        }

        if (hit.Option is { } option)
        {
            string line = _run.RunAction(option, out string? hotkey);
            if (hotkey is not null)
            {
                PressHotkey(hotkey);
            }
            else if (!option.Open)
            {
                _run.Note(line);
            }

            return;
        }

        if (hit.Entry is not { } entry)
        {
            return;
        }

        int handle = int.TryParse(entry.Handle, out int n) ? n : -1;
        switch (entry.Kind)
        {
            case MeaningKind.Menu:
                PressHotkey(entry.Handle);
                break;
            case MeaningKind.Place:
                LookAtRegion(handle);
                break;
            case MeaningKind.Lore:
                OpenCodex(handle);
                break;
            case MeaningKind.Book:
                PressHotkey("hero.books");
                break;
            case MeaningKind.Person when _run.World.CharacterById(handle) is { IsAlive: true } person:
                int where = _run.World.LocationOf(person);
                LookAtRegion(where);
                if (_run.Actor is { } actor && where >= 0 && where == _run.World.LocationOf(actor))
                {
                    OpenActionMenu(person.Id);
                }
                else
                {
                    _run.Note(Loc.F("{0} {1}에 있다.", PeopleText.Topic(person.Shown()), _run.RegionName(where)));
                }

                break;
        }
    }

    /// <summary>Presses a map command's key, as the dock's buttons do.</summary>
    private static void PressHotkey(string id)
    {
        Key code = Hotkeys.KeyOf(id);
        bool shift = HotkeyTable.Find(id) is { } def && HotkeyTable.KeysOf(def)[0].StartsWith("Shift+", System.StringComparison.Ordinal);
        if (code != Key.None)
        {
            HotkeyButtons.Send(code, shift);
        }
    }
}
