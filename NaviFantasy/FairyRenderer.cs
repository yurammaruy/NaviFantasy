using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;

namespace NaviFantasy;

/// <summary>
/// Moves the fairy around the player's on-screen position, keeps her on screen, and draws her:
/// glow halo, pixie-dust sparkles, flapping wings, a bright orb, and her speech bubble.
/// </summary>
public sealed class FairyRenderer
{
    private const int Columns = 4;
    private const int Rows = 2;
    private const int FrameCount = 8;
    private const float FlapFps = 60f;       // 8 frames -> ~7.5 flaps per second
    private const float BaseSize = 160f;     // pixels at scale 1
    private const float SparrowSprite = 0.30f; // side of the sprite in the world: the wings span the sparrow's
    private const float ShoulderHeight = 1.45f;    // world units (yalms) above the feet: where her "home" is
    private const float MinionHeight = 0.35f;      // where the speech bubble hangs over the minion
    private const float CompanionHeight = 1.2f;    // world units above the chocobo's feet, when she takes its place
    private const float SideDistanceYalms = 0.9f;  // how far to the side of the character she hovers
    private const float WanderYalms = 0.18f;       // how far she flutters around that spot
    private const float MouseMargin = 44f;         // she keeps at least this many pixels away from the mouse cursor
    private const float OrbOffsetY = 0.109f; // the orb sits a bit below the sprite's center (fraction of sprite size)
    private const int MaxParticles = 160;
    private const float LungeSeconds = 0.55f;       // dash to the enemy and back
    private const float SupportCircleSeconds = 1.2f; // circles after an instant heal or buff

