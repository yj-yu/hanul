using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly Dictionary<string, (TownSprite Art, float Scale)> _fieldArchitecture = new(StringComparer.Ordinal);
    private bool _fieldArchitectureReady;

    private void PrepareFlatTownArt(CampaignWorld world)
    {
        if (_fieldArchitectureReady || _town is null || _townPieces.Count == 0)
        {
            return;
        }

        _fieldArchitectureReady = true;
        string culture = world.RegionData(_region).Culture.Name;
        TownSheets? sheets = TownSheets.For(culture) ?? TownSheets.For("cheonwon");
        if (sheets is null)
        {
            return;
        }

        foreach ((Vector2 _, string name) in _townPieces)
        {
            TownSprite? art = name switch
            {
                "gate" => TownSheets.FieldGate(culture) ?? sheets.Piece("gate_h"),
                "house_0" => sheets.Structure("cottage", Facing.South),
                "house_1" => sheets.Structure("house", Facing.South),
                "house_2" => sheets.Structure("house_large", Facing.South),
                _ => sheets.Structure(name, Facing.South),
            };
            if (art is null || art.Width <= 0f || art.Height <= 0f)
            {
                continue;
            }

            Vector2 legacy = _town.Get(name).Source.Size;
            // The street view has more room. Keep the same footprint on the regional lens and preserve the roof shape.
            float scale = Mathf.Min(1f, Mathf.Min((legacy.X + 5f) / art.Width, (legacy.Y + 12f) / art.Height));
            _fieldArchitecture[name] = (art, scale);
        }
    }

    private void DrawTownPiece(string name, Vector2 feet)
    {
        if (name == "house_2" && _reachSite != ReachSite.None)
        {
            DrawFlatReach();
            return;
        }
        TownPiece piece = _town!.Get(name);
        Texture2D sheet = _town.Sheet;
        Rect2 source = piece.Source;
        float depth = piece.Feet;
        float scale = 1f;
        if (_fieldArchitecture.TryGetValue(name, out var regional))
        {
            sheet = regional.Art.Sheet;
            source = regional.Art.Source;
            depth = regional.Art.Feet;
            scale = regional.Scale;
        }

        Vector2 size = (source.Size * scale).Round();
        Vector2 at = TownArtOrigin(feet, size.X, depth * scale);
        Texture2D local = GroundedDecoration(sheet, architecture: true);
        DrawDecorationContact(feet, size.X);
        DrawTextureRectRegion(local, new Rect2(at, size), source);
    }

    private bool DrawFlatTownLights(string name, Vector2 feet)
    {
        if (name == "house_2" && _reachSite != ReachSite.None) return true;
        if (!_fieldArchitecture.TryGetValue(name, out var regional) || regional.Art.Lights.Count == 0)
        {
            return false;
        }

        TownSprite art = regional.Art;
        float scale = regional.Scale;
        Vector2 origin = TownArtOrigin(feet, Mathf.Round(art.Width * scale), art.Feet * scale);
        for (int i = 0; i < Math.Min(art.Lights.Count, 4); i++)
        {
            Vector3 spot = art.Lights[i];
            Vector2 at = origin + new Vector2(spot.X, spot.Y) * scale;
            float strength = Mathf.Clamp(spot.Z, 1f, 5f);
            float glow = 1f + 0.04f * Mathf.Sin(_time * 2f + at.X);
            DrawFieldGlow(at, (8f + strength * 1.8f) * glow,
                new Color(1f, 0.74f, 0.41f, 0.20f + 0.035f * strength));
        }
        return true;
    }

    private void DrawFlatTownGroundLights(Vector2 offset)
    {
        if (_townPieces.Count == 0 || !Daylight.IsNight(FieldHour))
        {
            return;
        }

        foreach ((Vector2 feet, string name) in _townPieces)
        {
            if (name is not ("tavern" or "market" or "smithy" or "gate" or "office" or "temple")
                || !_fieldArchitecture.TryGetValue(name, out var regional) || regional.Art.Lights.Count == 0)
            {
                continue;
            }

            // Door light lies across the ground and is covered by any sprite in front of it.
            float width = Mathf.Clamp(regional.Art.Width * regional.Scale * 0.88f, 22f, 54f);
            DrawFieldLight(feet + offset + new Vector2(0f, 7f), new Vector2(width, width * 0.42f),
                new Color(1f, 0.65f, 0.28f, 0.38f));
        }
    }

    private static Vector2 TownArtOrigin(Vector2 feet, float width, float depth) =>
        (feet - new Vector2(width * 0.5f, depth)).Round();
}
