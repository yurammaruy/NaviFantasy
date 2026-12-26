using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace NaviFantasy;

/// <summary>
/// Hides the model of the player's own chocobo companion (on this screen only) and tells where it is,
/// so the fairy can take its place. The chocobo itself keeps following and fighting as usual.
/// </summary>
public sealed unsafe class ChocoboSkin : IDisposable
{
    private readonly Configuration config;
    private readonly IBuddyList buddyList;
    private readonly IObjectTable objectTable;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly IGameGui gameGui;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Hook<ActionEffectHandler.Delegates.Receive>? actionHook; // tells us when the chocobo acts
    private uint hiddenId; // entity id of the chocobo we hid (0 = none)
    private readonly Dictionary<uint, int> redraw = new(); // released chocobos: frames left asking the game to draw them
    private bool healed; // your chocobo was asked to show up once since the plugin started
    private uint attackTargetId; // enemy the chocobo just attacked (0 = none)
    private bool usedSupport;    // the chocobo just used a heal or buff
    private uint usedActionId;   // last action it used (0 = none)

    public ChocoboSkin(Configuration config, IBuddyList buddyList, IObjectTable objectTable, IClientState clientState,
        ICondition condition, IGameGui gameGui, IFramework framework, IGameInteropProvider interop, IPluginLog log)
    {
        this.log = log;
        this.config = config;
        this.buddyList = buddyList;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
        this.gameGui = gameGui;
        this.framework = framework;
        framework.Update += OnUpdate;

        // Only feeds the animations: if it fails (e.g. after a game patch) everything else keeps working.
        try
        {
            actionHook = interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
                (nint)ActionEffectHandler.MemberFunctionPointers.Receive, OnActionEffect);
            actionHook.Enable();
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not watch the chocobo's actions; the attack animation is off.");
        }
    }

    /// <summary>Any action seen in the world: (caster entity id, target entity id).</summary>
    public event Action<uint, uint>? ActionSeen;

    /// <summary>Where the replaced chocobo is (null = nothing is being replaced).</summary>
    public Vector3? Position { get; private set; }

    /// <summary>The chocobo being replaced (null = none).</summary>
    public IGameObject? Companion { get; private set; }

    /// <summary>Entity id of the chocobo being replaced (0 = none).</summary>
    public uint HiddenId => hiddenId;

    /// <summary>The action the chocobo has just used (0 = none); each one is reported once.</summary>
    public uint TakeUsedAction()
    {
        var id = usedActionId;
        usedActionId = 0;
        return id;
    }

    /// <summary>True while the replaced chocobo is casting.</summary>
    public bool IsCasting { get; private set; }

    /// <summary>Position of an enemy the chocobo has just attacked (each attack is reported once).</summary>
    public Vector3? TakeAttack()
    {
        var id = attackTargetId;
        attackTargetId = 0;
        return id == 0 ? null : objectTable.SearchByEntityId(id)?.Position;
    }

    /// <summary>True once after the chocobo used a heal or buff.</summary>
    public bool TakeSupport()
    {
        var used = usedSupport;
        usedSupport = false;
        return used;
    }

    private void OnActionEffect(uint casterEntityId, Character* casterPtr, Vector3* targetPos,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targetEntityIds)
    {
        actionHook!.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);

        try
        {
            if (header != null)
                ActionSeen?.Invoke(casterEntityId, header->AnimationTargetId.ObjectId);

            if (hiddenId == 0 || casterEntityId != hiddenId || header == null)
                return;

            if (header->ActionType == 1) // a regular action (not an item, mount...)
                usedActionId = header->ActionId;

            // On itself or on its owner: a heal or buff. On anyone else: an attack.
            var target = header->AnimationTargetId.ObjectId;
            if (target == hiddenId || target == objectTable.LocalPlayer?.EntityId)
                usedSupport = true;
            else
                attackTargetId = target;
        }
        catch (Exception ex)
        {
            log.Error(ex, "Chocobo action watcher failed.");
        }
    }

    private void OnUpdate(IFramework _)
    {
        // When the fairy cannot be drawn (PvP, cutscene, hidden UI, group pose) the chocobo must stay visible.
        var fairyVisible = !clientState.IsPvP && !clientState.IsGPosing && !gameGui.GameUiHidden
            && !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene];

        Redraw();

        // Only your own chocobo companion: checked by kind and owner, never taken on trust.
        var own = buddyList.CompanionBuddy?.GameObject;
        if (own != null && (own.Address == nint.Zero || !IsChocoboOf(own, objectTable.LocalPlayer?.EntityId ?? 0)))
            own = null;

        // An earlier version could leave it undrawn: ask for it once.
        if (own != null && !healed)
        {
            healed = true;
            Release(own.EntityId);
        }

        var companion = config.ChocoboAsNavi && fairyVisible ? own : null;
        if (companion == null)
        {
            Restore();
            return;
        }

        if (hiddenId != 0 && hiddenId != companion.EntityId)
            Restore();

        // Set again every frame: the game may rebuild the flags.
        Native(companion)->RenderFlags |= VisibilityFlags.Model;
        hiddenId = companion.EntityId;
        Position = companion.Position;
        Companion = companion;
        IsCasting = companion is IBattleChara { IsCasting: true };
    }

    private void Restore()
    {
        Position = null;
        Companion = null;
        usedActionId = 0;
        IsCasting = false;
        usedSupport = false;
        attackTargetId = 0;
        if (hiddenId == 0)
            return;

        Release(hiddenId);
        hiddenId = 0;
    }

    /// <summary>True only for the chocobo companion that belongs to that player.</summary>
    public static bool IsChocoboOf(IGameObject obj, uint ownerId)
        => ownerId != 0 && ownerId != 0xE0000000 && obj is IBattleNpc npc && npc.OwnerId == ownerId && (byte)npc.BattleNpcKind == 3; // 3 = chocobo companion

    /// <summary>Gives back a chocobo this plugin hid.</summary>
    public void Release(uint entityId)
    {
        redraw[entityId] = 10;
        Show(entityId);
    }

    private void Redraw()
    {
        foreach (var (id, frames) in redraw.ToList())
        {
            Show(id);
            if (frames <= 1)
                redraw.Remove(id);
            else
                redraw[id] = frames - 1;
        }
    }

    // Looked up again each time: the chocobo may be gone, so an old address must never be reused.
    // The draw is never switched off here; doing that could leave the chocobo invisible for good.
    private void Show(uint entityId)
    {
        var obj = objectTable.SearchByEntityId(entityId);
        if (obj == null || (byte)((obj as IBattleNpc)?.BattleNpcKind ?? 0) != 3)
            return;

        Native(obj)->RenderFlags &= ~VisibilityFlags.Model;
        Native(obj)->EnableDraw();
    }

    private static GameObject* Native(IGameObject obj) => (GameObject*)obj.Address;

    public void Dispose()
    {
        actionHook?.Dispose();
        framework.Update -= OnUpdate;
        framework.RunOnFrameworkThread(Restore).Wait(1000); // give the chocobo back when the plugin is turned off
    }
}
