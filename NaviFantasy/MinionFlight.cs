using System;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// How the fairy flies when she is the minion: a quick dash to a random spot around someone, a short pause there, then
/// another, never through their body. The game walks the sparrow slowly behind you; this decides where she is drawn
/// instead.
/// </summary>
public sealed class MinionFlight
{
    private const float Nearest = 0.70f;     // closest and farthest spots, from the middle of the body
    private const float Farthest = 1.20f;
    private const float Lowest = 0.85f;      // lowest and highest spots, above the feet
    private const float Highest = 1.95f;
    private const float Clearance = 0.65f;   // never closer than this, so she does not go through anyone
    private const float Impulse = 11f;       // how hard each dash starts
    private const float LongestPause = 0.9f; // seconds hovering between dashes
    private const float Follow = 12f;        // how fast she keeps up when you move (higher = snappier)
    private const float TravelSpeed = 12f;   // yalms a second at most, going to someone else and back

    private Vector3 centre;
    private float angle, radius = 0.9f, height = 1.4f;
    private float nextAngle, nextRadius = 0.9f, nextHeight = 1.4f;
    private float time, nextDash;
    private bool started;

    /// <summary>
    /// Where to draw her, around <paramref name="around"/> and keeping clear of <paramref name="alsoAvoid"/> too.
    /// Call once every frame.
    /// </summary>
    public Vector3 Position(Vector3 around, Vector3 alsoAvoid, float dt)
    {
        var rnd = Random.Shared;
        time += dt;
        if (time >= nextDash)
        {
            nextDash = time + 0.35f + rnd.NextSingle() * LongestPause;
            var turn = 0.6f + rnd.NextSingle() * 1.7f; // to either side, not always the same way round
            nextAngle = angle + (rnd.Next(2) == 0 ? -turn : turn);
            nextRadius = Nearest + rnd.NextSingle() * (Farthest - Nearest);
            nextHeight = Lowest + rnd.NextSingle() * (Highest - Lowest);
        }

        // Fast at first, then settling: the dash and the pause.
        var step = MathF.Min(1f, dt * Impulse);
        angle += (nextAngle - angle) * step;
        radius += (nextRadius - radius) * step;
        height += (nextHeight - height) * step;

        if (!started || Vector3.Distance(around, centre) > 40f)
            centre = around;
        started = true;
        var move = (around - centre) * MathF.Min(1f, dt * Follow);
        if (move.Length() > TravelSpeed * dt)
            move = Vector3.Normalize(move) * TravelSpeed * dt;
        centre += move;

        var position = centre + new Vector3(MathF.Sin(angle) * radius, height + MathF.Sin(time * 6f) * 0.03f,
            MathF.Cos(angle) * radius);

        // While someone runs, or on her way elsewhere, she could cross a body: push her back out.
        position = KeepClear(position, around);
        return KeepClear(position, alsoAvoid);
    }

    private Vector3 KeepClear(Vector3 position, Vector3 body)
    {
        var away = new Vector2(position.X - body.X, position.Z - body.Z);
        var distance = away.Length();
        if (distance >= Clearance)
            return position;

        away = distance > 0.01f ? away / distance : new Vector2(MathF.Sin(angle), MathF.Cos(angle));
        return new Vector3(body.X + away.X * Clearance, position.Y, body.Z + away.Y * Clearance);
    }
}
