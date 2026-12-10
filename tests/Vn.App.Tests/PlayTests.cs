using Avalonia.Threading;
using Vn.App.Services;
using Vn.Authoring.Model;
using Vn.Authoring.Playing;
using Vn.Authoring.Serialization;

namespace Vn.App.Tests;

/// <summary>
/// <b>「▶ 재생」</b>(2026-12-10 · MainWindow.Play.cs) — 저장하고 보낸 뒤, 고른 줄을 플레이어에 알린다. ked 프로젝트 밖에서는 꺼져 있다.
/// 진짜 플레이어를 켜지 않는다 — 바깥(잠금 · 자리 · 프로세스)은 가짜고, 프로젝트는 임시 폴더에 지어낸 것이다.
/// </summary>
public sealed class PlayTests
{
    private sealed class FakeOutside(string game) : IPlayerOutside
    {
        public bool Running { get; set; }

        public List<IReadOnlyList<string>> Starts { get; } = [];

        /// <summary>켤 때 게임 폴더에 있던 파일 — 보내기가 알리기보다 먼저였는지 본다.</summary>
        public string[] GameFilesAtStart { get; private set; } = [];

        public bool IsRunning(string project) => Running;

        public string? FindPlayer(out string why)
        {
            why = string.Empty;
            return Path.Combine("C:", "fake", "KedPlayer.exe");
        }

        public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
        {
            GameFilesAtStart = Directory.Exists(game) ? [.. Directory.GetFiles(game).Select(path => Path.GetExtension(path)).Distinct().Order()] : [];
            Starts.Add(arguments);
            return new Started();
        }

        private sealed class Started : IStartedPlayer
        {
            public bool HasExited => true;   // 켜지는 중으로 막히지 않게 — 그 길은 PlayerLinkTests가 본다
        }
    }

    private static string TempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"VnTool.Play.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>창을 띄우고, 카드 하나에 대사 두 줄을 쓴다 — 저장은 시험이 한다.</summary>
    private static (MainWindow Window, AuthoringSession Session, DialogueNode Card, string[] Lines) Write()
    {
        var window = new MainWindow { Width = 1400, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        AuthoringSession session = window.SessionProbe;
        session.Editor.EnsureChapter("ch01");
        DialogueNode card = session.Editor.AddDialogueNode(session.Editor.EnsureChapterBoard("ch01"), "scene01", 0, 0);
        session.Editor.ApplyScenarioText(card.Id, "첫 줄\n둘째 줄");   // 새 카드의 빈 첫 줄이 첫 줄이 되고 둘째 줄이 선다
        Dispatcher.UIThread.RunJobs();

        return (window, session, card, [.. session.Project.FindDialogue(card.Id)!.Script.ActiveLines.Select(line => line.Id)]);
    }

    [Fact]
    public void ked_프로젝트_밖에서는_꺼져_있고_풍선이_까닭을_말한다() => HeadlessUi.Run(() =>
    {
        string folder = TempDirectory();

        try
        {
            (MainWindow window, AuthoringSession session, _, _) = Write();
            Assert.False(window.PlayEnabled);   // 저장한 적 없는 프로젝트

            session.Save(Path.Combine(folder, "project.vnproject.json"));
            Dispatcher.UIThread.RunJobs();

            Assert.False(window.PlayEnabled);
            Assert.Contains("ked-project.json", window.PlayTip);

            var outside = new FakeOutside(folder);
            window.UsePlayer(outside);
            window.Play();   // F6으로 눌러도 하지 않는다

            Assert.Empty(outside.Starts);
            Assert.Contains("ked-project.json", session.StatusMessage);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void 저장하고_보낸_뒤에_고른_카드의_줄을_플레이어에_알린다() => HeadlessUi.Run(() =>
    {
        string project = TempDirectory();

        try
        {
            File.WriteAllText(Path.Combine(project, KedProject.FileName), "{}");
            string story = Path.Combine(project, "stories", "tale");
            string game = Path.Combine(project, "game", "story", "tale");
            Directory.CreateDirectory(story);

            (MainWindow window, AuthoringSession session, DialogueNode card, string[] lines) = Write();
            Assert.Equal(2, lines.Length);
            session.Save(Path.Combine(story, "project.vnproject.json"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.PlayEnabled);
            Assert.Contains("F6", window.PlayTip);

            var outside = new FakeOutside(game);
            window.UsePlayer(outside);

            // 꺼져 있다 — 고친 것을 저장해 게임 폴더에 보낸 뒤에 켠다. 고른 카드의 첫 줄에서.
            session.Editor.SetScriptLineText(card.Id, lines[0], "라루", "고친 첫 줄");
            session.Select(card.Id);
            Dispatcher.UIThread.RunJobs();
            Assert.True(session.IsDirty);

            window.Play();

            Assert.False(session.IsDirty);   // 저장했다
            Assert.Equal(["--project", project, "--line", "line:" + lines[0]], Assert.Single(outside.Starts));
            Assert.Equal([".json", ".yarn"], outside.GameFilesAtStart);   // 진행 JSON · 대사 Yarn이 먼저 가 있었다(연출 층이 없다)
            Assert.Contains("고친 첫 줄", string.Concat(Directory.GetFiles(game, "*.yarn").Select(File.ReadAllText)));
            Assert.Equal($"플레이어를 켰습니다 — line:{lines[0]}", session.StatusMessage);

            // 켜져 있다 — 요청 파일로. 인스펙터에서 고른 줄이 있으면 그 줄이다.
            outside.Running = true;
            window.DialogueEditorProbe.FollowCaretLine(card.Id, lines[1]);
            window.Play();
            Assert.Equal($"{{\"line\":\"line:{lines[1]}\"}}\n", File.ReadAllText(Path.Combine(project, PlayerLink.RequestFileName)));
            Assert.Single(outside.Starts);

            // 고른 카드가 없으면 이야기의 처음부터.
            session.Select(null);
            Dispatcher.UIThread.RunJobs();
            window.Play();
            Assert.Equal("{\"story\":\"tale\"}\n", File.ReadAllText(Path.Combine(project, PlayerLink.RequestFileName)));

            // 연출 층이 있는 이야기 — 고친 대사는 합치기를 지나야 나온다고 덧붙인다.
            Directory.CreateDirectory(Path.Combine(story, "staging"));
            window.Play();
            Assert.Contains("플레이어에 보냈습니다", session.StatusMessage);
            Assert.Contains("연출 층이 있는 이야기입니다", session.StatusMessage);

            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    });
}
