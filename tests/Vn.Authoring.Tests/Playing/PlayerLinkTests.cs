using System.ComponentModel;
using Vn.Authoring.Playing;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests.Playing;

/// <summary>
/// <b>「재생」의 차례</b>(2026-12-10 · 런타임 docs/PLAN_player.md §5.3 · §5.5) — 켜져 있으면 요청 파일, 꺼져 있으면 자리를 읽어 켠다,
/// 모르면 알린다. 진짜 플레이어와 진짜 프로젝트를 쓰지 않는다 — 폴더는 지어낸 것이고 바깥(잠금 · 자리 · 프로세스)은 가짜다.
/// </summary>
public sealed class PlayerLinkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vn-play", Guid.NewGuid().ToString("N"));

    public PlayerLinkTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Manifest)!);
        File.WriteAllText(Path.Combine(Project, KedProject.FileName), """{ "format": "ked-project/1", "name": "지어낸 프로젝트" }""");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Project => Path.Combine(_root, "work");

    private string Manifest => Path.Combine(Project, "stories", "tale", "project.vnproject.json");

    private string RequestFile => Path.Combine(Project, PlayerLink.RequestFileName);

    private sealed class FakeStarted : IStartedPlayer
    {
        public bool HasExited { get; set; }
    }

    private sealed class FakeOutside : IPlayerOutside
    {
        public bool Running { get; set; }

        public string? Player { get; set; } = Path.Combine("C:", "fake", "KedPlayer.exe");

        public Exception? StartFails { get; set; }

        public List<(string Executable, IReadOnlyList<string> Arguments)> Starts { get; } = [];

        public FakeStarted? Last { get; private set; }

        public bool IsRunning(string project) => Running;

        public string? FindPlayer(out string why)
        {
            why = Player is null ? "자리 파일이 없다" : string.Empty;
            return Player;
        }

        public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
        {
            if (StartFails is { } failure)
            {
                throw failure;
            }

            Starts.Add((executable, arguments));
            return Last = new FakeStarted();
        }
    }

    [Fact]
    public void 켜져_있으면_요청_파일을_한_번에_바꿔_쓰고_켜지_않는다()
    {
        var outside = new FakeOutside { Running = true };

        PlayResult result = new PlayerLink(outside).PlayLine(Manifest, "ln_a2");

        Assert.Equal(PlayOutcome.Requested, result.Outcome);
        Assert.True(result.Ok);
        Assert.Equal("플레이어에 보냈습니다 — line:ln_a2", result.Message);
        Assert.Equal("{\"line\":\"line:ln_a2\"}\n", File.ReadAllText(RequestFile));   // 플레이어의 약속 — 칸 하나, 줄 ID는 line:까지
        Assert.False(File.Exists(AtomicFile.TempOf(RequestFile)));
        Assert.Empty(outside.Starts);
    }

    [Fact]
    public void 줄_ID에_머리가_이미_있으면_두_번_붙이지_않는다()
    {
        var outside = new FakeOutside { Running = true };

        new PlayerLink(outside).PlayLine(Manifest, "line:ln_a2");

        Assert.Equal("{\"line\":\"line:ln_a2\"}\n", File.ReadAllText(RequestFile));
    }

    [Fact]
    public void 꺼져_있으면_자리를_읽어_그_줄에서_켠다()
    {
        var outside = new FakeOutside();

        PlayResult result = new PlayerLink(outside).PlayLine(Manifest, "ln_a2");

        Assert.Equal(PlayOutcome.Started, result.Outcome);
        Assert.Equal("플레이어를 켰습니다 — line:ln_a2", result.Message);
        (string executable, IReadOnlyList<string> arguments) = Assert.Single(outside.Starts);
        Assert.Equal(outside.Player, executable);
        Assert.Equal(["--project", Project, "--line", "line:ln_a2"], arguments);   // 절대 경로를 넘긴다
        Assert.False(File.Exists(RequestFile));   // 켤 때 이미 있던 요청은 플레이어가 따르지 않는다 — 쓰지 않는다
    }

    [Fact]
    public void 틀_줄이_없으면_이야기의_처음부터_튼다()
    {
        var running = new FakeOutside { Running = true };
        Assert.Equal("플레이어에 보냈습니다 — 이야기 tale의 처음", new PlayerLink(running).PlayStory(Manifest).Message);
        Assert.Equal("{\"story\":\"tale\"}\n", File.ReadAllText(RequestFile));

        var off = new FakeOutside();
        Assert.Equal(PlayOutcome.Started, new PlayerLink(off).PlayStory(Manifest).Outcome);
        Assert.Equal(["--project", Project, "--story", "tale"], Assert.Single(off.Starts).Arguments);
    }

    [Fact]
    public void 방금_켠_플레이어가_살아_있으면_또_켜지_않는다()
    {
        // 플레이어는 켜지고 조금 뒤에야 잠금을 쥔다 — 그 사이에 또 켜면 둘째가 "이미 켜져 있다"만 띄우고 남는다.
        var outside = new FakeOutside();
        var link = new PlayerLink(outside);
        link.PlayLine(Manifest, "ln_a1");

        PlayResult again = link.PlayLine(Manifest, "ln_a2");

        Assert.Equal(PlayOutcome.Starting, again.Outcome);
        Assert.False(again.Ok);
        Assert.Contains("켜지는 중", again.Message);
        Assert.Single(outside.Starts);
        Assert.False(File.Exists(RequestFile));

        // 그 플레이어가 꺼졌으면(창을 닫았다) 다시 켠다. 잠금을 쥐었으면 요청으로 간다.
        outside.Last!.HasExited = true;
        Assert.Equal(PlayOutcome.Started, link.PlayLine(Manifest, "ln_a2").Outcome);
        outside.Running = true;
        Assert.Equal(PlayOutcome.Requested, link.PlayLine(Manifest, "ln_a3").Outcome);
        Assert.Equal(2, outside.Starts.Count);
    }

    [Fact]
    public void 자리를_모르면_까닭과_함께_알린다()
    {
        var outside = new FakeOutside { Player = null };

        PlayResult result = new PlayerLink(outside).PlayLine(Manifest, "ln_a2");

        Assert.Equal(PlayOutcome.NoPlayer, result.Outcome);
        Assert.Contains("플레이어를 찾지 못했습니다", result.Message);
        Assert.Contains("자리 파일이 없다", result.Message);
        Assert.Empty(outside.Starts);
    }

    [Fact]
    public void 켜지_못하면_알린다()
    {
        var outside = new FakeOutside { StartFails = new Win32Exception("지정된 파일을 찾을 수 없습니다") };

        PlayResult result = new PlayerLink(outside).PlayLine(Manifest, "ln_a2");

        Assert.Equal(PlayOutcome.Failed, result.Outcome);
        Assert.Contains("플레이어를 켜지 못했습니다", result.Message);
        Assert.Contains("지정된 파일을 찾을 수 없습니다", result.Message);
    }

    [Fact]
    public void ked_프로젝트_안의_이야기가_아니면_아무것도_하지_않는다()
    {
        string alone = Path.Combine(_root, "alone", "project.vnproject.json");
        Directory.CreateDirectory(Path.GetDirectoryName(alone)!);
        var outside = new FakeOutside { Running = true };

        PlayResult result = new PlayerLink(outside).PlayLine(alone, "ln_a2");

        Assert.Equal(PlayOutcome.NotInProject, result.Outcome);
        Assert.Contains("ked-project.json", result.Message);
        Assert.Empty(outside.Starts);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(alone)!));
    }

    // ── 진짜 바깥 — 지어낸 폴더로 ───────────────────────────────────────────────

    [Fact]
    public void 잠금_파일은_누가_쥐고_있을_때만_켜져_있는_것이다()
    {
        var outside = new PlayerOutside(Path.Combine(_root, "programs"));
        string lockFile = Path.Combine(Project, PlayerLink.LockFileName);

        Assert.False(outside.IsRunning(Project));   // 파일이 없다
        Assert.False(File.Exists(lockFile));        // 보는 것이 파일을 만들지 않는다

        File.WriteAllBytes(lockFile, []);
        Assert.False(outside.IsRunning(Project));   // 남아 있는 것만으로는 켜져 있는 것이 아니다

        using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            // 쥐고 있다 — 맥 · 리눅스에서도 그렇게 보인다: .NET이 FileShare.None을 권고 잠금(flock)으로 지켜, 보는 쪽의 열기가 거절된다.
            Assert.True(outside.IsRunning(Project));
        }

        Assert.False(outside.IsRunning(Project));   // 놓았다
    }

    [Fact]
    public void 자리는_적힌_한_줄이고_없거나_비었거나_그_자리에_파일이_없으면_모른다()
    {
        string programs = Path.Combine(_root, "programs");
        var outside = new PlayerOutside(programs);
        string location = Path.Combine(programs, PlayerOutside.LocationFileName);

        Assert.Null(outside.FindPlayer(out string why));
        Assert.Contains("파일이 없습니다", why);

        Directory.CreateDirectory(programs);
        File.WriteAllText(location, "  \n");
        Assert.Null(outside.FindPlayer(out why));
        Assert.Contains("비어 있습니다", why);

        string executable = Path.Combine(_root, "player", "KedPlayer.exe");
        File.WriteAllText(location, executable + "\n");
        Assert.Null(outside.FindPlayer(out why));
        Assert.Contains("실행 파일이 없습니다", why);

        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "지어낸 실행 파일");
        Assert.Equal(executable, outside.FindPlayer(out why));   // 앞뒤 공백 · 줄바꿈을 걷는다
        Assert.Equal(string.Empty, why);
    }
}
