using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Path = System.IO.Path;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Chapters;

namespace Vn.App.Tests;

/// <summary>
/// [대본] 탭 하이어아키에서 챕터를 고르면 인스펙터에 그 챕터의 스탯 표가 서고, 줄마다 대본에 쓰는 글
/// <c>{stat("키")}</c>가 짝지어 있다. [복사] 단추는 2026-11-30에 걷혔다.
/// </summary>
public sealed class DirectorChapterStatsTests : IDisposable
{
    private const int GraphTab = MainTab.Script;

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "vn-director-chapter-stats", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 챕터를_고르면_스탯_표와_대사에_붙일_글이_선다() => HeadlessUi.Run(() =>
    {
        (MainWindow window, AuthoringSession session) = HierarchyFixture.Open(_directory, GraphTab);
        session.Editor.AddChapterStat("ch01", "diligence", initial: 1, minimum: 0, maximum: 5);
        session.Editor.AddChapterStat("ch01", "trust", initial: 0, minimum: 0, maximum: 10);
        session.Editor.AddChapterStat("ch01", "met", type: ChapterStatType.Bool, maximum: 1);
        Dispatcher.UIThread.RunJobs();

        GraphEditorView graph = Pick(window, "ch01");

        Assert.Equal("{stat(\"diligence\")}", Snippet(graph, "diligence").Text);
        Assert.Equal("{stat(\"trust\")}", Snippet(graph, "trust").Text);   // 표시 이름이 달라도 대본에는 키가 들어간다
        Assert.Equal("{stat(\"met\")}", Snippet(graph, "met").Text);

        List<string> texts = Texts(graph);
        Assert.Contains("trust", texts);   // 스탯은 키만 있다(writer-fields W2)
        Assert.Contains("0~5 · 처음 1", texts);
        Assert.Contains("활성/비활성(1/0) · 처음 비활성", texts);   // ⛔ 「참/거짓」(usability UX12)

        window.Close();
    });

    [Fact]
    public void 스탯_표에는_복사_단추가_없다() => HeadlessUi.Run(() =>
    {
        // ⛔ [복사] 단추는 걷혔다(2026-11-30 소유자) — 대사에 {stat()}를 넣도록 권하는 단추였다. 글은 그대로 보인다.
        (MainWindow window, AuthoringSession session) = HierarchyFixture.Open(_directory, GraphTab);
        session.Editor.AddChapterStat("ch01", "diligence", maximum: 5);
        Dispatcher.UIThread.RunJobs();

        GraphEditorView graph = Pick(window, "ch01");

        Assert.Equal("{stat(\"diligence\")}", Snippet(graph, "diligence").Text);
        Assert.DoesNotContain(Side(graph), control => control is Button && control.Tag is string tag &&
            tag.StartsWith("stat-copy:", StringComparison.Ordinal));
        Assert.DoesNotContain(Side(graph).OfType<Button>(), button => Equals(button.Content, "복사"));

        window.Close();
    });

    [Fact]
    public void 스탯이_없는_챕터는_없다고_말한다() => HeadlessUi.Run(() =>
    {
        (MainWindow window, _) = HierarchyFixture.Open(_directory, GraphTab);

        GraphEditorView graph = Pick(window, "ch02");

        Assert.Contains(Texts(graph), text => text.StartsWith("이 챕터에는 아직 스탯이 없습니다", StringComparison.Ordinal));

        window.Close();
    });

    // ── 기반 ────────────────────────────────────────────────────────────────

    private static GraphEditorView Pick(MainWindow window, string chapterId)
    {
        GraphEditorView graph = window.FindControl<GraphEditorView>("Graph")!;
        graph.HierarchyView.RowButton(StoryHierarchy.ChapterKey(chapterId))!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(chapterId, graph.InspectorHeaderText);   // 머리는 이름만(2026-11-18)

        // 스탯 표는 「조건 및 스탯」 탭에 산다 — 그 탭은 지금 챕터(방금 고른 챕터)를 보인다(side-tabs V3). 사람이 탭을 누른다.
        graph.ShowSideTab(SideTab.Conditions);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(chapterId, graph.FindControl<ComboBox>("ConditionChapterCombo")!.SelectedItem);
        return graph;
    }

    private static IEnumerable<Control> Side(GraphEditorView graph) =>
        graph.ShownSideHost.GetLogicalDescendants().OfType<Control>().Distinct()
            .Where(control => control.IsEffectivelyVisible);

    private static Control Control(string tag, GraphEditorView graph) =>
        Side(graph).Single(control => (string?)control.Tag == tag);

    private static SelectableTextBlock Snippet(GraphEditorView graph, string key) =>
        (SelectableTextBlock)Control("stat-snippet:" + key, graph);

    private static List<string> Texts(GraphEditorView graph) =>
        Side(graph).OfType<TextBlock>().Select(block => block.Text ?? string.Empty).ToList();
}
