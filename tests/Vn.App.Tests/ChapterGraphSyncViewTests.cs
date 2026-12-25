using Avalonia.Controls;
using Avalonia.LogicalTree;
using Path = System.IO.Path;
using Vn.App.Services;
using Vn.Authoring.Editing;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;
using Vn.Authoring.Tests.Fixtures;

namespace Vn.App.Tests;

/// <summary>
/// 챕터 그래프가 읽어 보여 주는 것 — 고른 에피소드의 대사 미리보기, [챕터] 탭의 스탯 표, 그리고
/// 검증 보고와 진행 JSON 자동 내보내기.
/// </summary>
public sealed class ChapterGraphSyncViewTests
{
    [Fact]
    public void 에피소드를_고르면_대사_탭에서_대사가_읽힌다() => HeadlessUi.Run(() =>
    {
        // 시나리오 그래프까지 안 가도, 챕터 그래프의 [대사] 탭에서
        // 고른 에피소드의 대사가 (읽기 전용으로) 보여야 한다. 원천은 그 에피소드 카드의 대본이다.
        using var project = new TempProject();
        (ChapterGraphView view, AuthoringSession session) = Show(project);

        WriteLines(
            session,
            "main05.02",
            ("윌로", "복도는 조용했다."),
            ("라루", "여기서 기다릴까?"),
            ("윌로", "너를 믿어."),
            ("라루", "다리가 무거워."),
            ("라루", "아직도 화가 나."),
            ("윌로", "문이 열렸다."));

        view.SelectEpisode("main05.02");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var preview = view.FindControl<SelectableTextBlock>("DialoguePreviewText")!;

        // 깊이·들여쓰기 없이 「화자: 대사」 줄이 차례로 선다.
        Assert.Equal(
            """
            윌로: 복도는 조용했다.
            라루: 여기서 기다릴까?
            윌로: 너를 믿어.
            라루: 다리가 무거워.
            라루: 아직도 화가 나.
            윌로: 문이 열렸다.
            """.ReplaceLineEndings("\n"),
            preview.Text!.ReplaceLineEndings("\n"));

        // 대사가 있으면 머리 옆에 안내문을 달지 않는다(「읽기 전용 · 고치는 곳은 …」은 걷혔다).
        Assert.Equal(string.Empty, view.FindControl<TextBlock>("DialoguePreviewHeader")!.Text);

        // 아직 대사를 안 적은 에피소드는 빈 화면 대신 그 사실을 말한다.
        view.SelectEpisode("main05.01");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(string.Empty, preview.Text);
        Assert.Contains("아직 적힌 대사가 없습니다",
            view.FindControl<TextBlock>("DialoguePreviewHeader")!.Text);
    });

    [Fact]
    public void 챕터_탭이_스탯을_고칠_수_있게_세운다() => HeadlessUi.Run(() =>
    {
        // 스탯 표는 [챕터] 탭이 조건 아래에 세운다.
        // 에피소드·간선은 그래프가 이미 그린다.
        //
        // <b>읽기 전용이 아니다</b> — 조건과 스탯은 엑셀이 아니라 챕터 그래프에서 직접 정의한다.
        //
        // 픽스처 표는 세우지 않는다. 챕터의 픽스처는 그대로다: 화면만 없다.
        using var project = new TempProject();
        (ChapterGraphView view, _) = Show(project);

        StackPanel row = view.FindControl<StackPanel>("StatListPanel")!
            .Children.OfType<StackPanel>()
            .Single(panel => Equals(panel.Tag, "stat:trust"));

        // 칸 넷(키 · 처음 값 · 최소 · 최대) + 삭제. 표시 이름 칸은 걷혔고(W2), 키는 [✎] 대신 칸에서 고친다(writer-comfort WC4).
        Assert.Equal(4, row.GetLogicalDescendants().OfType<TextBox>().Count());
        Assert.Single(row.GetLogicalDescendants().OfType<Button>());

        Assert.Null(view.FindControl<StackPanel>("FixtureListPanel"));
    });

    // ── 내보내기 — 사람 손을 기다리지 않는다 ────────────────

    [Fact]
    public void 검증_오류가_있으면_JSON이_안_나가고_사유를_말한다() => HeadlessUi.Run(() =>
    {
        // 견본 챕터의 branch05.02A는 도달 불가다 — 신뢰를 올리는 길이 없어 `신뢰높음`이 안 선다 → 거부.
        // 쓰레기가 런타임으로 넘어가는 것보다 파일이 안 나가는 편이 낫다(G8).
        using var project = new TempProject();
        (ChapterGraphView view, _) = Show(project);

        Assert.False(Directory.Exists(project.ExportFolder));

        // 사유는 상태줄이 아니라 검증 보고에 선다 — 상태줄은 다음 동작의 보고가 곧 덮는다.
        // 접힌 채로도 <b>머리글이 말한다</b> — 런타임으로 나갈 것이 안 나간 상태다.
        var expander = view.FindControl<Expander>("DiagnosticsExpander")!;
        Assert.Contains("🔴", (string)expander.Header!);
        Assert.False(expander.IsExpanded);
    });

