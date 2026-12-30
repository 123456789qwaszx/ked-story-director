using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

public sealed class KedProjectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"L08 한글 {Guid.NewGuid():N}");
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static readonly string Fixtures = Environment.GetEnvironmentVariable("L08_FIXTURES") ??
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../ked-launcher/docs/L08/fixtures"));

    [Fact]
    public void TemporaryProjectAllowsSystemPathsButRejectsNestedLinks()
    {
        Directory.CreateDirectory(_root);
        KedProject.CheckPath(Path.Combine(_root, "story", "project.vnproject.json"));
        if (OperatingSystem.IsWindows()) return; // Windows에서 링크 생성은 별도 권한이 필요하다.
        if (OperatingSystem.IsMacOS())
        {
            KedProject.CheckPath("/var/folders");
            KedProject.CheckPath("/tmp");
        }
        string target = Directory.CreateDirectory(Path.Combine(_root, "original")).FullName;
        string link = Path.Combine(_root, "story");
        Directory.CreateSymbolicLink(link, target);
        Assert.Throws<InvalidDataException>(() => KedProject.CheckPath(Path.Combine(link, "project.vnproject.json")));
    }

    private sealed class FixtureFactAttribute : FactAttribute
    {
        public FixtureFactAttribute(bool windowsOnly = false)
        {
            if (!Directory.Exists(Fixtures)) Skip = "Set L08_FIXTURES to the L08 fixtures directory.";
            if (windowsOnly && !OperatingSystem.IsWindows()) Skip = "Windows FileShare semantics";
        }
    }

    private sealed class FixtureTheoryAttribute : TheoryAttribute
    {
        public FixtureTheoryAttribute() { if (!Directory.Exists(Fixtures)) Skip = "Set L08_FIXTURES to the L08 fixtures directory."; }
    }

    private KedStory Copy(string name)
    {
        string input = Path.Combine(Fixtures, name);
        foreach (string path in Directory.GetFiles(input, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(_root, Path.GetRelativePath(input, path));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target);
        }
        return KedProject.Require(new KedStory(_root).Manifest);
    }

    private string[] Snapshot() => Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
        .Order().Select(f => Path.GetRelativePath(_root, f) + " " + KedProject.Hash(f)).ToArray();

    [FixtureTheory]
    [InlineData("dialogue", "letter", 1)]
    [InlineData("classic", "z_depart", 2)]
    [InlineData("cycle", "ch_open", 8)]
    public void SaveAndReopen(string name, string start, int count)
    {
        var story = Copy(name);
        var project = ProjectStore.Load(story.Manifest).Project;
        var editor = new ProjectEditor(project);
        editor.ApplyScenarioText(project.StartNodeId!, "새 문장");
        string[] final = Directory.GetFiles(story.GameFolder, "*.yarn").Select(KedProject.Hash).ToArray();
        if (name == "classic")
        {
            DirectorSave.ExportCopy(story.Manifest, project, story.ProjectHash);
            Assert.Equal(final, Directory.GetFiles(story.GameFolder, "*.yarn").Select(KedProject.Hash));
        }
        else
        {
            Directory.CreateDirectory(story.StagingFolder);
            DirectorSave.Save(story.Manifest, project, story.ProjectHash);
            Assert.Contains(Directory.GetFiles(story.GameFolder, "*.yarn"), f => File.ReadAllText(f).Contains("새 문장"));
        }
        var index = KedProject.Read(Path.Combine(story.GameFolder, "index.json"));
        Assert.Equal(start, index.GetProperty("startChapterId").GetString());
        Assert.Equal(count, index.GetProperty("chapters").GetArrayLength());
        Assert.Equal(project.Chapters.Select(c => c.ChapterId + ".progression.json"),
            index.GetProperty("chapters").EnumerateArray().Select(e => e.GetString()));
        var loaded = ProjectStore.Load(story.Manifest).Project;
        Assert.Equal("새 문장", loaded.FindDialogue(loaded.StartNodeId)!.Script.Text("demo_001").Text);
        var record = KedProject.Read(Path.Combine(_root, "story/exported/.delivered.json"));
        foreach (var item in record.GetProperty("files").EnumerateArray())
        {
            Assert.Equal("../../game/script", item.GetProperty("folder").GetString());
            Assert.Equal(KedProject.Hash(Path.Combine(story.GameFolder, item.GetProperty("name").GetString()!)),
                item.GetProperty("sha256").GetString());
        }
        if (Environment.GetEnvironmentVariable("L08_EVIDENCE") is { } folder)
            File.WriteAllLines(Path.Combine(folder, name + ".txt"), Snapshot());
    }

    [FixtureFact]
    public void IndependentSaveComposesExistingStagingWithoutExternalPrograms()
    {
        var story = Copy("classic");
        var project = ProjectStore.Load(story.Manifest).Project;
        var stage = Assert.Single(story.ActiveStaging());
        var before = KedProject.Hash(stage);
        new ProjectEditor(project).ApplyScenarioText(project.StartNodeId!, "새 문장");
        var run = DirectorSave.Save(story.Manifest, project, story.ProjectHash);
        Assert.NotNull(run.Composed);
        Assert.Equal(before, KedProject.Hash(stage));
        string final = File.ReadAllText(Path.Combine(story.GameFolder, "z_depart_room.yarn"));
        Assert.Contains("새 문장", final);
        Assert.Contains("shot_zoom", final);
    }

    [FixtureTheory]
    [InlineData("external")]
    [InlineData("record")]
    [InlineData("staging")]
    [InlineData("compose")]
    [InlineData("missing")]
    public void FailurePreservesFiles(string problem)
    {
        var story = Copy("classic");
        string path = Path.Combine(story.GameFolder, "a_arrive_room.yarn");
        var project = ProjectStore.Load(story.Manifest).Project;
        project.Title += "!";
        if (problem == "external") File.AppendAllText(path, "!");
        if (problem == "missing") File.Delete(path);
        if (problem == "record") File.WriteAllText(Path.Combine(_root, "story/exported/.delivered.json"), """{"files":[],"files":[]}""");
        if (problem == "staging") File.Delete(Directory.GetFiles(story.StagingFolder, "*.yarn").Single());
        if (problem == "compose")
        {
            string stage = Assert.Single(story.ActiveStaging());
            File.WriteAllText(stage, File.ReadAllText(stage).Replace("demo_001","missing_001"));
        }
        string[] before = Snapshot();
        Assert.ThrowsAny<Exception>(() => DirectorSave.Save(story.Manifest, project, story.ProjectHash));
        Assert.Equal(before, Snapshot());
    }

    [FixtureTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetiredOnlyRequiresVerifiedRemoval(bool workbench)
    {
        var story = Copy("classic");
        string archive = Path.Combine(story.StagingFolder, "scene.RETIRED.YARN");
        File.Move(Assert.Single(story.ActiveStaging()), archive);
        string original = KedProject.Hash(archive);
        Assert.Empty(story.ActiveStaging());
        var project = ProjectStore.Load(story.Manifest).Project;
        project.Title += "!";
        void Save(bool approved)
        {
            if (workbench) DirectorSave.ExportCopy(story.Manifest, project, story.ProjectHash, approved);
            else DirectorSave.Save(story.Manifest, project, story.ProjectHash, confirmRemoval: approved);
        }
        var before = Snapshot();
        string fingerprint = KedProject.Hash(story.CompositionRecord);
        Assert.Equal(fingerprint, ExportDelivery.PendingRemoval(story));
        Assert.Equal(fingerprint, Assert.Throws<StagingRemovalException>(() => Save(false)).Fingerprint);
        Assert.Equal(before, Snapshot());

        string output = Path.Combine(story.GameFolder, "z_depart_room.yarn");
        byte[] bytes = File.ReadAllBytes(output);
        File.AppendAllText(output, "!");
        before = Snapshot();
        Assert.Throws<InvalidDataException>(() => Save(true));
        Assert.Equal(before, Snapshot());
        File.WriteAllBytes(output, bytes);
        Save(true);
        Assert.False(File.Exists(story.CompositionRecord));
        Assert.Equal(original, KedProject.Hash(archive));
        var record = KedProject.Read(Path.Combine(_root, "story/exported/.delivered.json"));
        var yarn = record.GetProperty("files").EnumerateArray()
            .Where(e => e.GetProperty("format").GetString() == "DialogueYarn").ToArray();
        Assert.Equal(2, yarn.Length);
        foreach (var entry in yarn)
        {
            string name = entry.GetProperty("name").GetString()!;
            string hash = KedProject.Hash(Path.Combine(story.GameFolder, name));
            Assert.Equal(hash, entry.GetProperty("sha256").GetString());
            Assert.Equal(hash, KedProject.Hash(Path.Combine(_root, "story/exported/yarn", name)));
        }
    }

    [FixtureFact]
    public void EmptyLedgerAndInvalidArchiveNeedNoComposerOrApproval()
    {
        var story = Copy("dialogue");
        Directory.CreateDirectory(story.StagingFolder);
        string archive = Path.Combine(story.StagingFolder, "old.retired.yarn");
        File.WriteAllText(archive, "보관 메모");
        File.WriteAllText(story.CompositionRecord, """{"files":{}}""");
        Assert.Null(ExportDelivery.PendingRemoval(story));
        var run = DirectorSave.Save(story.Manifest, ProjectStore.Load(story.Manifest).Project, story.ProjectHash);
        Assert.Null(run.Composed);
        Assert.False(File.Exists(story.CompositionRecord));
        Assert.Equal("보관 메모", File.ReadAllText(archive));
    }

    [FixtureFact]
    public void SplitYarnOwnershipBlocksRemoval()
    {
        var story = Copy("classic");
        File.Delete(Assert.Single(story.ActiveStaging()));
        string path = Path.Combine(_root, "story/exported/.delivered.json");
        var original = KedProject.Read(path).GetProperty("files").EnumerateArray().Cast<object>();
        string name = "a_arrive_room.yarn";
        string sha256 = KedProject.Hash(Path.Combine(story.GameFolder, name));
        var files = original.Append(new { format = "DialogueYarn", folder = "../../game/script", name, sha256 });
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { files }));
        var remaining = new Dictionary<string, string> { ["z_depart_room.yarn"] =
            KedProject.Hash(Path.Combine(story.GameFolder, "z_depart_room.yarn")) };
        File.WriteAllText(story.CompositionRecord, System.Text.Json.JsonSerializer.Serialize(new { files = remaining }));
        var before = Snapshot();
        Assert.Throws<InvalidDataException>(() => ExportDelivery.PendingRemoval(story));
        Assert.Throws<InvalidDataException>(() => DirectorSave.Save(story.Manifest,
            ProjectStore.Load(story.Manifest).Project, story.ProjectHash, confirmRemoval: true));
        Assert.Equal(before, Snapshot());
    }

    [FixtureFact]
    public void ApprovalDoesNotApplyToAnotherLedger()
    {
        var story = Copy("classic");
        File.Delete(Assert.Single(story.ActiveStaging()));
        var project = ProjectStore.Load(story.Manifest).Project;
        var approved = ExportDelivery.PendingRemoval(story);
        File.AppendAllText(story.CompositionRecord, " ");
        var before = Snapshot();
        var error = Assert.Throws<StagingRemovalException>(() =>
            DirectorSave.Save(story.Manifest, project, story.ProjectHash, approvedRemoval: approved));
        Assert.NotEqual(approved, error.Fingerprint);
        Assert.Equal(before, Snapshot());
    }

    [FixtureFact(true)]
    public void LockedLedgerRollsBackApprovedRemoval()
    {
        var story = Copy("classic");
        File.Delete(Assert.Single(story.ActiveStaging()));
        var project = ProjectStore.Load(story.Manifest).Project;
        project.Title += "!";
        var before = Snapshot();
        using var locked = File.Open(story.CompositionRecord, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Record.Exception(() => DirectorSave.Save(story.Manifest, project, story.ProjectHash, confirmRemoval: true));
        Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
        Assert.Equal(before, Snapshot());
    }

    [FixtureFact]
    public void ConfirmLastRemoval()
    {
        var story = Copy("classic");
        File.Delete(Directory.GetFiles(story.StagingFolder, "*.yarn").Single());
        DirectorSave.Save(story.Manifest, ProjectStore.Load(story.Manifest).Project, story.ProjectHash, confirmRemoval: true);
        Assert.False(File.Exists(Path.Combine(story.StagingFolder, ".composed.json")));
        Assert.DoesNotContain("shot_zoom", File.ReadAllText(Path.Combine(story.GameFolder, "z_depart_room.yarn")));
    }

    [FixtureFact(true)]
    public void LockedIndexRollsBack()
    {
        var story = Copy("dialogue");
        var project = ProjectStore.Load(story.Manifest).Project;
        project.Title += "!";
        new ProjectEditor(project).ApplyScenarioText(project.StartNodeId!, "수정");
        var before = Snapshot();
        using var locked = File.Open(Path.Combine(story.GameFolder, "index.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Contains("index.json", Assert.Throws<IOException>(() =>
            DirectorSave.Save(story.Manifest, project, story.ProjectHash)).Message);

        Assert.Equal(before, Snapshot());
    }

    [FixtureFact]
    public void StartDoesNotReorderChapters()
    {
        var story = Copy("classic");
        var project = ProjectStore.Load(story.Manifest).Project;
        project.StartNodeId = project.Files[1].Nodes.Single().Id;
        DirectorSave.ExportCopy(story.Manifest, project, story.ProjectHash);
        var index = KedProject.Read(Path.Combine(story.GameFolder, "index.json"));
        Assert.Equal("a_arrive", index.GetProperty("startChapterId").GetString());
        Assert.Equal("z_depart.progression.json", index.GetProperty("chapters")[0].GetString());
    }

    [FixtureFact]
    public void DraftRejectsChangedManifestAndEscapingChapter()
    {
        var story = Copy("dialogue");
        var project = ProjectStore.Load(story.Manifest).Project;
        var hash = story.ProjectHash;
        File.AppendAllText(Path.Combine(_root, KedProject.FileName), " ");
        Assert.Throws<InvalidDataException>(() => DirectorSave.ExportCopy(story.Manifest, project, hash));
        File.WriteAllText(story.Manifest, File.ReadAllText(story.Manifest).Replace("chapters/", "../"));
        var before = Snapshot();
        Assert.Throws<InvalidDataException>(() => DirectorSave.ExportCopy(story.Manifest, project, story.ProjectHash));
        Assert.Equal(before, Snapshot());
    }

    [FixtureFact]
    public void EmptyReadAndUnsafePaths()
    {
        var story = Copy("empty");
        Assert.Single(Directory.GetFileSystemEntries(_root));
        Assert.Throws<InvalidDataException>(() => KedProject.Require(Path.Combine(_root, "other", "project.vnproject.json")));
        foreach (string name in new[] { "story/a.vnstory.json", "chapters/../a.vnstory.json", "chapters/CON.vnstory.json" })
            Assert.Throws<InvalidDataException>(() => ProjectStore.NormalizeRelativeStoryPath(name));
        Assert.Single(Directory.GetFileSystemEntries(_root));
    }
}
