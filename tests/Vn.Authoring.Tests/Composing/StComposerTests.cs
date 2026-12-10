using System.ComponentModel;
using Vn.Authoring.Chapters;
using Vn.Authoring.Composing;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests.Composing;

/// <summary>
/// <b>저장한 뒤 합치기를 부른다</b>(2026-12-10 · 런타임 docs/PLAN_player.md §7.4의 5) — <c>st compose &lt;연출 층&gt; --json --utf8</c>을 불러 종료 코드와
/// JSON의 <c>errors</c> · <c>files</c>를 읽는다. 진짜 Story Tools를 켜지 않는다 — 바깥(자리 · 프로세스)은 가짜고, JSON은 그 툴의 출력을 본뜬 것이다.
/// </summary>
public sealed class StComposerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vn-compose-call", Guid.NewGuid().ToString("N"));

    public StComposerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private KedStory Story => new(Path.Combine(_root, "work"), "tale");

    private sealed class FakeOutside : IStOutside
    {
        public string? St { get; set; } = Path.Combine("C:", "fake", "st.exe");

        public StRun Answer { get; set; } = new(0, Json(), string.Empty);

        public Exception? RunFails { get; set; }

        public List<(string Executable, IReadOnlyList<string> Arguments, TimeSpan Limit)> Runs { get; } = [];

        public string? FindSt(out string why)
        {
            why = St is null ? "st.txt 파일이 없습니다" : string.Empty;
            return St;
        }

        public StRun Run(string executable, IReadOnlyList<string> arguments, TimeSpan limit)
        {
            Runs.Add((executable, arguments, limit));
            return RunFails is { } failure ? throw failure : Answer;
        }
    }

    /// <summary><c>st compose --json</c>의 출력을 본뜬 것 — 이 툴이 읽는 칸과 읽지 않는 칸을 함께.</summary>
    private static string Json(string files = "", string errors = "") => $$"""
        {
          "staging": "C:\\work\\stories\\tale\\staging",
          "scenes": 2,
          "lines": 10,
          "dryRun": false,
          "unchanged": 1,
          "notes": [],
          "files": [{{files}}],
          "errors": [{{errors}}]
        }
        """;

    private static string FileNote(string layer, string name, string change, string? reason = null) =>
        $$"""{ "layer": "{{layer}}", "name": "{{name}}", "change": "{{change}}", "reason": {{(reason is null ? "null" : $"\"{reason}\"")}} }""";

    [Fact]
    public void 연출_층_폴더를_주어_json과_utf8로_부르고_다시_쓴_게임_Yarn을_센다()
    {
        var outside = new FakeOutside
        {
            Answer = new StRun(0, Json(string.Join(",",
                FileNote("연출 층", "ch01_a.yarn", "written"),
                FileNote("게임", "ch01_a.yarn", "written"),
                FileNote("게임", "ch01_b.yarn", "written"))), string.Empty)
        };

        ComposeCall call = new StComposer(outside).Compose(Story);

        Assert.Equal(ComposeCallOutcome.Composed, call.Outcome);
        Assert.True(call.Ok);
        Assert.Equal("연출 층과 합쳤습니다 — 게임 Yarn 2개를 다시 썼습니다", call.Message);   // 연출 층의 것은 세지 않는다

        (string executable, IReadOnlyList<string> arguments, TimeSpan limit) = Assert.Single(outside.Runs);
        Assert.Equal(outside.St, executable);
        Assert.Equal(["compose", Story.StagingFolder, "--json", "--utf8"], arguments);   // --force는 주지 않는다
        Assert.Equal(StComposer.Limit, limit);
    }

    [Fact]
    public void 바뀐_것이_없으면_그렇다고_말한다()
    {
        ComposeCall call = new StComposer(new FakeOutside()).Compose(Story);

        Assert.True(call.Ok);
        Assert.Equal("연출 층과 합쳤습니다 — 바뀐 것이 없습니다", call.Message);
    }

    [Fact]
    public void st의_자리를_모르면_부르지_않고_알린다()
    {
        var outside = new FakeOutside { St = null };

        ComposeCall call = new StComposer(outside).Compose(Story);

        Assert.Equal(ComposeCallOutcome.NoSt, call.Outcome);
        Assert.False(call.Ok);
        Assert.Contains("Story Tools를 한 번 켜면 자리를 압니다", call.Message);
        Assert.Contains("st.txt 파일이 없습니다", call.Message);
        Assert.Contains("플레이어는 옛 대사를 틉니다", call.Message);   // 조용히 넘기지 않는다
        Assert.Empty(outside.Runs);
    }

    [Fact]
    public void 합치기가_거절하면_그_까닭을_옮긴다()
    {
        var outside = new FakeOutside { Answer = new StRun(1, Json(errors: "\"줄 ID ln_a2가 두 곳에 있다\""), "거절: 줄 ID ln_a2가 두 곳에 있다\n") };

        ComposeCall call = new StComposer(outside).Compose(Story);

        Assert.Equal(ComposeCallOutcome.Refused, call.Outcome);
        Assert.Contains("연출 층과 합치지 못했습니다 — 줄 ID ln_a2가 두 곳에 있다", call.Message);
    }

    [Fact]
    public void 손으로_고친_게임_Yarn은_덮지_않고_어느_파일인지_알린다()
    {
        var outside = new FakeOutside
        {
            Answer = new StRun(1, Json(string.Join(",",
                FileNote("게임", "ch01_a.yarn", "written"),
                FileNote("게임", "ch01_b.yarn", "held", "손으로 고친 파일이다"))), "멈춤: ch01_b.yarn\n")
        };

        ComposeCall call = new StComposer(outside).Compose(Story);

        Assert.Equal(ComposeCallOutcome.Held, call.Outcome);
        Assert.False(call.Ok);
        Assert.Contains("ch01_b.yarn — 손으로 고친 파일이다", call.Message);
        Assert.Contains("「덮어쓰기」", call.Message);
    }

    [Fact]
    public void JSON이_없으면_표준_오류의_첫_줄이_까닭이다()
    {
        // 쓰는 법이 틀렸다(옛 st가 --utf8을 모른다) · 연출 층 폴더가 없다 — JSON 없이 끝난다.
        var outside = new FakeOutside { Answer = new StRun(2, string.Empty, "\n쓰는 법: 모르는 선택지 --utf8 — st help\n") };

        ComposeCall call = new StComposer(outside).Compose(Story);

        Assert.Equal(ComposeCallOutcome.Failed, call.Outcome);
        Assert.Contains("쓰는 법: 모르는 선택지 --utf8", call.Message);

        outside.Answer = new StRun(3, string.Empty, string.Empty);
        Assert.Contains("종료 코드 3", new StComposer(outside).Compose(Story).Message);
    }

    [Fact]
    public void 켜지_못했거나_제때_끝나지_않으면_알린다()
    {
        var outside = new FakeOutside { RunFails = new Win32Exception("지정된 파일을 찾을 수 없습니다") };
        ComposeCall failed = new StComposer(outside).Compose(Story);
        Assert.Equal(ComposeCallOutcome.Failed, failed.Outcome);
        Assert.Contains("명령줄을 켜지 못했습니다", failed.Message);
        Assert.Contains("지정된 파일을 찾을 수 없습니다", failed.Message);

        outside.RunFails = null;
        outside.Answer = new StRun(-1, string.Empty, string.Empty, TimedOut: true);
        ComposeCall late = new StComposer(outside).Compose(Story);
        Assert.Equal(ComposeCallOutcome.TimedOut, late.Outcome);
        Assert.Contains("15초 안에 끝나지 않아", late.Message);
    }

    [Fact]
    public void 잘_된_합치기는_나간_자리에_서고_못_된_합치기는_검증_보고의_결론에_선다()
    {
        var ok = new ChapterExportRun([], []) with { Composed = new ComposeCall(ComposeCallOutcome.Composed, "연출 층과 합쳤습니다 — 바뀐 것이 없습니다") };
        Assert.Contains("연출 층과 합쳤습니다", ok.WhereNotice);
        Assert.Null(ok.Notice);

        var bad = new ChapterExportRun([], []) with { Composed = new ComposeCall(ComposeCallOutcome.NoSt, "연출 층과 합치지 못했습니다 — …") };
        Assert.Contains("연출 층과 합치지 못했습니다", bad.Notice);
        Assert.Null(bad.WhereNotice);
    }

    // ── 진짜 바깥 — 지어낸 폴더로 ───────────────────────────────────────────────

    [Fact]
    public void st의_자리는_적힌_한_줄이고_없거나_그_자리에_파일이_없으면_모른다()
    {
        string programs = Path.Combine(_root, "programs");
        var outside = new StOutside(programs);

        Assert.Null(outside.FindSt(out string why));
        Assert.Contains("파일이 없습니다", why);

        string st = Path.Combine(_root, "tools", "st.exe");
        Directory.CreateDirectory(programs);
        File.WriteAllText(Path.Combine(programs, StOutside.LocationFileName), st + "\n");
        Assert.Null(outside.FindSt(out why));
        Assert.Contains("실행 파일이 없습니다", why);

        Directory.CreateDirectory(Path.GetDirectoryName(st)!);
        File.WriteAllText(st, "지어낸 실행 파일");
        Assert.Equal(st, outside.FindSt(out why));
    }

    [Fact]
    public void 프로세스를_돌려_종료_코드와_두_출력을_받는다()
    {
        // 진짜 st가 아니다 — 시험을 돌리고 있는 dotnet 자신에게 판 번호를 묻는다(두 출력을 함께 읽어 멈추지 않는지 본다).
        StRun run = new StOutside(_root).Run("dotnet", ["--version"], TimeSpan.FromSeconds(30));

        Assert.False(run.TimedOut);
        Assert.Equal(0, run.ExitCode);
        Assert.Matches(@"^\d+\.\d+", run.Output.Trim());
    }
}
