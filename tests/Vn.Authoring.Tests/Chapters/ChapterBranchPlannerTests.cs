using Vn.Authoring.Chapters;

namespace Vn.Authoring.Tests.Chapters;

/// <summary>
/// 깊이 기반 분기 배치 (챕터 v2 8단계 · 2026-10-29 D3부터 깊이가 아래로 간다). 소유자 피드백 그대로의 사례를 고정한다:
/// "root에서 뻗어나온 두 에피소드 둘이서 다시 연결되는" 합류가 터무니없어 보이지 않아야 하고,
/// 서로 다른 부모의 자식이 겹치지 않아야 한다.
/// </summary>
public sealed class ChapterBranchPlannerTests
{
    private static ChapterEpisode Episode(string id, double x, double y) =>
        new(id, id, "10", x, y, Memo: null);

    private static ChapterEdge Edge(string from, string to) =>
        new(from, to, OptionLabel: null, ConditionLabel: null,
            LockedMessage: null);

    private static ChapterGraphModel Model(
        IReadOnlyList<ChapterEpisode> episodes, IReadOnlyList<ChapterEdge> edges) =>
        new("ch", "ch", episodes, edges, [], [], [], []);

    // ── 연출 그래프를 본뜬 배치 (2026-10-30) ───────────────────────────────────

