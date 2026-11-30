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
/// [대본] 탭 하이어아키에서 챕터를 고르면 「조건 및 스탯」 탭에 그 챕터의 스탯 표(「이 챕터의 스탯」 — 스탯 · 범위)가 선다.
/// ⛔ 2026-11-30까지는 줄마다 대본에 쓰는 글 <c>{stat("키")}</c>와 [복사] 단추가 있었다 — 대사에 중괄호를 쓸 수 없게 되며(고정 검열 문구) 걷혔다.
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
    public void 챕터를_고르면_스탯_표가_스탯과_범위로_선다() => HeadlessUi.Run(() =>
    {
        (MainWindow window, AuthoringSession session) = HierarchyFixture.Open(_directory, GraphTab);
        session.Editor.AddChapterStat("ch01", "diligence", initial: 1, minimum: 0, maximum: 5);
        session.Editor.AddChapterStat("ch01", "trust", initial: 0, minimum: 0, maximum: 10);
        session.Editor.AddChapterStat("ch01", "met", type: ChapterStatType.Bool, maximum: 1);
        Dispatcher.UIThread.RunJobs();

        GraphEditorView graph = Pick(window, "ch01");

        List<string> texts = Texts(graph);
        Assert.Contains("이 챕터의 스탯", texts);
        Assert.Equal(["diligence", "trust", "met"], Side(graph).Where(control => control.Tag is string tag && tag.StartsWith("stat-row:", StringComparison.Ordinal))
            .Select(control => ((TextBlock)control).Text));   // 스탯은 키만 있다(writer-fields W2)
        Assert.Contains("0~5 · 처음 1", texts);
        Assert.Contains("활성/비활성(1/0) · 처음 비활성", texts);   // ⛔ 「참/거짓」(usability UX12)

        // 대사에 스탯을 넣는 글 · 단추는 없다.
        Assert.DoesNotContain(texts, text => text.Contains("{stat(", StringComparison.Ordinal));
        Assert.DoesNotContain(Side(graph).OfType<Button>(), button => button.Tag is string tag && tag.StartsWith("stat-", StringComparison.Ordinal));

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

    private static List<string> Texts(GraphEditorView graph) =>
        Side(graph).OfType<TextBlock>().Select(block => block.Text ?? string.Empty).ToList();
}
