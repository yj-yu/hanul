using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    private const int PostcardsPage = 5;
    private string? _selectedPostcard;

    private void BuildPostcards()
    {
        IReadOnlyList<PostcardArchive.Card> cards = TravelPostcards.Recent();
        _summary!.Text = Loc.F("최근 엽서 {0}장", cards.Count);
        if (cards.Count == 0)
        {
            _rows!.AddChild(Row(Loc.T("아직 남긴 풍경이 없다. 마을이나 들판에서 여행 메뉴를 열면 지금 보는 풍경을 담을 수 있다."), UiPalette.Muted));
            return;
        }

        PostcardArchive.Card selected = cards.FirstOrDefault(card => card.ImagePath == _selectedPostcard) ?? cards[0];
        var composition = new HBoxContainer();
        composition.AddThemeConstantOverride("separation", 8);
        _rows!.AddChild(composition);

        var index = new VBoxContainer { CustomMinimumSize = new Vector2(139f, 0f) };
        index.AddThemeConstantOverride("separation", 3);
        composition.AddChild(index);
        int version = _buildVersion;
        foreach (PostcardArchive.Card card in cards)
        {
            Button button = Widgets.Button($"{card.Caption.Place}, {card.Caption.Date}", Vector2.Zero, new Vector2(139f, 16f),
                primary: card == selected, small: true);
            button.ClipText = true;
            button.TooltipText = $"{card.Caption.Place}, {card.Caption.Date}";
            button.Pressed += () =>
            {
                if (version != _buildVersion || !BookOpen)
                {
                    return;
                }

                // Pin an explicitly chosen postcard, but do not decode the same PNG again.
                _selectedPostcard = card.ImagePath;
                if (PostcardArchive.SelectionChanged(selected.ImagePath, card.ImagePath))
                {
                    Rebuild();
                }
            };
            index.AddChild(button);
        }

        var preview = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        composition.AddChild(preview);
        string title = $"{selected.Caption.Place}, {selected.Caption.Date}";
        var heading = new HBoxContainer();
        preview.AddChild(heading);
        Label caption = Widgets.Text(title, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        heading.AddChild(caption);
        if (ContentId.TryParse(selected.Caption.Region, out ContentId key)
            && _run!.World.TryGetRegionIndex(key, out int region)
            && _run.Explorer!.Regions[region] >= RegionKnowledge.Known)
        {
            Button map = HotkeyButtons.Make(Loc.T("지도"), "map");
            map.TooltipText = Loc.F("지도에서 {0} 찾기", _run.RegionName(region));
            map.Pressed += () =>
            {
                Close();
                JournalMapRequested?.Invoke(region);
            };
            heading.AddChild(map);
        }
        using Image image = Image.LoadFromFile(selected.ImagePath);
        if (!image.IsEmpty())
        {
            preview.AddChild(new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(image),
                CustomMinimumSize = new Vector2(0f, 171f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        }
    }
}
