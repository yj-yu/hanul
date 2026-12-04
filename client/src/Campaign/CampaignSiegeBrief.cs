using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The same walls, weather and equipment used if the waiting battle is accepted.</summary>
internal sealed record CampaignSiegeBrief(bool Attacking, Battlefield Field, BattleWeather Weather, SiegeWorks Works, int GateHp, SiegeKit Kit,
    SiegeCrewLimit CrewLimit)
{
    public const int MapWidth = 112;
    public const int MapHeight = 80;

    public Texture2D DrawMap()
    {
        int west = BattleSetup.SiegeWallX - 72;
        int north = Field.Size / 2 - MapHeight / 2;
        byte[] rgb = new byte[MapWidth * MapHeight * 3];
        for (int y = 0; y < MapHeight; y++)
        {
            for (int x = 0; x < MapWidth; x++)
            {
                Ground ground = Field.At(west + x, north + y);
                (byte red, byte green, byte blue) = GroundColor(ground);
                int index = (y * MapWidth + x) * 3;
                rgb[index] = red;
                rgb[index + 1] = green;
                rgb[index + 2] = blue;
            }
        }

        using Image map = Image.CreateFromData(MapWidth, MapHeight, false, Image.Format.Rgb8, rgb);
        return ImageTexture.CreateFromImage(map);
    }

    internal static (byte Red, byte Green, byte Blue) GroundColor(Ground ground) => ground switch
    {
        Ground.Wall => ((byte)192, (byte)195, (byte)197),
        Ground.Gate => ((byte)255, (byte)202, (byte)100),
        Ground.Water => ((byte)44, (byte)85, (byte)140),
        Ground.Ford => ((byte)97, (byte)192, (byte)188),
        Ground.Marsh => ((byte)93, (byte)106, (byte)82),
        Ground.Hill => ((byte)133, (byte)124, (byte)101),
        Ground.Forest => ((byte)65, (byte)92, (byte)65),
        Ground.Road => ((byte)145, (byte)112, (byte)76),
        Ground.Hamlet => ((byte)199, (byte)160, (byte)118),
        Ground.Courtyard => ((byte)170, (byte)139, (byte)97),
        Ground.StoneBank => ((byte)170, (byte)176, (byte)158),
        Ground.Cliff => ((byte)101, (byte)103, (byte)111),
        _ => ((byte)113, (byte)119, (byte)83),
    };
}
