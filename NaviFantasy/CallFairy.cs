using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace NaviFantasy;

/// <summary>A friend who was seen carrying the mod.</summary>
[Serializable]
public sealed class FairyContact
{
    public string Name { get; set; } = string.Empty;
    public string World { get; set; } = string.Empty;
    public string Fairy { get; set; } = string.Empty;
}

/// <summary>
/// "Call Fairy": a short message to a friend, carried by an ordinary /tell that starts with a marker. The friend's Navi
/// Fantasy hides that tell and has the fairy say it. Only sent when the button is clicked, and only accepted from
/// friends who were seen carrying the mod.
/// </summary>
public sealed unsafe class CallFairy : IDisposable
{
    public const int MaxLength = 100; // with the sender's name it still fits the two lines of the bubble
    private const string Marker = "[NaviFantasy] ";
    private const int MaxWaiting = 3;
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    private readonly Configuration config;
    private readonly IChatGui chatGui;
    private readonly Action save;
    private readonly Queue<(string Sender, string Text)> waiting = new();
    private DateTime lastSent;
    private (string Player, string Text)? unconfirmed;

    public CallFairy(Configuration config, IChatGui chatGui, Action save)
    {
        this.config = config;
        this.chatGui = chatGui;
        this.save = save;
        chatGui.ChatMessage += OnChat;
    }

    /// <summary>Loc key telling what happened to the last message.</summary>
    public string Status { get; private set; } = string.Empty;

    public bool CanSend => DateTime.UtcNow - lastSent >= Cooldown;

    /// <summary>Remembers a friend who carries the mod (and keeps the fairy's name up to date).</summary>
    public void Remember(string name, string world, string fairy)
    {
        if (name.Length == 0 || world.Length == 0)
            return;

        var contact = Find(name, world);
        if (contact == null)
            config.Contacts.Add(contact = new FairyContact { Name = name, World = world });
        else if (contact.Fairy == fairy)
            return;

        contact.Fairy = fairy;
        save();
    }

    public void Forget(FairyContact contact)
    {
        config.Contacts.Remove(contact);
        save();
    }

    private FairyContact? Find(string name, string world)
        => config.Contacts.FirstOrDefault(c => c.Name == name && c.World == world);

    /// <summary>Line breaks and &lt;placeholders&gt; never reach the chat box.</summary>
    private static string Clean(string text)
        => new string(text.Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();

    /// <summary>Framework thread only.</summary>
    public void Send(FairyContact contact, string text)
    {
        text = Clean(text);
        if (text.Length is 0 or > MaxLength || !CanSend)
            return;

        lastSent = DateTime.UtcNow;
        unconfirmed = ($"{contact.Name}@{contact.World}", text);
        Status = "call_sending";

        var line = Utf8String.FromString($"/tell {contact.Name}@{contact.World} {Marker}{text}");
        UIModule.Instance()->ProcessChatBoxEntry(line);
        line->Dtor(true);
    }

    private void OnChat(IHandleableChatMessage message)
    {
        if (message.LogKind != XivChatType.TellIncoming && message.LogKind != XivChatType.TellOutgoing)
            return;

        var body = message.Message.TextValue;
        if (!body.StartsWith(Marker, StringComparison.Ordinal))
            return;

        // Our own message echoed back: it went through. Show it in a tidier way.
        if (message.LogKind == XivChatType.TellOutgoing)
        {
            if (unconfirmed is not { } sent || Clean(body[Marker.Length..]) != sent.Text)
                return;

            unconfirmed = null;
            Status = "call_sent";
            message.PreventOriginal();
            chatGui.Print($"[NaviFantasy] {Loc.Get("call_out", sent.Player, sent.Text)}");
            return;
        }

        if (!config.ReceiveCalls || waiting.Count >= MaxWaiting)
            return;

        // Anyone else stays an ordinary tell.
        var sender = message.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        if (sender == null || Find(sender.PlayerName, sender.World.Value.Name.ExtractText()) == null)
            return;

        var text = Clean(body[Marker.Length..]);
        if (text.Length == 0)
            return;

        waiting.Enqueue((sender.PlayerName, text.Length > MaxLength ? text[..MaxLength] : text));
        message.PreventOriginal();
    }

    /// <summary>The next message for the fairy to say, if any.</summary>
    public string? Next() => waiting.TryDequeue(out var call) ? Loc.Get("call_heard", call.Sender, call.Text) : null;

    public void Dispose() => chatGui.ChatMessage -= OnChat;
}
