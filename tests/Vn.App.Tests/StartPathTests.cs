using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vn.Authoring.Serialization;
using Ked.Workspace;
using Vn.App.Services;

namespace Vn.App.Tests;

/// <summary>
/// 작품 루트 또는 고정 원고 목차로 시작한다.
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
    internal static string CreateRoot(string root)
    {
        File.WriteAllText(Path.Combine(root, "ked-project.json"), """
            {"format":"ked-project/2","projectId":"11111111111111111111111111111111","name":"작품","template":{"id":"ked-template-classic","version":"1.0.0","fingerprint":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","contentVersion":1,"saveVersion":1}}
            """);
        return Path.Combine(root, "story", "project.vnproject.json");
    }

    private static string SaveProject(string folder)
    {
        var session = new AuthoringSession();
        session.NewProject();
        session.Editor.EnsureChapter("ch01");
        session.Editor.AddDialogueNode(session.Editor.EnsureChapterBoard("ch01"), "scene01", 0, 0);

        string path = CreateRoot(folder);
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
    public void 런처가_연_원고는_포커스를_빼앗지_않고_현재_줄을_따라간다() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        try
        {
            CreateRoot(root);
            string folder = Directory.CreateDirectory(Path.Combine(root, "story")).FullName;
            string path = Path.Combine(folder, "project.vnproject.json");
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
                Assert.Contains(Path.GetFileName(root), window.Title);
                Assert.Null(window.SessionProbe.ProjectPath);
                Assert.Equal("completed", Send("follow", lines[1]));
                Assert.Equal(lines[1], window.DialogueEditorProbe.SelectedLineId);
                Assert.False(window.IsActive);
                var model = window.SessionProbe.Project;
                string token = WorkspaceWire.NewId();
                Directory.CreateDirectory(Path.Combine(root,".ked"));
                using (File.Open(Path.Combine(root,".ked","studio-edit.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.Equal("completed", Send("studioLock",token));
                    var reader = Assert.IsType<StudioReader>(window.Content);
                    Assert.True(reader.Document.IsReadOnly);
                    Assert.Contains(lines[1], reader.Document.Text);
                    Assert.True(reader.Document.IsEffectivelyVisible);
                    Assert.Equal("stale", Send("studioSync",token + ":wrong"));
                    Assert.Equal("completed", Send("studioSync",token + ":" + EditorVersion.Read(path,true)));
                    Assert.Equal("busy", Send("hello", token));
                    Assert.Equal("rejected", Send("studioUnlock",token));
                }
                Assert.Equal("completed", Send("studioUnlock",token));
                Assert.Same(model,window.SessionProbe.Project);
                Assert.Equal("unsupported", Send("locate", lines[0]));
                Assert.Equal("completed", Send("follow", lines[0]));
                Assert.Equal("completed", Send("focus", ""));
                Assert.Equal("busy", Send("follow", lines[1]));
                Assert.Equal(lines[0], window.DialogueEditorProbe.SelectedLineId);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public void WorkbenchExportWritesOnlyTheBoundCopy() => HeadlessUi.Run(() =>
    {
        string root = TempDirectory();
        string path = CreateRoot(root);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var initial = Show(path, StoryStart.Create);
        var project = initial.SessionProbe.Project;
        string node = project.StartNodeId!;
        initial.SessionProbe.Editor.ApplyScenarioText(node, "원문");
        initial.SessionProbe.Save();
        string line = project.FindDialogue(node)!.Script.ActiveLines.Single().Id;
        initial.Close();
        string key = WorkspaceWire.NewId();
        var writer = new WorkspaceWire(key, "writer", path);
        var save = new WorkspaceWire(key + "-save", "save", path);
        var window = new MainWindow(path);
        window.ConnectWorkspace(key, path);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        string id = WorkspaceWire.NewId();
        string copy = Path.Combine(root, ".ked", id, "copy");
        string draft = Path.Combine(copy, "story", "project.vnproject.json");
        foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(copy, Path.GetRelativePath(root, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        var server = save.Serve(["save"], async call =>
        {
            if (call.Value != line) return "failed";
            var wrong = await writer.Send(writer.Create("export", id, call.Revision + 1));
            var valid = await writer.Send(writer.Create("export", id, call.Revision));
            var repeat = await writer.Send(writer.Create("export", id, call.Revision));
            return wrong?.Result == "rejected" && valid?.Result == "completed" && repeat?.Result == "rejected"
                ? "saved" : "failed";
        }, stop.Token);
        try
        {
            Assert.True(window.LocateWorkspaceLine(line));
            window.SessionProbe.Editor.ApplyScenarioText(node, "변경");
            Dispatcher.UIThread.RunJobs();
            var view = writer.Send(writer.Create("working"));
            while (!view.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
            var working = System.Text.Json.JsonSerializer.Deserialize<WorkingCopy>(view.GetAwaiter().GetResult()!.Result)!;
            Assert.Contains(working.Files!.Values, body => body.Contains("변경"));
            Assert.Equal("원문",ProjectStore.Load(path).Project.FindDialogue(node)!.Script.Text(line).Text);
            window.FindControl<MenuItem>("SaveMenuItem")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            while (window.SessionProbe.IsDirty && !stop.IsCancellationRequested)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            Assert.False(window.SessionProbe.IsDirty, window.SessionProbe.StatusMessage);
            Assert.Equal("원문", ProjectStore.Load(path).Project.FindDialogue(node)!.Script.Text(line).Text);
            Assert.Equal("변경", ProjectStore.Load(draft).Project.FindDialogue(node)!.Script.Text(line).Text);
        }
        finally
        {
            stop.Cancel();
            server.GetAwaiter().GetResult();
            window.Close();
            Directory.Delete(root, true);
        }
    });

    [Fact]
    public void 명령줄의_이름_없는_첫_인자가_열_것이다()
    {
        Assert.Null(App.StartPath(null));
        Assert.Null(App.StartPath([]));
        Assert.Null(App.StartPath(["", "  "]));
        string manifest = Path.Combine(Path.GetTempPath(), "작품", "story", "project.vnproject.json");
        Assert.Equal(manifest, App.StartPath([manifest]));
        Assert.Null(App.StartPath([Path.Combine("story", "project.vnproject.json")]));
        Assert.Null(App.StartPath(["--어떤-옵션", "이야기", "둘째"]));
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
    public void 상위_폴더를_거친_목차_경로는_열지_않는다() => HeadlessUi.Run(() =>
    {
        string folder = TempDirectory();
        try
        {
            string path = SaveProject(folder);
            MainWindow window = Show(Path.Combine(Path.GetDirectoryName(path)!, "..", "story", Path.GetFileName(path)));
            Assert.Null(window.SessionProbe.ProjectPath);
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
            CreateRoot(root);
            string folder = Path.Combine(root, "story");
            if (empty)
            {
                Directory.CreateDirectory(folder);
            }
            StoryStart mode = StoryStart.Create;
            MainWindow created = Show(Path.Combine(folder, "project.vnproject.json"), mode);
            string path = Path.Combine(folder, "project.vnproject.json");
            Assert.True(created.SessionProbe.ProjectPath == path, created.SessionProbe.StatusMessage);
            Assert.Single(Assert.Single(created.SessionProbe.Project.Chapters).Episodes);
            Assert.Single(created.SessionProbe.Project.EnumerateNodes());
            Assert.True(!created.SessionProbe.IsDirty, created.SessionProbe.StatusMessage);
            created.Close();

            string before = File.ReadAllText(path);
            MainWindow duplicate = Show(Path.Combine(folder, "project.vnproject.json"), mode);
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
            string folder = Path.Combine(root, "story");
            MainWindow outside = Show(Path.Combine(folder, "project.vnproject.json"), StoryStart.Create);
            Assert.False(Directory.Exists(folder));
            outside.Close();
            CreateRoot(root);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "notes");
            MainWindow occupied = Show(Path.Combine(folder, "project.vnproject.json"), StoryStart.Create);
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
            Assert.False(window.CreateProjectIn(path));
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
            CreateRoot(root);
            string game = Directory.CreateDirectory(Path.Combine(root, "game", "script")).FullName;
            string script = Path.Combine(game, "chapter.yarn");
            File.WriteAllText(script, "original");
            string folder = Path.Combine(root, "story");
            MainWindow occupied = Show(Path.Combine(folder, "project.vnproject.json"), StoryStart.Create);
            Assert.Null(occupied.SessionProbe.ProjectPath);
            Assert.False(Directory.Exists(folder));
            Assert.Equal("original", File.ReadAllText(script));
            occupied.Close();

            string busy = Directory.CreateDirectory(Path.Combine(root, "story")).FullName;
            string marker = Path.Combine(busy, ".creating");
            File.WriteAllText(marker, "other");
            MainWindow concurrent = Show(Path.Combine(busy, "project.vnproject.json"), StoryStart.Create);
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
