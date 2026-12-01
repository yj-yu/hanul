using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ShaderMaterial? _fieldSeasonMaterial;
    private string? _fieldSeason;

    internal void UpdateFieldGroundSeason(string? season)
    {
        if (_fieldSeasonMaterial is not { } ground || string.Equals(_fieldSeason, season, StringComparison.Ordinal))
        {
            return;
        }

        _fieldSeason = season;
        int effect = season?.EndsWith("winter", StringComparison.Ordinal) == true ? 1
            : season?.EndsWith("summer", StringComparison.Ordinal) == true ? 2 : 0;
        ground.SetShaderParameter("ground_season", effect);
    }
}