    [Fact]
    public void 연출_그래프의_자리를_챕터_간격으로_줄여_본뜬다()
    {
        // 소유자: "연출 그래프에 배치된 노드들을 참고해서 그와 거의 같은 형태로". 연출 그래프의 열 하나(320)는 챕터의
        // 옆 칸(220), 줄 하나(400)는 깊이 한 칸(170)이다. 왼위가 (0,0)이다.
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 0, 0), Episode("b", 0, 0), Episode("c", 0, 0)],
            [Edge("root", "a"), Edge("root", "b")]);

        IReadOnlyDictionary<string, (double X, double Y)> placed = ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>
        {
            ["root"] = (100, 100), ["a"] = (420, 500), ["b"] = (-220, 500), ["c"] = (740, 100)
        });

        Assert.Equal((220, 0), placed["root"]);
        Assert.Equal((440, 170), placed["a"]);
        Assert.Equal((0, 170), placed["b"]);
        Assert.Equal((660, 0), placed["c"]);
    }

    [Fact]
    public void 바짝_붙은_카드는_겹치지_않게_오른쪽으로_비킨다()
    {
        // 연출 카드(폭 210)를 붙여 놓으면 줄인 자리에서 챕터 카드(폭 190)가 겹친다 — 왼쪽 이웃의 오른쪽으로 비키고,
        // 그 오른쪽 이웃도 따라 비킨다. 좌우 순서는 연출 그래프 그대로다.
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 0, 0), Episode("b", 0, 0), Episode("under", 0, 0)],
            []);

        IReadOnlyDictionary<string, (double X, double Y)> placed = ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>
        {
            ["root"] = (0, 0), ["a"] = (230, 10), ["b"] = (460, 0), ["under"] = (230, 400)
        });

        Assert.Equal((0, 0), placed["root"]);
        Assert.Equal(220, placed["a"].X);
        Assert.Equal(440, placed["b"].X);
        Assert.Equal(10 * 170 / 400.0, placed["a"].Y, 3);   // 세로 자리는 비키지 않는다
        Assert.Equal(230 * 220 / 320.0, placed["under"].X, 3);   // 아래 줄은 부딪치지 않아 그대로
        Assert.Equal(170, placed["under"].Y);
    }

    [Fact]
    public void 세로로_촘촘히_쌓은_카드는_오른쪽으로_밀리지_않고_한_열로_선다()
    {
        // 2026-12-14 소유자 — 「대본탭 기준으로 수직이 되도록 에피소드들을 맞춰뒀는데, 이상하게 우측으로 쏠려서 정렬」. [대본]에서 한 줄(400)보다
        // 촘촘히(260) 쌓고 왼쪽 끝이 조금씩 어긋났다(0 · 30 · 5 · 60 · 20). ⛔ 전에는 줄인 세로 거리(110)가 부딪침 띠(120)보다 짧아 아래 카드마다
        // 오른쪽으로 한 칸씩 밀려 사선 · 지그재그가 됐다.
        ChapterGraphModel model = Model(
            [Episode("armature", 0, 0), Episode("action", 0, 0), Episode("slot", 0, 0), Episode("blink", 0, 0), Episode("curve", 0, 0)],
            [Edge("armature", "action"), Edge("action", "slot"), Edge("slot", "blink"), Edge("blink", "curve")]);

        IReadOnlyDictionary<string, (double X, double Y)> placed = ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>
        {
            ["armature"] = (0, 0), ["action"] = (30, 260), ["slot"] = (5, 520), ["blink"] = (60, 780), ["curve"] = (20, 1040)
        });

        string[] order = ["armature", "action", "slot", "blink", "curve"];
        Assert.All(order, id => Assert.Equal(0, placed[id].X));   // 한 열 — 맨 왼쪽 카드의 X
        for (int index = 1; index < order.Length; index++)
        {
            Assert.True(placed[order[index]].Y >= placed[order[index - 1]].Y + 120, order[index]);   // 위에서 아래로, 겹치지 않게
        }
    }

    [Fact]
    public void 넉넉히_쌓은_카드는_줄인_거리_그대로다()
    {
        // 한 줄(400)씩 쌓았으면 세로는 깊이 한 칸(170)씩 — 비킬 일이 없다.
        ChapterGraphModel model = Model([Episode("a", 0, 0), Episode("b", 0, 0), Episode("c", 0, 0)], []);

        IReadOnlyDictionary<string, (double X, double Y)> placed = ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>
        {
            ["a"] = (0, 0), ["b"] = (40, 400), ["c"] = (0, 800)
        });

        Assert.Equal((0, 0), placed["a"]);
        Assert.Equal((0, 170), placed["b"]);
        Assert.Equal((0, 340), placed["c"]);
    }

    [Fact]
    public async Task 소수점_자리에서_비켜도_끝난다()
    {
        // 비킨 자리(이웃 X + 간격)를 다시 재면 소수점 오차로 간격이 아주 조금 모자라게 나와 같은 이웃에 다시 부딪쳤다 — 같은 자리로
        // 비키기를 끝없이 되풀이해 [자동 정렬]이 앱을 멈췄다. 연출 그래프의 카드 자리는 소수 둘째 자리까지 남는다.
        ChapterGraphModel model = Model([Episode("root", 0, 0), Episode("a", 0, 0), Episode("b", 0, 0)], []);
        var board = new Dictionary<string, (double X, double Y)>
        {
            ["root"] = (0, 0), ["a"] = (483.55, 1000), ["b"] = (533.55, 1000)
        };

        Task<IReadOnlyDictionary<string, (double X, double Y)>> arranging =
            Task.Run(() => ChapterBranchPlanner.LayoutLikeBoard(model, board));
        Assert.Same(arranging, await Task.WhenAny(arranging, Task.Delay(TimeSpan.FromSeconds(5))));

        IReadOnlyDictionary<string, (double X, double Y)> placed = await arranging;
        Assert.Equal(placed["a"].X + ChapterBranchPlanner.SiblingSpacing, placed["b"].X, 3);   // 이웃 바로 오른쪽으로 비켰다
    }

    [Fact]
    public void 연출_그래프에_카드가_없는_에피소드는_맨_아래_줄에_선다()
    {
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 0, 0), Episode("stray", 0, 0), Episode("stray2", 0, 0)],
            [Edge("root", "a")]);

        IReadOnlyDictionary<string, (double X, double Y)> placed = ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>
        {
            ["root"] = (0, 0), ["a"] = (0, 400)
        });

        Assert.Equal((0, 170 + 340), placed["stray"]);
        Assert.Equal((220, 170 + 340), placed["stray2"]);
    }

    [Fact]
    public void 연출_그래프에_카드가_하나도_없으면_흐름_순서_배치다()
    {
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 0, 0), Episode("b", 0, 0)],
            [Edge("root", "a"), Edge("a", "b")]);

        Assert.Equal(
            ChapterBranchPlanner.Layout(model).OrderBy(pair => pair.Key, StringComparer.Ordinal),
            ChapterBranchPlanner.LayoutLikeBoard(model, new Dictionary<string, (double X, double Y)>())
                .OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void 합류_노드의_깊이는_가장_깊은_부모_기준이다()
    {
        // root → a → c,  root → b → (b2) → c  — c는 depth 2가 아니라 3이어야
        // b2 → c 간선이 뒤로 꺾이지 않는다.
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 220, 0), Episode("b", 220, 110),
             Episode("b2", 440, 110), Episode("c", 440, 0)],
            [Edge("root", "a"), Edge("root", "b"), Edge("b", "b2"),
             Edge("a", "c"), Edge("b2", "c")]);

        IReadOnlyDictionary<string, int> depths = ChapterBranchPlanner.Depths(model);

        Assert.Equal(0, depths["root"]);
        Assert.Equal(1, depths["a"]);
        Assert.Equal(1, depths["b"]);
        Assert.Equal(2, depths["b2"]);
        Assert.Equal(3, depths["c"]);
    }

    [Fact]
    public void 순환이_있어도_깊이_계산이_멈춘다()
    {
        ChapterGraphModel model = Model(
            [Episode("root", 0, 0), Episode("a", 220, 0), Episode("b", 440, 0)],
            [Edge("root", "a"), Edge("a", "b"), Edge("b", "a")]);

        IReadOnlyDictionary<string, int> depths = ChapterBranchPlanner.Depths(model);

        Assert.True(depths["a"] < model.Episodes.Count);
        Assert.True(depths["b"] < model.Episodes.Count);
    }

    [Fact]
    public void 화면_배치는_줄이_깊이고_고아는_맨_아래_줄에_선다()
    {
        // 이 배치는 저장된 X·Y와 무관하게 흐름이 자리를 정한다(v3 — 지금은 처음 심을 때만 쓴다).
        ChapterGraphModel model = Model(
            [Episode("root", 10, 20), Episode("a", 900, -50), Episode("b", 30, 400),
             Episode("c", 500, 0), Episode("orphan", 777, 888)],
            [Edge("root", "a"), Edge("root", "b"), Edge("a", "c"), Edge("b", "c")]);

        IReadOnlyDictionary<string, (double X, double Y)> placed =
            ChapterBranchPlanner.Layout(model);

        // 줄 = 깊이 (원점 기준). 합류 c는 줄 2.
        Assert.Equal((0d, 0d), placed["root"]);
        Assert.Equal(ChapterBranchPlanner.DepthSpacing, placed["a"].Y);
        Assert.Equal(ChapterBranchPlanner.DepthSpacing, placed["b"].Y);
        Assert.Equal(2 * ChapterBranchPlanner.DepthSpacing, placed["c"].Y);

        // 같은 줄 안 순서 = 에피소드를 적은 순서 (a가 b보다 먼저 적힘).
        Assert.Equal(0d, placed["a"].X);
        Assert.Equal(ChapterBranchPlanner.SiblingSpacing, placed["b"].X);

        // 간선 없는 고아는 그래프 아래 줄에 따로 선다 — 겹쳐 숨기지 않는다.
        Assert.True(placed["orphan"].Y > placed["c"].Y + ChapterBranchPlanner.DepthSpacing,
            $"고아가 그래프와 겹친다: Y={placed["orphan"].Y}");
    }
}
