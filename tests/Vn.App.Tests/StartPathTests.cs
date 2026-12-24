using Avalonia.Threading;
using Ked.Workspace;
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

    private static MainWindow Show(string? startPath, StoryStart mode = StoryStart.Open)
    {
        var window = new MainWindow(startPath, mode) { Width = 1400, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [Fact]
    public void 작품_폴더는_원고_하나를_바로_열고_여럿이면_먼저_선택한다() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            string marker = Path.Combine(root, "ked-project.json");
            File.WriteAllText(marker, "{}");
            string SaveStory(string name) => SaveProject(Directory.CreateDirectory(Path.Combine(root, "stories", name)).FullName);
            string first = SaveStory("MainStory");
            SaveStory(".backup");
            var window = Show(root);
            try
            {
                Assert.True(window.SessionProbe.ProjectPath == first, window.SessionProbe.StatusMessage);
                Assert.Contains(Path.GetFileName(root) + "  /  MainStory", window.Title);
            }
            finally { window.Close(); }
            var second = SaveStory("SideStory");
            window = Show(marker);
            try
            {
                Assert.Null(window.SessionProbe.ProjectPath);
                var dialog = Assert.Single(window.OwnedWindows);
                dialog.Close(Path.GetDirectoryName(second)!);
                Dispatcher.UIThread.RunJobs();
                Assert.True(second == window.SessionProbe.ProjectPath, window.SessionProbe.StatusMessage);
            }
            finally { window.Close(); }
            window = Show(root);
            try
            {
                Assert.Single(window.OwnedWindows).Close();
                Dispatcher.UIThread.RunJobs();
                Assert.Null(window.SessionProbe.ProjectPath);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public void 런처가_연_원고는_포커스를_빼앗지_않고_현재_줄을_따라간다() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, "ked-project.json"), "{}");
            string folder = Directory.CreateDirectory(Path.Combine(root, "stories", "MainStory")).FullName;
            string path = Path.Combine(folder, "tale.vnproject.json");
            var session = new AuthoringSession();
            session.NewProject();
            session.Editor.EnsureChapter("ch01");
            var card = session.Editor.AddDialogueNode(session.Editor.EnsureChapterBoard("ch01"), "scene01", 0, 0);
            session.Editor.ApplyScenarioText(card.Id, "첫 줄\n둘째 줄");
            var lines = session.Project.FindDialogue(card.Id)!.Script.ActiveLines.Select(l => l.Id).ToArray();
            session.Save(path);
            var window = new MainWindow(path) { ShowActivated = false };
            string key = WorkspaceWire.NewId();
            var wire = new WorkspaceWire(key, "writer", path);
            window.ConnectWorkspace(key, path);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            string? Send(string command, string line)
            {
                var pending = wire.Send(wire.Create(command, line, 1));
                while (!pending.IsCompleted)
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(5);
                }
                return pending.GetAwaiter().GetResult()?.Result;
            }
            try
            {
                Assert.Contains(Path.GetFileName(root) + "  /  MainStory", window.Title);
                Assert.Null(window.SessionProbe.ProjectPath);
                Assert.Equal("completed", Send("follow", lines[1]));
                Assert.Equal(lines[1], window.DialogueEditorProbe.SelectedLineId);
                Assert.False(window.IsActive);
                Assert.Equal("completed", Send("locate", lines[0]));
                Assert.Equal("busy", Send("follow", lines[1]));
                Assert.Equal(lines[0], window.DialogueEditorProbe.SelectedLineId);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 런처에서_처음_쓰면_첫_카드가_저장되고_다시_만들어도_덮지_않는다(bool empty) => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, "ked-project.json"), "{}");
            string folder = Path.Combine(root, "stories", "MainStory");
            if (empty)
            {
                Directory.CreateDirectory(folder);
            }
            StoryStart mode = empty ? StoryStart.InitializeEmpty : StoryStart.Create;
            MainWindow created = Show(folder, mode);
            string path = Path.Combine(folder, "project.vnproject.json");
            Assert.True(created.SessionProbe.ProjectPath == path, created.SessionProbe.StatusMessage);
            Assert.Single(Assert.Single(created.SessionProbe.Project.Chapters).Episodes);
            Assert.Single(created.SessionProbe.Project.EnumerateNodes());
            Assert.True(!created.SessionProbe.IsDirty, created.SessionProbe.StatusMessage);
            created.Close();

            string before = File.ReadAllText(path);
            MainWindow duplicate = Show(folder, mode);
            Assert.Null(duplicate.SessionProbe.ProjectPath);
            duplicate.Close();
            Assert.Equal(before, File.ReadAllText(path));
            MainWindow reopened = Show(path);
            Assert.True(reopened.SessionProbe.ProjectPath == path, reopened.SessionProbe.StatusMessage);
            Assert.Single(Assert.Single(reopened.SessionProbe.Project.Chapters).Episodes);
            reopened.Close();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void 작품_밖이나_사용_중인_폴더에는_원고를_만들지_않는다() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            string folder = Path.Combine(root, "stories", "test");
            MainWindow outside = Show(folder, StoryStart.Create);
            Assert.False(Directory.Exists(folder));
            outside.Close();
            File.WriteAllText(Path.Combine(root, "ked-project.json"), "{}");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "notes");
            MainWindow occupied = Show(folder, StoryStart.InitializeEmpty);
            Assert.Null(occupied.SessionProbe.ProjectPath);
            Assert.Single(Directory.GetFiles(folder));
            occupied.Close();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void 생성_직전에_기존_원고가_발견되어도_열어_수정하지_않는다() => HeadlessUi.Run(() =>
    {
        string folder = TempDirectory();
        try
        {
            string path = SaveProject(folder);
            string before = File.ReadAllText(path);
            MainWindow window = Show(Path.Combine(folder, "missing"));
            Assert.False(window.CreateProjectIn(folder, openExisting: false));
            Assert.Null(window.SessionProbe.ProjectPath);
            Assert.Equal(before, File.ReadAllText(path));
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void 기존_재생본과_다른_생성_요청을_보호한다() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, "ked-project.json"), "{}");
            string game = Directory.CreateDirectory(Path.Combine(root, "game", "story", "MainStory")).FullName;
            string script = Path.Combine(game, "chapter.yarn");
            File.WriteAllText(script, "original");
            string folder = Path.Combine(root, "stories", "MainStory");
            MainWindow occupied = Show(folder, StoryStart.Create);
            Assert.Null(occupied.SessionProbe.ProjectPath);
            Assert.False(Directory.Exists(folder));
            Assert.Equal("original", File.ReadAllText(script));
            occupied.Close();

            string busy = Directory.CreateDirectory(Path.Combine(root, "stories", "Side")).FullName;
            string marker = Path.Combine(busy, ".creating");
            File.WriteAllText(marker, "other");
            MainWindow concurrent = Show(busy, StoryStart.InitializeEmpty);
            Assert.Null(concurrent.SessionProbe.ProjectPath);
            Assert.Equal("other", File.ReadAllText(marker));
            Assert.Single(Directory.GetFiles(busy));
            concurrent.Close();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });
}
