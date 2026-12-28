using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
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

        if (condition[ConditionFlag.Mounted] || condition[ConditionFlag.BetweenAreas])
        {
            unsettled = DateTime.UtcNow;
            checkedMinion = -1;
            gaveUpId = 0; // try again afterwards
        }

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

        if (Settled)
            Out = own != null;

        var companion = config.ChocoboAsNavi && fairyVisible ? own : null;
        UpdateMinion(companion != null, fairyVisible);
        if (companion == null)
        {
            Restore();
            return;
        }

        if (hiddenId != 0 && hiddenId != companion.EntityId)
            Restore();

        hiddenId = companion.EntityId; // she takes its name; it is only changed if it can wear the 3D fairy
        if (!Settled)
            LeaveModel();
        else if (Use3D && SparrowModel > 0 && gaveUpId != companion.EntityId && WearModel(companion))
            Native(companion)->SetDrawOffset(ModelOffset.X, ModelOffset.Y, ModelOffset.Z);
        else if (!Use3D)
            LeaveModel();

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
        var minion = (config.MinionAsNavi || config.ChocoboAsNavi) && me != null ? SparrowOf(me) : null;
        minionIndex = minion?.ObjectIndex ?? -1;
        if (minion != null)
            WatchPerch(minion);
        var drawnAt = FlyMinion(me, minion, config.MinionAsNavi && fairyVisible && !chocoboReplaced && Settled);
        MinionPosition = config.MinionAsNavi && minion != null && fairyVisible && !chocoboReplaced ? drawnAt : null;

        // The minion is only hidden while your chocobo is the fairy: there is just one (and they share the model).
        var hide = minion != null && chocoboReplaced && ModelShown;
        if (!config.MinionAsNavi && !hide)
            minionIndex = -1; // an ordinary sparrow keeps its own name
        if (hiddenMinion >= 0 && (!hide || hiddenMinion != minion!.ObjectIndex))
            RestoreMinion();

        if (!hide)
        {
            if (minion != null && config.MinionAsNavi)
                CheckMinionModel(minion);
            return;
        }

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
        hiddenId = 0;
    }

    // ------------------------------------------------------------------ the chocobo as the 3D fairy

    private const int MaxTries = 4;
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(1.5);

    private uint modelId;         // entity id of the chocobo we asked to wear the fairy's model (0 = none)
    private int originalModel;    // what it looked like before
    private float originalScale;
    private bool modelSeen;       // Penumbra confirmed that the fairy is what is drawn
    private int modelTries;
    private DateTime nextModelCheck;
    private uint gaveUpId;        // this chocobo could not change: leave it alone until something changes

    private DateTime unsettled;   // last moment you were mounted or changing area
    private int checkedMinion = -1;
    private int minionTries;
    private DateTime nextMinionCheck;
    private readonly HashSet<ushort> perchTimelines = new(); // what the sparrow plays on a shoulder, for Diagnose

    /// <summary>A couple of seconds after a mount or a new area, when the game has put everything back.</summary>
    private bool Settled => DateTime.UtcNow - unsettled > TimeSpan.FromSeconds(2);

    /// <summary>Your chocobo is out (kept while you are mounted or changing area).</summary>
    public bool Out { get; private set; }

    /// <summary>Whether the object at this index is drawn with your mod's fairy model.</summary>
    public Func<int, bool>? ShowsFairy { get; set; }

    /// <summary>Set by the plugin while your mod holds the 3D fairy and Penumbra is using it.</summary>
    public bool Use3D { get; set; }

    /// <summary>The model the Road Sparrow minion uses (0 = unknown).</summary>
    public int SparrowModel { get; set; }

    /// <summary>Where the 3D fairy flies, measured from where the chocobo really is.</summary>
    public Vector3 ModelOffset { get; set; }

    /// <summary>Asks Penumbra to draw the object at this index again.</summary>
    public Func<int, bool>? RedrawModel { get; set; }

    /// <summary>True while your chocobo is seen wearing the fairy's model.</summary>
    public bool ModelShown => modelId != 0 && modelSeen;

    /// <summary>
    /// Changes what your own chocobo looks like, on your screen only, to the Road Sparrow, which your mod turns into the
    /// fairy. Only true once Penumbra says the fairy is what got drawn, so a chocobo is never made to fly.
    /// </summary>
    private bool WearModel(IGameObject chocobo)
    {
        if (RedrawModel == null || ShowsFairy == null)
            return false;

        if (modelId != 0 && modelId != chocobo.EntityId)
            LeaveModel();

        var character = (Character*)chocobo.Address;
        var native = Native(chocobo);
        if (modelId == 0)
        {
            redraw.Remove(chocobo.EntityId); // no pending "show yourself" while Penumbra draws it again
            originalModel = character->ModelContainer.ModelCharaId;
            originalScale = native->Scale;
            modelId = chocobo.EntityId;
            modelSeen = false;
            modelTries = 0;
            nextModelCheck = default;
        }

        var wanted = character->ModelContainer.ModelCharaId == SparrowModel;
        if (wanted && DateTime.UtcNow < nextModelCheck)
            return modelSeen;

        nextModelCheck = DateTime.UtcNow + Retry;
        if (wanted && ShowsFairy(chocobo.ObjectIndex))
        {
            modelSeen = true;
            modelTries = 0;
            return true;
        }

        modelSeen = false;
        if (++modelTries > MaxTries)
        {
            gaveUpId = chocobo.EntityId;
            LeaveModel();
            return false;
        }

        native->SetDrawOffset(0f, 0f, 0f);
        character->ModelContainer.ModelCharaId = SparrowModel;
        native->Scale = 1f; // the fairy keeps the sparrow's size
        RedrawModel(chocobo.ObjectIndex);
        return false;
    }

    /// <summary>After a mount the game may bring your sparrow back without the mod: ask for it to be drawn again.</summary>
    private void CheckMinionModel(IGameObject minion)
    {
        if (!Use3D || !Settled || RedrawModel == null || ShowsFairy == null)
            return;

        if (checkedMinion != minion.ObjectIndex)
        {
            checkedMinion = minion.ObjectIndex;
            minionWearsFairy = false;
            minionTries = 0;
            nextMinionCheck = default;
        }

        if (DateTime.UtcNow < nextMinionCheck)
            return;

        nextMinionCheck = DateTime.UtcNow + Retry;
        minionWearsFairy = ShowsFairy(minion.ObjectIndex);
        if (minionWearsFairy)
            minionTries = 0;
        else if (minionTries++ < MaxTries)
            RedrawModel(minion.ObjectIndex);
    }

    private const float WatcherRange = 20f; // yalms
    private static readonly TimeSpan Notice = TimeSpan.FromSeconds(0.5); // looking this long calls her
    private static readonly TimeSpan Forget = TimeSpan.FromSeconds(1.5); // looking away this long sends her back

    private ulong watcherId, candidateId;
    private DateTime watcherSeen, candidateSince;

    /// <summary>
    /// The player she is visiting because they are looking at you (they have you targeted), or null. Only with that
    /// option on.
    /// </summary>
    private IGameObject? Watcher(IGameObject me)
    {
        if (!config.FlyToWatcher)
        {
            watcherId = candidateId = 0;
            return null;
        }

        var looking = objectTable.OfType<IPlayerCharacter>()
            .Where(p => p.EntityId != me.EntityId && p.TargetObjectId == me.GameObjectId
                        && Vector3.Distance(p.Position, me.Position) <= WatcherRange)
            .OrderBy(p => Vector3.Distance(p.Position, me.Position))
            .ToList();
        var now = DateTime.UtcNow;

        // She stays with the same one while they keep looking (a quick glance away does not count).
        if (watcherId != 0)
        {
            if (looking.FirstOrDefault(p => p.GameObjectId == watcherId) is { } still)
            {
                watcherSeen = now;
                return still;
            }

            var gone = objectTable.SearchById(watcherId);
            if (gone != null && now - watcherSeen < Forget && Vector3.Distance(gone.Position, me.Position) <= WatcherRange)
                return gone;
            watcherId = 0;
        }

        var next = looking.FirstOrDefault();
        if (next == null || next.GameObjectId != candidateId)
        {
            candidateId = next?.GameObjectId ?? 0;
            candidateSince = now;
            return null;
        }

        if (now - candidateSince < Notice)
            return null;

        watcherId = candidateId;
        watcherSeen = now;
        return next;
    }

    private readonly MinionFlight flight = new();
    private bool minionWearsFairy; // your sparrow is confirmed as the fairy
    private int flyingIndex = -1;  // the minion this plugin is drawing somewhere else

    /// <summary>Makes your fairy minion fly quickly beside you. Returns where she is drawn.</summary>
    private Vector3 FlyMinion(IGameObject? owner, IGameObject? minion, bool fly)
    {
        if (flyingIndex >= 0 && (!fly || minion == null || minion.ObjectIndex != flyingIndex || !minionWearsFairy))
        {
            var old = objectTable[flyingIndex];
            if (old != null && (byte)old.ObjectKind == MinionKind)
                Native(old)->SetDrawOffset(0f, 0f, 0f);
            flyingIndex = -1;
        }

        if (minion == null || owner == null)
            return default;
        if (!fly || !minionWearsFairy)
            return minion.Position;

        var at = PlaceMinion(minion, flight, Watcher(owner) ?? owner, owner, (float)framework.UpdateDelta.TotalSeconds);
        flyingIndex = minion.ObjectIndex;
        return at;
    }

    /// <summary>
    /// Moves a fairy minion (on this screen: minions are only scenery) to where she flies. The minion itself goes
    /// there, so its ground ring and name stay with her; only the height is added when drawing, as the game keeps
    /// minions on the ground.
    /// </summary>
    public static Vector3 PlaceMinion(IGameObject minion, MinionFlight flight, IGameObject around, IGameObject owner,
        float dt)
    {
        var ground = minion.Position;
        var at = flight.Position(around.Position, owner.Position, dt);
        var native = Native(minion);
        native->SetPosition(at.X, ground.Y, at.Z);
        native->SetRotation(around.Rotation);
        native->SetDrawOffset(0f, at.Y - ground.Y, 0f);
        return at;
    }

    private void WatchPerch(IGameObject minion)
    {
        var native = (NativeCompanion*)minion.Address;
        if (native->BehaviorState != CompanionBehaviorState.Place)
            return;

        for (uint slot = 0; slot < 14; slot++)
        {
            var id = ((Character*)minion.Address)->Timeline.TimelineSequencer.GetSlotTimeline(slot);
            if (id != 0)
                perchTimelines.Add(id);
        }
    }

    /// <summary>For the Diagnose button. <paramref name="name"/> turns an animation number into its name.</summary>
    public string Describe(Func<ushort, string> name)
        => $"\n13 Chocobo 3D: mod ready {Use3D}, sparrow model {SparrowModel}, worn {modelId != 0}, seen {modelSeen}, tries {modelTries}, gave up {gaveUpId != 0}"
           + $"\n14 Shoulder animations: {(perchTimelines.Count > 0 ? string.Join(", ", perchTimelines.Select(name)) : "none seen yet")}";

    private void LeaveModel()
    {
        if (modelId == 0)
            return;

        var chocobo = objectTable.SearchByEntityId(modelId);
        modelId = 0;
        modelSeen = false;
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
            FlyMinion(null, null, false);
        }).Wait(1000); // give the chocobo and the minion back when the plugin is turned off
    }
}
