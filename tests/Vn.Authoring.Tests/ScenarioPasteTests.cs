using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Rendering;
using Vn.Authoring.Script;

namespace Vn.Authoring.Tests;

/// <summary>
/// X12(a) — ScenarioOnly 붙여넣기. 전량 재생성은 없다: diff는 ScriptSynchronizer를
/// 지나 기존 LineId를 보존하고(불변식 1), 해석 못 한 줄은 목록으로 남는다(규칙 14).
/// </summary>
public class ScenarioPasteTests
{
    private static readonly Speaker[] Speakers = [new("라루", "laru"), new("윌로", "willo")];

    private static (ProjectEditor Editor, DialogueNode Node) BuildEditor()
    {
        var project = new StoryProject { Speakers = [.. Speakers] };
        var file = new StoryFile("sf_paste", "테스트", "chapters/sf_paste.vnstory.json");
        project.Files.Add(file);
        project.Chapters.Add(new global::Vn.Authoring.Chapters.ChapterDocument { ChapterId = "테스트" });   // 카드는 챕터 판에만 선다
        int next = 0;
        var editor = new ProjectEditor(project, newLineId: () => $"ln_{++next:D3}");
        DialogueNode node = editor.AddDialogueNode(file.Id, "장면", name: "장면");

        // 자동 생성된 첫 빈 줄은 붙여넣기 시 삭제 후보가 되므로 본문을 채워 시작한다.
        editor.SetScriptLineText(node.Id, "ln_001", "라루", "첫 줄");
        return (editor, node);
    }

    [Fact]
    public void 붙여넣은_대본이_화자_지문_미등록으로_올바르게_들어온다()
    {
        (ProjectEditor editor, DialogueNode node) = BuildEditor();

        // 수용 기준 1 — 12줄짜리 대본.
        string text = """
            라루: 첫 줄
            윌로: 둘째 줄
            창밖에는 비가 내리고 있었다.
            낯선이: 누구세요?
            라루: 셋째 줄
            윌로: 넷째 줄
            문이 천천히 열렸다.
            라루: 다섯째 줄
            윌로: 여섯째 줄
            라루: 일곱째 줄
            윌로 : 공백 접두는 지문이다
            마지막 지문.
            """;

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, text);

        Assert.True(outcome.Applied);
        ScriptDocument script = node.Script;
        List<(string Speaker, string Text)> lines = script.ActiveLines
            .Select(line => (script.Text(line.Id).Speaker, script.Text(line.Id).Text))
            .ToList();

