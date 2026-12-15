using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App.Tests;

/// <summary>
/// 같은 크기와 배율에서 두 판을 비교한다. 기본 입력은 합성 프로젝트이며 외부 입력은
/// 로컬 점검 전용이다. 실제 프로젝트나 캡처를 저장소로 복사하지 않는다.
/// </summary>
public sealed class BoardCaptureProbe
{
    private sealed record Request(string Manifest, string Output, Shot[] Shots, bool HideEmpty = false);
    private sealed record Shot(string Chapter, bool Structure, double Zoom, double X, double Y, string? Node = null, string? Scene = null);

    [Fact]
    public void 두_탭을_지정한_배율과_중심에서_그린다() => HeadlessUi.Run(() =>
    {
        string? input = Environment.GetEnvironmentVariable("VN_BOARD_CAPTURE");
        if (!string.IsNullOrWhiteSpace(input))
        {
            Assert.Null(Environment.GetEnvironmentVariable("CI"));
            var request = JsonSerializer.Deserialize<Request>(File.ReadAllText(input));
            Assert.NotNull(request);
            Assert.NotEmpty(request.Shots);
            CaptureCopy(request);
            return;
        }

        string folder = Directory.CreateTempSubdirectory("vn-board-").FullName;
        var (sample, _) = HierarchyFixture.Open(folder);
        try
        {
            Capture(sample, [new("ch01", false, 0.8, 500, 300), new("ch02", true, 1, 220, 0)], folder, wide: false);
            Assert.Equal(2, Directory.GetFiles(folder, "*.png").Length);
        }
        finally
        {
            sample.Close();
            Directory.Delete(folder, recursive: true);
        }
    });

    private static void CaptureCopy(Request request)
    {
        // 구성 탭은 열기만 해도 AutoExport를 실행한다. 입력 프로젝트의 exported와
        // 배달 대상이 바뀌지 않도록 저작 데이터만 별도 디렉터리에 복제한다.
        StoryProject source = ProjectStore.Load(request.Manifest).Project;
        Directory.CreateDirectory(request.Output);
        Assert.Empty(Directory.EnumerateFileSystemEntries(request.Output));
        DirectoryInfo scratch = Directory.CreateTempSubdirectory("vn-board-copy-");
        try
        {
            string copy = Path.Combine(scratch.FullName, "project", Path.GetFileName(request.Manifest));
            ProjectStore.Save(copy, source);
            var window = new MainWindow { Width = 1920, Height = 1200 };
            window.Show();
            try
            {
                Settle(window);
                AuthoringSession session = window.SessionProbe;
                session.Open(copy);
                if (request.HideEmpty)
                {
                    session.SetHideEmptyChoices(session.Project.EnumerateNodes().Select(node => node.Id).ToArray(), true);
                }

                Capture(window, request.Shots, request.Output, wide: true);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private static void Capture(MainWindow window, Shot[] shots, string output, bool wide)
    {
        AuthoringSession session = window.SessionProbe;
        var graph = window.FindControl<GraphEditorView>("Graph")!;
        var structure = window.FindControl<ChapterGraphView>("ChapterGraph")!;
        var tabs = window.FindControl<TabControl>("MainTabs")!;
        // 도킹과 표시 옵션은 프로세스 안에서 다음 창에도 남는다. 개별 실행에서만 바꾼다.
        if (wide)
        {
            session.SetShowMinimap(false);
            session.SetShowIds(false);
        }

        foreach (StoryFile board in session.Project.Files)
        {
            session.SetFileExpanded(board.Id, expanded: true);
        }

        var report = new List<string>();
        int index = 0;
        foreach (Shot shot in shots)
        {
            Assert.InRange(shot.Zoom, 0.1, 2.0);
            tabs.SelectedIndex = shot.Structure ? MainTab.Structure : MainTab.Script;
            Settle(window);
            UserControl view = shot.Structure ? structure : graph;
            var fold = view.FindControl<Button>("FoldSideButton")!;
            if (wide && shot.Scene is null && fold.IsEffectivelyVisible)
            {
                fold.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            Assert.Contains(session.Project.Chapters, chapter => chapter.ChapterId == shot.Chapter);
            structure.SelectChapter(shot.Chapter);
            if (shot.Scene is not null)
            {
                Assert.False(shot.Structure);
                graph.SideDock.Toggle(folded: false);
                graph.HierarchyView.Fold(StoryHierarchy.ChapterKey(shot.Chapter), collapse: false);
                var scene = graph.HierarchyView.RowButton(StoryHierarchy.SceneKey(shot.Chapter, shot.Scene));
                Assert.NotNull(scene);
                scene.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            else if (shot.Node is not null)
            {
                Assert.NotNull(session.Project.FindNode(shot.Node));
                session.Select(shot.Node);
            }

            Settle(window);
            var scroll = view.FindControl<ScrollViewer>("GraphScroll")!;
            var canvas = view.FindControl<Canvas>("GraphCanvas")!;
            if (shot.Structure)
            {
                structure.ZoomTo(shot.Zoom);
            }
            else
            {
                graph.ZoomTo(shot.Zoom);
            }

            Settle(window);
            Point at = canvas.TranslatePoint(new Point(shot.X, shot.Y), scroll)!.Value;
            scroll.Offset += new Vector(at.X - (scroll.Viewport.Width / 2), at.Y - (scroll.Viewport.Height / 2));
            Settle(window);
            Assert.True(scroll.Viewport.Width > 0 && scroll.Viewport.Height > 0);
            double scale = canvas.TranslatePoint(new Point(1, 0), scroll)!.Value.X -
                canvas.TranslatePoint(default, scroll)!.Value.X;
            Assert.Equal(shot.Zoom, scale, 5);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            string name = (++index).ToString("D2");
            using var stream = new FileStream(Path.Combine(output, name + ".png"), FileMode.CreateNew);
            Assert.True(frame.PixelSize.Width > 0 && frame.PixelSize.Height > 0);
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            report.Add($"{name}\t{shot.Chapter}\t{tabs.SelectedIndex}\t{scale:F3}\t{scroll.Viewport}\t{scroll.Offset}");
        }

        File.WriteAllLines(Path.Combine(output, "views.tsv"), report);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