    private struct Particle
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Life;
        public float MaxLife;
        public float Size;     // star radius in pixels
        public float Rot;
        public float RotSpeed;
        public float Twinkle;
        public Vector3 Color;
    }

    private readonly Configuration config;
    private readonly IGameGui gameGui;
    private readonly IObjectTable objectTable;
    private readonly ICondition condition;
    private readonly ISharedImmediateTexture sheet;
    private readonly ISharedImmediateTexture glowTexture;
    private readonly ISharedImmediateTexture sparkleTexture;
    private readonly ISharedImmediateTexture tintSheet; // colourless copies, painted with the chosen colour
    private readonly ISharedImmediateTexture tintGlow;
    private Vector3? tint;                              // null = original art
    private readonly SpeechBubble bubble;
    private readonly List<Particle> particles = new();

    private Vector2? perchPos;       // where on screen she should hover while delivering an alert (HUD readout)
    private float perchUntil;
    private Vector2 perchSize;
    private bool perchBeside;        // hover next to the target (party list names) instead of above it (HP/MP numbers)
    private string? pendingTip;      // message that comes right after the "Hey!"
    private float pendingDelay;
    private float tipDuration;

    private Vector2 position;
    private Vector2 velocity;
    private Vector2 wander;
    private Vector2 relMin = new(-1f);   // her bounding box (and speech bubble) relative to her position
    private Vector2 relMax = new(1f);
    private float side = Random.Shared.Next(2) == 0 ? -1f : 1f; // -1 left shoulder, +1 right shoulder
    private float sideTimer = 8f;
    private Vector2 lastOrb;
    private float lastUnit = 1f;
    private float retargetTimer;
    private float spawnAccumulator;
    private float time;
    private bool initialized;
    private float circleUntil;
    private float lungeStart = -10f;
    private Vector3 lungeTarget;
    private float depth = 1f; // size of another player's fairy: smaller the farther away she is

    public FairyRenderer(
        Configuration config,
        string assetsDir,
        ITextureProvider textureProvider,
        IGameGui gameGui,
        IObjectTable objectTable,
        ICondition condition)
    {
        this.config = config;
        this.gameGui = gameGui;
        this.objectTable = objectTable;
        this.condition = condition;
        sheet = textureProvider.GetFromFile(Path.Combine(assetsDir, "navi_wings_sheet.png"));
        glowTexture = textureProvider.GetFromFile(Path.Combine(assetsDir, "navi_glow.png"));
        sparkleTexture = textureProvider.GetFromFile(Path.Combine(assetsDir, "navi_sparkle.png"));
        tintSheet = textureProvider.GetFromFile(Path.Combine(assetsDir, "navi_wings_sheet_tint.png"));
        tintGlow = textureProvider.GetFromFile(Path.Combine(assetsDir, "navi_glow_tint.png"));
        bubble = new SpeechBubble(textureProvider, Path.Combine(assetsDir, "speech_bubble.png"));
    }

    /// <summary>
    /// World position of the chocobo companion she is replacing (null = normal mode, next to the player).
    /// While set she stays where the chocobo is and does not fly to the HUD.
    /// </summary>
    public Vector3? CompanionAnchor { get; set; }

    /// <summary>Whose fairy this is (null = yours).</summary>
    public Func<IGameObject?>? Owner { get; set; }

    /// <summary>Another player's colour (null = your own setting).</summary>
    public string? ColorOverride { get; set; }

    /// <summary>The replaced chocobo is casting: she flies in circles.</summary>
    public bool CompanionCasting { get; set; }

    /// <summary>The anchor is the minion: unlike at the chocobo, she still flies to the HUD to deliver alerts.</summary>
    public bool AtMinion { get; set; }

    /// <summary>
    /// The 3D model is the fairy (at the minion or the chocobo): only her light, blinking, pixie dust and speech bubble are
    /// drawn, over it.
    /// </summary>
    public bool Model3D { get; set; }

    /// <summary>Where the 3D fairy at the chocobo should be, from the chocobo's feet: hovering, dashing or circling.</summary>
    public Vector3 ModelOffset { get; private set; }

    private const float ModelLift = 1.0f;     // yalms above the ground, as the chocobo
    private const float ModelCentre = 0.078f; // the orb, above the model's feet
    private Vector2 lastModelOrb;

    private Vector3 FlightOffset(Vector3 chocobo)
    {
        var offset = new Vector3(MathF.Sin(time * 1.7f) * 0.08f, ModelLift + MathF.Sin(time * 3.1f) * 0.05f, MathF.Cos(time * 1.3f) * 0.08f);
        var lunge = (time - lungeStart) / LungeSeconds;
        if (lunge >= 0f && lunge < 1f)
        {
            var toEnemy = lungeTarget + new Vector3(0f, ModelLift, 0f) - chocobo - offset;
            return offset + toEnemy * (MathF.Sin(lunge * MathF.PI) * 0.9f); // there and back
        }

        if (CompanionCasting || time < circleUntil)
        {
            var turn = time * 9f; // about 1.4 turns per second
            return new Vector3(MathF.Cos(turn) * 0.6f, ModelLift, MathF.Sin(turn) * 0.6f);
        }

        return offset;
    }

    /// <summary>The 2D fairy's effects over the 3D one: a small pulsing light, a blinking star and the trail of dust.</summary>
    private void DrawEffects(float dt, Vector3 anchor)
    {
        var world = anchor + new Vector3(0f, ModelCentre, 0f);
        if (!AtMinion)
        {
            ModelOffset = FlightOffset(anchor);
            world += ModelOffset;
        }

        if (!gameGui.WorldToScreen(world, out var orb) || !gameGui.WorldToScreen(world + new Vector3(0f, SparrowSprite, 0f), out var top))
        {
            particles.Clear();
            initialized = false;
            return;
        }

        var gs = ImGuiHelpers.GlobalScale;
        var size = Math.Clamp(Vector2.Distance(orb, top), 14f * gs, 360f * gs);
        var unit = size / 48f;
        if (!initialized || Vector2.Distance(orb, lastModelOrb) > 600f)
        {
            particles.Clear();
            lastModelOrb = orb;
            initialized = true;
        }

        velocity = (orb - lastModelOrb) / MathF.Max(dt, 0.001f);
        lastModelOrb = orb;
        lastOrb = orb;
        lastUnit = unit;
        position = orb;
        UpdateParticles(dt, orb, unit);

        var dl = ImGui.GetBackgroundDrawList();
        var pulse = 0.5f + 0.5f * MathF.Sin(time * 5.2f);
        var body = tint ?? Vector3.One;
        var core = Vector3.Lerp(body, Vector3.One, 0.5f);
        if ((tint == null ? glowTexture : tintGlow).TryGetWrap(out var glow, out _) && glow != null)
            DrawSprite(dl, glow.Handle, orb, size * (0.34f + 0.08f * pulse), 0f, new Vector4(body, 0.20f + 0.25f * pulse));

        if (sparkleTexture.TryGetWrap(out var sparkle, out _) && sparkle != null)
        {
            DrawParticles(dl, sparkle.Handle);
            var blink = MathF.Pow(MathF.Max(0f, MathF.Sin(time * 2.6f)), 6f); // now and then a star flashes
            DrawSprite(dl, sparkle.Handle, orb, size * (0.14f + 0.26f * blink), time * 0.6f, new Vector4(core, 0.45f + 0.5f * blink));
        }

        bubble.Draw(orb, size * 0.5f, dt);
    }

    private void DrawParticles(ImDrawListPtr dl, ImTextureID sparkle)
    {
        foreach (var p in particles)
        {
            var t = p.Life / p.MaxLife; // 1 -> 0
            var twinkle = 0.65f + 0.35f * MathF.Sin(time * 14f + p.Twinkle);
            var alpha = Math.Clamp(t * 2.2f, 0f, 1f) * twinkle;
            var radius = p.Size * (0.45f + 0.55f * t);
            DrawSprite(dl, sparkle, p.Pos, radius, p.Rot, new Vector4(p.Color, alpha));
        }
    }

    /// <summary>A short spin, for a spell with no cast time.</summary>
    public void Circle() => circleUntil = time + SupportCircleSeconds;

    /// <summary>Dashes toward an enemy and comes back.</summary>
    public void Lunge(Vector3 worldTarget)
    {
        lungeTarget = worldTarget;
        lungeStart = time;
    }

    /// <summary>Makes the fairy say something in a speech bubble, with a burst of sparkles.</summary>
    public void Say(string text)
    {
        bubble.Show(text);
        Burst();
    }

    /// <summary>"Hey!" immediately, then the actual message. Optionally she flies to the HUD readout (see SetPerch).</summary>
    public void Announce(string tip, float tipSeconds, bool perch, bool urgent = false)
    {
        var heyLead = urgent ? 0.25f : 0.85f; // urgent warnings (danger!) do not wait
        bubble.Show("Hey!", urgent ? 0.5f : 1.0f);
        Burst();
        pendingTip = tip;
        pendingDelay = heyLead;
        tipDuration = tipSeconds;
        perchUntil = perch ? time + heyLead + tipSeconds + 0.6f : 0f;
    }

    /// <summary>A message with no "Hey!" first, for combat.</summary>
    public void Speak(string text, float seconds)
    {
        pendingTip = null;
        perchUntil = 0f;
        bubble.Show(text, seconds);
        Burst();
    }

    /// <summary>True while she is supposed to be hovering over the HUD.</summary>
    public bool IsPerchActive => time < perchUntil;

    /// <summary>Not drawn for now: next time she starts again from where she belongs.</summary>
    public void Rest()
    {
        initialized = false;
        particles.Clear();
    }

    /// <summary>Screen position of the HUD readout to hover over (null = none).</summary>
    public void SetPerch(Vector2? center, Vector2 size = default, bool beside = false)
    {
        perchPos = center;
        perchSize = size;
        perchBeside = beside;
    }

    /// <summary>Hides everything (used in PvP).</summary>
    public void Suspend()
    {
        initialized = false;
        particles.Clear();
        bubble.Dismiss();
        pendingTip = null;
        perchPos = null;
        perchUntil = 0f;
    }

    public void Draw(float dt)
    {
        var player = Owner != null ? Owner() : objectTable.LocalPlayer;
        if (player == null || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
        {
            initialized = false;
            particles.Clear();
            bubble.Dismiss();
            pendingTip = null;
            return;
        }

        tint = FairyColor.TryParse(ColorOverride ?? config.ColorHex, out var chosen) ? chosen : null;
        if (!(tint == null ? sheet : tintSheet).TryGetWrap(out var texture, out _) || texture == null)
            return;

        var anchored = CompanionAnchor.HasValue;
        if (Model3D && anchored)
        {
            time += dt;
            TickTip(dt);
            DrawEffects(dt, CompanionAnchor!.Value);
            return;
        }

        var basePos = CompanionAnchor ?? player.Position;
        var height = !anchored ? ShoulderHeight : AtMinion ? MinionHeight : CompanionHeight;

        if (!gameGui.WorldToScreen(basePos + new Vector3(0f, height, 0f), out var shoulder))
            return; // behind the camera / off screen
        if (!gameGui.WorldToScreen(basePos, out var feet))
            feet = shoulder + new Vector2(0f, 120f);

        // Another player's fairy shrinks with distance, in the same proportion as her owner compared with your character.
        var remote = Owner != null;
        var rawPxPerYalm = MathF.Abs(feet.Y - shoulder.Y) / height;
        if (remote && objectTable.LocalPlayer is { } me
            && gameGui.WorldToScreen(me.Position + new Vector3(0f, ShoulderHeight, 0f), out var myShoulder)
            && gameGui.WorldToScreen(me.Position, out var myFeet))
        {
            var mine = MathF.Abs(myFeet.Y - myShoulder.Y) / ShoulderHeight;
            if (mine > 8f) // looking straight down tells nothing: keep the last value
                depth = Math.Clamp(rawPxPerYalm / mine, 0.08f, 1.15f);
        }

        // She is as big as the Road Sparrow would be where she is (within what can still be seen and fits the screen).
        var spriteSize = Math.Clamp(SparrowSprite * rawPxPerYalm, (remote ? 8f : 56f) * ImGuiHelpers.GlobalScale, 360f * ImGuiHelpers.GlobalScale);
        var scale = spriteSize / BaseSize;
        var half = BaseSize * scale * 0.5f;
        var unit = BaseSize * scale / 48f;   // 1.0 at the default size (0.30x)
        var gs = ImGuiHelpers.GlobalScale;
        var pxPerYalm = MathF.Max(remote ? 2f : 24f, rawPxPerYalm); // how big the character looks on screen
        var vp = ImGui.GetMainViewport();
        time += dt;

        TickTip(dt);

        // While she is saying something she moves much less, so the message is easy to read.
        var calm = (!anchored || AtMinion) && (bubble.IsShowing || pendingTip != null);

        // Pick a new spot to flutter to every second or two, and swap shoulders every now and then.
        retargetTimer -= dt;
        if (retargetTimer <= 0f)
        {
            retargetTimer = 1.2f + Random.Shared.NextSingle() * 1.6f;
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var radius = 0.7f + Random.Shared.NextSingle() * 0.9f;
            wander = new Vector2(MathF.Cos(angle) * 1.3f, MathF.Sin(angle) * 0.8f) * radius;
        }

        if (!calm)
        {
            sideTimer -= dt;
            if (sideTimer <= 0f)
            {
                sideTimer = 8f + Random.Shared.NextSingle() * 6f;
                side = -side;
            }
        }

        // Small constant hovering wobble.
        var bob = new Vector2(MathF.Sin(time * 3.1f) * 8f, MathF.Sin(time * 4.3f) * 10f) * (remote ? unit : MathF.Max(unit, 0.6f));

        // Where she wants to be: next to the character's shoulder, or over the HUD number she is talking about.
        Vector2 home;
        if ((!anchored || AtMinion) && perchPos.HasValue && time < perchUntil)
        {
            if (perchBeside)
                home = perchPos.Value + new Vector2(perchSize.X * 0.5f + half + 10f * unit, 0f) + bob * 0.2f;
            else
                home = perchPos.Value + new Vector2(0f, -(half + 14f * unit)) + bob * 0.35f;
        }
        else if (anchored)
        {
            // She is the chocobo now: she flutters where it is.
            home = shoulder + wander * (WanderYalms * pxPerYalm * (calm ? 0.12f : 1f)) + bob * (calm ? 0.3f : 1f);
        }
        else
        {
            var sideDistance = MathF.Max(SideDistanceYalms * pxPerYalm, half * 1.8f + 16f * gs * depth);
            var x = shoulder.X + side * sideDistance;
            if (x < vp.Pos.X + half || x > vp.Pos.X + vp.Size.X - half)
            {
                side = -side; // that side is off screen: use the other shoulder
                x = shoulder.X + side * sideDistance;
            }

            home = new Vector2(x, shoulder.Y - 0.15f * pxPerYalm) + wander * (WanderYalms * pxPerYalm * (calm ? 0.12f : 1f)) + bob * (calm ? 0.3f : 1f);
        }

        // The speech bubble is rigidly attached to her (it never moves on its own), so while it is showing she stays far
        // enough from the side edges of the screen for the whole bubble to fit.
        var marginX = MathF.Max(half, MathF.Max(MathF.Abs(relMin.X), MathF.Abs(relMax.X)) + 4f * gs);
        var margins = new Vector2(marginX, half);

        // Combat animations (only as the chocobo; the speech bubble simply travels with her).
        var animating = false;
        if (anchored)
        {
            var lunge = (time - lungeStart) / LungeSeconds;
            if (lunge >= 0f && lunge < 1f && gameGui.WorldToScreen(lungeTarget + new Vector3(0f, CompanionHeight, 0f), out var enemy))
            {
                home = Vector2.Lerp(shoulder, enemy, MathF.Sin(lunge * MathF.PI) * 0.9f); // there and back
                animating = true;
            }
            else if (CompanionCasting || time < circleUntil)
            {
                var radius = MathF.Max(36f * gs * depth, 0.6f * pxPerYalm);
                var turn = time * 9f; // about 1.4 turns per second
                home = shoulder + new Vector2(MathF.Cos(turn) * radius, MathF.Sin(turn) * radius * 0.5f);
                animating = true;
            }
        }

        var target = ClampToScreen(home, margins);

        // The mouse cursor: she AND her bubble move away together, by the shortest way out, in any direction,
        // without leaving the screen.
        var sprint = false;
        var mouse = ImGui.GetMousePos();
        if (!remote && !animating && mouse.X > -5000f && mouse.Y > -5000f)
        {
            var margin = MouseMargin * gs;
            var boxMin = relMin;
            var boxMax = relMax;

            float DistanceToMouse(Vector2 p)
            {
                var dx = MathF.Max(MathF.Max(p.X + boxMin.X - mouse.X, mouse.X - (p.X + boxMax.X)), 0f);
                var dy = MathF.Max(MathF.Max(p.Y + boxMin.Y - mouse.Y, mouse.Y - (p.Y + boxMax.Y)), 0f);
                return MathF.Sqrt(dx * dx + dy * dy);
            }

            // Threatened: she is too close right now. Otherwise only her usual spot is too close to the mouse.
            var threatened = DistanceToMouse(position) < margin;
            if (threatened || DistanceToMouse(target) < margin)
            {
                var origin = threatened ? position : target;
                var maxStep = MathF.Max(vp.Size.X, vp.Size.Y);
                var found = false;
                for (var step = 12f * gs; step <= maxStep && !found; step += 12f * gs)
                {
                    var best = target;
                    var bestScore = float.MaxValue;
                    for (var i = 0; i < 32; i++)
                    {
                        var angle = i * MathF.Tau / 32f;
                        var cand = ClampToScreen(origin + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * step, margins);
                        if (DistanceToMouse(cand) < margin)
                            continue;

                        var score = Vector2.Distance(cand, target); // among the shortest escapes, stay close to her usual spot
                        if (score < bestScore)
                        {
                            bestScore = score;
                            best = cand;
                            found = true;
                        }
                    }

                    if (found)
                        target = best;
                }
            }

            sprint = DistanceToMouse(position) < margin * 1.8f;
        }

        if (!initialized || Vector2.Distance(position, target) > 2500f)
        {
            position = target;
            velocity = Vector2.Zero;
            initialized = true;
            particles.Clear();
        }

        // Underdamped spring: she overshoots a little, which reads as flying. Much snappier when dodging the mouse.
        var stiffness = sprint ? 75f : (calm ? 12f : 18f);
        var damping = 2f * MathF.Sqrt(stiffness) * (sprint ? 0.85f : (calm ? 1.0f : 0.55f)); // calm: no overshoot
        if (animating)
        {
            // Follow the path closely: the spring would flatten it.
            var next = Vector2.Lerp(position, target, MathF.Min(1f, dt * 25f));
            velocity = (next - position) / MathF.Max(dt, 0.001f);
            position = next;
        }
        else
        {
            var accel = (target - position) * stiffness - velocity * damping;
            velocity += accel * dt;
            position += velocity * dt;
        }

        // She can never leave the screen: that guarantees her speech bubble always has room
        // (above her, or below her when she is hugging the top edge).
        var minP = vp.Pos + margins;
        var maxP = vp.Pos + vp.Size - margins;
        if (position.X < minP.X) { position.X = minP.X; velocity.X = MathF.Max(0f, velocity.X); }
        else if (position.X > maxP.X) { position.X = maxP.X; velocity.X = MathF.Min(0f, velocity.X); }
        if (position.Y < minP.Y) { position.Y = minP.Y; velocity.Y = MathF.Max(0f, velocity.Y); }
        else if (position.Y > maxP.Y) { position.Y = maxP.Y; velocity.Y = MathF.Min(0f, velocity.Y); }

        // Lean into the direction of travel.
        var tilt = Math.Clamp(velocity.X * 0.0012f / MathF.Max(scale, 0.3f), -0.45f, 0.45f);

        // Current flipbook frame.
        var frame = (int)(time * FlapFps) % FrameCount;
        var col = frame % Columns;
        var row = frame / Columns;
        var uv0 = new Vector2(col / (float)Columns, row / (float)Rows);
        var uv1 = new Vector2((col + 1) / (float)Columns, (row + 1) / (float)Rows);

        var cos = MathF.Cos(tilt);
        var sin = MathF.Sin(tilt);
        Vector2 Corner(float x, float y) => position + new Vector2(x * cos - y * sin, x * sin + y * cos);

        var size = half * 2f;
        var orb = Corner(0f, size * OrbOffsetY);
        lastOrb = orb;
        lastUnit = unit;

        UpdateParticles(dt, orb, unit);

        var dl = ImGui.GetBackgroundDrawList();
        var pulse = 0.5f + 0.5f * MathF.Sin(time * 5.2f);
        var hasGlow = (tint == null ? glowTexture : tintGlow).TryGetWrap(out var glow, out _) && glow != null;
        var hasSparkle = sparkleTexture.TryGetWrap(out var sparkle, out _) && sparkle != null;

        var body = tint ?? Vector3.One;
        var core = Vector3.Lerp(body, Vector3.One, 0.5f); // the heart of the orb stays brighter

        // 1) soft halo behind everything
        if (hasGlow)
            DrawSprite(dl, glow!.Handle, orb, size * (1.12f + 0.08f * pulse), 0f, new Vector4(body, 0.50f + 0.18f * pulse));

        // 2) pixie dust
        if (hasSparkle)
            DrawParticles(dl, sparkle!.Handle);

        // 3) wings
        dl.AddImageQuad(
            texture.Handle,
            Corner(-half, -half), Corner(half, -half), Corner(half, half), Corner(-half, half),
            uv0, new Vector2(uv1.X, uv0.Y), uv1, new Vector2(uv0.X, uv1.Y),
            ImGui.ColorConvertFloat4ToU32(new Vector4(body, 1f)));

        // 4) bright orb body on top
        if (hasGlow)
            DrawSprite(dl, glow!.Handle, orb, size * (0.17f + 0.02f * pulse), 0f, new Vector4(core, 1f));
        if (hasSparkle)
            DrawSprite(dl, sparkle!.Handle, orb, size * (0.22f + 0.05f * pulse), time * 0.6f, new Vector4(core, 0.85f));

        bubble.Draw(position, half, dt);

        // Remember her bounding box together with her speech bubble: they are one thing as far as the mouse is concerned.
        relMin = new Vector2(-half);
        relMax = new Vector2(half);
        if (bubble.TryGetRect(out var bubbleMin, out var bubbleMax))
        {
            relMin = Vector2.Min(relMin, bubbleMin - position);
            relMax = Vector2.Max(relMax, bubbleMax - position);
        }
    }

    private void TickTip(float dt)
    {
        if (pendingTip == null)
            return;

        pendingDelay -= dt;
        if (pendingDelay <= 0f)
        {
            bubble.Show(pendingTip, tipDuration);
            pendingTip = null;
        }
    }

    private static Vector2 ClampToScreen(Vector2 p, Vector2 margins)
    {
        var vp = ImGui.GetMainViewport();
        var minX = vp.Pos.X + margins.X;
        var minY = vp.Pos.Y + margins.Y;
        var maxX = MathF.Max(minX, vp.Pos.X + vp.Size.X - margins.X);
        var maxY = MathF.Max(minY, vp.Pos.Y + vp.Size.Y - margins.Y);
        return new Vector2(Math.Clamp(p.X, minX, maxX), Math.Clamp(p.Y, minY, maxY));
    }

    private static void DrawSprite(ImDrawListPtr dl, ImTextureID tex, Vector2 center, float radius, float rotation, Vector4 tint)
    {
        var color = ImGui.ColorConvertFloat4ToU32(tint);
        if (MathF.Abs(rotation) < 0.001f)
        {
            dl.AddImage(tex, center - new Vector2(radius), center + new Vector2(radius), Vector2.Zero, Vector2.One, color);
            return;
        }

        var c = MathF.Cos(rotation);
        var s = MathF.Sin(rotation);
        Vector2 P(float x, float y) => center + new Vector2(x * c - y * s, x * s + y * c);
        dl.AddImageQuad(
            tex,
            P(-radius, -radius), P(radius, -radius), P(radius, radius), P(-radius, radius),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            color);
    }

    private void SpawnParticle(Vector2 pos, Vector2 vel, float unit, float lifeMin, float lifeMax)
    {
        if (particles.Count >= MaxParticles)
            return;

        var rnd = Random.Shared;
        var roll = rnd.NextSingle();
        var color = roll < 0.6f ? new Vector3(1f, 1f, 1f)
                  : roll < 0.9f ? new Vector3(0.6f, 0.95f, 1f)
                  : new Vector3(1f, 0.92f, 0.65f);
        if (tint is { } chosen) // dust of her colour, some of it paler
            color = Vector3.Lerp(chosen, Vector3.One, roll < 0.6f ? 0.55f : 0f);
        var life = lifeMin + rnd.NextSingle() * (lifeMax - lifeMin);

        particles.Add(new Particle
        {
            Pos = pos,
            Vel = vel,
            Life = life,
            MaxLife = life,
            Size = (3f + rnd.NextSingle() * 3.5f) * unit,
            Rot = rnd.NextSingle() * MathF.Tau,
            RotSpeed = (rnd.NextSingle() - 0.5f) * 2f,
            Twinkle = rnd.NextSingle() * MathF.Tau,
            Color = color,
        });
    }

    private void UpdateParticles(float dt, Vector2 orb, float unit)
    {
        var rnd = Random.Shared;

        // A steady trickle of dust, and more of it while she is darting around.
        spawnAccumulator += dt * (14f + MathF.Min(velocity.Length() / 12f, 40f));
        while (spawnAccumulator >= 1f)
        {
            spawnAccumulator -= 1f;
            var angle = rnd.NextSingle() * MathF.Tau;
            var dist = rnd.NextSingle() * 6f * unit;
            var pos = orb + new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist);
            var vel = new Vector2((rnd.NextSingle() - 0.5f) * 28f * unit, (rnd.NextSingle() - 0.2f) * 22f * unit) - velocity * 0.05f;
            SpawnParticle(pos, vel, unit, 0.7f, 1.4f);
        }

        for (var i = particles.Count - 1; i >= 0; i--)
        {
            var p = particles[i];
            p.Life -= dt;
            if (p.Life <= 0f)
            {
                particles.RemoveAt(i);
                continue;
            }

            p.Vel.Y += 38f * unit * dt;             // dust slowly falls
            p.Vel *= MathF.Max(0f, 1f - 0.9f * dt); // and loses speed
            p.Pos += p.Vel * dt;
            p.Rot += p.RotSpeed * dt;
            particles[i] = p;
        }
    }

    private void Burst()
    {
        if (!initialized)
            return;

        const int count = 26;
        var rnd = Random.Shared;
        for (var i = 0; i < count; i++)
        {
            var angle = MathF.Tau * i / count + rnd.NextSingle() * 0.2f;
            var speed = (50f + rnd.NextSingle() * 90f) * lastUnit;
            SpawnParticle(lastOrb, new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed, lastUnit, 0.7f, 1.5f);
        }
    }
}
