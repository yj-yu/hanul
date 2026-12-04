using Godot;

namespace Hanul.Client.Campaign;

internal enum TreeBark { Willow, Conifer, Broadleaf, Birch }

internal static class TreeBarkMaterials
{
    private const int Cell = 256;
    private static readonly Lazy<StandardMaterial3D[]> Shared = new(Load);

    internal static StandardMaterial3D? Of(TreeBark species)
    {
        StandardMaterial3D[] materials = Shared.Value;
        return materials.Length == 0 ? null : materials[(int)species];
    }

    private static StandardMaterial3D[] Load()
    {
        const string path = "res://assets/travel-vistas/tree-bark-2x2.jpg";
        using var sheet = new Image();
        if (!Godot.FileAccess.FileExists(path)
            || sheet.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) != Error.Ok
            || sheet.GetWidth() != Cell * 2 || sheet.GetHeight() != Cell * 2)
        {
            return Array.Empty<StandardMaterial3D>();
        }

        var materials = new StandardMaterial3D[4];
        for (int index = 0; index < materials.Length; index++)
        {
            using Image tile = sheet.GetRegion(new Rect2I(index % 2 * Cell, index / 2 * Cell, Cell, Cell));
            tile.GenerateMipmaps();
            materials[index] = new StandardMaterial3D
            {
                AlbedoTexture = ImageTexture.CreateFromImage(tile),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Uv1Scale = new Vector3(1f, 1.5f, 1f),
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 1f,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            };
        }
        return materials;
    }
}
