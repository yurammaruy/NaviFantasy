using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace NaviFantasy;

/// <summary>What kind of attack an enemy is casting (decides which tip she gives).</summary>
public enum Archetype
{
    Unknown,
    Raidwide,
    CircleOnCaster,
    CircleOnTargetMe,
    CircleOnTargetOther,
    CircleOnGround,
    Spread,
    Line,
    Cone,
    SingleTargetMe,
    SingleTargetOther,
}

/// <summary>One enemy cast, with the area it will hit when we are able to work that out.</summary>
public sealed class RadarCast
{
    public uint CasterId;
    public string CasterName = string.Empty;
    public Vector2 CasterPos;
    public float CasterYaw;

    public uint ActionId;
    public string ActionName = string.Empty;
    public int CastType;
    public int Range;
    public int Width;
    public float Total;
    public float Current;

    public bool TargetsMe;
    public string TargetName = string.Empty;
    public Vector2? TargetPos;
    public bool Pushes;              // the attack can push or pull you (the game flags actions that move players)
    public bool TargetsCaster;       // the attack is aimed at the caster itself (an area around the boss)
    public Vector2? CastLocation;   // where the game says the attack is aimed on the floor (ground-targeted areas)

    public Archetype Kind;

    /// <summary>True when the area is known well enough to draw it and to say "you are inside".</summary>
    public bool HasZone;
    public bool IsCircle;
    public Vector2 Center;
    public float Radius;
    public bool IsRect;
    public Vector2 RectOrigin;
    public Vector2 RectForward;
    public float RectLength;
    public float RectHalfWidth;
    public bool IsCone;       // drawn approximately, never used to say "you are inside"

    public bool PlayerInside;
    public float Remaining => Total - Current;
}

public readonly record struct HostileDot(Vector2 Pos, bool Casting, string Name, uint EntityId = 0, uint MaxHp = 0, bool InCombat = false, bool InFate = false);

/// <summary>
/// The fairy's "radar": where you and the enemies are, which enemy attacks are coming, and (for the shapes we can work
/// out reliably) whether you are standing in one. It only knows what the game tells plugins, so ground-targeted and
/// complex areas are reported as "an attack is coming" without claiming you are inside them.
/// </summary>
public sealed class BossRadar
{
    private const float ScanSeconds = 0.1f;
    private const float RaidwideRange = 25f;   // circles this big cannot be dodged: treated as damage to everyone
    private const float PlayerHitbox = 0.5f;
    private const float BossHpRatio = 15f;       // an enemy with this many times your HP counts as a boss
    private const float DutyBossHpRatio = 5f;    // in a duty, a lone or dominant enemy needs this much to be a real boss
    private const float FateSpecialHpRatio = 3f; // a FATE enemy with this many times your HP is a special one
    private const float BossGraceSeconds = 6f;   // the boss fight lasts this long after the boss was last seen in combat

    private readonly Configuration config;
    private readonly IObjectTable objectTable;
    private readonly IDataManager dataManager;
    private readonly IClientState clientState;
    private readonly IPluginLog log;
    private readonly string logPath;

    private readonly List<RadarCast> casts = new();
    private readonly List<HostileDot> hostiles = new();
    private readonly HashSet<string> recorded = new();
    private float scanTimer;
    private float elapsed;
    private float lastBossSeen = -100f;
    private float lastSpecialSeen = -100f;
    private float lastDetectLog = -100f;
    private bool errorLogged;
    private const string CastLogHeader = "territory,boss,actionId,actionName,actionNameEn,castType,range,width,castSeconds,targetsMe,archetype";

    public BossRadar(Configuration config, IObjectTable objectTable, IDataManager dataManager, IClientState clientState, IPluginLog log, string logPath)
    {
        this.config = config;
        this.objectTable = objectTable;
        this.dataManager = dataManager;
        this.clientState = clientState;
        this.log = log;
        this.logPath = logPath;
    }

    public bool Recording { get; set; }
    public string LogPath => logPath;

    public bool HasPlayer { get; private set; }

    /// <summary>Set by the plugin every frame: you are inside an instanced duty (dungeon, trial, raid...).</summary>
    public bool InDuty { get; set; }

    /// <summary>Escape hatch (/navi boss): treat any fight as a boss fight.</summary>
    public bool ForceBossFight { get; set; }

