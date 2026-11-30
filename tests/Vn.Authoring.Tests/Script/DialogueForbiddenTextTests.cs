using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Script;

namespace Vn.Authoring.Tests.Script;

/// <summary>
/// <b>대사에 쓸 수 없는 글자 — 고정 검열 문구</b>(2026-11-30 소유자). 런타임이 그 에피소드를 통째로 굽지 않는 글자는 쓰는 자리에서 막고,
/// 이미 들어 있는 줄은 검증 보고가 오류로 짚는다.
/// </summary>
public sealed class DialogueForbiddenTextTests
{
    private readonly ProjectEditor _editor = new(new StoryProject());

    public DialogueForbiddenTextTests()
    {
        _editor.EnsureChapter("ch01");
        _editor.AddEpisode("ch01", "a", "a", 0, 0, sceneId: "s");
        _editor.ApplyScenarioText(Card(), "라루: 첫 줄.");
    }

    [Fact]
    public void 목록은_일곱_글자이고_설정_창에는_중괄호가_한_줄이다()
    {
        Assert.Equal(["{", "}", "\\", "#", "<<", ">>", "//"], DialogueForbiddenText.All.Select(entry => entry.Text));
        Assert.Equal(["{ }", "\\", "#", "<<", ">>", "//"], DialogueForbiddenText.Shown.Select(entry => entry.Shown));
    }

    [Theory]
    [InlineData("라루: 값은 {3}이다.", "{ }")]
    [InlineData("라루: 닫는 것만 }", "{ }")]
    [InlineData("라루: 경로는 C:\\temp", "\\")]
    [InlineData("라루: 1번 #중요", "#")]
    [InlineData("라루: <<웃음>>", "<<")]
    [InlineData("라루: 화살 >> 저쪽", ">>")]
    [InlineData("라루: http://예", "//")]
    [InlineData("라#루: 화자 칸도 본다", "#")]
    public void 카드_글_칸은_검열_문구가_든_글을_통째로_받지_않는다(string text, string shown)
    {
        foreach (bool strict in new[] { true, false })
        {
            ScenarioPasteOutcome outcome = _editor.ApplyScenarioText(Card(), "라루: 첫 줄.\n" + text, strict: strict);

            Assert.False(outcome.Applied);
            Assert.Contains(outcome.Problems, problem => problem.Contains($"「{shown}」", StringComparison.Ordinal));
            Assert.Equal(["첫 줄."], Lines());
        }
    }

    [Fact]
    public void 한_줄에_여럿이면_앞의_것으로_말한다()
    {
        Assert.Equal("#", DialogueForbiddenText.Find("가 # 나 { 다")!.Shown);
        Assert.Equal("{ }", DialogueForbiddenText.Find("가 { 나 # 다")!.Shown);
    }

    [Fact]
    public void 홀로_쓴_꺾쇠_빗금과_낫표는_받는다()
    {
        ScenarioPasteOutcome outcome = _editor.ApplyScenarioText(Card(), "라루: 1 < 2 > 0 / 3 「인용」 『책』");

        Assert.True(outcome.Applied);
        Assert.Equal(["1 < 2 > 0 / 3 「인용」 『책』"], Lines());
    }

    [Fact]
    public void 인스펙터_줄_표도_거절하고_줄은_그대로_둔다()
    {
        DialogueNode card = _editor.Project.FindDialogue(Card())!;
        string lineId = card.Script.ActiveLines.First().Id;

        string? refused = _editor.SetScriptLineText(Card(), lineId, "라루", "값은 {3}");

        Assert.NotNull(refused);
        Assert.Contains("「{ }」", refused, StringComparison.Ordinal);
        Assert.Equal(["첫 줄."], Lines());

        // 번역 칸도 같다.
        Assert.NotNull(_editor.SetScriptLineText(Card(), lineId, "Laru", "see #1", locale: "en"));

        // 받으면 null이다.
        Assert.Null(_editor.SetScriptLineText(Card(), lineId, "라루", "고친 줄."));
        Assert.Equal(["고친 줄."], Lines());
    }

    [Fact]
    public void 이미_들어_있는_줄은_검증_보고가_오류로_짚는다()
    {
        _editor.ApplyScenarioText(Card(), "라루: 첫 줄.\n라루: 둘째 줄.");
        DialogueNode card = _editor.Project.FindDialogue(Card())!;
        string[] lineIds = card.Script.ActiveLines.Select(line => line.Id).ToArray();

        // 예전 프로젝트의 줄 — 편집기를 거치지 않고 모델에 바로 넣는다(첫 줄은 화자 칸 · 둘째 줄은 번역 칸). 한 줄에는 처음 걸리는 것 하나다.
        card.Script.RequireLocale(card.Script.PrimaryLocale).Entries[lineIds[0]] = new LocalizedLine("라#루", "첫 줄.");
        card.Script.RequireLocale("en").Entries[lineIds[1]] = new LocalizedLine("Laru", "a // b");

        List<ChapterDiagnostic> hits = ChapterValidator.Validate(_editor.FindChapter("ch01")!.ToGraphModel("ch01"), _editor.Project).Diagnostics
            .Where(item => item.Code == ChapterDiagnosticCode.DialogueForbiddenText)
            .ToList();

        Assert.Equal(2, hits.Count);
        Assert.All(hits, hit => Assert.Equal(ChapterDiagnosticSeverity.Error, hit.Severity));
        Assert.Contains(hits, hit => hit.Message.Contains("「#」", StringComparison.Ordinal));
        Assert.Contains(hits, hit => hit.Message.Contains("「//」", StringComparison.Ordinal));
    }

    [Fact]
    public void 깨끗한_챕터에는_검열_오류가_없다()
    {
        Assert.DoesNotContain(
            ChapterValidator.Validate(_editor.FindChapter("ch01")!.ToGraphModel("ch01"), _editor.Project).Diagnostics,
            item => item.Code == ChapterDiagnosticCode.DialogueForbiddenText);
    }

    private string Card() => EpisodeNaming.CardFor(_editor.Project, "ch01", "a")!.Id;

    private List<string> Lines()
    {
        ScriptDocument script = _editor.Project.FindDialogue(Card())!.Script;
        return script.ActiveLines.Select(line => script.Text(line.Id, script.PrimaryLocale).Text).ToList();
    }
}
