using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace NaviFantasy;

/// <summary>The fairies of nearby paired players: only their looks and movements, never a sound or a message.</summary>
public sealed unsafe class RemoteFairies : IDisposable
{
    private const float Range = 40f;      // yalms
    private const int MaxFairies = 8;
    private const float ReadEvery = 0.25f; // one player at a time, to stay light

    private sealed class Remote(FairyRenderer fairy)
    {
        public readonly FairyRenderer Fairy = fairy;
        public FairyLook Look;
        public string Player = string.Empty; // "First L."
        public uint ChocoboId; // the chocobo we hid for this player (0 = none)
        public int MinionIndex = -1; // the minion we hid for this player (-1 = none)
        public readonly MinionFlight Flight = new();
        public int FlyingIndex = -1; // their minion, drawn flying (-1 = none)
        public int PlateIndex = -1;  // their Road Sparrow, if it stands for the fairy
        public string PlateName = string.Empty;
    }

    private readonly Configuration config;
    private readonly IObjectTable objectTable;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly IGameGui gameGui;
    private readonly IFramework framework;
    private readonly ChocoboSkin actions;
    private readonly PenumbraMod mod;
    private readonly Func<Func<IGameObject?>, FairyRenderer> createFairy;
    private readonly Dictionary<uint, Remote> remotes = new(); // by player entity id
    private readonly Dictionary<uint, (FairyLook Look, string Player)> known = new(); // seen before: shown again at once
    private readonly HashSet<uint> checkedOnce = new();
    private float readTimer;
    private bool refreshed; // your mod was brought up to date once since the plugin started
    private int nextToRead;

    public RemoteFairies(Configuration config, IObjectTable objectTable, IClientState clientState, ICondition condition,
        IGameGui gameGui, IFramework framework, ChocoboSkin actions, PenumbraMod mod, Func<Func<IGameObject?>, FairyRenderer> createFairy)
    {
        this.config = config;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
        this.gameGui = gameGui;
        this.framework = framework;
        this.actions = actions;
        this.mod = mod;
        this.createFairy = createFairy;
        framework.Update += OnUpdate;
        actions.ActionSeen += OnAction;
    }

    /// <summary>How many other players' fairies are on screen.</summary>
    public int Count => remotes.Count;

    private static string Short(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? $"{parts[0]} {parts[^1][0]}." : name;
    }

    /// <summary>For the Diagnose button: why the selected player's fairy is or is not shown. Framework thread only.</summary>
    public string DiagnoseTarget()
    {
        var me = objectTable.LocalPlayer;
        if (me?.TargetObject is not IPlayerCharacter player)
            return "10 Target: select the other player (not the chocobo) and diagnose again";

        return $"10 Target: {Short(player.Name.TextValue)}, distance: {Vector3.Distance(player.Position, me.Position):0}, "
               + $"friend: {player.StatusFlags.HasFlag(StatusFlags.Friend)}, see others on: {config.ShowOtherFairies}, "
               + $"fairy shown: {remotes.ContainsKey(player.EntityId)}\n11 Target's mod: {mod.Explain(player.ObjectIndex)}";
    }

    /// <summary>For the Diagnose button: your own Road Sparrow. Framework thread only.</summary>
    public string DiagnoseMinion()
    {
        var me = objectTable.LocalPlayer;
        var sparrow = me == null ? null : actions.SparrowOf(me);
        return $"\n12 Minion mode: {config.MinionAsNavi}, Road Sparrow out: {sparrow != null}"
               + (sparrow == null ? string.Empty : ", " + mod.DescribeMinion(sparrow.ObjectIndex));
    }

    /// <summary>Temporary tool: copies the selected monster's files to the desktop. Framework thread only.</summary>
    public string CollectTarget(Dalamud.Plugin.Services.IDataManager data)
        => TargetExport.Run(objectTable.LocalPlayer?.TargetObject, data, mod.GamePaths, mod.AnimationName);

