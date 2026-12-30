using Godot;

namespace Unblessed;

/// What those have in common that come in numbers and are no larger than a man.
public abstract partial class Foe
{
    const float Watched = 30f, Beat = 1f / 20f; // metres from the camera, seconds

    float owed = Chance.Range(0f, Beat); // not all of them in the same picture

    /// Far off, and with nothing to do but breathe, it moves only so often, and then for all the time since. False: not in this picture.
    protected bool Stirs(bool rests, ref float dt)
    {
        owed += dt;
        if (rests && owed < Beat && GetViewport().GetCamera3D() is Camera3D eye && eye.GlobalPosition.DistanceSquaredTo(GlobalPosition) > Watched * Watched) return false;
        dt = owed;
        owed = 0f;
        return true;
    }

    static readonly PhysicsShapeQueryParameters3D ball = new() { CollisionMask = Floor.Layer };

    /// Metres a ball can fly that way before it meets a wall.
    protected float Free(Vector3 from, Vector3 way, float radius)
    {
        ball.Shape = new SphereShape3D { Radius = radius };
        ball.Transform = new Transform3D(Basis.Identity, from);
        ball.Motion = way;
        return GetWorld3D().DirectSpaceState.CastMotion(ball)[0] * way.Length();
    }

    /// Host. They have no bodies for each other or for the players, so whoever would stand inside another goes out of his way.
    protected void MakeRoom()
    {
        Vector3 off = Vector3.Zero;
        foreach (Player p in Player.All) if (!p.IsDown) off += Out(p.GlobalPosition, Player.Wide, 1f);
        foreach (Foe foe in All) if (foe != this && foe.IsAlive && foe is not Warlord) off += Out(foe.GlobalPosition, foe.Radius, 0.5f);
        if (off != Vector3.Zero) MoveAndCollide(Mathx.Clamp(off, 0.12f));

        Vector3 Out(Vector3 at, float wide, float share)
        {
            Vector3 away = GlobalPosition - at;
            if (Mathf.Abs(away.Y) > 1.5f) return Vector3.Zero;
            away.Y = 0f;
            float far = away.Length(), least = Radius + wide;
            return far < least ? (far > 0.01f ? away / far : -Ahead) * ((least - far) * share) : Vector3.Zero;
        }
    }
}
