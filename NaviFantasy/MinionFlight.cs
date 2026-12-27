using System;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// How the fairy flies when she is the minion. The game walks the sparrow slowly behind you; only where she is drawn
/// changes: quick darts beside your shoulder, keeping up with you.
/// </summary>
public sealed class MinionFlight
{
    private const float Height = 1.35f;     // above your feet
    private const float Beside = 0.55f;     // to your side
    private const float Follow = 10f;       // how fast she catches up (higher = snappier)
    private const float DartSpeed = 14f;
    private const float DartReach = 0.45f;  // how far each dart goes

    private Vector3 position, dart, target;
    private float time, nextDart;
    private bool started;

    /// <summary>Where to draw her, measured from where the game has the minion. Call once every frame.</summary>
    public Vector3 Offset(Vector3 owner, float ownerRotation, Vector3 minion, bool perched, float dt)
    {
        time += dt;
        if (time >= nextDart)
        {
            var rnd = Random.Shared;
            nextDart = time + 0.3f + rnd.NextSingle() * 0.6f;
            target = new Vector3(rnd.NextSingle() - 0.5f, (rnd.NextSingle() - 0.5f) * 0.6f, rnd.NextSingle() - 0.5f) * DartReach;
        }

        dart = Vector3.Lerp(dart, target, MathF.Min(1f, dt * DartSpeed));

        // Perched: the game puts her on your shoulder, so she goes exactly there.
        var side = new Vector3(MathF.Cos(ownerRotation), 0f, -MathF.Sin(ownerRotation));
        var wanted = perched ? minion : owner + side * Beside + new Vector3(0f, Height, 0f) + dart;
        if (!started || Vector3.Distance(wanted, position) > 15f)
            position = wanted;
        started = true;
        position = Vector3.Lerp(position, wanted, MathF.Min(1f, dt * Follow));
        return position - minion;
    }
}
