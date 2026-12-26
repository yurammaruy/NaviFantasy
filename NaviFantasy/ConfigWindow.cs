using System;
using System.Numerics;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;

namespace NaviFantasy;

public sealed class ConfigWindow : Window
{
    public const float MinScale = 0.1f;
    public const float MaxScale = 3.0f;

    private readonly Configuration config;
    private readonly Action save;
    private readonly DailyTracker tracker;
    private readonly Action forgetAll;
    private bool forgetArmed;

    public ConfigWindow(Configuration config, Action save, DailyTracker tracker, Action forgetAll)
        : base("Navi Fantasy###NaviFantasyConfig", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.config = config;
        this.save = save;
        this.tracker = tracker;
        this.forgetAll = forgetAll;
    }

    public override void Draw()
    {
        if (!ImGui.BeginTabBar("##navitabs"))
            return;

        if (ImGui.BeginTabItem(Loc.Get("tab_general") + "###tabgeneral"))
        {
            DrawGeneral();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(Loc.Get("tab_boss") + "###tabboss"))
        {
            DrawBoss();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(Loc.Get("tab_name") + "###tabname"))
        {
            DrawFairy();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Call Fairy###tabcall"))
        {
            DrawCall();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Arcadia###tabarcadia"))
        {
            DrawArcadia();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    // ------------------------------------------------------------------ Call Fairy

    private string callContact = string.Empty; // "Name@World" of the chosen friend
    private string callText = string.Empty;

    private void DrawCall()
    {
        if (Calls == null)
            return;

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 420f);
        Toggle("call_receive", config.ReceiveCalls, v => config.ReceiveCalls = v, "callreceive");
        ImGui.TextDisabled(Loc.Get("call_note"));
        ImGui.Separator();

        if (config.Contacts.Count == 0)
        {
            ImGui.TextDisabled(Loc.Get("call_none"));
            ImGui.PopTextWrapPos();
            return;
        }

        static string Id(FairyContact c) => $"{c.Name}@{c.World}";
        static string Label(FairyContact c) => $"{c.Name} @ {c.World} ({c.Fairy})";

        var chosen = config.Contacts.Find(c => Id(c) == callContact);
        ImGui.SetNextItemWidth(320f);
        if (ImGui.BeginCombo($"{Loc.Get("call_friend")}##callfriend", chosen == null ? "-" : Label(chosen)))
        {
            foreach (var contact in config.Contacts)
            {
                if (ImGui.Selectable(Label(contact), contact == chosen))
                    callContact = Id(contact);
            }

            ImGui.EndCombo();
        }

        ImGui.SetNextItemWidth(320f);
        ImGui.InputText($"{Loc.Get("call_message")}##calltext", ref callText, 400);
        var length = callText.Trim().Length;
        ImGui.TextDisabled($"{length}/{CallFairy.MaxLength}");

        ImGui.BeginDisabled(chosen == null || length == 0 || length > CallFairy.MaxLength || !Calls.CanSend);
        if (ImGui.Button($"{Loc.Get("call_send")}##callsend") && chosen != null)
        {
            var (to, text) = (chosen, callText);
            OnFramework(() => Calls.Send(to, text));
            callText = string.Empty;
        }

        ImGui.EndDisabled();

        if (chosen != null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"{Loc.Get("call_remove")}##callremove"))
                Calls.Forget(chosen);
        }

        if (Calls.Status.Length > 0)
            ImGui.TextDisabled(Loc.Get(Calls.Status));
        ImGui.PopTextWrapPos();
    }

    // ------------------------------------------------------------------ Arcadia

    private void DrawArcadia()
    {
        if (Others == null)
            return;

        if (!config.ShowOtherFairies || Others.Count == 0)
        {
            ImGui.TextDisabled(Loc.Get(config.ShowOtherFairies ? "arc_empty" : "arc_off"));
            return;
        }

        foreach (var (player, fairy) in Others.List)
        {
            ImGui.TextUnformatted(player);
            ImGui.SameLine(200f);
            ImGui.TextUnformatted(fairy);
        }
    }

    private void Toggle(string labelKey, bool current, Action<bool> set, string id)
    {
        var value = current;
        if (ImGui.Checkbox($"{Loc.Get(labelKey)}##{id}", ref value))
        {
            set(value);
            save();
        }
    }

    /// <summary>Rewrites the installed Penumbra mod (if there is one) with the current look.</summary>
    private void UpdateMod()
    {
        if (Penumbra == null || config.PenumbraModPath.Length == 0)
            return;

        OnFramework(() =>
        {
            penumbraStatus = Penumbra.Apply();
            save();
        });
    }

    private void IntSlider(string labelKey, int current, int min, int max, string format, Action<int> set, string id)
    {
        var value = current;
        ImGui.SetNextItemWidth(260f);
        if (ImGui.SliderInt($"{Loc.Get(labelKey)}##{id}", ref value, min, max, format))
            set(value);
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();
    }

    // ------------------------------------------------------------------ general

    private void DrawGeneral()
    {
        // ---- language
        if (ImGui.BeginCombo(Loc.Get("cfg_language"), Loc.NativeName(config.Language)))
        {
            foreach (var language in Loc.All)
            {
                if (!ImGui.Selectable(Loc.NativeName(language), language == config.Language))
                    continue;

                config.Language = language;
                Loc.Current = language;
                save();
            }

            ImGui.EndCombo();
        }

        ImGui.Separator();

        // ---- size
        var scale = config.Scale;
        ImGui.SetNextItemWidth(260f);
        if (ImGui.SliderFloat($"{Loc.Get("cfg_size")}##size", ref scale, MinScale, MaxScale, "%.2fx"))
            config.Scale = Math.Clamp(scale, MinScale, MaxScale);
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        IntSlider("cfg_volume", config.Volume, Configuration.MinVolume, 100, "%d%%", v => config.Volume = v, "volume");
        IntSlider("cfg_speech", config.SpeechSeconds, 3, 10, "%d s", v => config.SpeechSeconds = Math.Clamp(v, 3, 10), "speech");

        Toggle("cfg_chocobo", config.ChocoboAsNavi, v =>
        {
            config.ChocoboAsNavi = v;
            UpdateMod();
        }, "chocobo");
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 420f);
        ImGui.TextDisabled(Loc.Get("cfg_chocobo_note"));
        ImGui.PopTextWrapPos();

        ImGui.Separator();

        // ---- thresholds
        IntSlider("cfg_hp", config.HpAlertPercent, 5, 95, "%d%%", v => config.HpAlertPercent = v, "hp");
        IntSlider("cfg_mp", config.MpAlertPercent, 5, 95, "%d%%", v => config.MpAlertPercent = v, "mp");
        IntSlider("cfg_ally", config.AllyHealPercent, 5, 95, "%d%%", v => config.AllyHealPercent = v, "ally");

        ImGui.Separator();

        // ---- reminders
        Toggle("cfg_dailies", config.RemindDailies, v => config.RemindDailies = v, "dailies");

        if (config.RemindDailies && ImGui.CollapsingHeader($"{Loc.Get("cfg_roulettes")}##roulettes"))
        {
            var chosen = new HashSet<uint>(config.DailyRouletteIds ?? new List<uint>(tracker.DefaultIds()));
            foreach (var roulette in tracker.Roulettes)
            {
                var on = chosen.Contains(roulette.Id);
                if (!ImGui.Checkbox($"{roulette.Name}##roulette{roulette.Id}", ref on))
                    continue;

                if (on) chosen.Add(roulette.Id);
                else chosen.Remove(roulette.Id);
                config.DailyRouletteIds = new List<uint>(chosen);
                save();
            }
        }

        Toggle("cfg_tips_bossonly", config.TipsOnlyAgainstBosses, v => config.TipsOnlyAgainstBosses = v, "tipsbossonly");
        Toggle("cfg_combat_bossonly", config.CombatAlertsOnlyInBossFights, v => config.CombatAlertsOnlyInBossFights = v, "combatbossonly");
        Toggle("cfg_support", config.SupportMessages, v => config.SupportMessages = v, "support");
        Toggle("cfg_mail", config.RemindMail, v => config.RemindMail = v, "mail");
        Toggle("cfg_water", config.RemindHydration, v => config.RemindHydration = v, "water");
    }

