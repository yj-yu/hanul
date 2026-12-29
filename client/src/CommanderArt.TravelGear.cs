using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

public sealed partial class CommanderArt
{
    private CampaignWorld? _travelSwordWorld;
    private int _travelSwordTick = -1;
    private int _travelSwordPerson = -1;
    private StowedSwordStyle _travelSwordStyle;

    // Two authored body types, two directions, one walking and optional idle sheet each, three styles: at most 24 small textures.
    private readonly Dictionary<(ImageTexture Sheet, bool Rear, StowedSwordStyle Style), ImageTexture> _stowedTravelSwords = new();

    internal ImageTexture? WithStowedTravelSword(CampaignWorld world, Character person, bool rear,
        ImageTexture? directional, ImageTexture? sheet)
    {
        if (sheet is null || directional is null || !world.IsHero(person.Id) ||
            person.Culture.Value != "core:culture/misttower" || person.Sex is not (Sex.Male or Sex.Female))
        {
            return sheet;
        }

        // Never add a second weapon to a combat fallback, civilian substitute, or an unsupported authored silhouette.
        bool female = person.Sex == Sex.Female;
        string path = UnitSprites.Root + $"directional40/story_misttower_{(female ? "f" : "m")}_{(rear ? "rear" : "front")}.png";
        if (!_directionalTravel.TryGetValue(path, out var authored) || !ReferenceEquals(authored, directional) ||
            (!ReferenceEquals(sheet, directional) &&
                (!_idleSources.TryGetValue(directional, out var idle) || !ReferenceEquals(sheet, idle))) ||
            !TravelSwordVisual.FitsPilotFrame(_frameSize, sheet.GetWidth(), sheet.GetHeight()))
        {
            return sheet;
        }

        // EquippedIn scans the inventory. Do it once per simulation tick for the local hero, not once per draw.
        if (!ReferenceEquals(_travelSwordWorld, world) || _travelSwordTick != world.Tick || _travelSwordPerson != person.Id)
        {
            _travelSwordWorld = world;
            _travelSwordTick = world.Tick;
            _travelSwordPerson = person.Id;
            _travelSwordStyle = TravelSwordVisual.Resolve(world, person);
        }
        if (_travelSwordStyle == StowedSwordStyle.None)
        {
            return sheet;
        }

        var key = (sheet, rear, _travelSwordStyle);
        if (_stowedTravelSwords.TryGetValue(key, out var cached))
        {
            return cached;
        }

        using Image image = sheet.GetImage();
        if (image is null || image.IsEmpty())
        {
            return sheet;
        }
        image.Convert(Image.Format.Rgba8);
        var edge = new Color("#29252a");
        var leather = new Color("#6b4c37");
        var grip = new Color("#574233");
        var fittings = _travelSwordStyle switch
        {
            StowedSwordStyle.Gilt => new Color("#d6ad59"),
            StowedSwordStyle.Jade => new Color("#80b2a0"),
            _ => new Color("#a7a4a0"),
        };

        // A short diagonal scabbard at the hip, with the blade entirely covered; no combat-hand pose.
        for (int column = 0; column < image.GetWidth(); column += _frameSize)
        {
            int hilt = column + TravelSwordVisual.SheathX(rear, 0, female);
            image.SetPixel(hilt, 20, fittings);
            image.SetPixel(hilt, 21, grip);
            image.SetPixel(hilt, 22, grip);
            image.SetPixel(hilt - 1, 23, fittings);
            image.SetPixel(hilt, 23, fittings);
            image.SetPixel(hilt + 1, 23, fittings);
            for (int step = 0; step < 10; step++)
            {
                int x = column + TravelSwordVisual.SheathX(rear, step, female);
                int y = 24 + step;
                // Keep the male swinging hand/sleeve in front of the scabbard at its crossing.
                // This is a pilot-specific mask, not a general skin-colour heuristic.
                int halfWidth = TravelSwordVisual.SheathHalfWidth(step);
                for (int offset = -halfWidth; offset <= halfWidth; offset++)
                {
                    int px = x + offset;
                    if (TravelSwordVisual.CanPaintSheathPixel(step, image.GetPixel(px, y).A, female))
                    {
                        image.SetPixel(px, y, offset != 0 ? edge : step is 0 or 9 ? fittings : leather);
                    }
                }
            }
        }

        return _stowedTravelSwords[key] = ImageTexture.CreateFromImage(image);
    }
}