        Assert.Equal(12, lines.Count);
        Assert.Equal(("라루", "첫 줄"), lines[0]);
        Assert.Equal(("", "창밖에는 비가 내리고 있었다."), lines[2]); // 지문
        Assert.Equal(("낯선이", "누구세요?"), lines[3]);              // 미등록 화자도 화자다
        Assert.Equal(("", "윌로 : 공백 접두는 지문이다"), lines[10]);  // 접두 공백 → 지문
        Assert.Contains(outcome.Parsed.Lines, line => line is { Speaker: "낯선이", SpeakerUnregistered: true });
    }

    [Fact]
    public void 공백_있는_이름도_등록돼_있으면_화자다()
    {
        // 실사례 — 화자 칸의 공백 있는 이름이 지문으로 합쳐져 "화자와 내용이 합쳐진다"로
        // 보였다. 등록된 이름과 다듬기 없이 정확히 일치할 때만 예외를 연다: 미등록 산문
        // ("그는 말했다: …")과 이름 뒤 공백("윌로 : …")은 여전히 지문이다.
        Speaker[] speakers = [new("늙은 상인", "merchant")];

        ScenarioParseResult parsed = ScenarioTextParser.Parse("""
            늙은 상인: 어서 오게.
            그는 말했다: 이건 지문이다.
            늙은 상인 : 이름 뒤 공백은 지문이다.
            """, speakers);

        Assert.Equal(("늙은 상인", "어서 오게."), (parsed.Lines[0].Speaker, parsed.Lines[0].Text));
        Assert.Equal(string.Empty, parsed.Lines[1].Speaker);
        Assert.Equal(string.Empty, parsed.Lines[2].Speaker);
    }

    [Fact]
    public void 수정_삽입_삭제_후에도_나머지_LineId가_전부_보존된다()
    {
        // 수용 기준 2 — 테스트로 고정. 수정 3줄(1·4·8) + 삽입 1줄(2 뒤) + 삭제 1줄(6).
        // (한 구간에 서로 다른 변경이 겹치면 Ambiguous로 적용을 거부하는 것이
        //  이 알고리즘의 설계다 — 그 거부는 아래 별도 테스트가 지킨다.)
        (ProjectEditor editor, DialogueNode node) = BuildEditor();

        editor.ApplyScenarioText(node.Id, """
            라루: 첫 줄
            윌로: 둘째 줄
            라루: 셋째 줄
            윌로: 넷째 줄
            라루: 다섯째 줄
            윌로: 여섯째 줄
            라루: 일곱째 줄
            윌로: 여덟째 줄
            """, confirmDeletes: true);

        ScriptDocument script = node.Script;
        List<string> before = script.ActiveLines.Select(line => line.Id).ToList();
        Assert.Equal(8, before.Count);

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, """
            라루: 첫 줄 (고침)
            윌로: 둘째 줄
            사이에 끼운 지문.
            라루: 셋째 줄
            윌로: 넷째 줄 (고침)
            라루: 다섯째 줄
            라루: 일곱째 줄
            윌로: 여덟째 줄 (고침)
            """, confirmDeletes: true);

        Assert.True(outcome.Applied);
        List<string> after = script.ActiveLines.Select(line => line.Id).ToList();

        Assert.Equal(8, after.Count);
        Assert.Equal(before[0], after[0]); // 수정 — 같은 위치 ID 보존
        Assert.Equal(before[1], after[1]); // 유지
        Assert.DoesNotContain(after[2], before); // 삽입만 새 ID
        Assert.Equal(before[2], after[3]); // 유지
        Assert.Equal(before[3], after[4]); // 수정 — 보존
        Assert.Equal(before[4], after[5]); // 유지
        Assert.Equal(before[6], after[6]); // 유지 (여섯째는 삭제)
        Assert.Equal(before[7], after[7]); // 수정 — 보존
        Assert.Equal("첫 줄 (고침)", script.Text(after[0]).Text);

        // 삭제된 여섯째 줄은 지워지지 않고 은퇴로 남는다.
        Assert.Contains(script.Lines, line => line.Id == before[5] && line.IsRetired);
    }

    [Fact]
    public void 한_구간에_변경이_겹쳐_확신할_수_없으면_아무것도_바꾸지_않는다()
    {
        // 불변식 1의 다른 반쪽 — 임의로 잇는 대신 통째로 거부한다.
        (ProjectEditor editor, DialogueNode node) = BuildEditor();
        editor.ApplyScenarioText(
            node.Id, "라루: 첫 줄\n윌로: 둘째 줄\n라루: 셋째 줄", confirmDeletes: true);

        ScriptDocument script = node.Script;
        List<string> before = script.ActiveLines.Select(line => line.Id).ToList();

        // 인접한 두 줄을 동시에 고치면 어느 줄이 어느 줄의 수정인지 알 수 없다.
        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(
            node.Id, "라루: 완전히 새 문장 A\n윌로: 완전히 새 문장 B\n라루: 셋째 줄", confirmDeletes: true);

        Assert.False(outcome.Applied);
        Assert.True(outcome.Plan!.HasConflicts);
        Assert.Equal(before, script.ActiveLines.Select(line => line.Id)); // 전량 무변경
    }

    [Fact]
    public void 삭제는_확인_없이는_적용되지_않는다()
    {
        (ProjectEditor editor, DialogueNode node) = BuildEditor();
        editor.ApplyScenarioText(node.Id, "라루: 첫 줄\n윌로: 둘째 줄", confirmDeletes: true);

        ScenarioPasteOutcome first = editor.ApplyScenarioText(node.Id, "라루: 첫 줄");

        Assert.False(first.Applied);
        Assert.True(first.NeedsDeleteConfirmation);
        Assert.Equal(2, node.Script.ActiveLines.Count()); // 그대로

        ScenarioPasteOutcome second = editor.ApplyScenarioText(node.Id, "라루: 첫 줄", confirmDeletes: true);
        Assert.True(second.Applied);
        Assert.Single(node.Script.ActiveLines);
    }

    [Fact]
    public void 조건_문법이_왕복한다_표기가_곧_파싱이다()
    {
        // X11이 만든 전제: ScenarioOnly 표기 = 파싱 문법.
        (ProjectEditor editor, DialogueNode node) = BuildEditor();
        var file = editor.Project.Files[0];
        editor.AddChapterStat(file.Name, "favor", maximum: 10);
        editor.AddChapterCondition(file.Name, "호감 높음", "favor >= 5");   // 조건은 챕터의 것 — 줄 전환은 그 이름을 든다
        global::Vn.Authoring.Flow.AvailableCondition condition =
            global::Vn.Authoring.Flow.AvailableConditionResolver.Of(editor.FindChapter(file.Name)!).Conditions.Single();

        // 분기 카드의 빈 첫 줄이 첫 줄이 되고 나머지는 순수 삽입이다. 대본의 <<if>>는 그 조건을 Yarn으로 옮긴 식이다.
        // 조건 줄은 분기 카드 첫머리의 한 쌍만 받는다(2026-11-30) — 첫 줄 앞의 if, 마지막 줄 뒤의 endif.
        node = editor.AddBranchMarker(node.Id, "ln_001");
        Assert.True(editor.ApplyScenarioText(node.Id, $"""
            <<if {condition.Expression}>>
            라루: 첫 줄
            윌로: 갈래 안 줄
            라루: 갈래 뒤 줄
            <<endif>>
            """, confirmDeletes: true).Applied);

        ScriptDocument script = node.Script;
        List<string> ids = script.ActiveLines.Select(line => line.Id).ToList();
        Assert.Equal(3, ids.Count);
        Assert.Equal(ConditionTransitionKind.BeginIf, node.FindExtension(ids[0])!.Transition!.Kind);
        Assert.Equal(condition.Id, node.FindExtension(ids[0])!.Transition!.ConditionId);
        Assert.Equal([ConditionTransitionKind.EndIf], node.TrailingTransitions.Select(transition => transition.Kind));

        // 카드 글 칸에 보이는 글(ScenarioOnly 표기)을 그대로 넣으면 완전한 무변경이다.
        string roundTrip = WorkingDialoguePreview.ScenarioText(editor.Project, node.Id);

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, roundTrip, confirmDeletes: true);
        Assert.True(outcome.Applied);
        Assert.True(outcome.Plan!.IsNoOp);
        Assert.Equal(ids, node.Script.ActiveLines.Select(line => line.Id));
    }

    [Fact]
    public void 미지의_조건식은_보정_없이_문제로_남고_전환은_반영되지_않는다()
    {
        (ProjectEditor editor, DialogueNode node) = BuildEditor();
        node = editor.AddBranchMarker(node.Id, "ln_001");   // 조건 줄을 받는 곳은 분기 카드 첫머리뿐이다(2026-11-30)

        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, """
            <<if 미지의식 >= 1>>
            라루: 첫 줄
            윌로: 갈래 줄
            라루: 뒤 줄
            <<endif>>
            """, confirmDeletes: true);

        Assert.True(outcome.Applied); // 대사는 들어온다
        Assert.Contains(outcome.Problems, problem => problem.Contains("미지의식", StringComparison.Ordinal));

        ScriptDocument script = node.Script;
        string branchLineId = script.ActiveLines.First().Id;
        Assert.Null(node.FindExtension(branchLineId)?.Transition); // 추측해 잇지 않았다
    }

    [Fact]
    public void 해석_못_한_줄은_조용히_사라지지_않고_목록에_남는다()
    {
        (ProjectEditor editor, DialogueNode node) = BuildEditor();

        // 미해석은 연출 커맨드 하나다 — 「[」로 시작하는 줄은 2026-12-04부터 지문(대사)이다. (옵션 줄 `->`도 2026-11-04부터 다시 미해석이다 —
        // 대사 안 선택지가 걷혔다. LineIdRoundTripTests가 그쪽을 본다.)
        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(node.Id, """
            라루: 첫 줄
            <<camera_shake>>
            [주의] 장식 줄
            윌로: 둘째 줄
            """, confirmDeletes: true);

        Assert.True(outcome.Applied);
        Assert.Single(outcome.Parsed.UnparsedLines);
        Assert.Equal(3, node.Script.ActiveLines.Count());
    }

    [Fact]
    public void 대괄호로_시작하는_줄도_엄격하게_넣을_때_대사로_들어간다()
    {
        (ProjectEditor editor, DialogueNode node) = BuildEditor();

        // 첫 줄은 그대로 둔다 — 엄격한 넣기는 있던 줄이 지워진 것인지 고쳐진 것인지 가르지 못하면 넣지 않는다(이 시험이 보는 것이 아니다).
        ScenarioPasteOutcome outcome = editor.ApplyScenarioText(
            node.Id, "라루: 첫 줄\n[속으로] 정말 그럴까.\n라루: [작게] 응.", confirmDeletes: true, strict: true);

        Assert.True(outcome.Applied);
        Assert.Empty(outcome.Problems);
        Assert.Equal(["첫 줄", "[속으로] 정말 그럴까.", "[작게] 응."], outcome.Parsed.Lines.Select(line => line.Text));
        Assert.Equal(3, node.Script.ActiveLines.Count());
    }
}