    // ------------------------------------------------------------------ fairy

    private void DrawFairy()
    {
        var name = config.FairyName;
        ImGui.SetNextItemWidth(260f);
        if (ImGui.InputText($"{Loc.Get("cfg_name")}##fairyname", ref name, 24))
            config.FairyName = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            save();
            UpdateMod();
        }

        ImGui.TextDisabled(Loc.Get("cfg_name_note"));

        ImGui.Separator();
        DrawColor();

        ImGui.Separator();
        DrawPenumbra();
    }

    private string hexInput = string.Empty; // what is in the hex box while it is being typed in
    private bool hexEditing;

    private void DrawColor()
    {
        ImGui.TextUnformatted(Loc.Get("cfg_color"));

        if (!FairyColor.TryParse(config.ColorHex, out var color))
            FairyColor.TryParse(FairyColor.Original, out color);
        var r = (int)MathF.Round(color.X * 255f);
        var g = (int)MathF.Round(color.Y * 255f);
        var b = (int)MathF.Round(color.Z * 255f);

        var changed = ChannelSlider("R", ref r, new Vector4(0.55f, 0.12f, 0.12f, 1f));
        changed |= ChannelSlider("G", ref g, new Vector4(0.10f, 0.45f, 0.15f, 1f));
        changed |= ChannelSlider("B", ref b, new Vector4(0.12f, 0.22f, 0.60f, 1f));
        if (changed)
        {
            config.ColorHex = FairyColor.ToHex(r, g, b);
            hexEditing = false;
        }

        // The box follows the sliders, except while the user is typing in it.
        if (!hexEditing)
            hexInput = FairyColor.ToHex(r, g, b);

        ImGui.SetNextItemWidth(120f);
        if (ImGui.InputText("Hex##fairyhex", ref hexInput, 7) && FairyColor.TryParse(hexInput, out var typed))
            config.ColorHex = FairyColor.ToHex((int)MathF.Round(typed.X * 255f), (int)MathF.Round(typed.Y * 255f), (int)MathF.Round(typed.Z * 255f));
        hexEditing = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.Get("cfg_default")}##fairycolor"))
        {
            config.ColorHex = string.Empty;
            hexEditing = false;
            save();
        }
    }

    /// <summary>Set by the plugin: the Penumbra mod and the other players' fairies.</summary>
    public PenumbraMod? Penumbra { get; set; }
    public RemoteFairies? Others { get; set; }
    public CallFairy? Calls { get; set; }
    public Action<Action> OnFramework { get; set; } = action => action();

    private (string Key, string Arg) penumbraStatus = (string.Empty, string.Empty);
    private bool showTutorial;
    private string diagnosis = string.Empty;

    /// <summary>The folder picker; the plugin draws it every frame.</summary>
    public FileDialogManager Dialogs { get; } = new();

    private void DrawPenumbra()
    {
        if (Penumbra == null || Others == null)
            return;

        ImGui.TextUnformatted("Penumbra");
        Toggle("pen_enable", config.ShowOtherFairies, v => config.ShowOtherFairies = v, "others");

        if (ImGui.Button($"{Loc.Get("pen_create")}##pencreate"))
        {
            Dialogs.OpenFolderDialog(Loc.Get("pen_pick"), (ok, folder) =>
            {
                if (!ok)
                    return;

                OnFramework(() =>
                {
                    penumbraStatus = Penumbra.Create(folder);
                    save();
                });
            }, Penumbra.RootDirectory());
        }

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 420f);
        ImGui.TextDisabled(Loc.Get("pen_howto"));

        var path = config.PenumbraModPath;
        ImGui.SetNextItemWidth(320f);
        if (ImGui.InputText($"{Loc.Get("pen_path")}##penpath", ref path, 260))
            config.PenumbraModPath = path;
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        if (ImGui.Button($"{Loc.Get("pen_apply")}##penapply"))
        {
            OnFramework(() =>
            {
                penumbraStatus = Penumbra.Apply();
                save();
            });
        }

        if (penumbraStatus.Key.Length > 0)
            ImGui.TextUnformatted(Loc.Get(penumbraStatus.Key, penumbraStatus.Arg));

        ImGui.TextDisabled(Loc.Get(Others.OwnModActive ? "pen_own_on" : Others.OwnModDisabled ? "pen_own_disabled" : "pen_own_off"));
        ImGui.TextDisabled(Loc.Get("pen_count", Others.Count));

        // Kept at the very bottom.
        ImGui.Separator();
        if (ImGui.SmallButton("Tutorial##pentutorial"))
            showTutorial = !showTutorial;
        ImGui.SameLine();
        if (ImGui.SmallButton($"{Loc.Get("pen_diagnose")}##pendiagnose"))
            OnFramework(() => diagnosis = Penumbra.Diagnose());
        if (diagnosis.Length > 0)
        {
            if (ImGui.SmallButton($"{Loc.Get("pen_copy")}##pencopy"))
                ImGui.SetClipboardText(diagnosis);
            ImGui.TextUnformatted(diagnosis);
        }

        if (showTutorial)
            ImGui.TextUnformatted(Loc.Get("pen_tutorial"));
        ImGui.PopTextWrapPos();
    }

    private bool ChannelSlider(string label, ref int value, Vector4 background)
    {
        ImGui.PushStyleColor(ImGuiCol.FrameBg, background);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, background);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, background);
        ImGui.SetNextItemWidth(260f);
        var changed = ImGui.SliderInt($"{label}##fairycolor{label}", ref value, 0, 255);
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();
        return changed;
    }

    // ------------------------------------------------------------------ boss fights

    private void DrawBoss()
    {
        Toggle("cfg_boss_master", config.BossHelperEnabled, v => config.BossHelperEnabled = v, "bossmaster");

        ImGui.BeginDisabled(!config.BossHelperEnabled);

        ImGui.Separator();
        Toggle("cfg_alert_upcoming", config.AlertUpcoming, v => config.AlertUpcoming = v, "alertupcoming");
        Toggle("cfg_alert_danger", config.AlertDanger, v => config.AlertDanger = v, "alertdanger");
        Toggle("cfg_alert_raidwide", config.AlertRaidwide, v => config.AlertRaidwide = v, "alertraidwide");
        Toggle("cfg_alert_buster", config.AlertBusters, v => config.AlertBusters = v, "alertbuster");

        ImGui.Separator();
        Toggle("cfg_learning", config.LearningEnabled, v => config.LearningEnabled = v, "learning");
        ImGui.BeginDisabled(!config.LearningEnabled);
        Toggle("cfg_predict", config.LearnedPredictions, v => config.LearnedPredictions = v, "predict");
        ImGui.EndDisabled();

        // Erasing needs two clicks, so it cannot happen by accident.
        if (ImGui.Button((forgetArmed ? Loc.Get("cfg_forget_confirm") : Loc.Get("cfg_forget")) + "##forget"))
        {
            if (forgetArmed)
            {
                forgetAll();
                forgetArmed = false;
            }
            else
            {
                forgetArmed = true;
            }
        }

        ImGui.EndDisabled();

        ImGui.Separator();
        ImGui.TextWrapped(Loc.Get("cfg_boss_note"));
    }
}