    /// <summary>The boss she is fighting right now (null outside a boss fight).</summary>
    public HostileDot? Boss { get; private set; }


    /// <summary>The last problem the scan ran into (empty if none).</summary>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>True while you are fighting an enemy that looks like a boss (much more HP than you, in combat).</summary>
    public bool InBossFight { get; private set; }

    /// <summary>Stricter: a real boss or a special FATE enemy, not just a lone ordinary one.</summary>
    public bool SpecialFight { get; private set; }
    public Vector2 PlayerPos { get; private set; }
    public float PlayerY { get; private set; }
    public float PlayerYaw { get; private set; }

    public IReadOnlyList<RadarCast> Casts => casts;
    public IReadOnlyList<HostileDot> Hostiles => hostiles;

    public void Update(float dt)
    {
        elapsed += dt;
        scanTimer += dt;
        if (scanTimer < ScanSeconds)
            return;
        scanTimer = 0f;

        casts.Clear();
        hostiles.Clear();

        var player = objectTable.LocalPlayer;
        HasPlayer = player != null;
        if (player == null)
        {
            InBossFight = false;
            SpecialFight = false;
            Boss = null;
            return;
        }

        PlayerPos = new Vector2(player.Position.X, player.Position.Z);
        PlayerY = player.Position.Y;
        PlayerYaw = player.Rotation;

        const float reach = 55f; // how far around you she looks
        foreach (var obj in objectTable)
        {
            try
            {
                if (obj is not IBattleNpc npc || npc.IsDead)
                    continue;

                var hostile = (npc.StatusFlags & StatusFlags.Hostile) != 0;
                if (!hostile)
                {
                    // Many area attacks of boss fights are cast by invisible "helper" actors: they have no name and are not enemies
                    // you can target. They count; allies and named non-enemies do not.
                    var ally = (npc.StatusFlags & (StatusFlags.PartyMember | StatusFlags.AllianceMember | StatusFlags.Friend)) != 0;
                    if (ally || !string.IsNullOrWhiteSpace(npc.Name.TextValue))
                        continue;
                }

                var pos = new Vector2(npc.Position.X, npc.Position.Z);
                if (Vector2.Distance(pos, PlayerPos) > reach)
                    continue;

                if (hostile)
                {
                    var engaged = (npc.StatusFlags & StatusFlags.InCombat) != 0;
                    hostiles.Add(new HostileDot(pos, npc.IsCasting, npc.Name.TextValue, npc.EntityId, npc.MaxHp, engaged, IsFateEnemy(npc)));
                }

                if (!npc.IsCasting || npc.CastActionType != 1)
                    continue;

                var cast = Build(npc, player);
                casts.Add(cast);
                Record(cast);
            }
            catch (Exception ex)
            {
                // One odd actor must never stop the whole scan.
                LastError = ex.GetType().Name + ": " + ex.Message;
                if (!errorLogged)
                {
                    errorLogged = true;
                    log.Error(ex, "The radar scan hit a problem.");
                }
            }
        }

        MarkSpreads();
        DetectBoss(player);
    }

    /// <summary>When the same attack is aimed at three or more different players at once, everyone was marked: a spread.</summary>
    private void MarkSpreads()
    {
        foreach (var group in casts.Where(c => c.CastType == 2 && c.Range > 0 && c.Range < RaidwideRange && !string.IsNullOrEmpty(c.TargetName)).GroupBy(c => c.ActionId))
        {
            var members = group.ToList();
            if (members.Select(c => c.TargetName).Distinct().Count() < 3)
                continue;

            foreach (var c in members)
            {
                c.Kind = Archetype.Spread;
                // standing inside somebody else's circle is the mistake in a spread
                c.PlayerInside = !c.TargetsMe && c.IsCircle && Vector2.Distance(PlayerPos, c.Center) <= c.Radius;
            }
        }
    }