    [Fact]
    public void 열기와_편집은_기존_출력을_보존한다() => HeadlessUi.Run(() =>
    {
        using var project = new TempProject(true, "ch01", "ch02");
        Directory.CreateDirectory(project.ExportFolder);
        string file = Path.Combine(project.ExportFolder, "ch01.progression.json");
        File.WriteAllText(file, "기존 출력");
        var (view, session) = Show(project);
        session.Editor.UpdateChapterDisplayName("ch01", "수정");
        view.Refresh();
        Assert.Equal("기존 출력", File.ReadAllText(file));
        Assert.Single(Directory.GetFiles(project.ExportFolder));
    });

    private static string Reasons(TempProject project, string chapterId, StoryProject board)
    {
        ChapterGraphModel model = board.Chapters
            .Single(chapter => chapter.ChapterId == chapterId)
            .ToGraphModel(chapterId);

        // 내보내기까지 돌린다 — 검증만 보면 코어 관문(CoreRefusals)이 낸 거부가 안 보인다.
        ChapterExportResult result = ChapterProgressionExporter.Export(model, board);

        string errors = string.Join(" || ", result.Validation.All
            .Where(item => item.Severity == ChapterDiagnosticSeverity.Error)
            .Select(item => item.Message));

        string files = Directory.Exists(project.ExportFolder)
            ? string.Join(", ", Directory.GetFiles(project.ExportFolder).Select(Path.GetFileName))
            : "(폴더 없음)";

        return $"거부={result.Refused} / 오류={(errors.Length == 0 ? "(없음)" : errors)} / 나간 것={files}";
    }

    // ── 기반 ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 그 에피소드 카드에 대사를 줄마다 적는다 — 작가가 카드에서 하는 일. 첫 줄은 카드가 설 때
    /// 함께 선 빈 줄이다.
    ///
    /// 붙여넣기(<c>ApplyScenarioText</c>)로 한 번에 넣지 않는다 — 그 빈 줄이 고쳐진 것인지
    /// 사라진 것인지 판정이 서지 않아 붙여넣기가 통째로 멈춘다.
    /// </summary>
    private static void WriteLines(
        AuthoringSession session, string episodeId, params (string Speaker, string Text)[] lines)
    {
        DialogueNode card = EpisodeNaming.CardFor(session.Project, "ch05", episodeId)!;

        for (int index = 0; index < lines.Length; index++)
        {
            string lineId = index == 0
                ? card.Script.ActiveLines.First().Id
                : session.Editor.InsertScriptLine(card.Id).Id;

            session.Editor.SetScriptLineText(card.Id, lineId, lines[index].Speaker, lines[index].Text);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static (ChapterGraphView View, AuthoringSession Session) Show(TempProject project)
    {
        var session = new AuthoringSession();
        session.Open(project.ManifestPath);

        var view = new ChapterGraphView();
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        view.Attach(session);

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return (view, session);
    }

    /// <summary>견본 챕터(ch05 복도)를 든 프로젝트. 판과 카드는 열 때 선다.</summary>
    private sealed class TempProject : IDisposable
    {
        private readonly string _directory = Path.Combine(
            Path.GetTempPath(), "vn-chapter-sync-view", Guid.NewGuid().ToString("N"));

        /// <param name="passing">
        /// 견본의 의도된 오류를 고친다 — <c>branch05.02A</c>의 관문(신뢰높음 = trust ≥ 3)에 닿게 <c>main05.01 → main05.02</c>에서
        /// trust +3. 검증을 통과해 진행 JSON이 나가는 모양(⛔ 2026-11-17까지는 `도달불가 허용` 깃발로 오류를 낮췄다 — 그 깃발은 걷혔다).
        /// </param>
        /// <param name="chapterIds">견본을 세울 챕터 Id들. 비우면 <c>ch05</c> 하나다.</param>
        public TempProject(bool passing = false, params string[] chapterIds)
        {
            string[] ids = chapterIds.Length > 0 ? chapterIds : [SampleChapters.Corridor];

            ManifestPath = SampleProject.Create(
                _directory,
                "검증 보고",
                ids.Select(id => (SampleChapters.Corridor, id)),
                project =>
                {
                    var editor = new ProjectEditor(project);

                    // 견본 하나를 여러 챕터에 세우면 EpisodeId · 카드 이름이 같다 — Yarn 노드 이름은 프로젝트에서 하나여야 하므로
                    // (2026-11-17 · ChapterYarnNames) 둘째 챕터부터 그 Id를 앞에 붙인다(카드 이름도 따라간다).
                    foreach (string id in ids.Skip(1))
                    {
                        foreach (ChapterEpisode episode in editor.FindChapter(id)!.Episodes.ToList())
                        {
                            Assert.True(EpisodeRenamer.Rename(editor, id, episode.EpisodeId, EpisodeIdIn(ids, id, episode.EpisodeId)).Renamed);
                        }
                    }

                    if (passing)
                    {
                        foreach (string id in ids)
                        {
                            editor.UpdateEdge(
                                id, EpisodeIdIn(ids, id, "main05.01"), EpisodeIdIn(ids, id, "main05.02"),
                                statChanges: "trust +3", matchOptionLabel: "계속");
                        }
                    }
                });
        }

        public string ManifestPath { get; }

        private static string EpisodeIdIn(string[] ids, string chapterId, string episodeId) =>
            chapterId == ids[0] ? episodeId : $"{chapterId}.{episodeId}";

        public string ExportFolder => Path.Combine(_directory, ChapterExportService.ExportFolderName);

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }
}
