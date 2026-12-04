using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Path = System.IO.Path;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App.Tests;

/// <summary>
/// <b>[대본] 판 자동 정렬 단추</b>(2026-12-04) — AI가 쓴 프로젝트처럼 두 챕터의 카드가 한 자리에 포개진 판을 단추 하나로 갈라 세우고, 단추 이름이
/// 고른 것을 따르고, 되돌리기 한 번에 돌아온다.
/// </summary>
public sealed class DirectorArrangeTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "vn-director-arrange", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 포개진_두_챕터를_전체_정렬로_갈라_세우고_되돌리기로_돌아온다() => HeadlessUi.Run(() =>
    {
        (MainWindow window, AuthoringSession session, GraphEditorView graph) = Open();
        session.Select(null);
        Dispatcher.UIThread.RunJobs();

        Button button = graph.FindControl<Button>("ArrangeButton")!;
        Assert.Equal("전체 자동 정렬", button.Content);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        List<DialogueNode> cards = Cards(session).ToList();
        Assert.Equal(4, cards.Count);
        Assert.All(cards, card => Assert.All(cards.Where(other => !ReferenceEquals(other, card)), other =>
            Assert.True(
                Math.Abs(card.Layout.X - other.Layout.X) >= BoardSize.CardWidth ||
                Math.Abs(card.Layout.Y - other.Layout.Y) >= BoardSize.CardWritingHeight,
                $"{card.Name} · {other.Name}가 겹친다")));

        double rightOfFirst = Chapter(session, "ch01").Max(card => card.Layout.X + BoardSize.CardWidthOf(card));
        Assert.True(Chapter(session, "ch02").Min(card => card.Layout.X) > rightOfFirst);   // 챕터는 옆으로

        session.Editor.Undo();
        Dispatcher.UIThread.RunJobs();

        Assert.All(Cards(session), card => Assert.Equal((0.0, 0.0), (card.Layout.X, card.Layout.Y)));

        window.Close();
    });

    [Fact]
    public void 카드를_고르면_단추가_그_장면만_정렬한다고_말한다() => HeadlessUi.Run(() =>
    {
        (MainWindow window, AuthoringSession session, GraphEditorView graph) = Open();
        session.Select(EpisodeNaming.CardFor(session.Project, "ch01", "a")!.Id);
        Dispatcher.UIThread.RunJobs();

        Button button = graph.FindControl<Button>("ArrangeButton")!;
        Assert.Equal("장면 자동 정렬", button.Content);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        // ch02는 그대로 원점에 남는다.
        Assert.All(Chapter(session, "ch02"), card => Assert.Equal((0.0, 0.0), (card.Layout.X, card.Layout.Y)));

        window.Close();
    });

    private static IEnumerable<DialogueNode> Cards(AuthoringSession session) =>
        session.Project.EnumerateNodes().OfType<DialogueNode>();

    private static IEnumerable<DialogueNode> Chapter(AuthoringSession session, string chapterId) =>
        EpisodeNaming.BoardOf(session.Project, chapterId)!.Nodes.OfType<DialogueNode>();

    /// <summary>챕터 둘 — 에피소드 둘씩(a → b · c → d), 카드는 모두 원점에 포갠다(AI가 쓴 프로젝트처럼).</summary>
    private (MainWindow Window, AuthoringSession Session, GraphEditorView Graph) Open()
    {
        Directory.CreateDirectory(_directory);

        var editor = new Vn.Authoring.Editing.ProjectEditor(new StoryProject { Title = "자동 정렬" });

        foreach ((string chapterId, string first, string second) in new[] { ("ch01", "a", "b"), ("ch02", "c", "d") })
        {
            editor.EnsureChapter(chapterId);
            editor.EnsureChapterBoard(chapterId);
            editor.AddEpisode(chapterId, first, title: first, 0, 0, sceneId: "s1");
            editor.AddEpisode(chapterId, second, title: second, 0, 0, sceneId: "s1");
            editor.AddEdge(chapterId, first, second, optionLabel: "간다");
        }

        foreach (DialogueNode card in editor.Project.EnumerateNodes().OfType<DialogueNode>().ToList())
        {
            editor.MoveNode(card.Id, 0, 0);
        }

        string manifest = Path.Combine(_directory, "p" + ProjectManifestJson.FileExtension);
        ProjectStore.Save(manifest, editor.Project);

        var window = new MainWindow { Width = 1400, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.FindControl<TabControl>("MainTabs")!.SelectedIndex = MainTab.Script;
        Dispatcher.UIThread.RunJobs();

        AuthoringSession session = window.SessionProbe;
        session.Open(manifest);
        Dispatcher.UIThread.RunJobs();

        return (window, session, window.FindControl<GraphEditorView>("Graph")!);
    }
}
