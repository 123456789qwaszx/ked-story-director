using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Rendering;
using Vn.Authoring.Script;

namespace Vn.Authoring.Tests;

/// <summary>
/// <b>대사 노드 카드 안의 글 칸이 쓰는 길</b> (D4 · 2026-10-29, <c>docs/design/two-graphs.md</c> §2.4) — 편집기 수준.
///
/// 카드는 <see cref="WorkingDialoguePreview.ScenarioText"/>를 보이고, 넣을 때
/// <see cref="ProjectEditor.ApplyScenarioText"/>를 부른다. 그 길이 지켜야 할 셋: 새 카드의 빈 첫 줄이 거절을 부르지
/// 않는다 · 넣기 한 번이 되돌리기 한 칸이다 · 보인 글을 그대로 넣으면 아무 줄도 안 바뀐다(왕복).
/// </summary>
public sealed class CardWritingTests
{
    private static readonly Speaker[] Speakers = [new("라루", "laru"), new("윌로", "willo")];

    [Fact]
    public void 글_칸의_글은_대사마다_몇_번째_줄인가를_함께_낸다()
    {
        // 연출 그래프 카드가 분기 점을 그 대사의 높이에 세운다(2026-10-30) — 조건 줄(<<if>> · <<endif>>)이 끼어도 맞아야 한다.
        var sample = new Sample();
        (string l0, string l1, string l2, string l3, string l4, string l5, string l6) = sample.BuildSpecExample();

        (string text, IReadOnlyDictionary<string, int> rows) =
            WorkingDialoguePreview.ScenarioWriting(sample.Project, sample.Dialogue.Id);
        string[] shown = text.Split('\n');

        Assert.Equal(text, WorkingDialoguePreview.ScenarioText(sample.Project, sample.Dialogue.Id));
        Assert.Contains(shown, row => row.StartsWith("<<", StringComparison.Ordinal));   // 조건 줄이 끼어 있다

        foreach ((string lineId, string body) in new[] { (l0, "0"), (l1, "1"), (l2, "2"), (l3, "3"), (l4, "4"), (l5, "5"), (l6, "6") })
        {
            Assert.Equal(body, shown[rows[lineId]].Trim());
        }
    }

    [Fact]
    public void 분기는_글_칸의_줄을_더하지_않고_줄_짝은_대사의_자리다()
    {
        // 2026-10-30 — 한 줄의 분기들은 그 대사 옆의 점 하나로 접힌다(누르면 카드 밖으로 펼친다). 분기마다 대사 위에 끼던
        // 빈 줄(같은 날 오전)은 걷혔다.
        (ProjectEditor editor, DialogueNode node) = NewCard();
        editor.ApplyScenarioText(node.Id, """
            라루: 첫 줄
            윌로: 둘째 줄
            라루: 셋째 줄
            """);
        string[] lines = node.Script.ActiveLines.Select(line => line.Id).ToArray();
        editor.AddBranchMarker(node.Id, lines[1]);
        editor.AddBranchMarker(node.Id, lines[1]);
        editor.AddBranchMarker(node.Id, lines[2]);

        ScenarioWritingLayout layout = WorkingDialoguePreview.ScenarioWriting(editor.Project, node.Id);

        Assert.Equal(["라루: 첫 줄", "윌로: 둘째 줄", "라루: 셋째 줄"], layout.Text.Split('\n'));
        Assert.Equal([0, 1, 2], lines.Select(line => layout.RowOfLine[line]));

        // 보인 글을 그대로 넣으면 아무것도 바뀌지 않는다.
        long before = editor.Revision;
        editor.ApplyScenarioText(node.Id, layout.Text, confirmDeletes: true, strict: true);
        Assert.Equal(before, editor.Revision);
        Assert.Equal(lines, node.Script.ActiveLines.Select(line => line.Id));
    }

    [Fact]
    public void 새_카드에_여러_줄을_넣으면_빈_첫_줄이_첫_줄이_된다()
    {
        // ⛔ 조사에서 찾은 함정 — 새 카드는 빈 줄 하나를 들고 태어나, 여러 줄을 처음 넣으면
        //    "어느 줄이 어느 줄인지 확신할 수 없다"로 통째로 거절됐다.
        (ProjectEditor editor, DialogueNode node) = NewCard();
        string blank = Lines(editor, node).Single().Id;

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(
            node.Id, "라루: 하나\n윌로: 둘\n셋째는 지문이다.");

        Assert.True(outcome.Applied);
        Assert.Empty(outcome.Problems);

        List<ScriptLine> lines = Lines(editor, node);
        Assert.Equal(blank, lines[0].Id);
        Assert.Equal(
            [("라루", "하나"), ("윌로", "둘"), ("", "셋째는 지문이다.")],
            lines.Select(line => Said(editor, node, line.Id)));
    }

