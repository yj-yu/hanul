using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Words and stand-in pictures for the wild ways: yields, why something cannot be done, and plain shapes for beasts and finds the painted sheet lacks.</summary>
public static class WildText
{
    /// <summary>"고기 4" style: a commodity's name and a count.</summary>
    public static string Yield(CampaignWorld world, ContentId commodity, int units)
    {
        int c = world.CommodityIndexOf(commodity);
        string name = c >= 0 ? world.CommodityList[c].Names.Local() : commodity.Name;
        return Loc.F("{0} {1}", name, units);
    }

    public static string Obstacle(string why) => why switch
    {
        "cliff_detour" => Loc.T("절벽길에서는 물가에 접근할 수 없다."),
        "busy" => Loc.T("하던 일을 마저 끝내야 한다"),
        "far" => Loc.T("그 길 위에 있지 않다"),
        "beast" => Loc.T("짐승이 보이지 않는다"),
        "game" => Loc.T("짐승이 씨가 말랐다. 발길이 뜸해지면 돌아온다"),
        "full" => Loc.T("망태가 가득 찼다. 장터에 팔아야 한다"),
        "season" => Loc.T("철이 아니다"),
        "rare" => Loc.T("사람 발길이 잦은 길에서는 나지 않는다"),
        "bounty" => Loc.T("다 거둬 갔다. 시간이 지나야 다시 난다"),
        "remains" => Loc.T("뒤질 싸움터가 없다"),
        "road" => Loc.T("길 위에서는 팔 수 없다"),
        "town" => Loc.T("여기엔 장터가 없다"),
        "empty" => Loc.T("팔 것이 없다"),
        _ => Loc.T("지금은 할 수 없다"),
    };

    /// <summary>A plain silhouette for a beast the painted sheet lacks, sized by how dangerous it is.</summary>
    public static void DrawFallbackBeast(CanvasItem canvas, WildCreatureDef def, Vector2 feet, bool faceLeft, float phase)
    {
        float s = def.Danger >= 3 ? 1.6f : def.Danger == 2 ? 1.25f : def.Units <= 1 ? 0.7f : 1f;
        Color body = def.Spirit ? new Color("#e8f4ff") : def.Temper == "fierce" ? new Color("#5a3b2a") : new Color("#9b7048");
        Color dark = body.Darkened(0.35f);
        float dir = faceLeft ? -1f : 1f;
        float step = Mathf.Sin(phase * 10f) * 1.5f;
        canvas.DrawRect(new Rect2(feet.X - 6 * s, feet.Y - 2, 12 * s, 3), new Color(0, 0, 0, 0.28f));
        canvas.DrawRect(new Rect2(feet.X - 6 * s, feet.Y - 9 * s, 12 * s, 5 * s), body);
        canvas.DrawRect(new Rect2(feet.X + dir * 5 * s - (dir < 0 ? 4 * s : 0), feet.Y - 12 * s, 4 * s, 4 * s), body);
        canvas.DrawRect(new Rect2(feet.X - 5 * s + step, feet.Y - 4 * s, 1.5f * s, 4 * s), dark);
        canvas.DrawRect(new Rect2(feet.X + 3 * s - step, feet.Y - 4 * s, 1.5f * s, 4 * s), dark);
        canvas.DrawRect(new Rect2(feet.X + dir * 6.5f * s - (dir < 0 ? 1 : 0), feet.Y - 11 * s, 1, 1), Colors.Black);
    }

