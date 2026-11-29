using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The colours of the UI kit, mirrored from tools/uipaint/paint.py so text, bars and the painted pieces agree:
/// deep plum-navy panels, warm cream text, gold trim, jade and vermilion for good and bad news.
/// </summary>
public static class UiPalette
{
    public static readonly Color Void = new("#0d0b14");
    public static readonly Color Ink = new("#1a1726");
    public static readonly Color Panel = new("#252036");
    public static readonly Color PanelHi = new("#3a3352");
    public static readonly Color Card = new("#2f2944");
    public static readonly Color CardHi = new("#463e63");
    public static readonly Color Line = new("#574d78");
    public static readonly Color Well = new("#141120");
    public static readonly Color Cream = new("#f6ecd6");
    public static readonly Color CreamLo = new("#cdbf9f");
    public static readonly Color Muted = new("#9d92b8");
    public static readonly Color Gold = new("#f0c45a");
    public static readonly Color GoldHi = new("#ffe59a");
    public static readonly Color GoldLo = new("#a8782c");
    public static readonly Color Jade = new("#62c59c");
    public static readonly Color Vermilion = new("#e2574c");
    public static readonly Color Sky = new("#79b6e8");
    public static readonly Color Plum = new("#c27bd6");
    public static readonly Color Leaf = new("#8fcf5e");

    /// <summary>Text drawn on the gold and cream pieces.</summary>
    public static readonly Color OnGold = new("#2a1d12");

    /// <summary>A soft black for outlines under text that sits on the map or the field.</summary>
    public static readonly Color Shadow = new(0.03f, 0.02f, 0.06f, 0.9f);
}
