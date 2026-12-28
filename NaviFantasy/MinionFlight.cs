using System;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// How the fairy flies when she is the minion: she circles you, keeping clear of your body. The game walks the sparrow
/// slowly behind you; this decides where she is drawn instead.
/// </summary>
public sealed class MinionFlight
{
    private const float Height = 1.35f;      // above your feet
    private const float Radius = 0.80f;      // usual distance from the middle of your body
    private const float Clearance = 0.65f;   // never closer than this, so she does not go through you
    private const float Sway = 0.12f;        // how much that distance varies
    private const float TurnSpeed = 1.9f;    // radians per second: about one turn every 3 seconds
    private const float Follow = 12f;        // how fast she keeps up when you move (higher = snappier)

    private Vector3 centre;
    private float angle, speed = TurnSpeed, wanted = TurnSpeed, time, nextChange;
    private bool started;

    /// <summary>Where to draw her. Call once every frame.</summary>
    public Vector3 Position(Vector3 owner, float dt)
    {
        time += dt;
        if (time >= nextChange) // now quicker, now slower, so it does not look like a clock
        {
            nextChange = time + 0.6f + Random.Shared.NextSingle() * 1.2f;
            wanted = TurnSpeed * (0.6f + Random.Shared.NextSingle() * 0.9f);
        }

        speed += (wanted - speed) * MathF.Min(1f, dt * 4f);
        angle = (angle + speed * dt) % MathF.Tau;

        if (!started || Vector3.Distance(owner, centre) > 15f)
            centre = owner;
        started = true;
        centre = Vector3.Lerp(centre, owner, MathF.Min(1f, dt * Follow));

        var radius = Radius + MathF.Sin(time * 2.3f) * Sway;
        var position = centre + new Vector3(MathF.Sin(angle) * radius,
            Height + MathF.Sin(time * 3.7f) * 0.14f + MathF.Sin(time * 1.3f) * 0.08f, MathF.Cos(angle) * radius);

        // While you run she trails a little: push her back out if that would put her inside you.
        var away = new Vector2(position.X - owner.X, position.Z - owner.Z);
        var distance = away.Length();
        if (distance < Clearance)
        {
            away = distance > 0.01f ? away / distance : new Vector2(MathF.Sin(angle), MathF.Cos(angle));
            position.X = owner.X + away.X * Clearance;
            position.Z = owner.Z + away.Y * Clearance;
        }

        return position;
    }
}
