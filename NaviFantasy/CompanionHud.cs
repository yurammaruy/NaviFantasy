using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace NaviFantasy;

/// <summary>
/// Her own bar in the place of the chocobo's entry of the party list: same spot, about the same size,
/// with her name. The game's entry is made transparent (its status icons stay).
/// </summary>
public sealed unsafe class CompanionHud : IDisposable
{
    private const string PartyList = "_PartyList";
    private const float Width = 270f;              // at HUD scale 100%
    private const float Aspect = 2133f / 375f;     // of the art
    private const float SlotLeft = 0.2044f;        // where the HP slot starts and ends in the art
    private const float SlotRight = 0.7567f;

    private readonly IGameGui gameGui;
    private readonly IAddonLifecycle lifecycle;
    private readonly IFramework framework;
    private readonly ChocoboSkin chocobo;
    private readonly ISharedImmediateTexture frame;
    private readonly ISharedImmediateTexture fill;
    private readonly Dictionary<int, byte> hidden = new(); // original alpha of the game nodes we made transparent
    private bool barReady;

    public CompanionHud(string assetsDir, ITextureProvider textureProvider, IGameGui gameGui, IAddonLifecycle lifecycle,
        IFramework framework, ChocoboSkin chocobo)
    {
        this.gameGui = gameGui;
        this.lifecycle = lifecycle;
        this.framework = framework;
        this.chocobo = chocobo;
        frame = textureProvider.GetFromFile(Path.Combine(assetsDir, "hud_frame.png"));
        fill = textureProvider.GetFromFile(Path.Combine(assetsDir, "hud_fill.png"));
        lifecycle.RegisterListener(AddonEvent.PreDraw, PartyList, OnPreDraw);
    }

    private AddonPartyList* Addon => (AddonPartyList*)gameGui.GetAddonByName(PartyList).Address;

    private void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        var addon = Addon;
        if (addon == null)
            return;

        // Only hide the game's entry when ours can really be drawn.
        if (chocobo.Companion != null && barReady)
            Hide(addon);
        else
            Restore(addon);
    }

    private static void Nodes(AddonPartyList* addon, Span<nint> nodes)
    {
        ref var entry = ref addon->Chocobo;
        nodes[0] = (nint)entry.ClassJobIcon;
        nodes[1] = (nint)entry.Name;
        nodes[2] = (nint)entry.NameAndBarsContainer;
        nodes[3] = (nint)entry.GroupSlotIndicator;
        nodes[4] = (nint)entry.IconBottomLeftText;
    }

    private void Hide(AddonPartyList* addon)
    {
        Span<nint> nodes = stackalloc nint[5];
        Nodes(addon, nodes);
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = (AtkResNode*)nodes[i];
            if (node == null || node->Color.A == 0)
                continue;

            hidden[i] = node->Color.A;
            node->Color.A = 0;
        }
    }

    private void Restore(AddonPartyList* addon)
    {
        if (hidden.Count == 0 || addon == null)
            return;

        Span<nint> nodes = stackalloc nint[5];
        Nodes(addon, nodes);
        foreach (var (index, alpha) in hidden)
        {
            var node = (AtkResNode*)nodes[index];
            if (node != null)
                node->Color.A = alpha;
        }

        hidden.Clear();
    }

    public void Draw(string fairyName)
    {
        barReady = false;
        if (chocobo.Companion is not IBattleChara companion || companion.MaxHp == 0)
            return;
        if (!frame.TryGetWrap(out var frameTexture, out _) || frameTexture == null)
            return;
        if (!fill.TryGetWrap(out var fillTexture, out _) || fillTexture == null)
            return;

        var addon = Addon;
        if (addon == null || !((AtkUnitBase*)addon)->IsVisible)
            return;

        var icon = (AtkResNode*)addon->Chocobo.ClassJobIcon;
        if (icon == null)
            return;

        var scale = ((AtkUnitBase*)addon)->Scale;
        var size = new Vector2(Width, Width / Aspect) * scale;
        var min = ImGui.GetMainViewport().Pos
            + new Vector2(icon->ScreenX - 4f * scale, icon->ScreenY + icon->Height * scale * 0.5f - size.Y * 0.5f);
        barReady = true;

        var ratio = Math.Clamp(companion.CurrentHp / (float)companion.MaxHp, 0f, 1f);
        var right = SlotLeft + (SlotRight - SlotLeft) * ratio;
        var dl = ImGui.GetBackgroundDrawList();
        dl.AddImage(frameTexture.Handle, min, min + size);
        dl.AddImage(fillTexture.Handle, min, min + new Vector2(size.X * right, size.Y), Vector2.Zero, new Vector2(right, 1f));

        Text(dl, $"{fairyName}  Lv{companion.Level}", min + size * new Vector2(0.225f, 0.48f), size.Y * 0.29f, 0f);
        var left = (int)MathF.Max(0f, UIState.Instance()->Buddy.CompanionInfo.TimeLeft);
        Text(dl, $"{left / 60}:{left % 60:00}", min + size * new Vector2(0.80f, 0.48f), size.Y * 0.25f, 1f);
        Text(dl, companion.CurrentHp.ToString(), min + size * new Vector2(0.49f, 0.70f), size.Y * 0.24f, 0.5f);
    }

    /// <summary>Text with a dark outline, vertically centred on <paramref name="at"/>; align 0 = left, 1 = right.</summary>
    private static void Text(ImDrawListPtr dl, string text, Vector2 at, float fontSize, float align)
    {
        var font = ImGui.GetFont();
        var measured = ImGui.CalcTextSize(text) * (fontSize / ImGui.GetFontSize());
        var pos = at - new Vector2(measured.X * align, measured.Y * 0.5f);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (x != 0 || y != 0)
                dl.AddText(font, fontSize, pos + new Vector2(x, y), 0xE0000000, text);
        }

        dl.AddText(font, fontSize, pos, 0xFFFFFFFF, text);
    }

    public void Dispose()
    {
        lifecycle.UnregisterListener(OnPreDraw);
        framework.RunOnFrameworkThread(() => Restore(Addon)).Wait(1000);
    }
}
