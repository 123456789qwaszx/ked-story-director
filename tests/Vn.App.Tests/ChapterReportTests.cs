using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Code = Vn.Authoring.Chapters.ChapterDiagnosticCode;
using Severity = Vn.Authoring.Chapters.ChapterDiagnosticSeverity;

namespace Vn.App.Tests;

public sealed class ChapterReportTests
{
    [Fact]
    public void 종류별로_접거나_오류만_봐도_도움말을_포함한_전체_보고가_복사된다() => WithReport((_, session, view) =>
    {
        session.Editor.AddChapterCondition("ch01", "bad", "trust => 5");
        Open(view);
        var report = view.FullReport().ToArray();
        var help = Assert.Single(Panel(view).Children.OfType<Border>(), b => Equals(b.Tag, ChapterGraphView.DiagnosticHelpTag));
        Assert.Contains(((TextBlock)help.Child!).Text!, report);
        Assert.Contains(((ChapterDiagnostic)Go(view, Code.EpisodeNotConnected).Tag!).Describe(), report);

        Click(Filter(view, Severity.Error));
        Assert.True(help.IsVisible);
        Assert.False(Group(view, Code.EpisodeNotConnected).IsVisible);
        Assert.Equal(report, view.FullReport());
        Click(Filter(view, Severity.Warning));
        Assert.False(help.IsVisible);
        Assert.True(Group(view, Code.EpisodeNotConnected).IsVisible);
        Assert.Equal(report, view.FullReport());

        view.Refresh();
        Assert.False(Group(view, Code.ConditionExpressionMalformed).IsVisible);
        Click(Filter(view, "all"));
        Assert.True(Group(view, Code.ConditionExpressionMalformed).IsVisible);
        Assert.Equal(report, view.FullReport());
    });

    [Fact]
    public void 큰_경고_묶음은_접고_오류는_펼치며_다시_그려도_선택을_유지한다() => WithReport((_, session, view) =>
    {
        for (int i = 0; i < 9; i++)
        {
            session.Editor.AddEpisode("ch01", $"other{i}", "초안", 600 + i * 220, 0, sceneId: "hall");
        }

        session.Editor.AddChapterCondition("ch01", "bad", "trust => 5");
        Open(view);
        Assert.True(Panel(view).Children.OfType<Border>().Single(b => Equals(b.Tag, ChapterGraphView.DiagnosticHelpTag)).IsVisible);
        Assert.False(Go(view, Code.EpisodeNotConnected).IsEffectivelyVisible);
        Click(Group(view, Code.EpisodeNotConnected));
        Assert.True(Go(view, Code.EpisodeNotConnected).IsEffectivelyVisible);
        view.Refresh();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Go(view, Code.EpisodeNotConnected).IsEffectivelyVisible);
        Click(Filter(view, Severity.Error));
        view.SelectChapter("ch02");
        Dispatcher.UIThread.RunJobs();
        Assert.True(Go(view, Code.EpisodeNotConnected).IsEffectivelyVisible);
    });

    [Fact]
    public void 보고_문장을_끌면_글을_고르고_한번_누르면_해당_에피소드로_간다() => WithReport((window, session, view) =>
    {
        Open(view);
        view.SelectEpisode("root");
        var go = Go(view, Code.EpisodeNotConnected);
        var target = ((ChapterDiagnostic)go.Tag!).EpisodeId!;
        var line = ((Grid)go.Parent!).Children.OfType<SelectableTextBlock>().Single();
        line.BringIntoView();
        // 펼침 애니메이션 중에는 스크롤 영역이 입력을 먼저 받는다.
        Point at = default;
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            at = line.TranslatePoint(new Point(8, 9), window)!.Value;
            return window.InputHitTest(at) == line;
        }, TimeSpan.FromSeconds(3)));
        Point end = at + new Point(75, 0);
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(20, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Assert.NotEqual(line.SelectionStart, line.SelectionEnd);
        Assert.Equal(EpisodeNaming.CardFor(session.Project, "ch01", "root")!.Id, session.SelectedNodeId);
        Point next = at + new Point(125, 0);
        window.MouseDown(next, MouseButton.Left);
        window.MouseUp(next, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EpisodeNaming.CardFor(session.Project, "ch01", target)!.Id, session.SelectedNodeId);
    });

    [Fact]
    public void 선택지와_분기_진단은_각각의_인스펙터를_열고_길을_바꾸지_않는다() => WithReport((_, session, view) =>
    {
        var card = EpisodeNaming.CardFor(session.Project, "ch01", "b")!;
        var branch = session.Editor.AddBranchMarker(card.Id, card.Script.ActiveLines.First().Id);
        session.Editor.AddEdge("ch01", "root", "a");
        Open(view);
        var choice = Go(view, Code.OptionLabelBlank);
        Assert.Equal(("root", "a", ""), ((ChapterDiagnostic)choice.Tag!).Choice);
        Click(choice);
        Assert.True(view.FindControl<StackPanel>("EdgePanel")!.IsVisible);
        Click(Go(view, Code.BranchCardUnreachable));
        Assert.True(view.FindControl<StackPanel>("BranchPanel")!.IsVisible);
        Assert.Equal(branch.Name, view.FindControl<TextBox>("BranchIdBox")!.Text);
        Assert.Single(session.Project.Chapters[0].Edges);
    });

    [Fact]
    public void 주인_없는_메모로_이동해도_메모는_남는다() => WithReport((window, session, view) =>
    {
        session.Editor.SetSceneNote("ch01", "hall", "다시 검토");
        session.Editor.UpdateEpisode("ch01", "b", sceneId: "opening");
        Open(view);
        Click(Go(view, Code.SceneNoteOrphaned));
        Assert.Equal(MainTab.Script, window.FindControl<TabControl>("MainTabs")!.SelectedIndex);
        Assert.Contains(window.GetLogicalDescendants().OfType<DockPanel>(), row => row.Tag as string == "orphan-note:hall");
        Assert.Equal("다시 검토", Assert.Single(session.Project.Chapters[0].SceneNotes).Text);
    });

    private static void WithReport(Action<MainWindow, AuthoringSession, ChapterGraphView> test) => HeadlessUi.Run(() =>
    {
        var directory = Directory.CreateTempSubdirectory();
        var (window, session) = HierarchyFixture.Open(directory.FullName);
        try
        {
            var view = window.FindControl<ChapterGraphView>("ChapterGraph")!;
            view.SelectChapter("ch01");
            test(window, session, view);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    });

    private static void Open(ChapterGraphView view)
    {
        view.Refresh();
        view.FindControl<Expander>("DiagnosticsExpander")!.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
    }

    private static StackPanel Panel(ChapterGraphView view) => view.FindControl<StackPanel>("DiagnosticsPanel")!;
    private static Button Group(ChapterGraphView view, Code code) =>
        Panel(view).Children.OfType<Button>().Single(b => Equals(b.Tag, code));
    private static Button Filter(ChapterGraphView view, object tag) =>
        view.FindControl<StackPanel>("DiagnosticFilters")!.Children.OfType<Button>().Single(b => Equals(b.Tag, tag));
    private static Button Go(ChapterGraphView view, Code code) =>
        Panel(view).GetLogicalDescendants().OfType<Button>().First(b => b.Tag is ChapterDiagnostic d && d.Code == code);

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
}