    public string DiagnoseChocobo() => actions.Describe(mod.AnimationName);

    /// <summary>True while your own character is carrying the mod.</summary>
    public bool OwnModActive { get; private set; }

    /// <summary>True if the mod is installed but switched off in Penumbra.</summary>
    public bool OwnModDisabled { get; private set; }

    private void CheckOwnMod()
    {
        OwnModActive = mod.Read(0, self: true) != null;
        if (OwnModActive && !refreshed)
        {
            refreshed = true;
            mod.Refresh();
        }

        OwnModDisabled = !OwnModActive && mod.IsDisabled();
    }

    private bool Visible => !clientState.IsPvP && !clientState.IsGPosing && !gameGui.GameUiHidden
        && !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene]
        && !condition[ConditionFlag.BetweenAreas];

    private void OnUpdate(IFramework f)
    {
        var me = objectTable.LocalPlayer;
        if (me == null || !Visible)
        {
            Clear();
            return;
        }

        readTimer -= (float)f.UpdateDelta.TotalSeconds;
        if (readTimer <= 0f)
        {
            readTimer = ReadEvery;
            ReadNext(me);
        }

        if (OwnModActive)
            mod.SyncModel();

        foreach (var (playerId, remote) in remotes.ToList())
        {
            if (objectTable.SearchByEntityId(playerId) is not { } player || Vector3.Distance(player.Position, me.Position) > Range)
            {
                Remove(playerId);
                continue;
            }

            // Hiding someone's chocobo asks for proof: a mod that names its author (and is not yours, see PenumbraMod.Read).
            // No 2D fairy for others any more: their chocobo stays itself until it can wear the 3D one.
            IGameObject? chocobo = null;
            if (remote.ChocoboId != 0 && remote.ChocoboId != chocobo?.EntityId)
                Show(remote);

            if (chocobo != null)
            {
                ((GameObject*)chocobo.Address)->RenderFlags |= VisibilityFlags.Model;
                remote.ChocoboId = chocobo.EntityId;
            }

            var minion = remote.Look.Minion && remote.Look.Owner.Length > 0 ? actions.SparrowOf(player) : null;
            // Their sparrow is the fairy: she flies as quickly as yours.
            if (minion != null && chocobo == null)
            {
                var offset = remote.Flight.Offset(player.Position, player.Rotation, minion.Position,
                    ChocoboSkin.Perched(minion), (float)f.UpdateDelta.TotalSeconds);
                ((GameObject*)minion.Address)->SetDrawOffset(offset.X, offset.Y, offset.Z);
                remote.FlyingIndex = minion.ObjectIndex;
            }
            else
            {
                Land(remote);
            }

            // Their model is the fairy already. It is only hidden while their chocobo is one.
            var hide = minion != null && chocobo != null;
            if (remote.MinionIndex >= 0 && (!hide || remote.MinionIndex != minion!.ObjectIndex))
                ShowMinion(remote);

            if (hide)
            {
                actions.HideMinion(minion!);
                remote.MinionIndex = minion!.ObjectIndex;
            }

            remote.PlateIndex = minion?.ObjectIndex ?? -1;
            remote.PlateName = chocobo != null ? string.Empty : remote.Look.Name.Length > 0 ? remote.Look.Name : "Navi";
            remote.Fairy.CompanionAnchor = chocobo?.Position;
            remote.Fairy.CompanionCasting = chocobo is IBattleChara { IsCasting: true };
        }
    }

    /// <summary>Name plates of their sparrows: her name, or blank while their chocobo is the fairy.</summary>
    public IEnumerable<(int Index, string Name)> MinionPlates => remotes.Values
        .Where(r => r.PlateIndex >= 0)
        .Select(r => (r.PlateIndex, r.PlateName));

    private void ShowMinion(Remote remote)
    {
        if (remote.MinionIndex < 0)
            return;

        actions.ReleaseMinion(remote.MinionIndex);
        remote.MinionIndex = -1;
    }

    private IGameObject? Chocobo(uint ownerId)
        => objectTable.FirstOrDefault(o => ChocoboSkin.IsChocoboOf(o, ownerId));

    private void ReadNext(IGameObject me)
    {
        if (!config.ShowOtherFairies)
        {
            CheckOwnMod();
            Clear();
            return;
        }

        var players = objectTable.OfType<IPlayerCharacter>()
            .Where(p => p.EntityId != me.EntityId && Vector3.Distance(p.Position, me.Position) <= Range)
            .ToList();

        // Whoever had a fairy a moment ago gets her back without waiting for a turn.
        foreach (var seen in players)
        {
            if (known.TryGetValue(seen.EntityId, out var memory) && !remotes.ContainsKey(seen.EntityId))
                Add(seen.EntityId, memory.Look, memory.Player);
        }

        // Your own mod takes one turn of the round too.
        nextToRead = (nextToRead + 1) % (players.Count + 1);
        if (nextToRead == players.Count)
        {
            CheckOwnMod();
            return;
        }

        // Newcomers go first; then everyone takes turns.
        var player = players.FirstOrDefault(c => !checkedOnce.Contains(c.EntityId)) ?? players[nextToRead];
        checkedOnce.Add(player.EntityId);

        var look = mod.Read(player.ObjectIndex, self: false);
        if (look == null)
        {
            known.Remove(player.EntityId);
            Remove(player.EntityId);
            return;
        }

        var name = Short(player.Name.TextValue);
        known[player.EntityId] = (look.Value, name);
        Add(player.EntityId, look.Value, name);

    }

    private void Add(uint id, FairyLook look, string player)
    {
        if (!remotes.TryGetValue(id, out var remote))
        {
            if (remotes.Count >= MaxFairies)
                return;

            remotes[id] = remote = new Remote(createFairy(() => objectTable.SearchByEntityId(id)));
        }

        remote.Look = look;
        remote.Player = player;
        remote.Fairy.ColorOverride = look.ColorHex;
    }

    private void OnAction(uint casterId, uint targetId)
    {
        foreach (var (playerId, remote) in remotes)
        {
            if (remote.ChocoboId == 0 || remote.ChocoboId != casterId)
                continue;

            if (targetId == casterId || targetId == playerId)
                remote.Fairy.Circle();
            else if (objectTable.SearchByEntityId(targetId) is { } target)
                remote.Fairy.Lunge(target.Position);
        }
    }

    public void Draw(float dt)
    {
        if (!config.ShowOtherFairies)
            return;

        // The HUD fairy is private: of other players only the companion fairy is drawn.
        foreach (var remote in remotes.Values)
        {
            if (remote.Fairy.CompanionAnchor.HasValue)
                remote.Fairy.Draw(dt);
            else
                remote.Fairy.Rest();
        }
    }

    /// <summary>Gives a hidden chocobo back.</summary>
    private void Show(Remote remote)
    {
        if (remote.ChocoboId == 0)
            return;

        actions.Release(remote.ChocoboId);
        remote.ChocoboId = 0;
    }

    private void Remove(uint playerId)
    {
        if (!remotes.Remove(playerId, out var remote))
            return;

        Show(remote);
        ShowMinion(remote);
        Land(remote);
    }

    /// <summary>Draws their minion where the game has it again.</summary>
    private void Land(Remote remote)
    {
        if (remote.FlyingIndex < 0)
            return;

        var minion = objectTable[remote.FlyingIndex];
        if (minion != null && (byte)minion.ObjectKind == 9) // still a minion
            ((GameObject*)minion.Address)->SetDrawOffset(0f, 0f, 0f);
        remote.FlyingIndex = -1;
    }

    private void Clear()
    {
        foreach (var playerId in remotes.Keys.ToList())
            Remove(playerId);
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        actions.ActionSeen -= OnAction;
        framework.RunOnFrameworkThread(Clear).Wait(1000);
    }
}
