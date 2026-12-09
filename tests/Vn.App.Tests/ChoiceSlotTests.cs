using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Path = System.IO.Path;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App.Tests;

/// <summary>
/// <b>노드 아래 선택지 칸 — 문구를 적어야 살아난다</b>.
///
/// 칸은 세 자리를 색으로 가른다: <b>텅 빈 회색</b>(아직 못 끈다) · <b>붉은색</b>(살아났다) ·
/// <b>초록색</b>(이어졌다).
///
/// 예외가 하나 — 세 칸이 전부 비어 있으면 <b>첫 칸은 문구 없이도 살아 있다</b>.
/// 그것이 자동 길이고, 묻지 않고 지나가는 길에는 고를 것이 없으니 문구도 없는 것이 맞다.
///
/// 이 묶음의 카드는 칸이 셋 선 기본 상태다 — 인스펙터의 「빈 선택지 숨기기」로 안 이은 칸을 감추는 쪽은
/// <see cref="ChoiceSlotCountTests"/>가 잰다.
/// </summary>
public sealed class ChoiceSlotTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "vn-choice-slot", Guid.NewGuid().ToString("N"));

    private string ManifestPath => Path.Combine(_directory, "p" + ProjectManifestJson.FileExtension);

    public ChoiceSlotTests()
    {
        Directory.CreateDirectory(_directory);
        ProjectStore.Save(ManifestPath, new StoryProject { Title = "선택지 칸" });
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 아무_문구도_없으면_첫_칸만_살아_있다() => HeadlessUi.Run(() =>
    {
        // 그 하나가 자동 길 자리다 — 가장 흔한 "그냥 다음" 잇기에 타이핑이 필요 없다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        IReadOnlyList<IBrush> dots = Dots(graph, "root");

        Assert.Equal(3, dots.Count);
        Assert.Equal(GraphEditorView.SlotLive, dots[0]);
        Assert.Equal(GraphEditorView.SlotAsleep, dots[1]);
        Assert.Equal(GraphEditorView.SlotAsleep, dots[2]);
    });

    [Fact]
    public void 빈_칸은_점_옆의_더하기_단추이고_누르면_문구_칸이_열려_곧바로_적을_수_있다() => HeadlessUi.Run(() =>
    {
        // 2026-11-26 소유자 — 「바로 텍스트 박스를 노출 시키는 것보다는 개별 선택지 옆에 +버튼을 두는 방식」 · 「빈선택지를 누르더라도 바로 텍스트 박스가
        // 활성화 되는게 아니라 그 상태에서 다시 한 번 눌러야지 선택지를 입력할 수 있게 되는데 이 버그도」. 세 칸은 그대로 늘 선다 — 칸마다 제 [+]다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        IReadOnlyList<Control> faces = Labels(graph, "root");

        Assert.Equal(["자동", "+", "+"], faces.Select(TextOf));
        Border plus = Assert.IsType<Border>(faces[1]);
        Assert.True(plus.BorderThickness.Left > 0);      // 단추 모양의 네모
        Assert.Equal(plus.Width, plus.Height);           // 작은 정사각 — 적는 칸 모양이 아니다
        TextBlock text = Assert.IsType<TextBlock>(plus.Child);
        Assert.NotNull(text.Foreground);                 // ⛔ 「＋ 선택지」는 붓이 없어 보이지 않았다

        Press(plus);
        Assert.NotNull(graph.SlotLabelBox);
        Assert.True(graph.SlotLabelBox!.IsFocused);      // 한 번 누르면 곧바로 적는다 — 한 번 더 누를 일이 없다
    });

    [Fact]
    public void 문구를_적으면_그_칸이_붉어지고_자동_자리는_닫힌다() => HeadlessUi.Run(() =>
    {
        // 자동 길은 그 에피소드의 <b>유일한 간선</b>이어야 한다(`AutoEdgeHasSiblings`) —
        //    선택지가 하나라도 서면 자동일 수가 없으므로 화면이 먼저 그 문을 닫는다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 1, "왼쪽으로");

        IReadOnlyList<IBrush> dots = Dots(graph, "root");

        Assert.Equal(GraphEditorView.SlotLive, dots[1]);
        Assert.Equal(GraphEditorView.SlotAsleep, dots[0]);   // 자동 자리가 닫혔다
    });

    [Fact]
    public void 자동_길이_있는데_다른_칸을_이으면_자동_길이_빨간_빈_문구_선택지가_되고_적으면_고쳐진다() => HeadlessUi.Run(() =>
    {
        // 2026-11-23 소유자 — 「다른 칸에 두 번째 길을 이어 놓는 순간, 원래 자동 길을 지우지 않고, 문구가 빈 선택지로 바뀌는 게 맞겠네요. 도착은 그대로
        // 두고요」(auto-to-choice A2). 바뀐 칸은 빨갛게 「문구를 적어 주세요」로 서고 상태줄이 말한다. 새 길과 바꾼 것이 한 되돌리기 칸이다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        session.Editor.AddEdge("ch01", "root", "a", auto: true);
        graph.Rebuild();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("자동", TextOf(Labels(graph, "root")[0]));

        Write(graph, "root", slot: 1, "다른 길");
        Drag(graph, session, "root", slot: 1, onto: "a");

        List<ChapterEdge> edges = session.Editor.FindChapter("ch01")!.Edges.Where(edge => edge.FromEpisodeId == "root").ToList();
        Assert.Equal(2, edges.Count);
        Assert.All(edges, edge => Assert.False(edge.Auto));
        Assert.Contains(edges, edge => edge.HasNoOptionLabel && edge.ToEpisodeId == "a");
        Assert.Contains("자동 길이 선택지가 됐습니다", session.StatusMessage, StringComparison.Ordinal);

        Border needs = Assert.Single(Rows(graph, "root").SelectMany(row => row.Children.OfType<Border>()),
            face => face.Tag as string == GraphEditorView.SlotNeedsLabelTag);
        Assert.Equal(GraphEditorView.SlotNeedsLabelText, TextOf(needs));

        // 차례는 그대로다 — 자동이던 길이 첫 줄, 새 길이 둘째 줄(2026-11-26 소유자 — 「기존 오토의 것이 두번째 선택지로 밀려나는 문제 … 순서를
        // 뒤섞지 말고 유지」). 간선 순서(= 런타임 OptionIndex)와 같다.
        Assert.Equal(0, Rows(graph, "root").ToList().FindIndex(row =>
            row.Children.OfType<Border>().Any(face => face.Tag as string == GraphEditorView.SlotNeedsLabelTag)));
        Assert.Equal("다른 길", TextOf(Rows(graph, "root")[1].Children.First(child => child is TextBlock)));
        Assert.Equal(["a", "a"], edges.Select(edge => edge.ToEpisodeId));
        Assert.True(edges[0].HasNoOptionLabel);
        Assert.Equal("다른 길", edges[1].OptionLabel);

        // 되돌리기 한 번 — 새 길과 바꾼 것이 함께 돌아간다.
        session.Editor.Undo();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(Assert.Single(session.Editor.FindChapter("ch01")!.Edges).Auto);

        // 다시 하고 빨간 칸을 눌러 문구를 적으면 선택지가 된다.
        session.Editor.Redo();
        graph.Rebuild();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Press(Rows(graph, "root").SelectMany(row => row.Children.OfType<Border>()).Single(face => face.Tag as string == GraphEditorView.SlotNeedsLabelTag));
        Assert.NotNull(graph.SlotLabelBox);
        graph.SlotLabelBox!.Text = "그대로 간다";
        Key(graph.SlotLabelBox, Avalonia.Input.Key.Enter);

        Assert.DoesNotContain(session.Editor.FindChapter("ch01")!.Edges, edge => edge.HasNoOptionLabel);
        Assert.Contains(session.Editor.FindChapter("ch01")!.Edges, edge => edge.OptionLabel == "그대로 간다" && edge.ToEpisodeId == "a");
    });

    [Fact]
    public void 이어진_칸의_점은_그_칸의_길_색이다() => HeadlessUi.Run(() =>
    {
        // 2026-11-26 — 디자인 점검 2번: 점 · 문구 · 선이 한 색이다(⛔ 그 전에는 이은 점이 초록이었다).
        (GraphEditorView graph, AuthoringSession session) = Show();

        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로");
        graph.Rebuild();

        Assert.Equal(GraphEditorView.LaneBrush(0), Dots(graph, "root")[0]);
    });

    [Fact]
    public void 적은_문구는_챕터의_선택지_사전에_남는다() => HeadlessUi.Run(() =>
    {
        // 아직 이을 데가 없어 간선은 못 만들지만 <b>문구는 잃지 않는다</b> — 문구의 주인은
        // 챕터이고(v9 어휘집), 다음에 그 자리에서 고를 수 있어야 한다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 1, "왼쪽으로");

        Assert.Contains(
            session.Editor.FindChapter("ch01")!.ChoiceOptions,
            option => option.Text == "왼쪽으로");
    });

    [Fact]
    public void 이어진_길의_문구를_고치면_간선이_고쳐진다() => HeadlessUi.Run(() =>
    {
        // 여기가 이 조각의 관문이다 — 화면이 고치는 것은 <b>챕터 간선</b>이지 연출 층의
        //    사본이 아니다. 정본이 하나여야 내보내기·검증이 그대로 돈다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로");
        graph.Rebuild();

        Write(graph, "root", slot: 0, "오른쪽으로");

        ChapterEdge edge = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Equal("오른쪽으로", edge.OptionLabel);
    });

    [Fact]
    public void Esc를_누르면_없던_일이_된다() => HeadlessUi.Run(() =>
    {
        (GraphEditorView graph, AuthoringSession session) = Show();

        Press(Labels(graph, "root")[1]);
        graph.SlotLabelBox!.Text = "안 쓸 문구";
        Key(graph.SlotLabelBox, Avalonia.Input.Key.Escape);

        Assert.Empty(session.Editor.FindChapter("ch01")!.ChoiceOptions);
        Assert.Equal(GraphEditorView.SlotAsleep, Dots(graph, "root")[1]);
    });

    [Fact]
    public void 이은_선택지의_문구_칸을_열어도_레인이_글자_칸을_지나지_않는다() => HeadlessUi.Run(() =>
    {
        // 판은 칸 줄의 폭을 재서 레인이 나갈 자리를 정한다 — 판에 붙기 전의 글자 칸이 제 폭을 작게 재면 레인이 그 위를 지나간다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "선생님께 진행 상황도 보고한다");
        graph.Rebuild();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Press(Labels(graph, "root")[0]);
        TextBox box = graph.SlotLabelBox!;
        Canvas canvas = graph.FindControl<Canvas>("GraphCanvas")!;
        var boxRect = new Rect(box.TranslatePoint(default, canvas)!.Value, box.Bounds.Size);
        Avalonia.Controls.Shapes.Path lane = canvas.Children.OfType<Avalonia.Controls.Shapes.Path>()
            .Single(path => path.Tag as string == "레인:root>a");

        Assert.True(boxRect.Width > 0);
        Assert.Null(RubberBand.CaughtDistance(lane.Data!, boxRect.Deflate(1), default));
    });

    [Fact]
    public void 적고_빈_곳을_누르면_Enter처럼_넣는다() => HeadlessUi.Run(() =>
    {
        // 빈 판은 초점을 받지 않는다 — 누르는 것만으로 칸이 닫히고 적은 문구가 들어가야 한다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Press(Labels(graph, "root")[1]);
        graph.SlotLabelBox!.Text = "왼쪽으로";
        PressEmpty(graph);

        Assert.Null(graph.SlotLabelBox);
        Assert.Contains(session.Editor.FindChapter("ch01")!.ChoiceOptions, option => option.Text == "왼쪽으로");
        Assert.Equal("왼쪽으로", TextOf(Labels(graph, "root")[1]));
        Assert.Equal(GraphEditorView.SlotLive, Dots(graph, "root")[1]);
    });

    [Fact]
    public void 아무것도_안_적고_빈_곳을_누르면_그냥_닫힌다() => HeadlessUi.Run(() =>
    {
        (GraphEditorView graph, AuthoringSession session) = Show();

        Press(Labels(graph, "root")[1]);
        Assert.NotNull(graph.SlotLabelBox);
        PressEmpty(graph);

        Assert.Null(graph.SlotLabelBox);
        Assert.Empty(session.Editor.FindChapter("ch01")!.ChoiceOptions);
        Assert.Equal(GraphEditorView.SlotAsleep, Dots(graph, "root")[1]);
    });

    [Fact]
    public void 꺼진_점을_끌지_않고_눌렀다_떼면_켜지지_않고_문구_칸만_열린다() => HeadlessUi.Run(() =>
    {
        // <b>살리는 것은 적는 행위다</b>. 점을 눌러 켜는 길은 두지 않는다 —
        //    켜기와 적기가 갈라지면 손짓이 둘이 되고, 켜 두고 안 적은 칸이
        //    뜻 없이 붉게 남는다. 점은 <b>적을 자리로 데려가기만</b> 한다.
        //    끌면 문구 없이 잇는다(2026-11-26 — 아래 시험) — 그 자리에서 눌렀다 뗄 때만 문구 칸이다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Click(graph, Rows(graph, "root")[1].Children.OfType<Ellipse>().Single());

        Assert.NotNull(graph.SlotLabelBox);
        Assert.Equal(GraphEditorView.SlotAsleep, Dots(graph, "root")[1]);
        Assert.Empty(session.Editor.FindChapter("ch01")!.Edges);
    });

    [Fact]
    public void 회색_칸을_문구_없이_끌어_이으면_빨간_문구_빈_선택지가_되고_문구는_나중에_적는다() => HeadlessUi.Run(() =>
    {
        // 2026-11-26 소유자 — 「선택지부터 먼저 원하는 것에 연결하고, 그 다음에서야 선택지 문구를 쓰고 싶어지는 경우가 많다」. 자동 길 자리(칸이 모두
        // 빈 카드의 첫 칸)가 아닌 빈 칸은 문구 없이 이으면 문구가 빈 선택지다 — 빨간 「문구를 적어 주세요」로 서고, 적을 때까지 검증 오류다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Drag(graph, session, "root", slot: 1, onto: "a");

        ChapterEdge edge = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Equal("a", edge.ToEpisodeId);
        Assert.False(edge.Auto);
        Assert.True(edge.HasNoOptionLabel);
        Assert.Contains("문구가 빈 선택지로 이었습니다", session.StatusMessage, StringComparison.Ordinal);

        // 이은 칸은 제 줄(둘째)에 빨갛게 선다. 첫 칸은 더는 자동 자리가 아니다(이은 길이 있다).
        Border needs = Assert.Single(Rows(graph, "root")[1].Children.OfType<Border>(), face => face.Tag as string == GraphEditorView.SlotNeedsLabelTag);
        Assert.Equal(GraphEditorView.LaneBrush(1), Dots(graph, "root")[1]);
        Assert.Equal(GraphEditorView.SlotAsleep, Dots(graph, "root")[0]);

        // 적을 때까지 게임에는 임시 문구로 나간다 — 칸의 풍선이 그 문구를 그대로 보인다(2026-11-26 · MissingChoiceText).
        Assert.Contains("[TODO] Missing choice text -> a", ToolTip.GetTip(needs) as string, StringComparison.Ordinal);

        // 나중에 빨간 칸을 눌러 적으면 그 길의 문구가 된다.
        Press(needs);
        Assert.NotNull(graph.SlotLabelBox);
        graph.SlotLabelBox!.Text = "따라간다";
        Key(graph.SlotLabelBox, Avalonia.Input.Key.Enter);

        ChapterEdge written = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Equal("따라간다", written.OptionLabel);
        Assert.Equal("a", written.ToEpisodeId);
    });

    [Fact]
    public void 자동_길이_있는데_빈_칸을_문구_없이_다른_에피소드에_이으면_둘_다_빨간_칸이고_차례는_그대로다() => HeadlessUi.Run(() =>
    {
        // 먼저 잇고 나중에 적기(2026-11-26)의 흔한 흐름 — 첫 칸을 이으면 자동 길, 둘째 칸을 이으면 첫 칸도 문구가 빈 선택지가 된다(auto-to-choice).
        // 차례는 이은 차례 그대로다(= 간선 순서 = 런타임 OptionIndex).
        (GraphEditorView graph, AuthoringSession session) = Show();
        Seed(session, "ch01", string.Empty, 2 * Step, "b");
        graph.Rebuild();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Drag(graph, session, "root", slot: 0, onto: "a");
        Assert.True(Assert.Single(session.Editor.FindChapter("ch01")!.Edges).Auto);

        Drag(graph, session, "root", slot: 1, onto: "b");

        List<ChapterEdge> edges = session.Editor.FindChapter("ch01")!.Edges.Where(edge => edge.FromEpisodeId == "root").ToList();
        Assert.Equal(["a", "b"], edges.Select(edge => edge.ToEpisodeId));
        Assert.All(edges, edge =>
        {
            Assert.False(edge.Auto);
            Assert.True(edge.HasNoOptionLabel);
        });
        Assert.Contains("자동 길도 선택지가 됐습니다", session.StatusMessage, StringComparison.Ordinal);

        IReadOnlyList<StackPanel> rows = Rows(graph, "root");
        Assert.All(new[] { 0, 1 }, index =>
            Assert.Contains(rows[index].Children.OfType<Border>(), face => face.Tag as string == GraphEditorView.SlotNeedsLabelTag));

        // 되돌리기 한 번 — 새 길과 바꾼 것이 함께 돌아가 자동 길 하나로.
        session.Editor.Undo();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(Assert.Single(session.Editor.FindChapter("ch01")!.Edges).Auto);
    });

    [Fact]
    public void 문구_없이_같은_에피소드로_두_번은_잇지_않고_까닭을_말한다() => HeadlessUi.Run(() =>
    {
        // 간선의 신원은 (출발, 도착, 문구)다 — 문구가 둘 다 비면 같은 길이 둘이다. 자동 길도 선택지로 바꾸지 않는다(아무것도 안 바뀐다).
        (GraphEditorView graph, AuthoringSession session) = Show();

        Drag(graph, session, "root", slot: 0, onto: "a");
        Drag(graph, session, "root", slot: 1, onto: "a");

        Assert.True(Assert.Single(session.Editor.FindChapter("ch01")!.Edges).Auto);
        Assert.Contains("문구 없는 길이 이 에피소드에 이미 있어 잇지 않았습니다", session.StatusMessage, StringComparison.Ordinal);
    });

    [Fact]
    public void 문구를_비우면_도로_꺼진다() => HeadlessUi.Run(() =>
    {
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 1, "왼쪽으로");
        Assert.Equal(GraphEditorView.SlotLive, Dots(graph, "root")[1]);

        Write(graph, "root", slot: 1, string.Empty);
        Assert.Equal(GraphEditorView.SlotAsleep, Dots(graph, "root")[1]);
    });

    [Fact]
    public void 길을_끊어도_문구는_칸에_남는다() => HeadlessUi.Run(() =>
    {
        // 길을 끊는 것과 <b>무엇을 물을지 정한 것</b>은 다른 일이다 — 다시 이을 때 안 친다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로");
        graph.Rebuild();

        Drag(graph, session, "root", slot: 0, onto: null);

        Assert.Empty(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Equal("왼쪽으로", TextOf(Labels(graph, "root")[0]));
        Assert.Equal(GraphEditorView.SlotLive, Dots(graph, "root")[0]);
    });

    [Fact]
    public void 아래_칸을_먼저_이어도_적은_순서가_그대로다() => HeadlessUi.Run(() =>
    {
        // 선택지 문구는 적어 둔 순서를 지킨다. 이은 줄이 위로 모이면 둘째 칸을 먼저 이을 때
        // 그 줄이 첫째로 올라간다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 0, "asdsad");
        Write(graph, "root", slot: 1, "rrrrrrr");
        Drag(graph, session, "root", slot: 1, onto: "a");

        Assert.Equal(["asdsad", "rrrrrrr"], Labels(graph, "root").Take(2).Select(TextOf));
        Assert.Equal(GraphEditorView.SlotLive, Dots(graph, "root")[0]);
        Assert.Equal(GraphEditorView.LaneBrush(1), Dots(graph, "root")[1]);   // 이은 점은 그 칸의 길 색(디자인 점검 2번)

        // 첫째 칸을 나중에 이어도 그 자리다 — 간선은 그 줄 자리에 끼워 들어가, 런타임 선택지 순서도 화면과 같다.
        Drag(graph, session, "root", slot: 0, onto: "a");

        Assert.Equal(["asdsad", "rrrrrrr"], Labels(graph, "root").Take(2).Select(TextOf));
        Assert.Equal(
            ["asdsad", "rrrrrrr"],
            session.Editor.FindChapter("ch01")!.Edges.Select(edge => edge.OptionLabel));
    });

    [Fact]
    public void 길을_끊어도_그_줄은_제자리다() => HeadlessUi.Run(() =>
    {
        // 끊은 문구가 적어 둔 칸들의 맨 앞(= 이은 줄들 아래)으로 가면 순서가 뒤집힌다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "하나");
        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "둘");
        graph.Rebuild();

        Drag(graph, session, "root", slot: 0, onto: null);

        Assert.Equal(["하나", "둘"], Labels(graph, "root").Take(2).Select(TextOf));
        Assert.Equal(GraphEditorView.SlotLive, Dots(graph, "root")[0]);
        Assert.Equal(GraphEditorView.LaneBrush(1), Dots(graph, "root")[1]);   // 이은 점은 그 칸의 길 색(디자인 점검 2번)

        // 다시 이으면 도로 첫째다 — 간선도 「둘」 앞에 선다.
        Drag(graph, session, "root", slot: 0, onto: "a");

        Assert.Equal(["하나", "둘"], session.Editor.FindChapter("ch01")!.Edges.Select(edge => edge.OptionLabel));
    });

    [Fact]
    public void 사람이_안_만든_점은_안_선다() => HeadlessUi.Run(() =>
    {
        // 대본에서 파생된 "진행"·구판 OPTION 스텁은 두지 않는다 — 선택지를 긋는
        //    자리가 이 화면이라 사람이 만들지 않은 점이 섞이면 혼란스럽다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Assert.Equal(3, Rows(graph, "root").Count);
        Assert.DoesNotContain(Texts(graph), text => text.Contains("진행", StringComparison.Ordinal));
    });

    [Fact]
    public void 안_이은_칸_옆에는_종료가_안_붙는다() => HeadlessUi.Run(() =>
    {
        // 갈 곳이 없는 것과 거기서 끝나는 것은 다르다 — 빈 칸은 아직 아무 말도 안 한다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Assert.DoesNotContain(Texts(graph), text => text.Contains("종료", StringComparison.Ordinal));
    });

    // ── 끌어 잇기 ──────────────────────────────────────────────────────────

    [Fact]
    public void 문구를_적고_끌어다_놓으면_챕터_간선이_생긴다() => HeadlessUi.Run(() =>
    {
        // 이 조각의 관문 — 화면이 만드는 것은 <b>챕터 간선</b>이다. 그래야
        //    [챕터 그래프]에도 같은 길이 보이고 내보내기가 그대로 돈다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 1, "왼쪽으로");
        Drag(graph, session, "root", slot: 1, onto: "a");

        ChapterEdge edge = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);

        Assert.Equal("root", edge.FromEpisodeId);
        Assert.Equal("a", edge.ToEpisodeId);
        Assert.Equal("왼쪽으로", edge.OptionLabel);
        Assert.False(edge.Auto);
    });

    [Fact]
    public void 문구_없는_첫_칸을_끌면_자동_길이_된다() => HeadlessUi.Run(() =>
    {
        // §2 ③-a — 묻지 않고 지나가는 길에는 고를 것이 없으니 문구도 없다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        // 같은 장면 안의 외길 — 장면을 넘는 것은 아래 시험.
        session.Editor.UpdateEpisode("ch01", "root", sceneId: "opening");
        session.Editor.UpdateEpisode("ch01", "a", sceneId: "opening");
        graph.Rebuild();

        Drag(graph, session, "root", slot: 0, onto: "a");

        ChapterEdge edge = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);

        Assert.True(edge.Auto);
        Assert.True(string.IsNullOrEmpty(edge.OptionLabel));

        // 그리고 그 길은 규격을 지킨다 — 저작 시점 진단이 조용해야 한다.
        Assert.DoesNotContain(
            session.Editor.FindChapter("ch01")!.ToGraphModel("ch01").Errors,
            item => item.Code.ToString().StartsWith("AutoEdge", StringComparison.Ordinal));
    });

    [Fact]
    public void 장면을_넘는_자동_길도_이어진다() => HeadlessUi.Run(() =>
    {
        // 2026-11-18 — 런타임이 자동 간선의 「같은 장면」 규칙을 걷었다(경계의 일은 묻는 선택지로 넘을 때와 같고 박스만 뜨지 않는다).
        //    ⛔ 그 전에는 여기서 먼저 막고 「문구를 적어 선택지로」라고 말했다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        Assert.NotEqual(
            session.Editor.FindChapter("ch01")!.Episodes.Single(episode => episode.EpisodeId == "root").SceneId,
            session.Editor.FindChapter("ch01")!.Episodes.Single(episode => episode.EpisodeId == "a").SceneId);

        Drag(graph, session, "root", slot: 0, onto: "a");

        ChapterEdge edge = Assert.Single(session.Editor.FindChapter("ch01")!.Edges);
        Assert.True(edge.Auto);
        Assert.DoesNotContain(
            session.Editor.FindChapter("ch01")!.ToGraphModel("ch01").Errors,
            item => item.Code.ToString().StartsWith("AutoEdge", StringComparison.Ordinal));
    });

    [Fact]
    public void 빈_곳에_놓으면_길이_걷힌다() => HeadlessUi.Run(() =>
    {
        (GraphEditorView graph, AuthoringSession session) = Show();

        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로");
        graph.Rebuild();

        Drag(graph, session, "root", slot: 0, onto: null);

        Assert.Empty(session.Editor.FindChapter("ch01")!.Edges);
    });

    [Fact]
    public void 이어진_칸을_다른_카드로_옮겨도_순서와_스탯_변화가_남고_되돌리기_한_칸이다() => HeadlessUi.Run(() =>
    {
        // two-graphs.md §5-3 — 옛 길을 걷고 새로 그으면 옮긴 선택지가 목록 끝으로
        //    가고(= 런타임 OptionIndex가 바뀐다) 스탯 변화를 잃고 되돌리기도 두 칸이 된다.
        (GraphEditorView graph, AuthoringSession session) = Show();
        session.Editor.AddEpisode("ch01", "b", title: "b", 0, 0, sceneId: "b");
        session.Editor.MoveNode(
            EpisodeNaming.CardFor(session.Project, "ch01", "b")!.Id, 2 * Step, 0);
        session.Editor.AddChapterStat("ch01", "trust", maximum: 10);
        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로", statChanges: "trust +1");
        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "오른쪽으로");
        graph.Rebuild();

        Drag(graph, session, "root", slot: 0, onto: "b");

        IReadOnlyList<ChapterEdge> edges = session.Editor.FindChapter("ch01")!.Edges;
        Assert.Equal(
            [("b", "왼쪽으로"), ("a", "오른쪽으로")],
            edges.Select(edge => (edge.ToEpisodeId, edge.OptionLabel)));
        Assert.Equal("trust", Assert.Single(edges[0].StatChanges).Key);

        session.Editor.Undo();

        Assert.Equal(
            [("a", "왼쪽으로"), ("a", "오른쪽으로")],
            session.Editor.FindChapter("ch01")!.Edges.Select(edge => (edge.ToEpisodeId, edge.OptionLabel)));
    });

    [Fact]
    public void 다른_챕터의_노드에는_못_놓고_이유를_말한다() => HeadlessUi.Run(() =>
    {
        // 간선은 챕터 안의 길이다. 조용히 무시하면 사람은 손이 미끄러진 줄 안다.
        (GraphEditorView graph, AuthoringSession session) = Show(secondChapter: true);

        Write(graph, "root", slot: 1, "저쪽으로");
        Drag(graph, session, "root", slot: 1, onto: "far");

        Assert.Empty(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Contains("다른 챕터", session.StatusMessage, StringComparison.Ordinal);
    });

    [Fact]
    public void 같은_문구로_같은_곳에_두_번은_안_된다() => HeadlessUi.Run(() =>
    {
        // 간선의 신원은 (출발, 도착, 문구)다 (v9) — 겹치면 같은 버튼이 둘로 보인다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        session.Editor.AddEdge("ch01", "root", "a", optionLabel: "왼쪽으로");
        graph.Rebuild();

        Write(graph, "root", slot: 1, "왼쪽으로");
        Drag(graph, session, "root", slot: 1, onto: "a");

        Assert.Single(session.Editor.FindChapter("ch01")!.Edges);
        Assert.Contains("「왼쪽으로」 선택지가 이 에피소드에 이미 있어 잇지 않았습니다", session.StatusMessage, StringComparison.Ordinal);
    });

    [Fact]
    public void 이미_사전에_있는_문구를_다시_써도_된다() => HeadlessUi.Run(() =>
    {
        // 사전은 어휘집이다 — 같은 말을 다른 자리에서 다시 쓰는 것이 그 존재 이유다.
        //    [선택지 사전] 화면의 중복 거절을 그대로 부르면 <b>흔한 문구를 두 번째 노드에서
        //    못 쓴다</b>.
        (GraphEditorView graph, AuthoringSession session) = Show();

        Write(graph, "root", slot: 1, "돌아간다");
        Write(graph, "a", slot: 1, "돌아간다");

        Assert.DoesNotContain("오류", session.StatusMessage, StringComparison.Ordinal);
        Assert.Single(session.Editor.FindChapter("ch01")!.ChoiceOptions,
            option => option.Text == "돌아간다");
    });

    [Fact]
    public void 진행이_착지하지_않는_카드에도_칸_셋이_선다() => HeadlessUi.Run(() =>
    {
        // 척추 카드(진행이 착지하는 에피소드)만이 아니라 어느 카드든 레일 가지와 칸을 받는다.
        //
        // 「분기 추가」가 세우는 카드가 정확히 이 부류다 — 들어오는 간선이 없고
        // `<<detour>>`로만 불려 간다. 거기서 <b>진짜 분기를 뚫는</b> 것이 그 기능의 요점이라,
        // 칸이 안 서면 기능 자체가 성립하지 않는다.
        (GraphEditorView graph, AuthoringSession session) = Show();

        DialogueNode aside = session.Editor.AddDialogueNode(
            session.Project.Files[0].Id, "곁가지", 0, 400, name: "곁가지");
        graph.Rebuild();

        Assert.Equal("곁가지", aside.MarkedEpisodeId);
        Assert.DoesNotContain(
            session.Editor.FindChapter("ch01")!.Edges,
            edge => string.Equals(edge.ToEpisodeId, "곁가지", StringComparison.Ordinal));

        // 아무 데도 안 이은 카드도 칸이 셋 선다 — 이어 갈 자리가 거기다.
        Assert.Equal(3, Rows(graph, "곁가지").Count);
    });

    // ── 기반 ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 그 칸을 끌어 저 노드에 놓는다 — 사람이 하는 길 그대로다.
    /// <paramref name="onto"/>가 null이면 빈 곳에 놓는다(= 끊기).
    /// </summary>
    private static void Drag(
        GraphEditorView graph, AuthoringSession session, string nodeName, int slot, string? onto)
    {
        Press(Rows(graph, nodeName)[slot].Children.OfType<Ellipse>().Single());


        var canvas = graph.FindControl<Canvas>("GraphCanvas")!;

        // 빈 곳은 카드가 하나도 없는 먼 자리다.
        Point on = onto is null
            ? new Point(5000, 5000)
            : Card(graph, session, onto) is { } card
                ? new Point(Canvas.GetLeft(card) + 20, Canvas.GetTop(card) + 10)
                : default;

        // 주의: 포인터 이벤트의 자리는 <b>최상위 기준</b>이다 — 넘긴 rootVisual과 무관하게 그렇게
        //   풀린다. 판 좌표를 그대로
        //   주면 엉뚱한 데에 놓여 <b>조용히 아무 일도 안 일어난다</b>.
        var root = (Visual)TopLevel.GetTopLevel(canvas)!;
        Point at = canvas.TranslatePoint(on, root)!.Value;

        canvas.RaiseEvent(new PointerReleasedEventArgs(
            canvas, new Pointer(0, PointerType.Mouse, true), root, at, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
            KeyModifiers.None, MouseButton.Left));

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static Border? Card(GraphEditorView graph, AuthoringSession session, string nodeName) =>
        graph.FindControl<Canvas>("GraphCanvas")!.Children.OfType<Border>()
            .FirstOrDefault(card => card.Tag as string == NodeId(session, nodeName));

    /// <summary>그 에피소드의 선택지 칸 머리점들 — 칸 번호 차례대로.</summary>
    private static IReadOnlyList<IBrush> Dots(GraphEditorView graph, string episodeId) =>
        Rows(graph, episodeId)
            .Select(row => row.Children.OfType<Ellipse>().Single().Stroke!)
            .ToList();

    /// <summary>
    /// 칸마다 점 옆의 얼굴 — 문구(이은 · 적은 · 자동 칸)거나 빈 칸의 네모(「빈 선택지」). 칸 번호 차례대로. 문구 칸이 열린 칸은 빠진다.
    /// </summary>
    private static IReadOnlyList<Control> Labels(
        GraphEditorView graph, string episodeId) =>
        Rows(graph, episodeId)
            .Select(row => row.Children.FirstOrDefault(child => child is TextBlock || child.Tag as string == GraphEditorView.SlotPlaceholderTag))
            .Where(face => face is not null)
            .Select(face => face!)
            .ToList();

    /// <summary>얼굴의 글 — 빈 칸의 네모면 그 안의 「빈 선택지」.</summary>
    private static string? TextOf(Control face) =>
        face is TextBlock text ? text.Text : ((face as Border)?.Child as TextBlock)?.Text;

    /// <summary>
    /// 선택지 칸들 — <b>카드 아래 철도 위</b>에 선다.
    /// 줄은 Tag에 <c>{에피소드}#{칸}</c>을 진다.
    /// </summary>
    private static IReadOnlyList<StackPanel> Rows(
        GraphEditorView graph, string episodeId) =>
        graph.FindControl<Canvas>("GraphCanvas")!.Children.OfType<StackPanel>()
            .Where(row => (row.Tag as string)?.StartsWith(episodeId + "#", StringComparison.Ordinal) == true)
            .OrderBy(row => (row.Tag as string)![(episodeId.Length + 1)..], StringComparer.Ordinal)
            .ToList();

    /// <summary>판 위의 모든 글월 — 서면 안 되는 것이 섰는지 재는 자리.</summary>
    private static IReadOnlyList<string> Texts(GraphEditorView graph) =>
        graph.FindControl<Canvas>("GraphCanvas")!
            .GetVisualDescendants().OfType<TextBlock>()
            .Select(text => text.Text ?? string.Empty)
            .ToList();

    /// <summary>카드는 Tag에 NodeId를 진다 — 이름으로 찾으면 헤더 글월에 매인다.</summary>
    private static string NodeId(AuthoringSession session, string nodeName) =>
        session.Project.EnumerateNodes().First(node => node.Name == nodeName).Id;


    /// <summary>그 칸에 문구를 적어 넣는다 — 사람이 하는 길 그대로다.</summary>
    private static void Write(GraphEditorView graph, string nodeName, int slot, string text)
    {
        Press(Labels(graph, nodeName)[slot]);

        graph.SlotLabelBox!.Text = text;
        Key(graph.SlotLabelBox, Avalonia.Input.Key.Enter);
    }

    /// <summary>그 점을 끌지 않고 그 자리에서 눌렀다 뗀다 — 놓는 자리가 점 위다.</summary>
    private static void Click(GraphEditorView graph, Control knob)
    {
        Press(knob);

        var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
        var root = (Visual)TopLevel.GetTopLevel(canvas)!;
        Point at = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), root)!.Value;

        canvas.RaiseEvent(new PointerReleasedEventArgs(
            canvas, new Pointer(0, PointerType.Mouse, true), root, at, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
            KeyModifiers.None, MouseButton.Left));

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static void Press(Control control)
    {
        var root = (Visual)TopLevel.GetTopLevel(control)!;

        control.RaiseEvent(new PointerPressedEventArgs(
            control, new Pointer(0, PointerType.Mouse, true), root, default, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None));

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>판의 빈 곳을 눌렀다 놓는다.</summary>
    private static void PressEmpty(GraphEditorView graph)
    {
        Canvas canvas = graph.FindControl<Canvas>("GraphCanvas")!;
        var root = (Visual)TopLevel.GetTopLevel(canvas)!;
        Point spot = canvas.TranslatePoint(new Point(5, 5), root)!.Value;

        canvas.RaiseEvent(new PointerPressedEventArgs(
            canvas, new Pointer(0, PointerType.Mouse, true), root, spot, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None));
        canvas.RaiseEvent(new PointerReleasedEventArgs(
            canvas, new Pointer(0, PointerType.Mouse, true), root, spot, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
            KeyModifiers.None, MouseButton.Left));

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static void Key(Control control, Avalonia.Input.Key key)
    {
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// 카드 사이의 간격 — 카드의 기본 폭에 여유를 더한다. 카드가 겹치면 끌어 놓기가 위의 카드를 맞힌다(⛔ 2026-12-04 기본 폭이 320 → 480이 된 뒤
    /// 320 간격으로 놓은 카드가 겹쳐, 'a'에 놓으면 root에 놓은 것이 되었다).
    /// </summary>
    private static readonly double Step = CardDefaults.DefaultWidth + 160;

    /// <summary>ch01 — root · a, 각각 대사 노드가 선 판. 자리는 겹치지 않게 벌려 둔다.</summary>
    private (GraphEditorView Graph, AuthoringSession Session) Show(bool secondChapter = false)
    {
        var session = new AuthoringSession();
        session.Open(ManifestPath);

        session.Editor.EnsureChapter("ch01");
        string fileId = session.EnsureChapterBoard("ch01");

        Seed(session, "ch01", fileId, 0, "root", "a");

        if (secondChapter)
        {
            session.Editor.EnsureChapter("ch02");
            string second = session.EnsureChapterBoard("ch02");
            Seed(session, "ch02", second, 4 * Step, "far");
            session.SetFileExpanded(second, expanded: true);
        }

        // 판을 펴야 카드가 선다 — 접힌 판은 표 프록시 하나로 온다.
        session.SetFileExpanded(fileId, expanded: true);

        var graph = new GraphEditorView();
        var window = new Window { Width = 1400, Height = 900, Content = graph };
        window.Show();
        graph.Attach(session);
        graph.Rebuild();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        return (graph, session);
    }

    private static void Seed(
        AuthoringSession session, string chapterId, string fileId, double x, params string[] episodeIds)
    {
        _ = fileId;

        for (int index = 0; index < episodeIds.Length; index++)
        {
            // 주의: <b>카드를 따로 세우지 않는다</b> — `AddEpisode`가 함께 만든다.
            //    여기서 한 장 더 만들면 이름이 같은 카드가 둘 서서 끌어
            //    놓기가 <b>엉뚱한 카드</b>를 맞힌다(`root → root` 간선이 생긴다).
            session.Editor.AddEpisode(chapterId, episodeIds[index], title: episodeIds[index], 0, 0, sceneId: episodeIds[index]);

            DialogueNode card = session.Project.EnumerateNodes().OfType<DialogueNode>()
                .Single(node => EpisodeNaming.EpisodeIdOf(node) == episodeIds[index]);

            // 자리는 이 테스트가 정한다 — 카드를 맞히려면 좌표를 알아야 한다.
            session.Editor.MoveNode(card.Id, x + (index * Step), 0);
        }
    }
}
