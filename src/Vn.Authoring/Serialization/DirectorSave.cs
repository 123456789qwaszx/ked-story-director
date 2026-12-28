using System.Text.Json;
using Vn.Authoring.Chapters;
using Vn.Authoring.Composing;
using Vn.Authoring.Model;

namespace Vn.Authoring.Serialization;

/// <summary>원고, 출력, 연출 입력만 대상으로 한다. UI, 자료, 모션은 교체하지 않는다.</summary>
public static class DirectorSave
{
    private static readonly string Schedule = Path.Combine("game", "cycle", "schedule.json");

    private static SortedDictionary<string, string> Snapshot(KedStory story)
    {
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Include(string path)
        {
            KedProject.CheckPath(path);
            KedProject.CheckName(Path.GetFileName(path));
            if (File.Exists(path)) files.Add(Path.GetRelativePath(story.Project, path), KedProject.Hash(path));
        }
        Include(Path.Combine(story.Project, KedProject.FileName));
        Include(story.Manifest);
        Include(Path.Combine(story.Project, Schedule));
        foreach (var (folder, pattern) in new[]
        {
            ("story/chapters", "*.vnstory.json"), ("story/release-baselines", "*.progression.json"),
            ("story/exported", "*.progression.json"), ("story/exported", ".delivered.json"),
            ("story/exported/yarn", "*.yarn"), ("story/staging", "*.yarn"), ("story/staging", ".composed.json"),
            ("game/script", "index.json"), ("game/script", "*.progression.json"), ("game/script", "*.yarn")
        })
        {
            string dir = Path.Combine(story.Project, folder);
            KedProject.CheckPath(dir);
            if (!Directory.Exists(dir)) continue;
            foreach (var item in Directory.EnumerateFileSystemEntries(dir)) KedProject.CheckPath(item);
            var options = new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0, IgnoreInaccessible = false
            };
            foreach (var path in Directory.GetFiles(dir, pattern, options)) Include(path);
        }
        return files;
    }

    public static ChapterExportRun ExportCopy(string manifest, StoryProject project, string projectHash,
        bool confirmRemoval = false)
    {
        var copy = KedProject.Require(manifest);
        if (copy.ProjectHash != projectHash) throw new InvalidDataException(manifest);
        Snapshot(copy);
        ProjectStore.Load(manifest);
        return ExportDelivery.Prepare(copy, project, null, confirmRemoval);
    }

    public static FileStream WritePermit(KedStory story, bool temporary = false)
    {
        KedProject.CheckPath(Path.Combine(story.Project, ".ked"));
        string local = Directory.CreateDirectory(Path.Combine(story.Project, ".ked")).FullName;
        string gate = Path.Combine(local, "studio-edit.lock");
        KedProject.CheckPath(gate);
        // Only a newly-created, short-lived save guard owns cleanup. Standalone
        // editors and the inner composer may hold compatible handles concurrently.
        if (temporary && !File.Exists(gate))
            return new FileStream(gate, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete,
                1, FileOptions.DeleteOnClose);
        return new FileStream(gate, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    public static ChapterExportRun Save(string manifest, StoryProject project, string projectHash,
        bool create = false, bool confirmRemoval = false, StComposer? composer = null, string? approvedRemoval = null)
    {
        var story = KedProject.Require(manifest);
        using var studio = WritePermit(story, temporary: true);
        string local = Path.Combine(story.Project, ".ked");
        string claim = Path.Combine(local, "director.lock");
        using var handle = new FileStream(claim, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        if (story.ProjectHash != projectHash) throw new InvalidDataException(KedProject.FileName);
        var before = Snapshot(story);
        if (create)
        {
            string dir = Path.GetDirectoryName(manifest)!;
            if ((Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) ||
                (Directory.Exists(story.GameFolder) && Directory.EnumerateFileSystemEntries(story.GameFolder).Any()))
                throw new IOException($"기존 원고 또는 재생본을 확인하세요 · {dir}");
        }
        else ProjectStore.Load(manifest);

        string work = Path.Combine(local, $"director-{Guid.NewGuid():N}");
        var copy = new KedStory(Path.Combine(work, "copy"));
        string recovery = Path.Combine(local, "director-recovery");
        try
        {
            foreach (string path in before.Keys)
            {
                string target = Path.Combine(copy.Project, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(story.Project, path), target);
            }
            KedProject.Require(copy.Manifest);
            // 대화창이 열린 뒤 합성 기록이 바뀌었으면 새 사본에는 이전 승인을 쓰지 않는다.
            if (approvedRemoval != null)
                confirmRemoval = approvedRemoval == ExportDelivery.PendingRemoval(copy);
            var run = ExportDelivery.Prepare(copy, project, composer ?? new StComposer(new StOutside()), confirmRemoval);
            run = run with
            {
                Written = run.Written?.Select(p => Path.Combine(story.Project, Path.GetRelativePath(copy.Project, p))).ToArray(),
                YarnWritten = run.YarnWritten?.Select(p => Path.Combine(story.Project, Path.GetRelativePath(copy.Project, p))).ToArray()
            };
            var after = Snapshot(copy);
            var changes = before.Keys.Union(after.Keys).Where(p => before.GetValueOrDefault(p) != after.GetValueOrDefault(p)).ToArray();
            // Tools가 Cycle의 장 참조를 검증할 때 쓰는 일정은 읽기 전용이다.
            if (changes.Contains(Schedule, StringComparer.OrdinalIgnoreCase))
                throw new IOException($"합성 중 일정이 변경되었습니다 · {Schedule}");
            // Workbench와 마찬가지로 Director 저장은 연출 저작본과 보관소를 교체하지 않는다.
            foreach (string path in changes)
                if (path.StartsWith(Path.Combine("story", "staging") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    path.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"합성 중 연출 원본이 변경되었습니다 · {path}");
            if (changes.Length == 0)
            {
                if (!before.SequenceEqual(Snapshot(story))) throw new IOException("저장 중 외부 변경");
                return run;
            }

            string backup = Path.Combine(work, "backup");
            Directory.CreateDirectory(backup);
            foreach (string path in changes.Where(before.ContainsKey))
            {
                string target = Path.Combine(backup, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(story.Project, path), target);
            }
            File.WriteAllBytes(Path.Combine(backup, "changes.json"), JsonSerializer.SerializeToUtf8Bytes(changes));
            if (!before.SequenceEqual(Snapshot(story))) throw new IOException("저장 중 외부 변경");
            // 교체에 쓰는 임시 파일도 같은 볼륨의 .ked 아래에만 둔다.
            void Replace(string source, string target)
            {
                string temp = Path.Combine(work, Guid.NewGuid().ToString("N"));
                File.Copy(source, temp);
                try { File.Move(temp, target, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new IOException($"파일 교체 실패 · {target}", e);
                }
            }
            Directory.Move(backup, recovery);
            var applied = new Stack<string>();
            try
            {
                foreach (string path in changes)
                {
                    string target = Path.Combine(story.Project, path);
                    KedProject.CheckPath(target);
                    if ((File.Exists(target) ? KedProject.Hash(target) : null) != before.GetValueOrDefault(path))
                        throw new IOException($"저장 중 외부 변경 · {path}");
                    if (after.ContainsKey(path))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        Replace(Path.Combine(copy.Project, path), target);
                    }
                    else File.Delete(target);
                    applied.Push(path);
                }
                if (!after.SequenceEqual(Snapshot(story))) throw new IOException("반영 중 외부 변경");
            }
            catch
            {
                foreach (string path in applied)
                {
                    string target = Path.Combine(story.Project, path);
                    KedProject.CheckPath(target);
                    if ((File.Exists(target) ? KedProject.Hash(target) : null) != after.GetValueOrDefault(path))
                        throw new IOException($"복구 중 외부 변경 · {path}");
                    if (before.ContainsKey(path)) Replace(Path.Combine(recovery, path), target);
                    else File.Delete(target);
                }
                Directory.Move(recovery, backup);
                throw;
            }
            Directory.Move(recovery, backup);
            return run;
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }
}