    /// <summary>
    /// Is this a boss fight? Inside a duty: the enemy in combat is alone, or has much more HP than the others in combat
    /// (a pack of ordinary enemies does not count). Outside duties: an enemy with far more HP than you. Your own HP does not
    /// matter inside duties, so playing without level sync works too.
    /// </summary>
    private void DetectBoss(IPlayerCharacter player)
    {
        uint top = 0, second = 0;
        HostileDot? topDot = null;
        var engagedCount = 0;
        var casting = 0;
        foreach (var h in hostiles)
        {
            if (h.Casting)
                casting++;
            if (!h.InCombat || h.MaxHp == 0)
                continue;

            engagedCount++;
            if (h.MaxHp > top)
            {
                second = top;
                top = h.MaxHp;
                topDot = h;
            }
            else if (h.MaxHp > second)
            {
                second = h.MaxHp;
            }
        }

        var minBossHp = Math.Max(1u, player.MaxHp) * BossHpRatio;
        var byHp = engagedCount > 0 && top >= minBossHp;
        var byDuty = InDuty && engagedCount > 0 && (engagedCount == 1 || top >= second * 2.5f);
        var forced = ForceBossFight && engagedCount > 0;
        var bossNow = byHp || byDuty || forced;

        if (bossNow)
        {
            lastBossSeen = elapsed;
            Boss = topDot;
        }

        InBossFight = elapsed - lastBossSeen < BossGraceSeconds;

        var fateHp = Math.Max(1u, player.MaxHp) * FateSpecialHpRatio;
        var special = byHp || forced
            || (byDuty && top >= Math.Max(1u, player.MaxHp) * DutyBossHpRatio)
            || hostiles.Any(h => h.InCombat && h.InFate && h.MaxHp >= fateHp);
        if (special)
            lastSpecialSeen = elapsed;
        SpecialFight = elapsed - lastSpecialSeen < BossGraceSeconds;
        if (!InBossFight)
            Boss = null;

        if (Recording && engagedCount > 0 && elapsed - lastDetectLog >= 3f)
        {
            lastDetectLog = elapsed;
            LogDetection(engagedCount, topDot?.Name ?? "-", top, second, player.MaxHp, byHp, byDuty, forced, bossNow);
        }
    }

    // ---------------------------------------------------------------- recording

    private static unsafe bool IsFateEnemy(IBattleNpc npc)
        => ((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)npc.Address)->FateId != 0;

