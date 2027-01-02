using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace NaviFantasy;

/// <summary>What a player's fairy looks like, and her name. No messages, no sounds.</summary>
/// <param name="ColorHex">"#RRGGBB", or blank for the original colour.</param>
/// <param name="Chocobo">True if she takes the place of the chocobo companion.</param>
/// <param name="Name">Blank if she was never renamed (or the mod was made by an older version).</param>
public readonly record struct FairyLook(string ColorHex, bool Chocobo, string Name, string Owner, bool Minion);

/// <summary>
/// The "messenger" mod. Penumbra mods only replace game files, so the look is written at the end of a copy of one of the
/// character's own materials. Sync plugins send that file to paired players, whose Navi Fantasy reads it back.
/// </summary>
public sealed class PenumbraMod
{
    public const string ModName = "NaviFantasy Aparencia";
    private const string Magic = "NAVIFY01";
    private const int TagLength = 16; // magic (8) + colour (6) + mode (1) + '\n'

    // The name sits just before the tag, so older versions still find the look at the very end.
    private const string NameMagic = "NVNM";
    private const int NameLength = 64; // magic (4) + up to 60 bytes of UTF-8, padded with zeros

    // And before the name, who made the mod.
    private const string OwnerMagic = "NVID";
    private const int OwnerLength = 16; // magic (4) + id (12)

    private readonly IDataManager dataManager;
    private readonly Configuration config;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly Dictionary<string, (FairyLook? Look, DateTime Read)> cache = new(StringComparer.OrdinalIgnoreCase);

    public PenumbraMod(IDalamudPluginInterface pluginInterface, IDataManager dataManager, Configuration config)
    {
        this.pluginInterface = pluginInterface;
        this.dataManager = dataManager;
        this.config = config;
    }

    /// <summary>Files a character has loaded: actual path -> game paths. Null if Penumbra is not there. Framework thread only.</summary>
    private Dictionary<string, HashSet<string>>? Resources(ushort objectIndex)
    {
        try
        {
            var result = pluginInterface
                .GetIpcSubscriber<ushort[], Dictionary<string, HashSet<string>>?[]>("Penumbra.GetGameObjectResourcePaths.V5")
                .InvokeFunc(new[] { objectIndex });
            return result is { Length: > 0 } ? result[0] : null;
        }
        catch (Exception)
        {
            return null; // Penumbra not installed or not ready
        }
    }

