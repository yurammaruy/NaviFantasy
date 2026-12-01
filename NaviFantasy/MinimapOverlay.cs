using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;

namespace NaviFantasy;

/// <summary>
/// Draws the radar directly on the game's own minimap (only during boss fights): the attack areas, the enemies and the
/// green "where you were safe" marks. The minimap itself is not touched; this is drawn on top of it.
/// </summary>
public sealed class MinimapOverlay
{
    private readonly Configuration config;
    private readonly BossRadar radar;
    private readonly BossMemory memory;
    private readonly HudLocator hud;
    private readonly IGameGui gameGui;
    private float lastYaw;

    public MinimapOverlay(Configuration config, BossRadar radar, BossMemory memory, HudLocator hud, IGameGui gameGui)
    {
        this.config = config;
        this.radar = radar;
        this.memory = memory;
        this.hud = hud;
        this.gameGui = gameGui;
    }

    private static uint Col(float r, float g, float b, float a) => ImGui.ColorConvertFloat4ToU32(new Vector4(r, g, b, a));

    /// <summary>Where the camera looks, worked out from how the ground directions appear on screen.</summary>
    private float CameraYaw()
    {
        var p = new Vector3(radar.PlayerPos.X, radar.PlayerY, radar.PlayerPos.Y);
        const float step = 2f;
        if (gameGui.WorldToScreen(p, out var origin) &&
            gameGui.WorldToScreen(p + new Vector3(step, 0f, 0f), out var east) &&      // +X is east
            gameGui.WorldToScreen(p + new Vector3(0f, 0f, -step), out var north))      // -Z is north
        {
            lastYaw = MathF.Atan2(-(north.X - origin.X), east.X - origin.X);
        }

        return lastYaw;
    }

    public void Draw(bool showAreas, bool showGuide)
    {
        if (!radar.HasPlayer || (!showAreas && !showGuide))
            return;
        if (!hud.TryFindMinimap(out var center, out var radius))
            return;

        center += new Vector2(config.MinimapOffsetX, config.MinimapOffsetY);
        radius *= Math.Clamp(config.MinimapRadiusPercent, 30, 200) / 100f;
        if (radius < 20f)
            return;

        var dl = ImGui.GetBackgroundDrawList();
        var yaw = config.MinimapRotates ? CameraYaw() : 0f;
        var cos = MathF.Cos(yaw);
        var sin = MathF.Sin(yaw);

        if (showGuide)
        {
            // The ring shows where the radar sits. The "N" shows where the radar thinks north is: it must be on top of the
            // game's own compass "N". If it is not, switch "the minimap rotates with the camera" the other way.
            dl.AddCircle(center, radius, Col(0.3f, 1f, 0.5f, 0.9f), 64, 2f);
            var north = center + new Vector2(-sin, -cos) * radius;
            dl.AddCircleFilled(north, 5f, Col(0.3f, 1f, 0.5f, 0.9f), 16);
            dl.AddText(north + new Vector2(-4f, -22f), Col(0.3f, 1f, 0.5f, 1f), "N");
        }

        if (!showAreas)
            return;

        var range = Math.Max(10, config.RadarRangeMeters);
        var scale = radius / range;
        var centerPoint = center;
        var radiusPixels = radius;

        Vector2 Map(Vector2 world)
        {
            var east = world.X - radar.PlayerPos.X;
            var north = -(world.Y - radar.PlayerPos.Y);
            var right = east * cos - north * sin;
            var ahead = east * sin + north * cos;
            return centerPoint + new Vector2(right * scale, -ahead * scale);
        }

        // Shapes that run off the minimap are pulled back to its edge, so nothing is drawn outside the circle.
        Vector2 Clamp(Vector2 p)
        {
            var d = p - centerPoint;
            var length = d.Length();
            return length > radiusPixels ? centerPoint + d / length * radiusPixels : p;
        }

        void Fan(Vector2 hub, Vector2[] rim, bool closed, uint fill, uint edge)
        {
            var h = Clamp(Map(hub));
            var previous = Clamp(Map(rim[closed ? rim.Length - 1 : 0]));
            for (var i = closed ? 0 : 1; i < rim.Length; i++)
            {
                var next = Clamp(Map(rim[i]));
                dl.AddTriangleFilled(h, previous, next, fill);
                dl.AddLine(previous, next, edge, 1.5f);
                previous = next;
            }
        }

        // ---- attack areas
        foreach (var c in radar.Casts)
        {
            if (c.Total < 1f)
                continue;

            var danger = c.PlayerInside;
            var fill = danger ? Col(1f, 0.15f, 0.15f, 0.26f) : Col(1f, 0.6f, 0.1f, 0.14f);
            var edge = danger ? Col(1f, 0.3f, 0.3f, 1f) : Col(1f, 0.7f, 0.2f, 0.95f);

            if (c.IsCircle)
            {
                const int points = 32;
                var rim = new Vector2[points];
                for (var i = 0; i < points; i++)
                {
                    var a = i * MathF.Tau / points;
                    rim[i] = c.Center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * c.Radius;
                }

                Fan(c.Center, rim, true, fill, edge);
            }
            else if (c.IsRect)
            {
                var side = new Vector2(-c.RectForward.Y, c.RectForward.X) * c.RectHalfWidth;
                var fwd = c.RectForward * c.RectLength;
                var rim = new[] { c.RectOrigin + side, c.RectOrigin + side + fwd, c.RectOrigin - side + fwd, c.RectOrigin - side };
                Fan(c.RectOrigin + c.RectForward * (c.RectLength * 0.5f), rim, true, fill, edge);
            }
            else if (c.IsCone)
            {
                // The cone's angle is not known: a rough wedge, in yellow so it is not mistaken for a sure area.
                const int steps = 8;
                const float half = MathF.PI / 3f;
                var rim = new Vector2[steps + 1];
                for (var i = 0; i <= steps; i++)
                {
                    var yawOfEdge = c.CasterYaw - half + 2f * half * i / steps;
                    rim[i] = c.CasterPos + new Vector2(MathF.Sin(yawOfEdge), MathF.Cos(yawOfEdge)) * c.Range;
                }

                Fan(c.CasterPos, rim, false, Col(1f, 0.9f, 0.2f, 0.12f), Col(1f, 0.9f, 0.2f, 0.7f));
            }
        }

        // ---- where you were safe last time
        if (config.RadarShowSafeSpots)
        {
            foreach (var spot in memory.SafeSpots)
            {
                var p = Clamp(Map(spot));
                dl.AddCircleFilled(p, 4f, Col(0.2f, 1f, 0.4f, 0.4f), 12);
                dl.AddCircle(p, 7f, Col(0.3f, 1f, 0.5f, 1f), 20, 2f);
            }
        }

        // ---- enemies
        foreach (var h in radar.Hostiles)
        {
            var p = Map(h.Pos);
            if (Vector2.Distance(p, centerPoint) > radiusPixels)
                continue;

            dl.AddCircleFilled(p, h.Casting ? 3.5f : 2f, h.Casting ? Col(1f, 0.25f, 0.25f, 1f) : Col(0.75f, 0.75f, 0.75f, 0.8f), 12);
        }
    }
}
