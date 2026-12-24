using System;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace NaviFantasy;

/// <summary>
/// What she says while she is the chocobo and you are in combat. These four messages replace every other one:
/// your HP is low, the enemy is about to use something, she is about to use something, her HP is low.
/// </summary>
public sealed class CombatVoice
{
    private const float HpRepeatSeconds = 12f;
    private const float MineRepeatSeconds = 5f;
    private const float WarningHoldSeconds = 2.5f; // her own attacks do not cover a warning before this

    private readonly Configuration config;
    private readonly IObjectTable objectTable;
    private readonly IDataManager dataManager;
    private readonly ICondition condition;
    private readonly ChocoboSkin chocobo;

    private float clock;
    private float nextMyHp;
    private float nextHisHp; // her (the chocobo's) HP
    private float warningUntil;
    private float nextMine;
    private uint lastMine;
    private ulong lastEnemy;
    private uint lastEnemyAction;

    public CombatVoice(Configuration config, IObjectTable objectTable, IDataManager dataManager, ICondition condition, ChocoboSkin chocobo)
    {
        this.config = config;
        this.objectTable = objectTable;
        this.dataManager = dataManager;
        this.condition = condition;
        this.chocobo = chocobo;
    }

    /// <summary>True while these messages are the only ones she says.</summary>
    public bool Active => chocobo.Companion != null && condition[ConditionFlag.InCombat];

    /// <summary>The message to show now, or null. <c>Sound</c> is true for warnings.</summary>
    public (string Text, bool Sound)? Update(float dt)
    {
        clock += dt;
        var mine = chocobo.TakeUsedAction(); // always taken, so an old one is never announced later

        var player = objectTable.LocalPlayer;
        if (player == null || player.IsDead || chocobo.Companion is not IBattleChara companion)
            return null;

        if (IsLow(player.CurrentHp, player.MaxHp) && clock >= nextMyHp)
        {
            nextMyHp = clock + HpRepeatSeconds;
            return Warning(Loc.Get("combat_hp"));
        }

        if (EnemyCast(player, companion) is { } enemyAction)
            return Warning(Loc.Get("combat_enemy", enemyAction));

        if (!companion.IsDead && IsLow(companion.CurrentHp, companion.MaxHp) && clock >= nextHisHp)
        {
            nextHisHp = clock + HpRepeatSeconds;
            return Warning(Loc.Get("combat_my_hp"));
        }

        // A spell with a cast bar is announced when it starts; an instant one when it is used.
        var id = companion.IsCasting ? companion.CastActionId : mine;
        if (id == 0 || clock < warningUntil || (id == lastMine && clock < nextMine))
            return null;

        var name = ActionName(id);
        if (name == null)
            return null;

        lastMine = id;
        nextMine = clock + MineRepeatSeconds;
        return (Loc.Get("combat_mine", name), false);
    }

    private (string, bool) Warning(string text)
    {
        warningUntil = clock + WarningHoldSeconds;
        return (text, true);
    }

    private bool IsLow(uint current, uint max) => max > 0 && current > 0 && current * 100f / max < config.HpAlertPercent;

    /// <summary>A named attack that an enemy fighting you (or her) has just started to cast.</summary>
    private string? EnemyCast(IGameObject player, IBattleChara companion)
    {
        foreach (var obj in objectTable)
        {
            if (obj is not IBattleNpc npc || npc.IsDead || !npc.IsCasting || (npc.StatusFlags & StatusFlags.Hostile) == 0)
                continue;

            var involved = npc.TargetObjectId == player.GameObjectId || npc.TargetObjectId == companion.GameObjectId
                || player.TargetObjectId == npc.GameObjectId || companion.TargetObjectId == npc.GameObjectId;
            if (!involved || (npc.GameObjectId == lastEnemy && npc.CastActionId == lastEnemyAction && npc.CurrentCastTime > 0.5f))
                continue;

            var name = ActionName(npc.CastActionId);
            if (name == null)
                continue;

            lastEnemy = npc.GameObjectId;
            lastEnemyAction = npc.CastActionId;
            return name;
        }

        return null;
    }

    /// <summary>Name of an action in the game's language (null for auto-attacks and unnamed actions).</summary>
    private string? ActionName(uint id)
    {
        if (!dataManager.GetExcelSheet<LuminaAction>().TryGetRow(id, out var action) || action.ActionCategory.RowId == 1)
            return null;

        var name = action.Name.ExtractText();
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }
}
