using Godot;

namespace Hanul.Client.Campaign;

internal static class CampaignMovementInput
{
    internal static Vector2 ReadDirection(bool arrows = true)
    {
        Vector2 move = Vector2.Zero;
        if (Input.IsPhysicalKeyPressed(Key.A) || (arrows && Input.IsPhysicalKeyPressed(Key.Left)))
        {
            move.X -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.D) || (arrows && Input.IsPhysicalKeyPressed(Key.Right)))
        {
            move.X += 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.W) || (arrows && Input.IsPhysicalKeyPressed(Key.Up)))
        {
            move.Y -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.S) || (arrows && Input.IsPhysicalKeyPressed(Key.Down)))
        {
            move.Y += 1;
        }

        return move;
    }
}