    /// <summary>A plain mark for a find the sheets lack (salt, shells, fish, wool, a hive, a sheaf).</summary>
    public static void DrawFallbackNode(CanvasItem canvas, string look, Vector2 feet)
    {
        Color c = look switch
        {
            "salt" => new Color("#eeeae0"),
            "shell" => new Color("#e7c9b5"),
            "fish" or "trap" => new Color("#7fa3b8"),
            "wool" => new Color("#d9d1c0"),
            "sheaf" => new Color("#d8b65a"),
            "relic" => new Color("#c9a64a"),
            _ => new Color("#7aa35a"),
        };
        canvas.DrawRect(new Rect2(feet.X - 5, feet.Y - 2, 10, 3), new Color(0, 0, 0, 0.25f));
        canvas.DrawRect(new Rect2(feet.X - 4, feet.Y - 5, 8, 4), c.Darkened(0.2f));
        canvas.DrawRect(new Rect2(feet.X - 3, feet.Y - 7, 6, 3), c);
        canvas.DrawRect(new Rect2(feet.X - 1, feet.Y - 7, 2, 1), c.Lightened(0.4f));
    }
}

/// <summary>The painted sheet of the wild ways' beasts and finds (client/assets/wilds, cut by tools/higgsfield/sheet.py --atlas wilds); pieces are named by the beast's key or "node_" + a find's look.</summary>
public sealed class WildArt
{
    private const string Root = "res://assets/wilds/";
    private readonly Image _image;
    private readonly System.Collections.Generic.Dictionary<string, TownPiece> _pieces;

    private WildArt(Image image, System.Collections.Generic.Dictionary<string, TownPiece> pieces, bool facesLeft)
    {
        _image = image;
        Sheet = ImageTexture.CreateFromImage(image);
        _pieces = pieces;
        FacesLeft = facesLeft;
    }

    public ImageTexture Sheet { get; }

    /// <summary>Whether the pieces were drawn facing left (they are flipped to face the way they walk).</summary>
    public bool FacesLeft { get; }

    public bool Has(string name) => _pieces.ContainsKey(name);

    internal bool TryGet(string name, out TownPiece piece) => _pieces.TryGetValue(name, out piece);

    internal bool IsOpaque(TownPiece piece, Vector2 pixel, bool flipped)
    {
        int x = (int)pixel.X;
        int y = (int)pixel.Y;
        if ((uint)x >= (uint)piece.Source.Size.X || (uint)y >= (uint)piece.Source.Size.Y)
        {
            return false;
        }

        if (flipped)
        {
            x = (int)piece.Source.Size.X - 1 - x;
        }

        return _image.GetPixel((int)piece.Source.Position.X + x, (int)piece.Source.Position.Y + y).A >= TownSpatialView.BillboardAlphaThreshold;
    }

    public TownPiece Get(string name) => _pieces.TryGetValue(name, out TownPiece piece) ? piece : new TownPiece(name, new Rect2(0, 0, 0, 0), 0, -1);

    public static WildArt? Load()
    {
        string jsonPath = Root + "wilds.json";
        string pngPath = Root + "wilds.png";
        if (!Godot.FileAccess.FileExists(jsonPath) || !Godot.FileAccess.FileExists(pngPath))
        {
            return null;
        }

        using var document = System.Text.Json.JsonDocument.Parse(Godot.FileAccess.GetFileAsString(jsonPath));
        var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(pngPath)) != Error.Ok)
        {
            return null;
        }

        var pieces = new System.Collections.Generic.Dictionary<string, TownPiece>(System.StringComparer.Ordinal);
        foreach (System.Text.Json.JsonProperty pair in document.RootElement.GetProperty("pieces").EnumerateObject())
        {
            System.Text.Json.JsonElement p = pair.Value;
            var source = new Rect2(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32());
            int feet = p.TryGetProperty("feet", out System.Text.Json.JsonElement f) && f.ValueKind == System.Text.Json.JsonValueKind.Number ? f.GetInt32() : (int)source.Size.Y;
            pieces[pair.Name] = new TownPiece(pair.Name, source, feet, -1);
        }

        bool left = document.RootElement.TryGetProperty("facesLeft", out System.Text.Json.JsonElement l) && l.ValueKind == System.Text.Json.JsonValueKind.True;
        return new WildArt(image, pieces, left);
    }
}