    [Fact]
    public void 넣기_한_번은_되돌리기_한_칸이다()
    {
        // 줄 동기화와 조건 전환이 따로 Mutate이던 때는 한 번 물렀을 때 반쪽이 남았다(§5-7). 조건 줄은 분기 카드 첫머리의 한 쌍이다.
        (ProjectEditor editor, DialogueNode node) = NewCard(branch: true);
        var condition = Condition(editor);
        int changes = 0;
        editor.Changed += (_, _) => changes++;

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, $"""
            <<if {condition.Expression}>>
            라루: 처음
            윌로: 갈래 안
            라루: 끝
            <<endif>>
            """);

        Assert.True(outcome.Applied);
        Assert.Equal(1, changes);
        Assert.Contains(
            editor.Project.FindDialogue(node.Id)!.LineExtensions.SelectMany(extension => extension.Transitions),
            transition => transition.ConditionId == condition.Id);

        editor.Undo();

        DialogueNode restored = editor.Project.FindDialogue(node.Id)!;
        Assert.Equal([("", "")], Lines(editor, restored).Select(line => Said(editor, restored, line.Id)));
        Assert.Empty(restored.LineExtensions.SelectMany(extension => extension.Transitions));
    }

    [Fact]
    public void 카드에_보인_글을_그대로_넣으면_아무_줄도_안_바뀐다()
    {
        // 쓰는 면은 왕복해야 한다 — 보인 글을 손대지 않고 넣었는데 줄이 고쳐지거나 조건이 풀리면 안 된다.
        (ProjectEditor editor, DialogueNode node) = NewCard(branch: true);
        var condition = Condition(editor);
        Assert.True(editor.ApplyScenarioText(node.Id, $"""
            <<if {condition.Expression}>>
            라루: 처음
            윌로: 갈래 안
            지문 한 줄.
            <<endif>>
            """).Applied);

        string shown = WorkingDialoguePreview.ScenarioText(editor.Project, node.Id);
        ScenarioPasteOutcome again = editor.ApplyScenarioText(node.Id, shown);

        Assert.DoesNotContain("[", shown, StringComparison.Ordinal);   // 머리글 · 진단 줄이 없다
        Assert.Empty(again.Problems);
        Assert.All(again.Plan!.Entries, entry => Assert.Equal(ScriptSyncKind.Unchanged, entry.Kind));
    }

    [Theory]
    [InlineData("라루: 하나\n<<camera_shake>>")]   // 연출 커맨드는 대본에 넣지 못한다(⛔ 2026-12-04 전에는 「[메모] …」 — 이제 지문이다)
    [InlineData("<<if 없는 조건 >= 1>>\n라루: 하나\n윌로: 둘\n<<endif>>")]
    public void 엄격한_넣기는_문제가_하나라도_있으면_아무것도_넣지_않는다(string text)
    {
        // 카드의 글 칸은 넣은 뒤 모델의 모습으로 다시 그려진다 — 반쯤 넣으면 못 넣은 줄이 사람이 쓴
        // 글에서 조용히 사라진다. 그래서 카드는 strict로 넣고, 문제가 있으면 글을 칸에 둔 채 사유를 보인다.
        (ProjectEditor editor, DialogueNode node) = NewCard(branch: true);
        long revision = editor.Revision;

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, text, strict: true);

        Assert.False(outcome.Applied);
        Assert.NotEmpty(outcome.Problems);
        Assert.Equal(revision, editor.Revision);

        // 엄격하지 않으면 예전처럼 넣을 수 있는 것은 넣는다.
        Assert.True(editor.ApplyScenarioText(node.Id, text).Applied);
    }

    [Fact]
    public void 모양만_다른_글을_넣으면_아무것도_적지_않는다()
    {
        // 줄도 전환도 그대로인데 적으면 되돌리기에 빈 칸이 끼고 판이 다시 그려진다(§5-8).
        (ProjectEditor editor, DialogueNode node) = NewCard();
        editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘");
        long revision = editor.Revision;

        // 첫 줄 앞 · 끝의 빈 줄 · 화자 띄어쓰기는 모양이다. ⛔ 줄 사이의 빈 줄은 2026-11-25부터 모양이 아니다(작가가 띄운 줄 사이 — 아래 시험).
        ScenarioPasteOutcome again = editor.ApplyScenarioText(node.Id, "\n\n라루:하나\n윌로:  둘\n\n");

        Assert.True(again.Applied);
        Assert.Equal(revision, editor.Revision);
    }

    [Fact]
    public void 줄_사이에_띄운_빈_줄은_넣어도_남는다()
    {
        // 2026-11-25 소유자 — 「줄과 줄사이에 빈 공간을 두면서 작성하고 싶을 때가 있는데, 현재는 저장이 되면서 자동으로 저게 붙어 버리는 규칙입니다」.
        // 띄운 수 그대로 남고(두 줄이면 두 줄), 첫 줄 앞 · 끝의 빈 줄은 전처럼 걷힌다. 줄은 셋 그대로다 — 빈 줄은 대본 줄이 아니다.
        (ProjectEditor editor, DialogueNode node) = NewCard();

        Assert.True(editor.ApplyScenarioText(node.Id, "\n라루: 하나\n\n윌로: 둘\n\n\n라루: 셋\n\n").Applied);

        ScenarioWritingLayout layout = WorkingDialoguePreview.ScenarioWriting(editor.Project, node.Id);
        string[] lines = Lines(editor, node).Select(line => line.Id).ToArray();

        Assert.Equal("라루: 하나\n\n윌로: 둘\n\n\n라루: 셋", layout.Text);
        Assert.Equal(3, lines.Length);
        Assert.Equal([0, 2, 5], lines.Select(line => layout.RowOfLine[line]));

        // 보인 글을 그대로 넣으면 아무것도 바뀌지 않는다(왕복).
        long revision = editor.Revision;
        Assert.True(editor.ApplyScenarioText(node.Id, layout.Text).Applied);
        Assert.Equal(revision, editor.Revision);
    }

    [Fact]
    public void 빈_줄만_더하거나_걷어도_넣기_한_번이_되돌리기_한_칸이다()
    {
        // 줄 사이만 바뀐 글도 바뀐 글이다 — 넣고, 되돌리면 붙은 모습으로 돌아간다. 줄의 신원은 그대로다.
        (ProjectEditor editor, DialogueNode node) = NewCard();
        editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘");
        string[] before = Lines(editor, node).Select(line => line.Id).ToArray();
        long revision = editor.Revision;

        Assert.True(editor.ApplyScenarioText(node.Id, "라루: 하나\n\n윌로: 둘").Applied);

        Assert.Equal(revision + 1, editor.Revision);
        Assert.Equal(before, Lines(editor, node).Select(line => line.Id));
        Assert.Equal("라루: 하나\n\n윌로: 둘", WorkingDialoguePreview.ScenarioText(editor.Project, node.Id));

        editor.Undo();
        Assert.Equal("라루: 하나\n윌로: 둘", WorkingDialoguePreview.ScenarioText(editor.Project, node.Id));

        editor.Redo();
        Assert.True(editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘").Applied);
        Assert.Equal("라루: 하나\n윌로: 둘", WorkingDialoguePreview.ScenarioText(editor.Project, node.Id));
        Assert.Empty(editor.Project.FindDialogue(node.Id)!.WriterGaps);
    }

    // ── 손으로 적은 조건 줄 (2026-11-30 소유자) ─────────────────────────────────
    // 받는 조건 줄은 분기 카드 첫머리의 한 쌍뿐이다 — 「⑂ 조건」이 거는 모양. 그 밖의 것은 `->`처럼 이유와 함께 물리고,
    // 엄격하든 아니든 아무것도 넣지 않는다. ⛔ 그 전에는 카드 중간의 <<if>> · <<elseif>> 블록을 받았다(빈 줄을 그 앞뒤에 세우던 시험도 함께 걷혔다).

    [Theory]
    [InlineData(false, "라루: 처음\n<<if {0}>>\n윌로: 갈래 안\n<<endif>>\n라루: 끝", "<<if {0}>>")]
    [InlineData(false, "<<if {0}>>\n라루: 처음\n윌로: 둘\n<<endif>>", "<<if {0}>>")]   // 에피소드 카드는 첫머리 조건도 없다
    [InlineData(false, "라루: 처음\n<<endif>>\n윌로: 둘", "<<endif>>")]
    [InlineData(true, "라루: 처음\n<<if {0}>>\n윌로: 갈래 안\n<<endif>>", "<<if {0}>>")]   // 분기 카드라도 첫 줄 앞이 아니다
    [InlineData(true, "<<if {0}>>\n라루: 처음\n<<endif>>\n윌로: 둘", "<<if {0}>>")]   // 끝이 마지막 줄 뒤가 아니다
    [InlineData(true, "<<if {0}>>\n라루: 처음\n<<elseif {0}>>\n윌로: 둘\n<<endif>>", "<<elseif {0}>>")]
    [InlineData(true, "<<if {0}>>\n라루: 처음\n<<if {0}>>\n윌로: 둘\n<<endif>>\n<<endif>>", "<<if {0}>>")]   // 첫머리 안의 조건
    public void 카드_중간의_조건_줄은_이유와_함께_물리고_아무것도_넣지_않는다(bool branch, string template, string blamed)
    {
        (ProjectEditor editor, DialogueNode node) = NewCard(branch);
        var condition = Condition(editor);
        string text = string.Format(template, condition.Expression);
        long revision = editor.Revision;

        foreach (bool strict in new[] { true, false })
        {
            ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, text, strict: strict);

            Assert.False(outcome.Applied);
            Assert.Contains(outcome.Problems, problem =>
                problem.StartsWith(string.Format(blamed, condition.Expression) + " — ", StringComparison.Ordinal) &&
                problem.Contains("카드 ", StringComparison.Ordinal));
            Assert.Equal(revision, editor.Revision);
        }

        Assert.Equal([("", "")], Lines(editor, node).Select(line => Said(editor, node, line.Id)));
    }

    [Fact]
    public void 분기_카드_첫머리의_한_쌍은_받고_그대로_되돌아온다()
    {
        (ProjectEditor editor, DialogueNode node) = NewCard(branch: true);
        var condition = Condition(editor);
        string[] written = [$"<<if {condition.Expression}>>", "라루: 처음", "윌로: 둘", "<<endif>>"];

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, string.Join('\n', written), strict: true);

        Assert.True(outcome.Applied, string.Join(" / ", outcome.Problems));
        Assert.Empty(outcome.Problems);
        Assert.Equal(written, WorkingDialoguePreview.ScenarioText(editor.Project, node.Id).Split('\n'));
        Assert.Equal(condition.Name,
            global::Vn.Authoring.Chapters.BranchEntryCondition.Read(editor.Project, node.Id).Label);
    }

    [Fact]
    public void 띄운_빈_줄은_저장하고_다시_읽어도_남고_없으면_칸을_적지_않는다()
    {
        (ProjectEditor editor, DialogueNode node) = NewCard();
        editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘");

        Assert.DoesNotContain("writerGaps", global::Vn.Authoring.Serialization.ProjectSnapshotCodec.Encode(editor.Project), StringComparison.Ordinal);

        editor.ApplyScenarioText(node.Id, "라루: 하나\n\n\n윌로: 둘");
        StoryProject reread = global::Vn.Authoring.Serialization.ProjectSnapshotCodec.Decode(
            global::Vn.Authoring.Serialization.ProjectSnapshotCodec.Encode(editor.Project));

        Assert.Equal("라루: 하나\n\n\n윌로: 둘", WorkingDialoguePreview.ScenarioText(reread, node.Id));
    }

    [Fact]
    public void 다_지운_글은_비우기를_허락하면_줄을_모두_지워_줄_없는_카드가_된다()
    {
        // 2026-12-14 소유자 — 칸의 대사를 다 지우면 경고 없이 비워져야 한다(⛔ 그 전에는 늘 「빈 글은 넣지 않습니다」로 물렸다).
        (ProjectEditor editor, DialogueNode node) = NewCard();
        Assert.True(editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘\n셋").Applied);

        // 비우기를 허락하지 않는 넣기(쓰는 도중 · 붙여넣기 창)는 예전처럼 물린다.
        Assert.False(editor.ApplyScenarioText(node.Id, "\n  \n", confirmDeletes: true, strict: true).Applied);
        Assert.Equal(3, Lines(editor, node).Count);

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, "\n  \n", confirmDeletes: true, strict: true, clearWhenEmpty: true);

        Assert.True(outcome.Applied);
        Assert.Empty(outcome.Problems);
        Assert.Empty(Lines(editor, node));   // 줄 없는 카드 — 게임에서는 지나가고 검증이 노란 경고로 알린다
        Assert.Equal(string.Empty, WorkingDialoguePreview.ScenarioText(editor.Project, node.Id));

        // 이미 줄이 없으면 할 일이 없다.
        Assert.False(editor.ApplyScenarioText(node.Id, string.Empty, confirmDeletes: true, strict: true, clearWhenEmpty: true).Applied);

        // 다시 쓰면 새 줄로 선다.
        Assert.True(editor.ApplyScenarioText(node.Id, "라루: 다시", confirmDeletes: true, strict: true, clearWhenEmpty: true).Applied);
        Assert.Single(Lines(editor, node));
        editor.Undo();

        // 넣기 한 번이 되돌리기 한 칸이다.
        editor.Undo();
        Assert.Equal(3, Lines(editor, node).Count);
    }

    [Fact]
    public void 해석_못_한_줄만_남은_글은_비우지_않는다()
    {
        // 「-> 」 줄만 남은 글은 빈 글이 아니다 — 비우면 쓴 것이 까닭도 없이 사라진다.
        (ProjectEditor editor, DialogueNode node) = NewCard();
        Assert.True(editor.ApplyScenarioText(node.Id, "라루: 하나\n윌로: 둘").Applied);

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, "-> 가자", confirmDeletes: true, strict: true, clearWhenEmpty: true);

        Assert.False(outcome.Applied);
        Assert.NotEmpty(outcome.Problems);
        Assert.Equal(2, Lines(editor, node).Count);
    }

    [Fact]
    public void 새_카드의_글_칸은_비어_있다()
    {
        (ProjectEditor editor, DialogueNode node) = NewCard();

        Assert.Equal(string.Empty, WorkingDialoguePreview.ScenarioText(editor.Project, node.Id));
    }

    // ── 기반 ────────────────────────────────────────────────────────────────

    /// <param name="branch">분기 카드로 세운다 — 조건 줄(첫머리의 한 쌍)을 받는 카드다.</param>
    private static (ProjectEditor Editor, DialogueNode Node) NewCard(bool branch = false)
    {
        var project = new StoryProject { Speakers = [.. Speakers] };
        var file = new StoryFile("sf_card", "카드", "chapters/sf_card.vnstory.json");
        project.Files.Add(file);
        project.Chapters.Add(new global::Vn.Authoring.Chapters.ChapterDocument { ChapterId = "카드" });   // 카드는 챕터 판에만 선다
        var editor = new ProjectEditor(project);
        DialogueNode node = editor.AddDialogueNode(file.Id, "장면", name: "장면");

        // 분기 카드는 에피소드 줄의 분기점과 함께 선다 — 홀로 선 분기 카드는 저장이 받지 않는다.
        return branch
            ? (editor, editor.AddBranchMarker(node.Id, node.Script.ActiveLines.First().Id))
            : (editor, node);
    }

    /// <summary>챕터 조건 「호감 높음」(favor >= 5) — 대사가 보는 모양(대본의 <c>&lt;&lt;if&gt;&gt;</c>는 그 식이다)으로 돌려준다.</summary>
    private static global::Vn.Authoring.Flow.AvailableCondition Condition(ProjectEditor editor)
    {
        StoryFile board = editor.Project.Files[0];
        editor.AddChapterStat(board.Name, "favor", maximum: 10);
        editor.AddChapterCondition(board.Name, "호감 높음", "favor >= 5");
        return global::Vn.Authoring.Flow.AvailableConditionResolver.Of(editor.FindChapter(board.Name)!).Conditions.Single();
    }

    // 지금 프로젝트에서 다시 찾는다 — 되돌리기는 프로젝트를 새 객체로 갈아 끼운다.
    private static List<ScriptLine> Lines(ProjectEditor editor, DialogueNode node) =>
        editor.Project.FindDialogue(node.Id)!.Script.ActiveLines.ToList();

    private static (string Speaker, string Text) Said(ProjectEditor editor, DialogueNode node, string lineId)
    {
        LocalizedLine line = editor.Project.FindDialogue(node.Id)!.Script.Text(lineId);
        return (line.Speaker, line.Text);
    }
}
