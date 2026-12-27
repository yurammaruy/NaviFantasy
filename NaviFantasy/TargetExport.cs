using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace NaviFantasy;

/// <summary>
/// A temporary tool: copies the files of the selected monster (model, textures, animations, visual effects) to a zip on
/// the desktop, so that its look can be studied for the fairy. Game files: not for the repository.
/// </summary>
public static unsafe class TargetExport
{
    private const int MaxFiles = 250;
    private static readonly Regex Paths = new(@"(?:chara|vfx|bgcommon)/[A-Za-z0-9_\-/.]+\.(?:avfx|atex|tex|mtrl|mdl|pap|tmb|sklb|eid|imc)",
        RegexOptions.Compiled);

    /// <summary>Framework thread only. Returns a line saying what happened.</summary>
    public static string Run(IGameObject? target, IDataManager data, Func<int, IEnumerable<string>> loaded, Func<ushort, string> animationName)
    {
        if (target == null || target.Address == nint.Zero)
            return "Selecione o mob (clique nele) e tente de novo.";

        try
        {
            var report = new StringBuilder();
            var character = (Character*)target.Address;
            var modelId = character->ModelContainer.ModelCharaId;
            report.AppendLine($"name: {target.Name.TextValue}, object kind: {target.ObjectKind}, base id: {target.BaseId}, model chara: {modelId}");

            var queue = new Queue<string>();
            if (data.GetExcelSheet<Lumina.Excel.Sheets.ModelChara>().TryGetRow((uint)modelId, out var row))
            {
                int type = row.Type, model = row.Model, body = row.Base, variant = row.Variant;
                report.AppendLine($"type {type}, model {model}, base {body}, variant {variant}");
                var kind = type == 2 ? "demihuman/d" : "monster/m";
                var root = $"chara/{kind}{model:0000}/";
                var part = type == 2 ? $"obj/equipment/e{body:0000}/" : $"obj/body/b{body:0000}/";
                var letter = type == 2 ? $"d{model:0000}e{body:0000}" : $"m{model:0000}b{body:0000}";

                var imc = root + part + (type == 2 ? $"e{body:0000}.imc" : $"b{body:0000}.imc");
                queue.Enqueue(imc);
                queue.Enqueue(root + part + $"model/{letter}.mdl");
                for (var i = 1; i <= 12; i++)
                    queue.Enqueue(root + part + $"vfx/eff/v{(type == 2 ? "d" : "m")}{i:0000}.avfx");
                queue.Enqueue(root + $"skeleton/base/b0001/skl_{(type == 2 ? "d" : "m")}{model:0000}b0001.sklb");
                queue.Enqueue(root + $"skeleton/base/b0001/eid_{(type == 2 ? "d" : "m")}{model:0000}b0001.eid");
                foreach (var name in new[] { "monster", "idle", "move", "move_a", "move_b" })
                    queue.Enqueue(root + $"animation/a0001/bt_common/resident/{name}.pap");
            }

            foreach (var path in loaded(target.ObjectIndex))
                queue.Enqueue(path);

            var playing = new List<string>();
            for (uint slot = 0; slot < 14; slot++)
            {
                var id = character->Timeline.TimelineSequencer.GetSlotTimeline(slot);
                if (id != 0)
                    playing.Add($"{slot}: {animationName(id)}");
            }

            report.AppendLine("playing: " + string.Join(", ", playing));

            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            while (queue.Count > 0 && files.Count < MaxFiles)
            {
                var path = queue.Dequeue().Replace('\\', '/').ToLowerInvariant();
                if (files.ContainsKey(path) || !(path.StartsWith("chara/") || path.StartsWith("vfx/") || path.StartsWith("bgcommon/")))
                    continue;

                byte[]? bytes;
                try { bytes = data.GetFile(path)?.Data; }
                catch (Exception) { continue; } // a string that only looked like a path

                if (bytes == null)
                    continue;

                files[path] = bytes;
                foreach (Match match in Paths.Matches(Encoding.Latin1.GetString(bytes)))
                    queue.Enqueue(match.Value);
            }

            foreach (var (path, bytes) in files)
                report.AppendLine($"{path} ({bytes.Length})");

            var zipPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NaviFantasy_Alvo.zip");
            File.Delete(zipPath);
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var (path, bytes) in files.Append(new KeyValuePair<string, byte[]>("report.txt", Encoding.UTF8.GetBytes(report.ToString()))))
                {
                    using var stream = zip.CreateEntry(path).Open();
                    stream.Write(bytes);
                }
            }

            return $"{files.Count} arquivos de \"{target.Name.TextValue}\" em: {zipPath}";
        }
        catch (Exception ex)
        {
            return "Não deu para coletar: " + ex.Message;
        }
    }
}
