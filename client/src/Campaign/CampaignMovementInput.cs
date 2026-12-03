using Godot;

namespace Hanul.Client.Campaign;

internal static class CampaignMovementInput
{
    internal static Vector2 ReadDirection()
    {
        Vector2 move = Vector2.Zero;
        if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left))
        {
            move.X -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right))
        {
            move.X += 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up))
        {
            move.Y -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down))
        {
            move.Y += 1;
        }

        return move;
    }
}
