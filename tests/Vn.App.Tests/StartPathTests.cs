using Avalonia.Threading;
using Vn.App.Services;

namespace Vn.App.Tests;

/// <summary>
/// 켤 때 받은 경로(2026-12-11 — 런처가 이야기를 골라 이 툴을 연다). 받은 프로젝트가 열린 채로 뜬다 — 프로젝트 파일이나 그것이 든 폴더.
/// </summary>
public class StartPathTests
{
    private static string TempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"VnTool.StartPath.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>카드 하나가 든 프로젝트를 그 폴더에 저장해 둔다 — 프로젝트 파일의 경로를 돌려준다.</summary>
    private static string SaveProject(string folder)
    {
        var session = new AuthoringSession();
        session.NewProject();
        session.Editor.EnsureChapter("ch01");
        session.Editor.AddDialogueNode(session.Editor.EnsureChapterBoard("ch01"), "scene01", 0, 0);

        string path = Path.Combine(folder, "tale.vnproject.json");
        session.Save(path);
        return path;
    }

    private static MainWindow Show(string? startPath)
    {
        var window = new MainWindow(startPath) { Width = 1400, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [Fact]
    public void 명령줄의_이름_없는_첫_인자가_열_것이다()
    {
        Assert.Null(App.StartPath(null));
        Assert.Null(App.StartPath([]));
        Assert.Null(App.StartPath(["", "  "]));
        Assert.Equal(@"C:\작품\stories\tale\tale.vnproject.json", App.StartPath([@"C:\작품\stories\tale\tale.vnproject.json"]));
        Assert.Equal("이야기", App.StartPath(["--어떤-옵션", "이야기", "둘째"]));
    }

    [Fact]
    public void 프로젝트_파일을_받으면_그_프로젝트를_연_채_뜬다() => HeadlessUi.Run(() =>
    {
        string folder = TempDirectory();

        try
        {
            string path = SaveProject(folder);
            MainWindow window = Show(path);

            Assert.Equal(path, window.SessionProbe.ProjectPath);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void 프로젝트가_든_폴더를_받아도_연다() => HeadlessUi.Run(() =>
    {
        string folder = TempDirectory();

        try
        {
            string path = SaveProject(folder);
            MainWindow window = Show(folder);

            Assert.Equal(path, window.SessionProbe.ProjectPath);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void 없는_경로를_받으면_까닭을_말하고_빈_창으로_뜬다() => HeadlessUi.Run(() =>
    {
        string missing = Path.Combine(Path.GetTempPath(), $"VnTool.StartPath.없는-폴더.{Guid.NewGuid():N}");
        MainWindow window = Show(missing);

        Assert.Null(window.SessionProbe.ProjectPath);
        Assert.Contains(missing, window.SessionProbe.StatusMessage);
        window.Close();
    });
}
