using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace NaviFantasy;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/navi";
    private const string FactCommandName = "/ykff14"; // "You Know FF14"

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly IObjectTable objectTable;
    private readonly IClientState clientState;
    private readonly IPartyList partyList;
    private readonly IChatGui chatGui;
    private readonly IGameGui gameGui;
    private readonly BossRadar radar;
    private readonly BossMemory memory;
    private readonly ICondition condition;
    private readonly Configuration configuration;
    private readonly WindowSystem windowSystem = new("NaviFantasy");
    private readonly ConfigWindow configWindow;
    private readonly FairyRenderer fairy;
    private readonly AudioPlayer audio;
    private readonly AlertEngine engine;
    private readonly HudLocator hud;
    private readonly PenumbraMod penumbra;
    private readonly ChocoboSkin chocobo;
    private readonly CombatVoice combatVoice;
    private readonly CompanionHud companionHud;
    private readonly RemoteFairies remoteFairies;
    private readonly INamePlateGui namePlateGui;
    private (uint Id, string Name) shownNamePlate = (0, string.Empty);
    private string shownPlates = string.Empty; // minion name plates, to redraw them when they change
    private readonly DailyTracker dailies;
    private readonly MailWatcher mailWatcher;

    private HudPerch perch = HudPerch.None;
    private string? perchName;
    private IReadOnlyList<string>? perchNames;
    private float perchRefresh;
    private bool wasPvP;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        ITextureProvider textureProvider,
        IObjectTable objectTable,
        IGameGui gameGui,
        ICondition condition,
        IClientState clientState,
        IPartyList partyList,
        IDataManager dataManager,
        IChatGui chatGui,
        IAddonLifecycle addonLifecycle,
        IBuddyList buddyList,
        IFramework framework,
        IGameInteropProvider interop,
        INamePlateGui namePlateGui,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.partyList = partyList;
        this.chatGui = chatGui;
        this.condition = condition;
        this.gameGui = gameGui;

        configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Loc.Current = configuration.Language;
        if (configuration.ModOwnerId.Length != 12)
        {
            configuration.ModOwnerId = Guid.NewGuid().ToString("N")[..12];
            pluginInterface.SavePluginConfig(configuration);
        }

        var assets = Path.Combine(pluginInterface.AssemblyLocation.DirectoryName ?? string.Empty, "Assets");
        fairy = new FairyRenderer(configuration, assets, textureProvider, gameGui, objectTable, condition);
        audio = new AudioPlayer(Path.Combine(assets, "hey_listen.mp3"), () => configuration.Volume, log);
        dailies = new DailyTracker(dataManager, log);
        mailWatcher = new MailWatcher(addonLifecycle, gameGui);
        var facts = new FunFacts(assets, log);
        var logPath = Path.Combine(pluginInterface.ConfigDirectory.FullName, "bosslog.csv");
        radar = new BossRadar(configuration, objectTable, dataManager, clientState, log, logPath);
        var tips = new MechanicTips(Path.Combine(assets, "mechanics.json"), log);
        memory = new BossMemory(configuration, radar, objectTable, condition, clientState, tips, Path.Combine(pluginInterface.ConfigDirectory.FullName, "learned"), log);
        engine = new AlertEngine(configuration, objectTable, partyList, dataManager, condition, facts, clientState, dailies, mailWatcher, radar, tips, memory);
        hud = new HudLocator(gameGui);
        chocobo = new ChocoboSkin(configuration, buddyList, objectTable, clientState, condition, gameGui, framework, interop, log);
        // By number, not by name: looking it up by its English name found nothing on some players' games.
        const uint RoadSparrow = 247;  // the minion
        const int SparrowLook = 1789;  // and the model it wears
        chocobo.SparrowId = RoadSparrow;
        chocobo.SparrowModel = dataManager.GetExcelSheet<Lumina.Excel.Sheets.Companion>().TryGetRow(RoadSparrow, out var sparrow)
                               && sparrow.Model.RowId != 0 ? (int)sparrow.Model.RowId : SparrowLook;
        combatVoice = new CombatVoice(configuration, objectTable, dataManager, condition, chocobo, radar);
        companionHud = new CompanionHud(assets, textureProvider, gameGui, addonLifecycle, framework, chocobo);
        this.namePlateGui = namePlateGui;
        namePlateGui.OnNamePlateUpdate += OnNamePlates;

        configWindow = new ConfigWindow(configuration, () => pluginInterface.SavePluginConfig(configuration), dailies, () =>
        {
            memory.ForgetAll();
            Say(Loc.Get("forget_done"));
        });
        var penumbraMod = penumbra = new PenumbraMod(pluginInterface, dataManager, configuration);
        chocobo.RedrawModel = penumbraMod.Redraw;
        chocobo.ShowsFairy = penumbraMod.ShowsFairy;
        remoteFairies = new RemoteFairies(configuration, objectTable, clientState, condition, gameGui, framework, chocobo, penumbraMod,
            owner => new FairyRenderer(configuration, assets, textureProvider, gameGui, objectTable, condition) { Owner = owner });
        configWindow.Penumbra = penumbraMod;
        configWindow.Others = remoteFairies;
        configWindow.OnFramework = action => framework.RunOnFrameworkThread(action);
        windowSystem.AddWindow(configWindow);


        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = Loc.Get("cmd_help"),
        });

        commandManager.AddHandler(FactCommandName, new CommandInfo(OnFactCommand)
        {
            HelpMessage = Loc.Get("cmd_fact_help"),
        });

        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        pluginInterface.UiBuilder.OpenMainUi += ToggleConfig;
    }

    private void ToggleConfig() => configWindow.Toggle();

    private void Say(string text) => chatGui.Print($"[{configuration.DisplayName}] {text}");

    /// <summary>Object index of each hidden minion, and what its name plate should say.</summary>
    private Dictionary<int, string> MinionPlates()
    {
        var plates = remoteFairies.MinionPlates.ToDictionary(p => p.Index, p => p.Name);
        var (index, replaced) = chocobo.Minion;
        if (index >= 0)
            plates[index] = replaced ? configuration.DisplayName : string.Empty;
        return plates;
    }

    /// <summary>The chocobo's (or minion's) name over its head becomes hers.</summary>
    private void OnNamePlates(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        var minions = shownPlates.Length > 0 ? MinionPlates() : null;
        if (chocobo.HiddenId == 0 && minions == null)
            return;

        foreach (var handler in handlers)
        {
            if (handler.GameObject is not { } obj)
                continue;

            if (chocobo.HiddenId != 0 && obj.EntityId == chocobo.HiddenId)
                handler.Name = configuration.DisplayName;
            else if (minions != null && minions.TryGetValue(obj.ObjectIndex, out var name))
                handler.Name = name;
        }
    }

    private void Draw()
    {
        var dt = Math.Min(ImGui.GetIO().DeltaTime, 0.05f);

        windowSystem.Draw();
        configWindow.Dialogs.Draw();

        // PvP: the fairy is switched off (PvP features will come later).
        if (clientState.IsPvP)
        {
            if (!wasPvP)
            {
                fairy.Suspend();
                engine.Reset();
                perch = HudPerch.None;
                wasPvP = true;
            }

            return;
        }

        wasPvP = false;

        radar.InDuty = condition[ConditionFlag.BoundByDuty];
        radar.Update(dt); // reads the fight; it also tells us whether we are in a boss fight

        if (configuration.BossHelperEnabled && configuration.LearningEnabled)
            memory.Update(dt);
        else
            memory.Cancel();

        if (combatVoice.Active)
        {
            // In combat as the chocobo, the four combat messages are the only ones.
            perch = HudPerch.None;
            if (combatVoice.Update(dt) is { } line)
            {
                if (line.Sound)
                    audio.Play();
                fairy.Speak(line.Text, configuration.SpeechSeconds);
            }
        }
        else
        {
            chocobo.TakeUsedAction();
            var alert = engine.Update(dt);
            if (alert != null)
                Raise(alert);
        }

        var namePlate = (chocobo.HiddenId, configuration.DisplayName);
        var plates = string.Join('|', MinionPlates().Select(p => $"{p.Key}:{p.Value}"));
        if (namePlate != shownNamePlate || plates != shownPlates)
        {
            shownNamePlate = namePlate;
            shownPlates = plates;
            namePlateGui.RequestRedraw();
        }

        companionHud.Draw(configuration.DisplayName);

        UpdatePerch(dt);
        fairy.CompanionAnchor = chocobo.Position ?? chocobo.MinionPosition;
        fairy.AtMinion = chocobo.Position == null && chocobo.MinionPosition != null;
        fairy.CompanionCasting = chocobo.IsCasting;
        chocobo.Use3D = remoteFairies.OwnModActive && penumbra.HasModel;
        fairy.Model3D = fairy.CompanionAnchor != null; // with a chocobo or minion out, the 2D fairy is never drawn
        if (chocobo.TakeSupport())
            fairy.Circle();
        if (chocobo.TakeAttack() is { } enemy)
            fairy.Lunge(enemy);
        fairy.Draw(dt);
        chocobo.ModelOffset = fairy.ModelOffset;
        penumbra.ChocoboOut = chocobo.Out;
        remoteFairies.Draw(dt);
    }

    /// <summary>"Hey!" sound + bubble, then the actual message.</summary>
    private void Raise(Alert alert)
    {
        audio.Play();
        fairy.Announce(alert.Text, configuration.SpeechSeconds, alert.Perch != HudPerch.None, alert.Urgent);
        perch = alert.Perch;
        perchName = alert.PerchName;
        perchNames = alert.PerchNames;
        perchRefresh = 0f;
    }

    /// <summary>While an alert that points at something on the HUD is active, keep telling the fairy where it is.</summary>
    private void UpdatePerch(float dt)
    {
        if (perch == HudPerch.None)
            return;

        if (!fairy.IsPerchActive)
        {
            perch = HudPerch.None;
            fairy.SetPerch(null);
            return;
        }

        perchRefresh -= dt;
        if (perchRefresh > 0f)
            return;
        perchRefresh = 0.25f;

        var player = objectTable.LocalPlayer;
        if (player == null)
            return;

        // If the target is not found this frame, she simply stays where she was.
        switch (perch)
        {
            case HudPerch.PartyMember:
            {
                // One name: next to it. Several: next to the middle of those names in the party list.
                var wanted = perchNames is { Count: > 1 } ? perchNames : (perchName != null ? new[] { perchName } : Array.Empty<string>());
                var sum = Vector2.Zero;
                var width = 0f;
                var found = 0;
                foreach (var name in wanted)
                {
                    if (!hud.TryLocatePartyMember(name, out var nameCenter, out var nameSize))
                        continue;
                    sum += nameCenter;
                    width = MathF.Max(width, nameSize.X);
                    found++;
                }

                if (found > 0)
                    fairy.SetPerch(sum / found, new Vector2(width, 0f), beside: true);
                break;
            }

            case HudPerch.Hp:
            case HudPerch.Mp:
            {
                var isHp = perch == HudPerch.Hp;
                var value = isHp ? player.CurrentHp : player.CurrentMp;
                if (hud.TryLocate(value, !isHp, out var center))
                    fairy.SetPerch(center);
                break;
            }
        }
    }

    private void OnFactCommand(string command, string args)
    {
        if (clientState.IsPvP)
        {
            Say(Loc.Get("pvp_off"));
            return;
        }

        if (objectTable.LocalPlayer == null || !engine.MakeFactAlert(out var alert))
        {
            Say(Loc.Get("no_facts"));
            return;
        }

        Raise(alert);
    }

    private void OnCommand(string command, string args)
    {
        var parts = args.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            ToggleConfig();
            return;
        }

        switch (parts[0])
        {
            case "status":
                PrintStatus();
                break;
            case "test":
                RunTest(parts.Length > 1 ? parts[1] : string.Empty);
                break;
            case "roulettes":
                PrintRoulettes();
                break;
            case "mail":
                PrintMail();
                break;
            case "record":
                ToggleRecording();
                break;
            case "boss":
                ToggleForceBoss();
                break;
            default:
                Say(Loc.Get("cmd_usage"));
                break;
        }
    }

    private string RoleName(int role) => role switch
    {
        1 => Loc.Get("role_tank"),
        2 => Loc.Get("role_melee"),
        3 => Loc.Get("role_ranged"),
        4 => Loc.Get("role_healer"),
        _ => Loc.Get("role_none"),
    };

    private static string YesNo(bool value) => Loc.Get(value ? "yes" : "no");

    private void PrintStatus()
    {
        var player = objectTable.LocalPlayer;
        if (player == null || !engine.TryGetProfile(out var me))
        {
            Say(Loc.Get("no_char"));
            return;
        }

        Say(Loc.Get("status_hello", me.FirstName, me.JobName, me.JobAbbreviation, RoleName(me.Role)));

        Say(Loc.Get("status_learned", memory.KnownBossCount));
        Say($"Radar: cast position field = {BossRadar.CastLocationFieldName}");
        var pendingDailies = engine.PendingDailies();
        Say(Loc.Get("status_daily", pendingDailies.Count == 0 ? Loc.Get("none_word") : string.Join(", ", pendingDailies)));

        var use = engine.CurrentTerritoryUse();
        Say(Loc.Get("status_area", use == uint.MaxValue ? "?" : use.ToString(), YesNo(engine.IsInSafeArea())));
        Say(Loc.Get("status_timer", (engine.SafeSeconds / 60f).ToString("0.0")));

        var pvp = clientState.IsPvP ? Loc.Get("pvp_on") : Loc.Get("no");
        Say(Loc.Get("status_vitals", player.CurrentHp, player.MaxHp, player.CurrentMp, player.MaxMp));
        Say(Loc.Get("status_group", partyList.Length, pvp, YesNo(condition[ConditionFlag.InCombat])));
        Say(Loc.Get("status_boss", YesNo(radar.InBossFight), radar.Boss?.Name ?? "-"));
        if (radar.LastError.Length > 0)
            Say("Radar: " + radar.LastError);
    }

    private void PrintRoulettes()
    {
        var chosen = configuration.DailyRouletteIds != null ? new HashSet<uint>(configuration.DailyRouletteIds) : dailies.DefaultIds();
        if (dailies.Roulettes.Count == 0)
        {
            Say(Loc.Get("roulettes_fail"));
            return;
        }

        foreach (var r in dailies.Roulettes)
        {
            var state = Loc.Get(dailies.IsComplete(r.Id) ? "done_today" : "pending_word");
            var tracked = chosen.Contains(r.Id) ? Loc.Get("tracked_tag") : string.Empty;
            Say($"{r.Id}: {r.Name} - {state}{tracked}");
        }
    }

    private void ToggleRecording()
    {
        radar.SetRecording(!radar.Recording);
        Say(radar.Recording ? Loc.Get("record_on", radar.LogPath) : Loc.Get("record_off"));
    }

    /// <summary>Escape hatch: if she does not recognise a boss fight, this makes every fight count as one.</summary>
    private void ToggleForceBoss()
    {
        radar.ForceBossFight = !radar.ForceBossFight;
        Say(Loc.Get(radar.ForceBossFight ? "boss_force_on" : "boss_force_off"));
    }

    private void PrintMail()
    {
        var seen = mailWatcher.Describe();
        if (seen.Count == 0)
        {
            Say(Loc.Get("mail_none_seen"));
        }
        else
        {
            foreach (var (name, visible) in seen)
                Say($"HUD: {name} - {Loc.Get(visible ? "visible_word" : "hidden_word")}");
        }

        Say(Loc.Get("mail_guess", YesNo(mailWatcher.HasUnreadMail())));
    }

    private void RunTest(string what)
    {
        if (clientState.IsPvP)
        {
            Say(Loc.Get("pvp_off"));
            return;
        }

        if (!engine.TryGetProfile(out var me))
        {
            Say(Loc.Get("no_char"));
            return;
        }

        // For the healer test, point at a real party member (so you can see her fly to the party list).
        var allies = new List<string>();
        foreach (var member in partyList)
        {
            var name = member.Name.TextValue;
            if (name != me.FullName && allies.Count < 3)
                allies.Add(name);
        }

        var ally = allies.Count > 0 ? allies[0] : null;

        var samplePending = engine.PendingDailies();
        if (samplePending.Count == 0)
            samplePending = new List<string> { "Leveling", "Trials", "Main Scenario" }; // nothing pending: show a sample

        Alert? alert = what switch
        {
            "hp" => new Alert(AlertKind.Test, Loc.Get("hp_low", me.FirstName), 70, HudPerch.Hp, 4.5f),
            "mp" => new Alert(AlertKind.Test, Loc.Get("mp_low", me.FirstName), 40, HudPerch.Mp, 4.5f),
            "heal" when allies.Count > 1 => new Alert(AlertKind.Test, Loc.Get("ally_heal_many", AlertEngine.JoinNames(allies)), 62, HudPerch.PartyMember, 4f, allies[0], false, allies),
            "heal" => new Alert(
                AlertKind.Test,
                Loc.Get("ally_heal", ally != null ? AlertEngine.FirstName(ally) : "Fulano"),
                60,
                ally != null ? HudPerch.PartyMember : HudPerch.None,
                3.5f,
                ally),
            "support" => engine.MakeSupportAlert(me.FirstName),
            "tank" => new Alert(AlertKind.Test, Loc.Get("allies_hurt", me.FirstName), 50, HudPerch.None, 4f),
            "boss" => new Alert(AlertKind.Test, Loc.Get("boss_cast_tip", "Boss", "Devastating Blow", Loc.Get("tip_line")), 80, HudPerch.None, 5f),
            "danger" => new Alert(AlertKind.Test, Loc.Get("danger_now", me.FirstName, Loc.Get("adv_line")), 100, HudPerch.None, 4f, null, true),
            "fact" => engine.MakeFactAlert(out var fact) ? fact : null,
            "daily" => engine.MakeDailyAlert(me.FirstName, samplePending),
            "mail" => engine.MakeMailAlert(me.FirstName),
            "water" => AlertEngine.MakeHydrationAlert(),
            _ => null,
        };

        if (alert == null)
        {
            Say(Loc.Get("test_usage"));
            return;
        }

        Raise(alert);
    }

    public void Dispose()
    {
        pluginInterface.UiBuilder.Draw -= Draw;
        pluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        pluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
        commandManager.RemoveHandler(CommandName);
        commandManager.RemoveHandler(FactCommandName);
        windowSystem.RemoveAllWindows();
        namePlateGui.OnNamePlateUpdate -= OnNamePlates;
        remoteFairies.Dispose();
        companionHud.Dispose();
        chocobo.Dispose();
        namePlateGui.RequestRedraw();
        audio.Dispose();
        mailWatcher.Dispose();
    }
}
