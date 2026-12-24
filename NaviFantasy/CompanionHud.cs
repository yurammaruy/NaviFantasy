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
/// with her name. Everything else of the game's entry is made transparent, and its status icons go under her bar.
/// </summary>
public sealed unsafe class CompanionHud : IDisposable
{
    private const string PartyList = "_PartyList";
    private const float Width = 340f;              // at HUD scale 100%
    private const float Aspect = 2133f / 375f;     // of the art
    private const float SlotLeft = 0.2044f;        // where the HP slot starts and ends in the art
    private const float SlotRight = 0.7567f;
    private const float AboveIcon = 0.38f;         // part of the bar above the middle of the game's job icon
    private const float IconsLeft = 0.21f;         // where the status icons start, under the HP slot

    private readonly IGameGui gameGui;
    private readonly IAddonLifecycle lifecycle;
    private readonly IFramework framework;
    private readonly ChocoboSkin chocobo;
    private readonly ISharedImmediateTexture frame;
    private readonly ISharedImmediateTexture fill;
    private readonly Dictionary<nint, byte> hidden = new();    // original alpha of the game nodes we made transparent
    private readonly Dictionary<nint, Vector2> moved = new();  // original position of the status icons we moved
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

    /// <summary>The status icons of the chocobo's entry, left to right.</summary>
    private static List<nint> StatusNodes(AddonPartyList* addon)
    {
        var icons = new List<nint>();
        foreach (var pointer in addon->Chocobo.StatusIcons)
        {
            var component = (AtkComponentBase*)pointer.Value;
            if (component != null && component->OwnerNode != null)
                icons.Add((nint)component->OwnerNode);
        }

        return icons;
    }

    /// <summary>Every node of the chocobo's entry.</summary>
    private static List<nint> EntryNodes(AddonPartyList* addon)
    {
        var nodes = new List<nint>();
        var entry = addon->Chocobo.PartyMemberComponent;
        if (entry == null || entry->UldManager.NodeList == null)
            return nodes;

        for (var i = 0; i < entry->UldManager.NodeListCount; i++)
        {
            var node = entry->UldManager.NodeList[i];
            if (node != null)
                nodes.Add((nint)node);
        }

        return nodes;
    }

    private void Hide(AddonPartyList* addon)
    {
        // The status icons, and whatever contains them, stay visible.
        var keep = new HashSet<nint>();
        foreach (var icon in StatusNodes(addon))
        {
            for (var node = (AtkResNode*)icon; node != null; node = node->ParentNode)
                keep.Add((nint)node);
        }

        foreach (var address in EntryNodes(addon))
        {
            var node = (AtkResNode*)address;
            if (keep.Contains(address) || node->Color.A == 0)
                continue;

            hidden[address] = node->Color.A;
            node->Color.A = 0;
        }

        MoveIcons(addon);
    }

    /// <summary>Position of a node inside the entry (the sum of its own and its containers').</summary>
    private static Vector2 InEntry(AddonPartyList* addon, AtkResNode* node)
    {
        var entry = addon->Chocobo.PartyMemberComponent;
        var owner = entry == null ? null : (AtkResNode*)entry->OwnerNode;
        var sum = Vector2.Zero;
        for (; node != null && node != owner; node = node->ParentNode)
            sum += new Vector2(node->X, node->Y);
        return sum;
    }

    /// <summary>Puts the status icons in a row right under her bar.</summary>
    private void MoveIcons(AddonPartyList* addon)
    {
        var job = (AtkResNode*)addon->Chocobo.ClassJobIcon;
        var icons = StatusNodes(addon);
        if (job == null || icons.Count == 0)
            return;

        var height = Width / Aspect;
        var jobPosition = InEntry(addon, job);
        var left = jobPosition.X - 4f + Width * IconsLeft;
        var top = jobPosition.Y + job->Height * 0.5f + height * (1f - AboveIcon);

        var x = left;
        foreach (var address in icons)
        {
            var node = (AtkResNode*)address;
            if (!moved.ContainsKey(address))
                moved[address] = new Vector2(node->X, node->Y);

            var target = new Vector2(x, top) - InEntry(addon, node->ParentNode);
            node->SetPositionFloat(target.X, target.Y);
            x += node->Width;
        }
    }

    private void Restore(AddonPartyList* addon)
    {
        if ((hidden.Count == 0 && moved.Count == 0) || addon == null)
            return;

        // Only touch nodes that still exist in the entry.
        foreach (var address in EntryNodes(addon))
        {
            if (hidden.TryGetValue(address, out var alpha))
                ((AtkResNode*)address)->Color.A = alpha;
        }

        foreach (var address in StatusNodes(addon))
        {
            if (moved.TryGetValue(address, out var position))
                ((AtkResNode*)address)->SetPositionFloat(position.X, position.Y);
        }

        hidden.Clear();
        moved.Clear();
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
            + new Vector2(icon->ScreenX - 4f * scale, icon->ScreenY + icon->Height * scale * 0.5f - size.Y * AboveIcon);
        barReady = true;

        var ratio = Math.Clamp(companion.CurrentHp / (float)companion.MaxHp, 0f, 1f);
        var right = SlotLeft + (SlotRight - SlotLeft) * ratio;
        var dl = ImGui.GetBackgroundDrawList();
        dl.AddImage(frameTexture.Handle, min, min + size);
        dl.AddImage(fillTexture.Handle, min, min + new Vector2(size.X * right, size.Y), Vector2.Zero, new Vector2(right, 1f));

        Text(dl, $"{fairyName}  Lv{companion.Level}", min + size * new Vector2(0.225f, 0.48f), size.Y * 0.28f, 0f);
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
