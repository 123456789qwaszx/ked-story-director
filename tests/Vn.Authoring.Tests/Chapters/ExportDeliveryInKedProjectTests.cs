using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests.Chapters;

/// <summary>
/// <b>ked 프로젝트 안의 보내기</b>(2026-12-10 · 런타임 docs/PLAN_player.md §6 · D8) — <c>&lt;ked 프로젝트&gt;/stories/&lt;이야기&gt;</c>의 프로젝트는 보낼 곳을
/// 적지 않아도 게임 폴더(<c>game/story/&lt;이야기&gt;</c>)로 간다. 대사 Yarn은 연출 층이 없을 때만 — 층이 생기면 보내지 않고, 보낸 것은 그대로 둔다.
/// 프로젝트도 이야기도 지어낸 것이다.
/// </summary>
public sealed class ExportDeliveryInKedProjectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vn-delivery-work", Guid.NewGuid().ToString("N"));

    public ExportDeliveryInKedProjectTests()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, KedProject.FileName), """{ "format": "ked-project/1", "name": "지어낸 프로젝트" }""");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Root => Path.Combine(_root, "work");

    private string Manifest => Path.Combine(Root, "stories", "tale", "project.vnproject.json");

    private string Game => Path.Combine(Root, "game", "story", "tale");

    private string Staging => Path.Combine(Root, "stories", "tale", "staging");

    private static string[] Names(string folder, string pattern) =>
        Directory.Exists(folder) ? [.. Directory.GetFiles(folder, pattern).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)] : [];

    [Fact]
    public void 적지_않아도_게임_폴더로_가고_폴더는_만든다()
    {
        Export("ch01");
        Assert.False(Directory.Exists(Game));

        ExportDeliveryRun run = ExportDelivery.Deliver(Manifest, ExportDestinations.None);

        Assert.Equal(
            File.ReadAllBytes(ChapterExportService.ExportPathFor(Manifest, "ch01")),
            File.ReadAllBytes(Path.Combine(Game, "ch01" + ChapterExportService.ExportFileSuffix)));
        Assert.NotEmpty(Names(Game, "*.yarn"));   // 연출 층이 없다 — 대사 Yarn이 곧 게임 Yarn이다
        Assert.Equal(Names(ChapterYarnExporter.FolderFor(Manifest), "*.yarn"), Names(Game, "*.yarn"));
        Assert.Empty(Names(Game, "*" + AtomicFile.TempSuffix));
        Assert.Null(run.Problem);
        Assert.Contains("복제한 곳 → 진행 JSON game/story/tale · 대사 Yarn game/story/tale", run.Where);
        Assert.False(File.Exists(ExportDestinations.PathFor(Manifest)));   // 스스로 정한 자리는 적지 않는다
    }

    [Fact]
    public void 연출_층이_있으면_대사_Yarn은_보내지_않고_알린다()
    {
        Export("ch01");
        Directory.CreateDirectory(Staging);

        ExportDeliveryRun run = ExportDelivery.Deliver(Manifest, ExportDestinations.None);

        Assert.True(File.Exists(Path.Combine(Game, "ch01" + ChapterExportService.ExportFileSuffix)));
        Assert.Empty(Names(Game, "*.yarn"));
        Assert.Null(run.Problem);   // 잘못이 아니다
        Assert.Contains("진행 JSON game/story/tale", run.Where);
        Assert.Contains("대사 Yarn — 연출 층이 있어 게임 폴더로 보내지 않았습니다", run.Where);
        Assert.Contains("연출 층이 있어", (new ChapterExportRun([], []) with { Delivery = run }).WhereNotice);
    }

    [Fact]
    public void 연출_층이_생기면_이미_보낸_대사_Yarn은_걷지_않고_둔다()
    {
        Export("ch01", "ch02");
        ExportDelivery.Deliver(Manifest, ExportDestinations.None);
        string[] sent = Names(Game, "*.yarn");
        Assert.NotEmpty(sent);

        // 연출 층이 섰다 — 그 뒤로 챕터를 하나 걷고 다시 저장해도, 게임 폴더의 Yarn은 합치기의 것이라 건드리지 않는다.
        Directory.CreateDirectory(Staging);
        Export("ch01");
        ExportDeliveryRun run = ExportDelivery.Deliver(Manifest, ExportDestinations.None);

        Assert.Equal(sent, Names(Game, "*.yarn"));
        Assert.Equal(["ch01" + ChapterExportService.ExportFileSuffix], Names(Game, "*" + ChapterExportService.ExportFileSuffix));   // 진행 JSON은 여전히 이 툴의 것
        Assert.DoesNotContain(".yarn", run.Where!.Split("연출 층")[0]);   // 걷었다고 말하지 않는다
        Assert.DoesNotContain(nameof(ExportFormat.DialogueYarn),
            File.ReadAllText(Path.Combine(Path.GetDirectoryName(Manifest)!, "exported", ExportDelivery.RecordFileName)));   // 기록에서 놓았다
    }

    [Fact]
    public void 적힌_것이_먼저다()
    {
        Export("ch01");
        string elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);

        ExportDeliveryRun run = ExportDelivery.Deliver(
            Manifest, ExportDestinations.None.With(ExportFormat.Progression, ExportDestinations.Relativize(Manifest, elsewhere)));

        Assert.True(File.Exists(Path.Combine(elsewhere, "ch01" + ChapterExportService.ExportFileSuffix)));
        Assert.Empty(Names(Game, "*" + ChapterExportService.ExportFileSuffix));
        Assert.NotEmpty(Names(Game, "*.yarn"));   // 적지 않은 칸은 ked 프로젝트의 자리로
        Assert.Null(run.Problem);
    }

    [Fact]
    public void 대사_Yarn을_게임_폴더로_적은_것은_ked_프로젝트_안에서도_받지_않는다()
    {
        // 적지 않고 가는 것(연출 층이 없는 이야기)만 게임 폴더로 간다 — 손으로 같은 폴더를 적은 것은 지금까지처럼 막는다.
        Export("ch01");
        Directory.CreateDirectory(Staging);

        ExportDeliveryRun run = ExportDelivery.Deliver(
            Manifest, ExportDestinations.None.With(ExportFormat.DialogueYarn, ExportDestinations.Relativize(Manifest, Game)));

        Assert.Empty(Names(Game, "*.yarn"));
        Assert.Contains("게임 폴더와 같은 곳으로는 복제하지 않습니다", run.Problem);
    }

    [Fact]
    public void 갈_곳은_적힌_것과_프로젝트의_자리와_연출_층으로_정해진다()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Manifest)!);

        ExportPlace yarn = ExportDestinations.None.PlaceOf(Manifest, ExportFormat.DialogueYarn);
        Assert.Equal(Game, yarn.Folder);
        Assert.True(yarn.FromProject);
        Assert.Equal("game/story/tale", yarn.Label);

        Directory.CreateDirectory(Staging);
        ExportPlace held = ExportDestinations.None.PlaceOf(Manifest, ExportFormat.DialogueYarn);
        Assert.Null(held.Folder);
        Assert.True(held.HeldForStaging);
        Assert.Equal(Game, ExportDestinations.None.PlaceOf(Manifest, ExportFormat.Progression).Folder);   // 진행 JSON은 층과 상관없다

        ExportPlace written = ExportDestinations.None.With(ExportFormat.DialogueYarn, "../out").PlaceOf(Manifest, ExportFormat.DialogueYarn);
        Assert.False(written.FromProject);
        Assert.Equal("../out", written.Label);

        // ked 프로젝트 밖 — 적지 않으면 보내지 않는다(지금까지와 같다).
        string outside = Path.Combine(_root, "alone", "project.vnproject.json");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        Assert.All(ExportDestinations.None.PlacesOf(outside), place => Assert.Null(place.Folder));
    }

    /// <summary>그 챕터들만 든 프로젝트를 저장하고 exported/로 낸다(다시 읽기의 내보내기와 같다 — 없는 챕터의 파일은 걷힌다).</summary>
    private void Export(params string[] chapterIds)
    {
        var editor = new ProjectEditor(new StoryProject());

        foreach (string chapterId in chapterIds)
        {
            DialogueNode card = editor.AddDialogueNode(TestChapter.Board(editor, chapterId).Id, "scene01", 0, 0);
            editor.SetScriptLineText(card.Id, card.Script.ActiveLines.First().Id, "라루", $"{chapterId}의 첫 줄");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Manifest)!);
        ProjectStore.Save(Manifest, editor.Project);

        ChapterExportRun run = new ChapterExportService().ExportAll(
            [.. chapterIds.Select(id => new ChapterEntry(id, editor.FindChapter(id)!.ToGraphModel(id)))], Manifest, editor.Project);
        Assert.True(run.AllExported, run.Notice);
    }
}
