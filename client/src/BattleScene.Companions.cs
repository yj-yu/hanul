using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int CompanionDrawKind = 3;
    private const int CompanionPlaces = 2;
    private readonly record struct CompanionPose(ImageTexture Sheet, Rect2 Source, Vector2 Feet, bool Right);
    private readonly List<(Character Person, string Role)> _battleCompanions = new(CompanionPlaces);
    private readonly CompanionPose[] _flatCompanions = new CompanionPose[CompanionPlaces];

    // The campaign is parked for this field. Its bonus is already in the general's
    // stats, so these are just two faces from the travelling file, never combatants.
    private void BindBattleCompanions()
    {
        if (CampaignHandoff.Run is not { Hero: { IsAlive: true } hero } run
            || CampaignHandoff.ArmyOnSide(LocalSide) is not { IsAlive: true } army || army.General != hero.Id
            || PlayerCommander() is not { FieldCorps: 0 } leader || leader.Side != LocalSide) return;

        var party = new List<Character>();
        run.World.CompanionsOf(hero.Id, party);
        foreach (Character person in party)
        {
            if (person.HeldBy >= 0 || run.World.IsJailed(person)) continue;
            int look = _sprites!.FolkLookFor(person.Sex == Sex.Female, person.Id);
            if (look < 0) continue;
            _battleCompanions.Add((person, _sprites.FolkLooks[look].Id));
            if (_battleCompanions.Count == CompanionPlaces) break;
        }
    }

    private (bool Rear, bool Right) PresentedGeneralFacing(General general)
    {
        (bool rear, bool right) = _fx.GeneralFacing(general.Id);
        if (_viewYawRadians != 0f)
        {
            float angle = (float)general.Facing.ToDouble() - _viewYawRadians;
            rear = Mathf.Sin(angle) < 0f;
            right = Mathf.Cos(angle) >= 0f;
        }
        return (rear || _previewRear, right);
    }

    private bool BattleCompanionPose(int slot, float alpha, out CompanionPose pose)
    {
        pose = default;
        if (!ReferenceEquals(_session!.Setup, CampaignHandoff.Setup)
            || LivingPlayerCommander() is not { InDuel: false } leader) return false;
        var (rear, right) = PresentedGeneralFacing(leader);
        var (person, role) = _battleCompanions[slot];
        // Same named civilian and palette row as FieldView.NamedWalkerArt.
        var sheet = _sprites!.ForDirectionalFolk(person.Culture, role, rear, person.Sex == Sex.Female);
        if (sheet is null) return false;

        int frame = 0;
        float advance = 0f;
        if (!UiFx.Still)
        {
            // Time the two answering blows from the real swing. Short walking-only
            // atlases still keep their own gait, and a paused battle stays still.
            int beat = BattleWorld.SwingCooldownTicks - leader.AttackCooldown - slot * 2;
            bool hasActionFrames = sheet.GetWidth() >= 17 * _sprites.FrameSize;
            if (hasActionFrames && leader.AttackCooldown > 0 && beat is >= 0 and < 9)
            {
                frame = beat < 3 ? 10 + beat : beat < 5 ? 13 : 14 + (beat - 5) / 2;
                advance = beat is 3 or 4 ? 3f : beat is 2 or 5 ? 1.5f : 0f;
            }
            else if (_fx.GeneralIsMoving(leader.Id))
            {
                int step = _fx.GeneralWalkFrame(leader.Id, alpha, directional: true);
                frame = 1 + (step + slot * 3) % 8;
            }
            else if (hasActionFrames && leader.Blocking) frame = 11;
        }

        Vector2 origin = _fx.GeneralAt(leader.Id, alpha);
        Vector2 lunge = Vector2.Right.Rotated((float)leader.Facing.ToDouble()) * advance;
        // Hold a flank in world space even when the camera or the aim turns.
        // Tuck in on a narrow crossing without stepping over a cliff or gate.
        Vector2 offset = new((leader.Side == 0 ? -1 : 1) * (slot == 0 ? 17 : 12), slot == 0 ? 11 : -17);
        Ground footing = World.GroundAt(ToTiles(origin));
        float edge = World.FieldSize * PixelsPerTile - 1f;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Vector2 step = attempt switch
            {
                0 => offset + lunge,
                1 => offset * 0.7f,
                2 => new(0f, slot == 0 ? 18f : -18f),
                3 => new(-offset.X, offset.Y),
                _ => new(slot == 0 ? -18f : 18f, 0f),
            };
            Vector2 feet = (origin + step).Clamp(Vector2.One, Vector2.One * edge);
            if (feet.DistanceSquaredTo(origin) < 12 * 12
                || !Open(origin.Lerp(feet, 0.5f)) || !Open(feet)) continue;
            pose = new CompanionPose(sheet, _sprites.CivilianFrameRect(frame, sheet, person.Culture, person.Id), feet, right);
            return true;
        }
        return false;

        bool Open(Vector2 at)
        {
            Ground ground = World.GroundAt(ToTiles(at));
            return ground is not (Ground.Cliff or Ground.Gate)
                && (ground == Ground.Wall) == (footing == Ground.Wall)
                && (ground != Ground.Water || footing == Ground.Water);
        }
    }

    private void DrawFlatCompanion(CompanionPose pose)
    {
        float size = pose.Source.Size.X * CommanderDisplayScale;
        DrawSetTransform(pose.Feet, _viewYawRadians, Vector2.One);
        DrawTextureRectRegion(pose.Sheet, new Rect2(-size / 2, -size + CommanderDisplayScale,
            pose.Right ? size : -size, size), pose.Source);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
