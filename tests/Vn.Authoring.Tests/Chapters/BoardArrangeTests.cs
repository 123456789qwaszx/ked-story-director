using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;

namespace Vn.Authoring.Tests.Chapters;

/// <summary>
/// <b>[대본] 판 자동 정렬</b>(2026-12-04) — AI가 쓴 프로젝트처럼 카드가 한 자리에 포개진 판을 다시 세운다. 챕터는 왼→오 한 열씩, 장면은 그 열 안에서
/// 위→아래, 장면 안은 선택지로 가는 다음 에피소드가 아래 줄 · 분기 카드가 오른쪽이다.
/// </summary>
public sealed class BoardArrangeTests
{
    private static readonly (double X, double Y) Origin = (100, 100);

    private const double CardW = 200;

    private const double CardH = 180;

    private static (double Width, double Height) Fixed(DialogueNode card) => (CardW, CardH);

    [Fact]
    public void 한_자리에_포개진_두_챕터가_옆으로_갈라선다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        Episode(editor, "ch01", "b", "s1");
        editor.AddEdge("ch01", "a", "b", optionLabel: "간다");
        Episode(editor, "ch02", "c", "s9");

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);

        (double X, double Y) a = plan.Positions[Card(editor, "ch01", "a").Id];
        (double X, double Y) c = plan.Positions[Card(editor, "ch02", "c").Id];

        Assert.Equal(Origin, a);
        Assert.Equal(Origin.Y, c.Y);
        Assert.True(c.X >= a.X + CardW + BoardArrange.ChapterGap);
        AssertNoOverlap(plan);
    }

    [Fact]
    public void 장면은_위에서_아래로_쌓이고_한_줄기는_곧게_내려간다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        Episode(editor, "ch01", "b", "s1");
        Episode(editor, "ch01", "c", "s2");
        editor.AddEdge("ch01", "a", "b", optionLabel: "간다");
        editor.AddEdge("ch01", "b", "c", optionLabel: "다음 장면");

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);

        (double X, double Y) a = plan.Positions[Card(editor, "ch01", "a").Id];
        (double X, double Y) b = plan.Positions[Card(editor, "ch01", "b").Id];
        (double X, double Y) c = plan.Positions[Card(editor, "ch01", "c").Id];

        Assert.Equal(a.X, b.X);
        Assert.Equal(a.Y + CardH + BoardArrange.RowGap, b.Y);
        Assert.Equal(b.Y + CardH + BoardArrange.SceneGap, c.Y);
        AssertNoOverlap(plan);
    }

    [Fact]
    public void 갈래는_한_줄에_선택지_칸_차례로_선다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        Episode(editor, "ch01", "b", "s1");
        Episode(editor, "ch01", "c", "s1");
        editor.AddEdge("ch01", "a", "c", optionLabel: "먼저 적은 칸");
        editor.AddEdge("ch01", "a", "b", optionLabel: "다음 칸");

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);

        (double X, double Y) a = plan.Positions[Card(editor, "ch01", "a").Id];
        (double X, double Y) b = plan.Positions[Card(editor, "ch01", "b").Id];
        (double X, double Y) c = plan.Positions[Card(editor, "ch01", "c").Id];

        Assert.Equal(b.Y, c.Y);
        Assert.True(c.X < b.X);   // 칸 차례 — 먼저 적은 칸이 왼쪽
        Assert.True(a.X > c.X && a.X < b.X);   // 부모는 두 갈래의 가운데 위
        AssertNoOverlap(plan);
    }

    [Fact]
    public void 되돌아가는_길이_있어도_줄이_밀리지_않는다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        Episode(editor, "ch01", "b", "s1");
        editor.AddEdge("ch01", "a", "b", optionLabel: "간다");
        editor.AddEdge("ch01", "b", "a", optionLabel: "돌아간다");

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);

        Assert.Equal(Origin, plan.Positions[Card(editor, "ch01", "a").Id]);
        Assert.Equal(Origin.Y + CardH + BoardArrange.RowGap, plan.Positions[Card(editor, "ch01", "b").Id].Y);
    }

    [Fact]
    public void 분기_카드는_부르는_카드의_오른쪽에_선다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        DialogueNode caller = Card(editor, "ch01", "a");
        DialogueNode branch = editor.AddBranchMarker(caller.Id, caller.Script.ActiveLines.First().Id);
        editor.MoveNode(branch.Id, 0, 0);   // AI가 쓴 판처럼 포갠다

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);

        Assert.Equal((Origin.X + CardW + BoardArrange.BranchGap, Origin.Y), plan.Positions[branch.Id]);
        Assert.Equal(("ch01", "s1"), BoardArrange.SceneOf(editor.Project, branch));
    }

    [Fact]
    public void 고른_장면만_다시_세우고_지금_자리의_왼위에서_시작한다()
    {
        ProjectEditor editor = Editor();
        Episode(editor, "ch01", "a", "s1");
        Episode(editor, "ch01", "b", "s1");
        Episode(editor, "ch01", "c", "s2");
        editor.AddEdge("ch01", "a", "b", optionLabel: "간다");
        editor.AddEdge("ch01", "b", "c", optionLabel: "다음 장면");
        editor.MoveNode(Card(editor, "ch01", "a").Id, 500, 700);
        editor.MoveNode(Card(editor, "ch01", "b").Id, 520, 690);

        var scope = new BoardArrangeScope([], [("ch01", "s1")]);
        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, scope, Origin, Fixed);

        Assert.Equal(2, plan.Positions.Count);
        Assert.DoesNotContain(Card(editor, "ch01", "c").Id, plan.Positions.Keys);
        Assert.Equal((500, 690), plan.Positions[Card(editor, "ch01", "a").Id]);
    }

    [Fact]
    public void 정렬은_되돌리기_한_칸이고_판이_모자라면_넓힌다()
    {
        ProjectEditor editor = Editor();

        for (int index = 0; index < 30; index++)
        {
            Episode(editor, $"ch{index:00}", "a", "s1");
        }

        BoardSize before = editor.Project.Board;
        Dictionary<string, (double X, double Y)> was = editor.Project.EnumerateNodes()
            .ToDictionary(node => node.Id, node => (node.Layout.X, node.Layout.Y));

        BoardArrangePlan plan = BoardArrange.Plan(editor.Project, BoardArrangeScope.Whole, Origin, Fixed);
        editor.ArrangeBoard(plan);

        Assert.True(editor.Project.Board.Width > before.Width);   // 30열 × (200 + 260)은 기본 폭 12000을 넘는다
        AssertNoOverlap(plan);

        editor.Undo();

        Assert.Equal(before, editor.Project.Board);
        Assert.All(editor.Project.EnumerateNodes(), node => Assert.Equal(was[node.Id], (node.Layout.X, node.Layout.Y)));
    }

    // ── 기반 ────────────────────────────────────────────────────────────────

    private static ProjectEditor Editor() => new(new StoryProject());

    /// <summary>에피소드와 그 카드를 원점에 — AI가 쓴 프로젝트처럼 모두 한 자리에 포갠다.</summary>
    private static void Episode(ProjectEditor editor, string chapterId, string episodeId, string sceneId)
    {
        editor.EnsureChapter(chapterId);
        editor.AddEpisode(chapterId, episodeId, episodeId, 0, 0, sceneId: sceneId);
        editor.MoveNode(Card(editor, chapterId, episodeId).Id, 0, 0);
    }

    private static DialogueNode Card(ProjectEditor editor, string chapterId, string episodeId) =>
        EpisodeNaming.CardFor(editor.Project, chapterId, episodeId)!;

    private static void AssertNoOverlap(BoardArrangePlan plan)
    {
        List<(double X, double Y)> places = plan.Positions.Values.ToList();

        for (int i = 0; i < places.Count; i++)
        {
            for (int j = i + 1; j < places.Count; j++)
            {
                bool apart = Math.Abs(places[i].X - places[j].X) >= CardW || Math.Abs(places[i].Y - places[j].Y) >= CardH;
                Assert.True(apart, $"{places[i]} · {places[j]}가 겹친다");
            }
        }
    }
}
