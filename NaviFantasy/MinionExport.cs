using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace NaviFantasy;

/// <summary>
/// TEMPORARY. Packs the original game files of the Road Sparrow minion (model, materials, textures, skeleton) into a
/// zip on the Desktop, to build the fairy model from. Remove once the model exists. The files belong to Square Enix:
/// the zip must not be committed to the repository or published.
/// </summary>
public sealed class MinionExport
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IDataManager dataManager;
    private readonly IObjectTable objectTable;
    private readonly ChocoboSkin chocobo;

    public MinionExport(IDalamudPluginInterface pluginInterface, IDataManager dataManager, IObjectTable objectTable, ChocoboSkin chocobo)
    {
        this.pluginInterface = pluginInterface;
        this.dataManager = dataManager;
        this.objectTable = objectTable;
        this.chocobo = chocobo;
    }

    /// <summary>Framework thread only. Returns the message to show.</summary>
    public string Run()
    {
        try
        {
            var me = objectTable.LocalPlayer;
            var minion = me == null ? null : chocobo.SparrowOf(me);
            if (minion == null)
                return "Invoque o minion Road Sparrow e tente de novo.";

            var answer = pluginInterface
                .GetIpcSubscriber<ushort[], Dictionary<string, HashSet<string>>?[]>("Penumbra.GetGameObjectResourcePaths.V5")
                .InvokeFunc(new[] { minion.ObjectIndex });
            if (answer is not { Length: > 0 } || answer[0] is not { } resources)
                return "O Penumbra não informou os arquivos do minion.";

            var paths = new SortedSet<string>(resources.Values.SelectMany(v => v), StringComparer.OrdinalIgnoreCase);
            AddRelated(paths);

            var folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!Directory.Exists(folder))
                folder = pluginInterface.ConfigDirectory.FullName;
            var zipPath = Path.Combine(folder, "NaviFantasy_RoadSparrow.zip");

            var report = new StringBuilder();
            report.AppendLine($"Road Sparrow: companion {minion.BaseId}");
            var saved = 0;
            using (var stream = File.Create(zipPath))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var path in paths)
                {
                    // Read from the game itself, so a mod of yours never ends up in the package.
                    var data = TryRead(path);
                    report.AppendLine($"{path}: {(data == null ? "not found" : data.Length + " bytes")}");
                    if (data == null)
                        continue;

                    using var entry = zip.CreateEntry(path).Open();
                    entry.Write(data, 0, data.Length);
                    saved++;
                }

                using var text = new StreamWriter(zip.CreateEntry("report.txt").Open());
                text.Write(report.ToString());
            }

            return $"{saved} arquivos salvos em:\n{zipPath}";
        }
        catch (Exception ex)
        {
            return "Erro: " + ex.Message;
        }
    }

    /// <summary>Files the character does not report: variants, skeleton and the basic animations.</summary>
    private static void AddRelated(SortedSet<string> paths)
    {
        var found = paths.Select(p => Regex.Match(p, @"^chara/(monster|demihuman)/([md]\d{4})/obj/(body|equipment)/([be]\d{4})/"))
            .Where(m => m.Success)
            .ToList();
        foreach (var match in found)
        {
            var kind = match.Groups[1].Value;
            var id = match.Groups[2].Value;
            var part = match.Groups[4].Value;
            var root = $"chara/{kind}/{id}";
            paths.Add($"{root}/obj/{match.Groups[3].Value}/{part}/{part}.imc");
            paths.Add($"{root}/skeleton/base/b0001/skl_{id}b0001.sklb");
            paths.Add($"{root}/skeleton/base/b0001/phy_{id}b0001.phyb");
            paths.Add($"{root}/skeleton/base/b0001/eid_{id}b0001.eid");
            paths.Add($"{root}/animation/a0001/bt_common/resident/monster.pap");
            paths.Add($"{root}/animation/a0001/bt_common/resident/idle.pap");
        }
    }

    private byte[]? TryRead(string gamePath)
    {
        try
        {
            return dataManager.GetFile(gamePath)?.Data;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
