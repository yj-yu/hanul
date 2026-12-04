using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleFieldFeatures : Node2D
{
    private readonly Vector2[] _bankLine;

    public BattleFieldFeatures(Vector2[] bankLine)
    {
        _bankLine = bankLine;
    }

    internal static Vector2[] StoneBanks(Battlefield field)
    {
        if (!field.Cells.Contains((byte)Ground.StoneBank))
        {
            return [];
        }

        List<Vector2> banks = [];
        for (int y = 0; y < field.Size; y++)
        {
            for (int x = 0; x < field.Size; x++)
            {
                if (field.At(x, y) == Ground.StoneBank)
                {
                    banks.Add(new Vector2(x + 0.5f, y + 0.5f) * BattleScene.PixelsPerTile);
                }
            }
        }

        return banks.ToArray();
    }

    public override void _Draw()
    {
        foreach (Vector2 bank in _bankLine)
        {
            float rise = 4f + ((int)(bank.X * 0.7f + bank.Y) & 1);
            DrawRect(new Rect2(bank + new Vector2(-8f, -rise), new Vector2(16f, rise + 2f)), new Color("#5b5c50"));
            DrawRect(new Rect2(bank + new Vector2(-7f, -rise - 1f), new Vector2(6f, 2f)), new Color("#ada68e"));
            DrawRect(new Rect2(bank + new Vector2(0f, -rise), new Vector2(7f, 2f)), new Color("#8d8b77"));
        }
    }
}
