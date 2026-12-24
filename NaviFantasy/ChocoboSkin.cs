using System;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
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
    private uint hiddenId; // entity id of the chocobo we hid (0 = none)

    public ChocoboSkin(Configuration config, IBuddyList buddyList, IObjectTable objectTable, IClientState clientState,
        ICondition condition, IGameGui gameGui, IFramework framework)
    {
        this.config = config;
        this.buddyList = buddyList;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
        this.gameGui = gameGui;
        this.framework = framework;
        framework.Update += OnUpdate;
    }

    /// <summary>Where the replaced chocobo is (null = nothing is being replaced).</summary>
    public Vector3? Position { get; private set; }

    private void OnUpdate(IFramework _)
    {
        // When the fairy cannot be drawn (PvP, cutscene, hidden UI, group pose) the chocobo must stay visible.
        var fairyVisible = !clientState.IsPvP && !clientState.IsGPosing && !gameGui.GameUiHidden
            && !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene];

        var companion = config.ChocoboAsNavi && fairyVisible ? buddyList.CompanionBuddy?.GameObject : null;
        if (companion == null || companion.Address == nint.Zero)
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
    }

    private void Restore()
    {
        Position = null;
        if (hiddenId == 0)
            return;

        // Look it up again: the chocobo may be gone, so an old address must never be reused.
        var companion = objectTable.SearchByEntityId(hiddenId);
        if (companion != null)
            Native(companion)->RenderFlags &= ~VisibilityFlags.Model;
        hiddenId = 0;
    }

    private static GameObject* Native(IGameObject obj) => (GameObject*)obj.Address;

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        framework.RunOnFrameworkThread(Restore).Wait(1000); // give the chocobo back when the plugin is turned off
    }
}
