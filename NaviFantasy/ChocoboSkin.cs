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
using NativeCompanion = FFXIVClientStructs.FFXIV.Client.Game.Character.Companion;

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
    private readonly Dictionary<int, int> minionRedraw = new(); // released minion slots: frames left
    private int minionIndex = -1; // your Road Sparrow while the minion mode is on
    private int hiddenMinion = -1; // object index of your hidden minion (minions have no entity id of their own)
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
        UpdateMinion(companion != null, fairyVisible);
        if (companion == null)
        {
            Restore();
            return;
        }

        if (hiddenId != 0 && hiddenId != companion.EntityId)
            Restore();

        hiddenId = companion.EntityId;
        if (Use3D && SparrowModel > 0 && ShowAsModel(companion))
        {
            Native(companion)->SetDrawOffset(ModelOffset.X, ModelOffset.Y, ModelOffset.Z);
        }
        else
        {
            LeaveModel();
            // Set again every frame: the game may rebuild the flags.
            Native(companion)->RenderFlags |= VisibilityFlags.Model;
            hiddenByFlag = true;
        }

        Position = companion.Position;
        Companion = companion;
        IsCasting = companion is IBattleChara { IsCasting: true };
    }

    /// <summary>Entity "row" of the Road Sparrow minion (0 = not found, so no minion is ever touched).</summary>
    public uint SparrowId { get; set; }

    /// <summary>Where she is when she takes the place of your minion (null otherwise).</summary>
    public System.Numerics.Vector3? MinionPosition { get; private set; }

    /// <summary>Your hidden minion's object index, and whether she is standing in for it.</summary>
    public (int Index, bool Replaced) Minion => (minionIndex, MinionPosition != null);

    /// <summary>That player's Road Sparrow, if it is out. The slot right after a player is that player's minion.</summary>
    public IGameObject? SparrowOf(IGameObject player)
    {
        var obj = objectTable[player.ObjectIndex + 1];
        return obj != null && SparrowId != 0 && (byte)obj.ObjectKind == MinionKind && obj.BaseId == SparrowId ? obj : null;
    }

    private const byte MinionKind = 9;

    public void HideMinion(IGameObject minion) => Native(minion)->RenderFlags |= VisibilityFlags.Model;

    /// <summary>
    /// The sparrow wanders and lands on shoulders on its own, pecking with folded wings. A fairy stays in the air beside her
    /// friend, so hers is treated as an obedient minion. Only for sparrows that are fairies.
    /// </summary>
    public void KeepInTheAir(IGameObject minion)
    {
        var native = (NativeCompanion*)minion.Address;
        native->Behavior = CompanionMove.Obedient;
        if (native->BehaviorState == CompanionBehaviorState.Place) // already sitting: get up and follow
            native->BehaviorState = CompanionBehaviorState.Follow;
    }

    /// <summary>Gives back a minion this plugin hid.</summary>
    public void ReleaseMinion(int index)
    {
        minionRedraw[index] = 10;
        ShowMinion(index);
    }

    private void ShowMinion(int index)
    {
        var obj = objectTable[index];
        if (obj == null || (byte)obj.ObjectKind != MinionKind)
            return;

        Native(obj)->RenderFlags &= ~VisibilityFlags.Model;
        Native(obj)->EnableDraw();
    }

    /// <summary>Only one fairy: with the chocobo companion replaced, the minion just disappears.</summary>
    private void UpdateMinion(bool chocoboReplaced, bool fairyVisible)
    {
        var me = objectTable.LocalPlayer;
        var minion = config.MinionAsNavi && me != null ? SparrowOf(me) : null;
        minionIndex = minion?.ObjectIndex ?? -1;
        if (minion != null)
            KeepInTheAir(minion);
        MinionPosition = minion != null && fairyVisible && !chocoboReplaced ? minion.Position : null;

        // The minion is only hidden while your chocobo is the fairy: there is just one.
        var hide = minion != null && chocoboReplaced;
        if (hiddenMinion >= 0 && (!hide || hiddenMinion != minion!.ObjectIndex))
            RestoreMinion();

        if (!hide)
            return;

        HideMinion(minion!);
        hiddenMinion = minion!.ObjectIndex;
    }

    private void RestoreMinion()
    {
        if (hiddenMinion < 0)
            return;

        ReleaseMinion(hiddenMinion);
        hiddenMinion = -1;
    }

    private void Restore()
    {
        Position = null;
        Companion = null;
        usedActionId = 0;
        IsCasting = false;
        usedSupport = false;
        attackTargetId = 0;
        LeaveModel();
        if (hiddenByFlag && hiddenId != 0)
            Release(hiddenId);
        hiddenByFlag = false;
        hiddenId = 0;
    }

    // ------------------------------------------------------------------ the chocobo as the 3D fairy

    private bool hiddenByFlag;    // the chocobo is not drawn because of us (the 2D fairy stands in)
    private uint modelId;         // entity id of the chocobo wearing the fairy's model (0 = none)
    private int originalModel;    // what it looked like before
    private float originalScale;

    /// <summary>Set by the plugin while your mod holds the 3D fairy and Penumbra is using it.</summary>
    public bool Use3D { get; set; }

    /// <summary>The model the Road Sparrow minion uses (0 = unknown).</summary>
    public int SparrowModel { get; set; }

    /// <summary>Where the 3D fairy flies, measured from where the chocobo really is.</summary>
    public Vector3 ModelOffset { get; set; }

    /// <summary>Asks Penumbra to draw the object at this index again.</summary>
    public Func<int, bool>? RedrawModel { get; set; }

    /// <summary>True while your chocobo is wearing the fairy's model.</summary>
    public bool ModelShown => modelId != 0;

    /// <summary>
    /// Changes what your own chocobo looks like, on your screen only, to the Road Sparrow, which your mod turns into the
    /// fairy. No game file of the chocobo is replaced, so no other chocobo can change.
    /// </summary>
    private bool ShowAsModel(IGameObject chocobo)
    {
        if (modelId != 0 && modelId != chocobo.EntityId)
            LeaveModel();

        var character = (Character*)chocobo.Address;
        if (modelId == chocobo.EntityId && character->ModelContainer.ModelCharaId == SparrowModel)
            return true;

        if (RedrawModel == null)
            return false;

        if (hiddenByFlag)
        {
            Show(chocobo.EntityId);
            hiddenByFlag = false;
        }

        redraw.Remove(chocobo.EntityId); // no pending "show yourself" while Penumbra draws it again
        var native = Native(chocobo);
        if (modelId == 0)
        {
            originalModel = character->ModelContainer.ModelCharaId;
            originalScale = native->Scale;
        }

        character->ModelContainer.ModelCharaId = SparrowModel;
        native->Scale = 1f; // the fairy keeps the sparrow's size
        if (!RedrawModel(chocobo.ObjectIndex))
        {
            character->ModelContainer.ModelCharaId = originalModel;
            native->Scale = originalScale;
            return false;
        }

        modelId = chocobo.EntityId;
        return true;
    }

    private void LeaveModel()
    {
        if (modelId == 0)
            return;

        var chocobo = objectTable.SearchByEntityId(modelId);
        modelId = 0;
        // Gone already: a chocobo summoned again comes back as itself.
        if (chocobo == null || !IsChocoboOf(chocobo, objectTable.LocalPlayer?.EntityId ?? 0))
            return;

        var native = Native(chocobo);
        ((Character*)chocobo.Address)->ModelContainer.ModelCharaId = originalModel;
        native->Scale = originalScale;
        native->SetDrawOffset(0f, 0f, 0f);
        RedrawModel?.Invoke(chocobo.ObjectIndex);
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
        foreach (var (index, frames) in minionRedraw.ToList())
        {
            ShowMinion(index);
            if (frames <= 1)
                minionRedraw.Remove(index);
            else
                minionRedraw[index] = frames - 1;
        }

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
        framework.RunOnFrameworkThread(() =>
        {
            Restore();
            RestoreMinion();
        }).Wait(1000); // give the chocobo and the minion back when the plugin is turned off
    }
}