    /// <summary>The fairy that the character at this index carries, if any.</summary>
    public FairyLook? Read(ushort objectIndex, bool self)
    {
        var resources = Resources(objectIndex);
        if (resources == null)
            return null;

        foreach (var path in resources.Keys)
        {
            if (!path.EndsWith(".mtrl", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(path))
                continue;

            // "Nothing there" is only believed for a while: a sync plugin may still be writing the file.
            if (!cache.TryGetValue(path, out var entry) || (entry.Look == null && DateTime.UtcNow - entry.Read > TimeSpan.FromSeconds(10)))
                cache[path] = entry = (ReadTag(path), DateTime.UtcNow);
            var look = entry.Look;
            // Penumbra's default collection also dresses players you are not paired with in YOUR mods: that is not their fairy.
            if (look != null && (self || !IsMine(path, look.Value)))
                return look;
        }

        return null;
    }

    /// <summary>What Penumbra says another character has loaded, and what was made of it. Framework thread only.</summary>
    public string Explain(ushort objectIndex)
    {
        var resources = Resources(objectIndex);
        if (resources == null)
            return "Penumbra: no answer for this player";

        var modded = resources.Keys.Where(Path.IsPathRooted).ToList();
        var materials = modded.Where(p => p.EndsWith(".mtrl", StringComparison.OrdinalIgnoreCase)).ToList();
        var report = new StringBuilder();
        report.AppendLine($"files: {resources.Count}, from mods: {modded.Count}, materials from mods: {materials.Count}");

        var found = 0;
        foreach (var path in materials)
        {
            var look = ReadTag(path);
            if (look == null)
                continue;

            found++;
            var verdict = IsMine(path, look.Value) ? "IGNORED: it is your own mod" : "accepted";
            var name = look.Value.Name.Length > 0 ? look.Value.Name : "(blank)";
            var owner = look.Value.Owner.Length > 0 ? "yes" : "no";
            report.AppendLine($"{Path.GetFileName(path)}: {verdict}, chocobo mode: {look.Value.Chocobo}, minion mode: {look.Value.Minion}, name: {name}, id: {owner}");
        }

        if (found == 0)
            report.AppendLine("no fairy mod among this player's files");
        return report.ToString();
    }

    private bool IsMine(string path, FairyLook look)
        => (look.Owner.Length > 0 && look.Owner == config.ModOwnerId)
           || path.Replace('\\', '/').Contains($"/{ModName}/", StringComparison.OrdinalIgnoreCase); // mods made before the id

    private static string ReadOwner(byte[] material)
    {
        var block = MtrlTag.Read(material, OwnerLength + NameLength + TagLength);
        return block != null && Encoding.ASCII.GetString(block, 0, OwnerMagic.Length) == OwnerMagic
            ? Encoding.ASCII.GetString(block, OwnerMagic.Length, OwnerLength - OwnerMagic.Length)
            : string.Empty;
    }

    private static FairyLook? ReadTag(string path)
    {
        try
        {
            var material = File.ReadAllBytes(path);
            var bytes = MtrlTag.Read(material, TagLength);
            if (bytes == null)
                return null;

            var tag = Encoding.ASCII.GetString(bytes);
            if (!tag.StartsWith(Magic, StringComparison.Ordinal))
                return null;

            var color = tag.Substring(8, 6);
            return new FairyLook(FairyColor.TryParse(color, out _) ? "#" + color : string.Empty, tag[14] is 'C' or 'B', ReadName(material), ReadOwner(material), tag[14] is 'M' or 'B');
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ReadName(byte[] material)
    {
        var block = MtrlTag.Read(material, NameLength + TagLength);
        if (block == null || Encoding.ASCII.GetString(block, 0, NameMagic.Length) != NameMagic)
            return string.Empty;

        var text = Encoding.UTF8.GetString(block, NameMagic.Length, NameLength - NameMagic.Length);
        return new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim(); // it comes from someone else
    }

    private byte[] Tag(string color, char mode)
    {
        var tag = new byte[OwnerLength + NameLength + TagLength];
        Encoding.ASCII.GetBytes(OwnerMagic + config.ModOwnerId).CopyTo(tag, 0);
        Encoding.ASCII.GetBytes(NameMagic).CopyTo(tag, OwnerLength);
        var name = Encoding.UTF8.GetBytes(config.FairyName.Trim());
        Array.Copy(name, 0, tag, OwnerLength + NameMagic.Length, Math.Min(name.Length, NameLength - NameMagic.Length));
        Encoding.ASCII.GetBytes($"{Magic}{color}{mode}\n").CopyTo(tag, OwnerLength + NameLength);
        return tag;
    }

    // ------------------------------------------------------------------ export

    /// <summary>Penumbra's mod folder ("Root Directory"), or null if it cannot be asked.</summary>
    public string? RootDirectory()
    {
        try
        {
            var root = pluginInterface.GetIpcSubscriber<string>("Penumbra.GetModDirectory").InvokeFunc();
            return string.IsNullOrWhiteSpace(root) ? null : root;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Clean(string path) => path.Trim().Trim('"').TrimEnd('\\', '/');

    private static bool SameFolder(string a, string b)
        => string.Equals(Path.GetFullPath(Clean(a)), Path.GetFullPath(Clean(b)), StringComparison.OrdinalIgnoreCase);

    private static bool IsOurMod(string folder)
    {
        var meta = Path.Combine(folder, "meta.json");
        return File.Exists(meta) && File.ReadAllText(meta).Contains(ModName);
    }

    /// <summary>Creates the mod inside the chosen Penumbra folder. Framework thread only. Returns a Loc key and its argument.</summary>
    public (string Key, string Arg) Create(string chosen)
    {
        try
        {
            chosen = Clean(chosen);
            if (chosen.Length == 0 || !Directory.Exists(chosen))
                return ("pen_badpath", string.Empty);

            // Picking the mod's own folder is fine too.
            if (IsOurMod(chosen) && Path.GetDirectoryName(chosen) is { Length: > 0 } parent)
                chosen = parent;

            // Penumbra only reads the folders directly inside its own one.
            var root = RootDirectory();
            if (root != null && !SameFolder(chosen, root))
                return ("pen_wrongroot", root);

            var resources = Resources(0);
            if (resources == null)
                return ("pen_nopenumbra", string.Empty);

            var folder = Path.Combine(chosen, ModName);
            var gamePath = CurrentGamePath(folder);
            string? moddedSource = null;
            var chosenNow = gamePath == null;
            if (chosenNow)
            {
                gamePath = FreeGamePath(resources);
                // Face and hair all replaced by other mods: take a copy of one of those, so it keeps its look.
                if (gamePath == null && ModdedMaterial(resources) is { } modded)
                    (gamePath, moddedSource) = modded;
            }

            if (gamePath == null)
                return ("pen_nofile", string.Empty);

            Directory.CreateDirectory(folder);
            if (chosenNow)
            {
                File.Delete(Path.Combine(folder, SourceFile));
                if (moddedSource != null)
                    File.Copy(moddedSource, Path.Combine(folder, SourceFile));
            }

            var meta = new Dictionary<string, object>
            {
                ["FileVersion"] = 3,
                ["Name"] = ModName,
                ["Author"] = "Navi Fantasy",
                ["Description"] = "Requer / Requires: Penumbra, Glamourer, PlayerSync / Lightless Sync, Navi Fantasy.",
                ["Version"] = "1.0",
                ["Website"] = "https://github.com/yurammaruy/NaviFantasy",
                ["ModTags"] = Array.Empty<string>(),
            };
            if (NewFormat(folder) == null)
                File.WriteAllText(Path.Combine(folder, "meta.json"), JsonSerializer.Serialize(meta));
            if (!Write(folder, gamePath))
                return ("pen_nofile", string.Empty);

            config.PenumbraModPath = folder;
            return Register() ? ("pen_created", folder) : ("pen_refused", string.Empty);
        }
        catch (Exception ex)
        {
            return ("pen_error", ex.Message);
        }
    }

    /// <summary>Rewrites the installed mod with the current look. Framework thread only.</summary>
    public (string Key, string Arg) Apply()
    {
        try
        {
            var folder = Clean(config.PenumbraModPath);
            if (folder.Length == 0)
                return ("pen_badpath", string.Empty);

            // The user typed Penumbra's folder itself (e.g. to fix a wrong one): create the mod there.
            if (!IsOurMod(folder))
                return RootDirectory() is { } root && Directory.Exists(folder) && SameFolder(folder, root)
                    ? Create(folder)
                    : ("pen_badpath", string.Empty);

            var gamePath = CurrentGamePath(folder);
            if (gamePath == null || !Write(folder, gamePath))
                return ("pen_nofile", string.Empty);

            if (!Register())
                return ("pen_refused", string.Empty);
            return modelFailed ? ("pen_nomodel", string.Empty) : ("pen_applied", string.Empty);
        }
        catch (Exception ex)
        {
            return ("pen_error", ex.Message);
        }
    }

    /// <summary>
    /// Rewrites a mod that no longer matches your settings (made by an older version, or before a rename),
    /// so nobody has to remember "apply change". Framework thread only.
    /// </summary>
    public void Refresh()
    {
        try
        {
            var folder = Clean(config.PenumbraModPath);
            if (folder.Length == 0 || !IsOurMod(folder))
                return;

            var file = Directory.GetFiles(folder, "navi_*.mtrl").FirstOrDefault();
            if (file == null)
                return;

            var wanted = Tag(Color(), Mode());
            var current = MtrlTag.Read(File.ReadAllBytes(file), wanted.Length);
            var noModel = WantsModel && Directory.GetFiles(folder, ModelPrefix + "*.mdl").Length == 0;
            if (current == null || !current.SequenceEqual(wanted) || noModel)
                Apply();
        }
        catch (Exception)
        {
            // The button in the Fairy tab reports what is wrong.
        }
    }

    /// <summary>C = chocobo companion, M = minion, B = both, P = neither.</summary>
    private char Mode()
        => config.ChocoboAsNavi ? (config.MinionAsNavi ? 'B' : 'C') : (config.MinionAsNavi ? 'M' : 'P');

    private string Color()
        => FairyColor.TryParse(config.ColorHex, out _) ? config.ColorHex.Trim().TrimStart('#') : "------";

    /// <summary>A plain report of every step between the mod folder and your character. Framework thread only.</summary>
    public string Diagnose()
    {
        var report = new StringBuilder();
        void Step(string name, Func<string> value)
        {
            try
            {
                report.AppendLine($"{name}: {value()}");
            }
            catch (Exception ex)
            {
                report.AppendLine($"{name}: ERROR {ex.Message}");
            }
        }

        var folder = Clean(config.PenumbraModPath);
        string? gamePath = null;

        Step("1 Penumbra folder", () => RootDirectory() ?? "no answer");
        Step("2 Mod folder", () => $"{folder} (exists: {Directory.Exists(folder)}, ours: {IsOurMod(folder)})");
        Step("3 Format", () => NewFormat(folder) != null ? "new (meta.json)" : "old (default_mod.json)");
        Step("4 Replaced file", () => gamePath = CurrentGamePath(folder) ?? "none");
        Step("5 Mod files", () => string.Join(", ", Directory.GetFiles(folder).Select(f => Path.GetFileName(f))));
        Step("6 Reload answer (0 = ok)", () => pluginInterface
            .GetIpcSubscriber<string, string, int>("Penumbra.ReloadMod.V5")
            .InvokeFunc(Path.GetFileName(folder), ModName).ToString());
        Step("7 Collection and settings", () =>
        {
            var collection = pluginInterface
                .GetIpcSubscriber<int, (bool, bool, (Guid Id, string Name))>("Penumbra.GetCollectionForObject.V5")
                .InvokeFunc(0);
            var (error, settings) = pluginInterface
                .GetIpcSubscriber<Guid, string, string, bool, (int, (bool, int, Dictionary<string, List<string>>, bool)?)>(
                    "Penumbra.GetCurrentModSettings.V5")
                .InvokeFunc(collection.Item3.Id, ModName, ModName, false);
            var state = settings is { } s ? $"enabled: {s.Item1}, priority: {s.Item2}" : "never enabled";
            return $"{collection.Item3.Name}, answer {error}, {state}";
        });
        Step("8 Character loads", () =>
        {
            var resources = Resources(0);
            if (resources == null)
                return "no answer";

            var loaded = resources.Where(r => r.Value.Contains(gamePath ?? string.Empty, StringComparer.OrdinalIgnoreCase))
                .Select(r => r.Key).ToList();
            var ours = resources.Keys.Count(k => k.Contains("navi_", StringComparison.OrdinalIgnoreCase));
            return $"{(loaded.Count > 0 ? string.Join(", ", loaded) : "that file is NOT loaded")} | files: {resources.Count}, navi: {ours}";
        });

        Step("9 Fairy name in the mod", () =>
        {
            var file = Directory.GetFiles(folder, "navi_*.mtrl").FirstOrDefault();
            if (file == null)
                return "no file";

            var name = ReadName(File.ReadAllBytes(file));
            return name.Length > 0 ? name : "(blank: shows as Navi)";
        });

        return report.ToString();
    }

    /// <summary>
    /// With a copied material, this mod and the one it was copied from replace the same file: ours has to win.
    /// </summary>
    private void OutrankOtherMods()
    {
        if (!File.Exists(Path.Combine(Clean(config.PenumbraModPath), SourceFile)))
            return;

        var collection = pluginInterface
            .GetIpcSubscriber<int, (bool, bool, (Guid Id, string Name))>("Penumbra.GetCollectionForObject.V5")
            .InvokeFunc(0);
        pluginInterface.GetIpcSubscriber<Guid, string, string, int, int>("Penumbra.TrySetModPriority.V5")
            .InvokeFunc(collection.Item3.Id, ModName, ModName, 99);
    }

    /// <summary>Makes Penumbra add or reload the mod and redraws your character.</summary>
    private bool Register()
    {
        try
        {
            pluginInterface.GetIpcSubscriber<string, int>("Penumbra.AddMod.V5").InvokeFunc(ModName);
            var reload = pluginInterface.GetIpcSubscriber<string, string, int>("Penumbra.ReloadMod.V5").InvokeFunc(ModName, ModName);
            OutrankOtherMods();
            var redraw = pluginInterface.GetIpcSubscriber<int, int, object>("Penumbra.RedrawObject.V5");
            redraw.InvokeAction(0, 0);
            redraw.InvokeAction(1, 0); // your minion, if one is out
            return reload is 0 or 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The game file an existing copy of the mod already replaces.</summary>
    private static string? CurrentGamePath(string folder)
    {
        var meta = NewFormat(folder);
        if (meta != null)
            return TagPath(meta["DefaultData"]?["Files"] as JsonObject);

        var defaultMod = Path.Combine(folder, "default_mod.json");
        if (!File.Exists(defaultMod))
            return null;

        return TagPath(JsonNode.Parse(File.ReadAllText(defaultMod))?["Files"] as JsonObject);
    }

    /// <summary>The character material that carries the look (the other files are the minion model).</summary>
    private static string? TagPath(JsonObject? files)
        => files?.Select(p => p.Key).FirstOrDefault(k => k.StartsWith("chara/human/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Newer Penumbra versions move everything into meta.json (FileVersion 4) and delete default_mod.json.
    /// Returns that meta.json, or null if the mod is still in the old format.
    /// </summary>
    private static JsonObject? NewFormat(string folder)
    {
        var path = Path.Combine(folder, "meta.json");
        if (!File.Exists(path))
            return null;

        return JsonNode.Parse(File.ReadAllText(path)) is JsonObject meta && (int?)meta["FileVersion"] >= 4 ? meta : null;
    }

    /// <summary>True if the mod is installed but not enabled for your character. Framework thread only.</summary>
    public bool IsDisabled()
    {
        try
        {
            var collection = pluginInterface
                .GetIpcSubscriber<int, (bool, bool, (Guid Id, string Name))>("Penumbra.GetCollectionForObject.V5")
                .InvokeFunc(0);
            var (error, settings) = pluginInterface
                .GetIpcSubscriber<Guid, string, string, bool, (int, (bool, int, Dictionary<string, List<string>>, bool)?)>(
                    "Penumbra.GetCurrentModSettings.V5")
                .InvokeFunc(collection.Item3.Id, ModName, ModName, false);
            return error == 0 && (settings == null || !settings.Value.Item1);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private const string SourceFile = "source_material.bin";

    /// <summary>A face or hair material that another mod replaces: its game path and the file on disk.</summary>
    private static (string GamePath, string File)? ModdedMaterial(Dictionary<string, HashSet<string>> resources)
    {
        var modded = resources
            .Where(r => Path.IsPathRooted(r.Key) && File.Exists(r.Key)
                        && !r.Key.Replace('\\', '/').Contains($"/{ModName}/", StringComparison.OrdinalIgnoreCase))
            .SelectMany(r => r.Value.Select(game => (GamePath: game, File: r.Key)))
            .Where(m => m.GamePath.EndsWith(".mtrl", StringComparison.OrdinalIgnoreCase)
                        && m.GamePath.StartsWith("chara/human/", StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.GamePath.Contains("/obj/face/") ? (m.GamePath.Contains("_iri") ? 0 : 1)
                : m.GamePath.Contains("/obj/hair/") ? 2 : 3)
            .ToList();
        return modded.Count > 0 ? modded[0] : null;
    }

    /// <summary>A material of the face (or hair) that no other mod replaces: loaded as long as the character is visible.</summary>
    private static string? FreeGamePath(Dictionary<string, HashSet<string>> resources)
    {
        var vanilla = resources
            .SelectMany(r => r.Value.Where(game => string.Equals(r.Key.Replace('\\', '/'), game, StringComparison.OrdinalIgnoreCase)))
            .Where(game => game.EndsWith(".mtrl", StringComparison.OrdinalIgnoreCase) && game.StartsWith("chara/human/", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return vanilla.FirstOrDefault(p => p.Contains("/obj/face/") && p.Contains("_iri"))
               ?? vanilla.FirstOrDefault(p => p.Contains("/obj/face/"))
               ?? vanilla.FirstOrDefault(p => p.Contains("/obj/hair/"))
               ?? vanilla.FirstOrDefault(); // ears, tail or body: also always there
    }

    private const string ModelPrefix = "navim8_"; // a new number makes older models be rebuilt

    private bool modelFailed; // the last mod was written without the minion model
    private bool hasModel;
    private DateTime nextSync;

    /// <summary>Set by the plugin: your chocobo is out.</summary>
    public bool ChocoboOut { get; set; }

    // The chocobo and the Morpho share one model: with only the chocobo option on, it is in the mod just while he is out.
    private bool WantsModel => config.MinionAsNavi || (config.ChocoboAsNavi && ChocoboOut);

    /// <summary>Adds or removes the model when that changes. Framework thread only.</summary>
    public void SyncModel()
    {
        var folder = Clean(config.PenumbraModPath);
        if (folder.Length == 0 || !Directory.Exists(folder) || DateTime.UtcNow < nextSync
            || HasModel == WantsModel || (WantsModel && modelFailed))
            return;

        nextSync = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        Apply();
        modelChecked = default;
    }

    /// <summary>The game files the object at this index has loaded, as far as Penumbra knows.</summary>
    public IEnumerable<string> GamePaths(int objectIndex)
        => Resources((ushort)objectIndex)?.Values.SelectMany(v => v).ToArray() ?? Array.Empty<string>();
    private DateTime modelChecked;

    /// <summary>True if your mod holds the 3D fairy (checked every couple of seconds).</summary>
    public bool HasModel
    {
        get
        {
            if (DateTime.UtcNow - modelChecked > TimeSpan.FromSeconds(2))
            {
                modelChecked = DateTime.UtcNow;
                var folder = Clean(config.PenumbraModPath);
                hasModel = folder.Length > 0 && Directory.Exists(folder) && Directory.GetFiles(folder, ModelPrefix + "*.mdl").Length > 0;
            }

            return hasModel;
        }
    }

    public string Collect(RemoteFairies others) => others.CollectTarget(dataManager);

    public string AnimationName(ushort id)
        => dataManager.GetExcelSheet<Lumina.Excel.Sheets.ActionTimeline>().TryGetRow(id, out var row)
            ? $"{id} {row.Key.ExtractText()}"
            : id.ToString();

    /// <summary>True if the object at this index has loaded your mod's fairy model. Framework thread only.</summary>
    public bool ShowsFairy(int objectIndex)
        => Resources((ushort)objectIndex)?.Keys.Any(path => Path.GetFileName(path).StartsWith(ModelPrefix, StringComparison.OrdinalIgnoreCase)
                                                            && path.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Asks Penumbra to draw a character again. Framework thread only. False if it could not be asked.</summary>
    public bool Redraw(int objectIndex)
    {
        try
        {
            pluginInterface.GetIpcSubscriber<int, int, object>("Penumbra.RedrawObject.V5").InvokeAction(objectIndex, 0);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The Morpho minion, the model it wears and that model's variant, read from the game's own tables (0 = not found).
    /// It is found by its model, not by its name, which changes with the game's language.
    /// </summary>
    public static (uint Minion, int Look, int Variant) FindMorpho(IDataManager data)
    {
        var looks = data.GetExcelSheet<Lumina.Excel.Sheets.ModelChara>();
        var english = data.GetExcelSheet<Lumina.Excel.Sheets.Companion>(Dalamud.Game.ClientLanguage.English);
        (uint Minion, int Look, int Variant) found = default;
        foreach (var minion in data.GetExcelSheet<Lumina.Excel.Sheets.Companion>())
        {
            if (!looks.TryGetRow(minion.Model.RowId, out var look) || look.Type != 3 || look.Model != FairyModel.Monster || look.Base != 1)
                continue;

            // Should other minions share the model, the one called Morpho wins.
            if (english.TryGetRow(minion.RowId, out var named)
                && named.Singular.ToString().Contains("morpho", StringComparison.OrdinalIgnoreCase))
                return (minion.RowId, (int)look.RowId, look.Variant);

            if (found.Minion == 0)
                found = (minion.RowId, (int)look.RowId, look.Variant);
        }

        return found;
    }

    /// <summary>
    /// Tells the game that the Morpho's model carries a magic effect (number 1), as the Minobi's does. Everything else
    /// about how the model is shown is copied from the game's own entry.
    /// </summary>
    private object GlowEntry()
    {
        var variant = Math.Max(1, FindMorpho(dataManager).Variant);

        // The game's list: how many variants, which parts, the default entry, then one entry of 6 bytes per variant.
        var imc = dataManager.GetFile(FairyModel.ImcPath)?.Data;
        var at = imc != null && imc.Length >= 10 + 6 * variant && variant <= BitConverter.ToUInt16(imc, 0) ? 4 + 6 * variant : 4;
        var known = imc != null && imc.Length >= at + 6;
        var attributes = known ? BitConverter.ToUInt16(imc!, at + 2) : (ushort)1023;

        return new
        {
            Type = "Imc",
            Manipulation = new
            {
                Entry = new
                {
                    MaterialId = known ? imc![at] : (byte)1,
                    DecalId = known ? imc![at + 1] : (byte)0,
                    VfxId = 1,
                    MaterialAnimationId = known ? imc![at + 5] : (byte)0,
                    AttributeMask = attributes & 0x3FF,
                    SoundId = attributes >> 10,
                },
                PrimaryId = FairyModel.Monster,
                SecondaryId = 1,
                Variant = variant,
                ObjectType = "Monster",
                EquipSlot = "Unknown",
                BodySlot = "Unknown",
            },
        };
    }

    /// <summary>
    /// The fairy that replaces the Morpho, built from the game's own files. True if she has the magic effect.
    /// </summary>
    private bool WriteModel(string folder, Dictionary<string, string> files)
    {
        modelFailed = false;
        foreach (var old in Directory.GetFiles(folder, "navim*"))
            File.Delete(old);
        if (!WantsModel)
            return false;

        try
        {
            // Without a chosen colour: the original images. With one: the grey images painted with it.
            var chosen = FairyColor.TryParse(config.ColorHex, out var color);
            if (!chosen)
                FairyColor.TryParse(FairyColor.Original, out color);
            var atlas = Path.Combine(pluginInterface.AssemblyLocation.DirectoryName ?? string.Empty, "Assets",
                chosen ? "fairy_atlas_tint.bin" : "fairy_atlas.bin");
            var tint = chosen ? new System.Numerics.Vector3(color.X, color.Y, color.Z) : System.Numerics.Vector3.One;
            var textures = FairyModel.BuildTextures(File.ReadAllBytes(atlas), tint);
            byte[]? Game(string path) => dataManager.GetFile(path)?.Data;

            var glow = Game(MinobiGlow.SourcePath) is { } effect
                ? MinobiGlow.Build(effect, new System.Numerics.Vector3(color.X, color.Y, color.Z))
                : null;

            var parts = new List<(string Path, byte[]? Data)>
            {
                (FairyModel.ModelPath, Game(FairyModel.ModelPath) is { } model ? FairyModel.BuildModel(model, 1f, glow != null) : null),
                (FairyModel.MaterialPath, Game(FairyModel.MaterialPath) is { } material
                    ? FairyModel.BuildMaterial(material, new System.Numerics.Vector3(color.X, color.Y, color.Z))
                    : null),
                (FairyModel.DiffusePath, textures?.Diffuse),
                (FairyModel.NormalPath, textures?.Normal),
                (FairyModel.MaskPath, textures?.Mask),
                (FairyModel.IdPath, textures?.Id),
            };

            // The fairy's own wing beat, written into the Morpho's animations. Where that can't be done, the
            // butterfly's own beat stays: the fairy is still complete.
            var skeleton = Game(FairyModel.SkeletonPath);
            byte[]? Beat(byte[]? animation)
                => animation != null && skeleton != null ? WingMotion.Apply(animation, skeleton) : null;

            if (Beat(Game(FairyModel.AnimationPath)) is { } idle)
                parts.Add((FairyModel.AnimationPath, idle));

            foreach (var path in FairyModel.MovementPaths)
            {
                if (Game(path) is { } movement && Beat(movement) is { } beaten)
                    parts.Add((path, beaten));
            }

            if (glow != null)
                parts.Add((MinobiGlow.TargetPath, glow));

            // On your shoulder she keeps flying, the wings at half speed.
            var slow = skeleton != null && Game(FairyModel.AnimationPath) is { } flying
                ? WingMotion.Apply(flying, skeleton, 0.5f)
                : null;
            foreach (var path in FairyModel.PerchPaths)
            {
                if (slow != null && Game(path) is { } perch && FairyModel.FlyInstead(perch, slow) is { } hovering)
                    parts.Add((path, hovering));
            }

            // All or nothing: half a model would look broken.
            if (parts.Any(part => part.Data == null))
            {
                modelFailed = true;
                return false;
            }

            foreach (var (path, data) in parts)
            {
                var hash = data!.Aggregate(2166136261u, (h, b) => (h ^ b) * 16777619u); // a new name for every change
                var name = $"{ModelPrefix}{hash:X8}{Path.GetExtension(path)}";
                File.WriteAllBytes(Path.Combine(folder, name), data!);
                files[path] = name;
            }

            return glow != null;
        }
        catch (Exception)
        {
            modelFailed = true;
            return false;
        }
    }

    /// <summary>For the Diagnose button: what the game loaded for the minion, and what the mod holds for it.</summary>
    public string DescribeMinion(ushort objectIndex)
    {
        var folder = Clean(config.PenumbraModPath);
        var built = folder.Length > 0 && Directory.Exists(folder) ? Directory.GetFiles(folder, ModelPrefix + "*").Length : 0;
        var resources = Resources(objectIndex);
        var modded = resources?.Keys.Where(Path.IsPathRooted).Select(p => Path.GetFileName(p)).ToList();
        var movements = string.Join(", ", FairyModel.MovementPaths.Where(p => dataManager.FileExists(p)).Select(p => Path.GetFileName(p)));
        var perch = FairyModel.PerchPaths.Count(p => dataManager.FileExists(p));
        return $"shoulder files: {perch}, glow effect: {dataManager.FileExists(MinobiGlow.SourcePath)}, model files in the mod: {built}, movement animations: {(movements.Length > 0 ? movements : "none")}, loaded from mods: "
               + (modded == null ? "no answer" : modded.Count == 0 ? "none" : string.Join(", ", modded));
    }

    private bool Write(string folder, string gamePath)
    {
        var source = Path.Combine(folder, SourceFile); // only there if another mod's material was copied
        var original = File.Exists(source) ? File.ReadAllBytes(source) : dataManager.GetFile(gamePath)?.Data;
        if (original == null)
            return false;

        var color = Color();
        var mode = Mode();
        var tag = Tag(color, mode);
        var tagged = MtrlTag.Embed(original, tag);
        if (tagged == null)
            return false;

        // A new file name for every look, so nothing keeps showing a cached one.
        var nameId = tag.Take(OwnerLength + NameLength).Aggregate(2166136261u, (hash, b) => (hash ^ b) * 16777619u); // changes with the fairy's name
        var name = $"navi_{(color == "------" ? "original" : color)}_{mode}_{nameId:X8}.mtrl";
        foreach (var old in Directory.GetFiles(folder, "navi_*.mtrl"))
            File.Delete(old);
        File.WriteAllBytes(Path.Combine(folder, name), tagged);

        var files = new Dictionary<string, string> { [gamePath] = name };
        var manipulations = WriteModel(folder, files) ? new[] { GlowEntry() } : Array.Empty<object>();

        if (NewFormat(folder) is { } converted)
        {
            var list = new JsonObject();
            foreach (var (game, local) in files)
                list[game] = local;
            var data = new JsonObject { ["Files"] = list };
            if (manipulations.Length > 0)
                data["Manipulations"] = JsonSerializer.SerializeToNode(manipulations);
            converted["DefaultData"] = data;
            File.WriteAllText(Path.Combine(folder, "meta.json"), converted.ToJsonString());
            return true;
        }

        var mod = new Dictionary<string, object>
        {
            ["Name"] = string.Empty,
            ["Priority"] = 0,
            ["Files"] = files,
            ["FileSwaps"] = new Dictionary<string, string>(),
            ["Manipulations"] = manipulations,
        };
        File.WriteAllText(Path.Combine(folder, "default_mod.json"), JsonSerializer.Serialize(mod));
        return true;
    }
}
