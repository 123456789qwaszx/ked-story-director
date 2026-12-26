using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vn.Authoring.Composing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;
using static Vn.Authoring.Serialization.KedProject;

namespace Vn.Authoring.Chapters;

public sealed class StagingRemovalException(string fingerprint) : IOException("연출 원본이 없습니다. 마지막 연출 삭제를 확인하세요.")
{
    public string Fingerprint { get; } = fingerprint;
}

public sealed record ExportDeliveryRun(string? Where, string? Problem);

/// <summary>검증된 작업 사본 안에서만 원고와 재생 파일을 준비한다.</summary>
public static class ExportDelivery
{
    public const string RecordFileName = ".delivered.json";
    private const string Folder = "../../game/script";
    private const string Index = "index.json";
    private const string Progression = ".progression.json";

    private static Dictionary<string, string> Owners(KedStory story, string delivered, string composed, out int staged)
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string? hash, string? format)
        {
            CheckName(name);
            bool valid = format switch
            {
                "ScriptIndex" => name == Index,
                "Progression" => name.EndsWith(Progression, StringComparison.Ordinal),
                "DialogueYarn" => name.EndsWith(".yarn", StringComparison.Ordinal),
                _ => false
            };
            string path = Path.Combine(story.GameFolder, name);
            CheckPath(path);
            if (!valid || !Hex(hash, 64) || !owners.TryAdd(name, hash!) || !File.Exists(path) || Hash(path) != hash)
                throw new InvalidDataException($"출력 기록 누락 또는 외부 변경 · {name}");
        }
        if (File.Exists(delivered))
        {
            var data = Read(delivered);
            Fields(data, "files");
            foreach (var entry in data.GetProperty("files").EnumerateArray())
            {
                Fields(entry, "format", "folder", "name", "sha256");
                if (entry.GetProperty("folder").GetString() != Folder) throw new InvalidDataException(delivered);
                Add(entry.GetProperty("name").GetString()!, entry.GetProperty("sha256").GetString(),
                    entry.GetProperty("format").GetString());
            }
        }
        bool directorYarn = owners.Keys.Any(name => name.EndsWith(".yarn", StringComparison.Ordinal));
        staged = 0;
        if (File.Exists(composed))
        {
            var data = Read(composed);
            Fields(data, "files");
            foreach (var pair in data.GetProperty("files").EnumerateObject())
            {
                Add(pair.Name, pair.Value.GetString(), "DialogueYarn");
                staged++;
            }
        }
        if (directorYarn && staged > 0)
            throw new InvalidDataException("Director와 Tools의 최종 Yarn 소유 기록이 섞여 있습니다.");
        if (Directory.Exists(story.GameFolder))
            foreach (string file in Directory.GetFiles(story.GameFolder))
                if ((file.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase) ||
                     file.EndsWith(Progression, StringComparison.OrdinalIgnoreCase) ||
                     Path.GetFileName(file).Equals(Index, StringComparison.OrdinalIgnoreCase)) &&
                    !owners.ContainsKey(Path.GetFileName(file))) throw new InvalidDataException($"미등록 출력 · {file}");
        return owners;
    }

    // 승인 전에 기록과 현재 출력을 대조한다. 승인 후에는 작업 사본에서 다시 검사한다.
    public static string? PendingRemoval(KedStory story)
    {
        CheckPath(story.CompositionRecord);
        if (!File.Exists(story.CompositionRecord) || story.ActiveStaging().Length != 0) return null;
        CheckPath(story.GameFolder);
        string delivered = Path.Combine(story.Project, "story", "exported", RecordFileName);
        CheckPath(delivered);
        Owners(story, delivered, story.CompositionRecord, out int count);
        return count == 0 ? null : Hash(story.CompositionRecord);
    }

    private static HashSet<string> YarnIds(IEnumerable<string> paths, string pattern)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            string text = File.ReadAllText(path, new UTF8Encoding(false, true));
            foreach (Match match in Regex.Matches(text, pattern, RegexOptions.Multiline))
                if (!ids.Add(match.Groups[1].Value)) throw new InvalidDataException($"중복 · {match.Value} · {path}");
        }
        return ids;
    }

    internal static ChapterExportRun Prepare(KedStory story, StoryProject project, StComposer? composer, bool confirmRemoval)
    {
        string exported = Path.Combine(story.Project, "story", "exported");
        string delivered = Path.Combine(exported, RecordFileName);
        string composed = story.CompositionRecord;
        var before = Owners(story, delivered, composed, out int staged);
        string[] sources = story.ActiveStaging();
        bool tools = sources.Length != 0;
        if (!tools && staged > 0 && !confirmRemoval)
            throw new StagingRemovalException(Hash(composed));
        ProjectStore.Save(story.Manifest, project);
        ProjectStore.Load(story.Manifest);
        if (project.Chapters.Count == 0 && before.Count == 0 && !tools) return ChapterExportRun.Empty;

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in project.Chapters)
        {
            CheckName(chapter.ChapterId);
            if (!Regex.IsMatch(chapter.ChapterId, @"\A[A-Za-z0-9_-]+\z") || !names.Add(chapter.ChapterId))
                throw new InvalidDataException(chapter.ChapterId);
        }
        var start = project.FindDialogue(project.StartNodeId)?.MarkedEpisodeId;
        var first = project.Chapters.SingleOrDefault(c => c.Episodes.Any(e => e.EpisodeId == start))
            ?? throw new InvalidDataException("시작 노드에 연결된 에피소드가 없습니다.");
        var entries = project.Chapters.Select(c => new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId, start))).ToArray();
        var run = new ChapterExportService().ExportAll(entries, story.Manifest, project);
        if (!run.AllExported || run.Written?.Count != entries.Length || run.YarnWritten is not { Count: > 0 } yarn ||
            run.RemoveFailed is { Count: > 0 } || run.YarnProblems is { Count: > 0 })
            throw new InvalidDataException(run.Notice ?? "진행 또는 대사 출력 실패");

        const string title = @"^title:[ \t]*(\S+)";
        const string line = @"#line:([^\s#]+)";
        var titles = YarnIds(yarn, title);
        var lines = YarnIds(yarn, line);
        foreach (var source in sources)
        {
            var text = File.ReadAllText(source, new UTF8Encoding(false, true));
            if (!Regex.IsMatch(text, @"(?m)^title: .+\r?\n---\r?$") || !text.TrimEnd().EndsWith("===", StringComparison.Ordinal))
                throw new InvalidDataException(source);
        }
        if (!YarnIds(sources, title).IsSubsetOf(titles) || !YarnIds(sources, line).IsSubsetOf(lines))
            throw new InvalidDataException("연출 원본의 노드 또는 줄 ID가 원고와 다릅니다.");

        string[] chapters = project.Chapters.Select(c => c.ChapterId + Progression).ToArray();
        Directory.CreateDirectory(story.GameFolder);
        foreach (string name in chapters)
        {
            string path = Path.Combine(exported, name);
            var graph = Read(path);
            if (graph.GetProperty("ChapterId").GetString() + Progression != name) throw new InvalidDataException(name);
            foreach (var node in graph.GetProperty("Nodes").EnumerateArray())
                if (!titles.Contains(node.GetProperty("DialogueEntryId").GetString()!)) throw new InvalidDataException(name);
            if (name == first.ChapterId + Progression && graph.GetProperty("StartEpisodeId").GetString() != start)
            {
                throw new InvalidDataException(name);
            }
            File.Copy(path, Path.Combine(story.GameFolder, name), true);
        }
        File.WriteAllBytes(Path.Combine(story.GameFolder, Index), JsonSerializer.SerializeToUtf8Bytes(
            new { format = "ked-script/1", startChapterId = first.ChapterId, chapters }));
        var outputs = chapters.Append(Index).ToList();
        if (!tools)
        {
            foreach (string path in yarn)
            {
                outputs.Add(Path.GetFileName(path));
                File.Copy(path, Path.Combine(story.GameFolder, Path.GetFileName(path)), true);
            }
            if (File.Exists(composed)) File.Delete(composed);
        }
        foreach (var old in before.Keys.Except(outputs, StringComparer.OrdinalIgnoreCase))
            if (!tools || !old.EndsWith(".yarn", StringComparison.Ordinal) || staged == 0)
                File.Delete(Path.Combine(story.GameFolder, old));

        var files = outputs.Select(name => new
        {
            format = name == Index ? "ScriptIndex" : name.EndsWith(Progression, StringComparison.Ordinal) ? "Progression" : "DialogueYarn",
            folder = Folder, name, sha256 = Hash(Path.Combine(story.GameFolder, name))
        });
        File.WriteAllBytes(delivered, JsonSerializer.SerializeToUtf8Bytes(new { files }));
        if (tools && composer != null)
        {
            var result = composer.Compose(story);
            if (!result.Ok) throw new IOException(result.Message);
            Owners(story, delivered, composed, out int count);
            var final = Directory.GetFiles(story.GameFolder, "*.yarn");
            if (count != yarn.Count || !YarnIds(final, title).SetEquals(titles) || !YarnIds(final, line).SetEquals(lines))
                throw new InvalidDataException(composed);
            run = run with { Composed = result };
        }
        return run with { Delivery = new("game/script", null) };
    }
}
