using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client.Campaign;

/// <summary>What townsfolk can report about an open field before the armies deploy.</summary>
internal sealed record CampaignFieldSurvey(Battlefield Field, int Gratitude, string? Surveyor)
{
    public const int MapSize = 108;

    public Texture2D DrawMap()
    {
        byte[] rgb = new byte[MapSize * MapSize * 3];
        for (int y = 0; y < MapSize; y++)
        {
            for (int x = 0; x < MapSize; x++)
            {
                Ground ground = SurveyGround(x, y);
                (byte red, byte green, byte blue) = CampaignSiegeBrief.GroundColor(ground);
                int index = (y * MapSize + x) * 3;
                rgb[index] = red;
                rgb[index + 1] = green;
                rgb[index + 2] = blue;
            }
        }

        using Image map = Image.CreateFromData(MapSize, MapSize, false, Image.Format.Rgb8, rgb);
        return ImageTexture.CreateFromImage(map);
    }

    private Ground SurveyGround(int x, int y)
    {
        int west = x * Field.Size / MapSize;
        int north = y * Field.Size / MapSize;
        int east = (x + 1) * Field.Size / MapSize;
        int south = (y + 1) * Field.Size / MapSize;
        // Keep a ford readable even when it falls between two samples.
        for (int row = north; row < south; row++)
        {
            for (int column = west; column < east; column++)
            {
                if (Field.At(column, row) == Ground.Ford)
                {
                    return Ground.Ford;
                }
            }
        }

        return Field.At((west + east) / 2, (north + south) / 2);
    }
}