    /// <summary>Starts or stops writing what the radar sees to files (the file is created right away).</summary>
    public void SetRecording(bool on)
    {
        Recording = on;
        if (!on)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath) ?? ".");
            if (!File.Exists(logPath))
                File.WriteAllText(logPath, CastLogHeader + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not create the boss log.");
        }
    }

    private void LogDetection(int engaged, string topName, uint top, uint second, uint playerMaxHp, bool byHp, bool byDuty, bool forced, bool boss)
    {
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(logPath) ?? ".", "bossdetect.csv");
            var sb = new StringBuilder();
            if (!File.Exists(path))
                sb.AppendLine("time,territory,inDuty,playerMaxHp,engagedEnemies,topEnemy,topHp,secondHp,byHp,byDuty,forced,isBossFight");

            sb.Append(DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append(clientState.TerritoryType).Append(',')
                .Append(InDuty ? 1 : 0).Append(',')
                .Append(playerMaxHp).Append(',')
                .Append(engaged).Append(',')
                .Append(Csv(topName)).Append(',')
                .Append(top).Append(',')
                .Append(second).Append(',')
                .Append(byHp ? 1 : 0).Append(',')
                .Append(byDuty ? 1 : 0).Append(',')
                .Append(forced ? 1 : 0).Append(',')
                .Append(boss ? 1 : 0)
                .AppendLine();

            File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not write the detection log.");
        }
    }

    private RadarCast Build(IBattleNpc npc, IPlayerCharacter player)
    {
        var cast = new RadarCast
        {
            CasterId = npc.EntityId,
            CasterName = npc.Name.TextValue,
            CasterPos = new Vector2(npc.Position.X, npc.Position.Z),
            CasterYaw = npc.Rotation,
            ActionId = npc.CastActionId,
            Total = npc.TotalCastTime,
            Current = npc.CurrentCastTime,
        };

        var actions = dataManager.GetExcelSheet<LuminaAction>();
        if (actions.TryGetRow(npc.CastActionId, out var action))
        {
            cast.ActionName = action.Name.ExtractText();
            cast.CastType = action.CastType;
            cast.Range = action.EffectRange;
            cast.Width = action.XAxisModifier;
            cast.Pushes = ReadAffectsPosition(action);
        }

        // Who is it aimed at?
        var targetId = npc.CastTargetObjectId;
        cast.TargetsMe = targetId == player.GameObjectId;
        cast.TargetsCaster = targetId == npc.GameObjectId;
        if (cast.TargetsMe)
        {
            cast.TargetName = player.Name.TextValue;
        }
        else if (cast.CastType == 1 || cast.CastType == 2)
        {
            foreach (var other in objectTable)
            {
                if (other.GameObjectId != targetId)
                    continue;
                cast.TargetName = other.Name.TextValue;
                cast.TargetPos = new Vector2(other.Position.X, other.Position.Z);
                break;
            }
        }

        if (TryGetCastLocation(npc, out var location))
            cast.CastLocation = location;

        Classify(cast);
        return cast;
    }

    private void Classify(RadarCast c)
    {
        switch (c.CastType)
        {
            case 1: // single target
                c.Kind = c.TargetsMe ? Archetype.SingleTargetMe : Archetype.SingleTargetOther;
                break;

            case 2: // circle centered on the target
                if (c.Range >= RaidwideRange)
                {
                    c.Kind = Archetype.Raidwide;
                }
                else if (c.Range > 0 && c.TargetsCaster)
                {
                    // aimed at the caster itself: an area around the boss
                    c.Kind = Archetype.CircleOnCaster;
                    SetCircle(c, c.CasterPos, c.Range + PlayerHitbox, inside: true);
                }
                else if (c.Range > 0 && c.TargetsMe)
                {
                    c.Kind = Archetype.CircleOnTargetMe;
                    SetCircle(c, PlayerPos, c.Range + PlayerHitbox, inside: false); // it lands on you: the answer is "spread", not "get out"
                }
                else if (c.Range > 0 && c.TargetPos.HasValue)
                {
                    c.Kind = Archetype.CircleOnTargetOther;
                    SetCircle(c, c.TargetPos.Value, c.Range + PlayerHitbox, inside: false); // may be a stack: no alarm
                }
                else if (c.Range > 0 && c.CastLocation.HasValue)
                {
                    c.Kind = Archetype.CircleOnGround;
                    SetCircle(c, c.CastLocation.Value, c.Range + PlayerHitbox, inside: true);
                }

                break;

            case 7: // circle aimed at a spot on the floor (unconfirmed id, see README)
                if (c.Range >= RaidwideRange)
                {
                    c.Kind = Archetype.Raidwide;
                }
                else if (c.Range > 0 && c.CastLocation.HasValue)
                {
                    c.Kind = Archetype.CircleOnGround;
                    SetCircle(c, c.CastLocation.Value, c.Range + PlayerHitbox, inside: true);
                }

                break;

            case 5: // circle centered on the caster (unconfirmed id, see README)
                if (c.Range >= RaidwideRange)
                {
                    c.Kind = Archetype.Raidwide;
                }
                else if (c.Range > 0)
                {
                    c.Kind = Archetype.CircleOnCaster;
                    SetCircle(c, c.CasterPos, c.Range + PlayerHitbox, inside: true);
                }

                break;

            case 4: // line / rectangle in front of the caster
                if (c.Range > 0 && c.Width > 0)
                {
                    c.Kind = Archetype.Line;
                    c.HasZone = true;
                    c.IsRect = true;
                    c.RectOrigin = c.CasterPos;
                    c.RectForward = new Vector2(MathF.Sin(c.CasterYaw), MathF.Cos(c.CasterYaw));
                    c.RectLength = c.Range + PlayerHitbox;
                    c.RectHalfWidth = c.Width * 0.5f + PlayerHitbox;

                    var d = PlayerPos - c.RectOrigin;
                    var along = Vector2.Dot(d, c.RectForward);
                    var across = MathF.Abs(d.X * c.RectForward.Y - d.Y * c.RectForward.X);
                    c.PlayerInside = along >= -PlayerHitbox && along <= c.RectLength && across <= c.RectHalfWidth;
                }

                break;

            case 3:
            case 13: // cones: the angle is not known, so it is only drawn approximately
                c.Kind = Archetype.Cone;
                c.IsCone = c.Range > 0;
                break;

            default:
                c.Kind = Archetype.Unknown;
                break;
        }
    }

    private static PropertyInfo? affectsPositionProperty;
    private static bool affectsPositionSearched;

    /// <summary>Whether the game flags this action as one that moves players (knock-backs, pulls, dashes). Read by name.</summary>
    private static bool ReadAffectsPosition(object action)
    {
        if (!affectsPositionSearched)
        {
            affectsPositionSearched = true;
            affectsPositionProperty = action.GetType().GetProperty("AffectsPosition");
        }

        return affectsPositionProperty?.GetValue(action) is true;
    }

    private static FieldInfo? castLocationField;
    private static bool castLocationSearched;

    /// <summary>Name of the native field the fairy reads the aimed position from (empty until a cast has been seen).</summary>
    public static string CastLocationFieldName => castLocationField?.Name ?? "?";

    /// <summary>
    /// The position the game stores for where this cast is aimed (the native "cast info" struct). Its field name is not the
    /// same in every version of the game's structures, so the position field is found by its type instead of its name.
    /// If it cannot be found, ground-aimed areas are simply treated as unknown (no false claims).
    /// </summary>
    private static unsafe bool TryGetCastLocation(IBattleNpc npc, out Vector2 location)
    {
        location = default;
        var chara = (FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara*)npc.Address;
        if (chara == null)
            return false;

        var info = chara->GetCastInfo();
        if (info == null)
            return false;

        object boxed = *info; // a copy of the native cast info
        if (!castLocationSearched)
        {
            castLocationSearched = true;
            castLocationField = FindLocationField(boxed.GetType());
        }

        if (castLocationField == null)
            return false;

        var value = castLocationField.GetValue(boxed);
        if (value == null)
            return false;

        var type = value.GetType();
        var x = type.GetField("X")?.GetValue(value);
        var z = type.GetField("Z")?.GetValue(value);
        if (x is not float fx || z is not float fz)
            return false;
        if (fx == 0f && fz == 0f)
            return false;

        location = new Vector2(fx, fz);
        return true;
    }

    private static FieldInfo? FindLocationField(Type structType)
    {
        FieldInfo? best = null;
        var bestScore = -1;
        foreach (var field in structType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (field.FieldType.Name != "Vector3")
                continue;

            var name = field.Name;
            var score = name.Contains("Location", StringComparison.OrdinalIgnoreCase) ? 3
                : name.Contains("Target", StringComparison.OrdinalIgnoreCase) ? 2
                : name.Contains("Pos", StringComparison.OrdinalIgnoreCase) ? 1
                : 0;
            if (score > bestScore)
            {
                best = field;
                bestScore = score;
            }
        }

        return best;
    }

    private void SetCircle(RadarCast c, Vector2 center, float radius, bool inside)
    {
        c.HasZone = true;
        c.IsCircle = true;
        c.Center = center;
        c.Radius = radius;
        c.PlayerInside = inside && Vector2.Distance(PlayerPos, center) <= radius;
    }

    // ---------------------------------------------------------------- recording (so specific tips can be written from real fights)

    private void Record(RadarCast cast)
    {
        if (!Recording)
            return;

        var territory = clientState.TerritoryType;
        var key = $"{territory}|{cast.CasterName}|{cast.ActionId}";
        if (!recorded.Add(key))
            return;

        try
        {
            var english = cast.ActionName;
            var sheet = dataManager.GetExcelSheet<LuminaAction>(ClientLanguage.English);
            if (sheet.TryGetRow(cast.ActionId, out var row))
                english = row.Name.ExtractText();

            Directory.CreateDirectory(Path.GetDirectoryName(logPath) ?? ".");
            var sb = new StringBuilder();
            if (!File.Exists(logPath))
                sb.AppendLine(CastLogHeader);

            sb.Append(territory).Append(',')
                .Append(Csv(cast.CasterName)).Append(',')
                .Append(cast.ActionId).Append(',')
                .Append(Csv(cast.ActionName)).Append(',')
                .Append(Csv(english)).Append(',')
                .Append(cast.CastType).Append(',')
                .Append(cast.Range).Append(',')
                .Append(cast.Width).Append(',')
                .Append(cast.Total.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append(cast.TargetsMe ? "1" : "0").Append(',')
                .Append(cast.Kind)
                .AppendLine();

            File.AppendAllText(logPath, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not write the boss log.");
        }
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
