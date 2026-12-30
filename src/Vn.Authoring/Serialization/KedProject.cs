using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vn.Authoring.Serialization;

public sealed record KedStory(string Project)
{
    public string Manifest => Path.Combine(Project, "story", ProjectFolder.DefaultManifestName);
    public string GameFolder => Path.Combine(Project, "game", "script");
    public string StagingFolder => Path.Combine(Project, "story", "staging");
    public string CompositionRecord => Path.Combine(StagingFolder, ".composed.json");

    // 보관 파일은 사본과 지문 검사에 포함하되 합성 입력으로 읽지 않는다.
    public string[] ActiveStaging()
    {
        KedProject.CheckPath(StagingFolder);
        try
        {
            return Directory.EnumerateFiles(StagingFolder)
                .Where(path => path.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase) &&
                               !path.EndsWith(".retired.yarn", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (DirectoryNotFoundException) { return []; }
    }

    public string ProjectHash => KedProject.Hash(Path.Combine(Project, KedProject.FileName));
}

public static class KedProject
{
    public const string FileName = "ked-project.json";

    internal static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    internal static void CheckName(string name)
    {
        if (name.Length == 0 || name.EndsWith('.') || name.EndsWith(' ') ||
            name.Any(c => c < 32 || "<>:\"/\\|?*".Contains(c)) ||
            Regex.IsMatch(name.Split('.')[0].TrimEnd(), @"^(CON|NUL|PRN|AUX|COM[1-9¹²³]|LPT[1-9¹²³])$", RegexOptions.IgnoreCase))
            throw new InvalidDataException(name);
    }

    public static void CheckPath(string path)
    {
        for (string? part = Path.GetFullPath(path); part != null; part = Path.GetDirectoryName(part))
        {
            try
            {
                if (!File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint)) continue;

                // macOS의 임시 폴더는 /var 또는 /tmp로 시작한다. 시스템 별칭의
                // 바로 다음 대상까지 확인하고 작품 안의 링크는 계속 거부한다.
                if (OperatingSystem.IsMacOS() && part is "/var" or "/tmp" &&
                    Directory.ResolveLinkTarget(part, returnFinalTarget: false)?.FullName == "/private" + part)
                {
                    CheckPath("/private" + part);
                    continue;
                }
                throw new InvalidDataException(part);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(path),
        new JsonSerializerOptions { AllowDuplicateProperties = false });

    internal static void Fields(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object ||
            !obj.EnumerateObject().Select(p => p.Name).ToHashSet().SetEquals(names))
            throw new InvalidDataException(string.Join(", ", names));
    }

    internal static bool Hex(string? s, int length) =>
        s?.Length == length && s.All(c => char.IsAsciiHexDigitLower(c));

    public static KedStory Require(string manifest)
    {
        if (!Path.IsPathFullyQualified(manifest) || manifest.Split(['/', '\\']).Any(part => part is "." or ".."))
            throw new InvalidDataException(manifest);
        var file = new FileInfo(manifest);
        if (file.Name != ProjectFolder.DefaultManifestName || file.Directory?.Name != "story" ||
            file.Directory.Parent is not { } root) throw new InvalidDataException(manifest);
        var story = new KedStory(root.FullName);
        string marker = Path.Combine(story.Project, FileName);
        CheckPath(marker);
        CheckPath(story.Manifest);
        CheckPath(Path.Combine(file.Directory.FullName, "chapters"));
        CheckPath(Path.Combine(root.FullName, ".ked"));
        if (Directory.Exists(Path.Combine(root.FullName, ".ked", "director-recovery")))
            throw new IOException("이전 저장의 복구가 필요합니다. .ked/director-recovery");
        if (Directory.Exists(file.Directory.FullName) &&
            Directory.EnumerateFiles(file.Directory.FullName, "*.vnproject.json").Any(p => Path.GetFileName(p) != file.Name))
            throw new InvalidDataException(file.Directory.FullName);
        var data = Read(marker);
        Fields(data, "format", "projectId", "name", "template");
        var template = data.GetProperty("template");
        Fields(template, "id", "version", "fingerprint", "contentVersion", "saveVersion");
        var id = data.GetProperty("projectId").GetString();
        if (data.GetProperty("format").GetString() != "ked-project/2" || !Hex(id, 32) || id == new string('0', 32) ||
            string.IsNullOrWhiteSpace(data.GetProperty("name").GetString()) ||
            !Regex.IsMatch(template.GetProperty("id").GetString() ?? "", @"\A[A-Za-z0-9_-]+\z") ||
            !Regex.IsMatch(template.GetProperty("version").GetString() ?? "", @"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Hex(template.GetProperty("fingerprint").GetString(), 64) ||
            template.GetProperty("contentVersion").GetInt32() < 1 || template.GetProperty("saveVersion").GetInt32() < 1)
            throw new InvalidDataException(marker);
        return story;
    }
}
