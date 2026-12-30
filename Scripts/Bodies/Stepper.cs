using Godot;

namespace Unblessed;

/// Moves a body along the ground, through shallow water and up small steps, which the engine by itself takes for walls.
public static class Stepper
{
    /// step: metres it gets up without a jump.
    public static void Go(CharacterBody3D body, float step, float dt)
    {
        body.Velocity = Sea.Wade(body.Velocity, body.GlobalPosition);
        Vector3 flat = body.Velocity.Flat();
        if (step > 0f && body.IsOnFloor() && body.Velocity.Y <= 0f && flat.LengthSquared() > 0.04f)
        {
            // At least a hand's width ahead: slower than that nobody would ever get his foot over the edge.
            Vector3 way = flat * dt, ahead = flat.Normalized() * Mathf.Max(way.Length(), 0.12f);
            Transform3D here = body.GlobalTransform, raised = here.Translated(Vector3.Up * step);
            var hit = new KinematicCollision3D();
            if (body.TestMove(here, ahead, hit) && hit.GetNormal().Y < 0.7f && !body.TestMove(here, Vector3.Up * step) && !body.TestMove(raised, ahead)
                && body.TestMove(raised.Translated(ahead), Vector3.Down * step, hit) && hit.GetNormal().Y > 0.7f)
            {
                float up = step + hit.GetTravel().Y;
                if (up > 0.01f) body.GlobalPosition += Vector3.Up * (up + 0.005f);
            }
        }
        body.MoveAndSlide();
    }
}
