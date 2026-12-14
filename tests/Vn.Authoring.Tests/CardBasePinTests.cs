using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

/// <summary>
/// <b>새 카드의 처음 크기와 기본 크기 고정</b>(2026-11-25 소유자 — 「생성 시에 세팅해주는 기본크기는 별개여야 … 가로 세로 크기 맞춤을 무시 + 기본크기로
/// 돌려보내는 일종의 최소화 모드 / 반대로 그 상태에서 다시 더블 클릭하면 가로 세로 크기맞춤의 영향을 받도록」). 처음 크기는 앱이 대고
/// (<see cref="Editing.ProjectEditor.NewCardSize"/>) 카드에 적힌다. 기본 크기 고정은 지금 크기를 풀면 돌아갈 크기로 적어 두고 카드를 그 크기로 둔다 — 되돌리기 한 칸이고
/// 프로젝트에 싣는다.
/// </summary>
public sealed class CardBasePinTests
{
    [Fact]
    public void 새_카드는_앱이_대는_크기로_서고_가장_작은_크기와_같은_쪽은_적지_않는다()
    {
        var sample = new Sample();
        sample.Editor.NewCardSize = () => (320, 160);

        NodeLayout made = sample.Editor.AddDialogueNode(sample.File.Id, "본문", name: "새 카드").Layout;
        Assert.Equal((320, 160), (made.Width, made.WritingHeight));
        Assert.True(made.FitHeight);
        Assert.False(made.FitWidth);

        // 가장 작은 크기(210 · 88)와 같은 쪽은 적지 않는다 — 판의 기본(null)이다.
        sample.Editor.NewCardSize = () => (BoardSize.CardWidth, 200);
        NodeLayout narrow = sample.Editor.AddDialogueNode(sample.File.Id, "본문", name: "좁은 카드").Layout;
        Assert.Null(narrow.Width);
        Assert.Equal(200, narrow.WritingHeight);
    }

    [Fact]
    public void 대는_곳이_없으면_가장_작은_크기로_선다()
    {
        var sample = new Sample();
        NodeLayout made = sample.Project.FindNode(sample.Dialogue.Id)!.Layout;
        Assert.Null(made.Width);
        Assert.Null(made.WritingHeight);
    }

    [Fact]
    public void 기본_크기로_고정하면_지금_크기를_적어_두고_기본_크기로_두며_되돌리기_한_칸이다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, 520, 300, fitWidth: true);
        int notifications = 0;
        sample.Editor.Changed += (_, _) => notifications++;

        sample.Editor.PinToBaseSize(id, 320, 160);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.True(layout.PinnedToBase);
        Assert.Equal((320, 160), (layout.Width, layout.WritingHeight));
        Assert.Equal((520, 300), (layout.UnpinnedWidth, layout.UnpinnedWritingHeight));
        Assert.True(layout.FitWidth);    // 맞춤은 켜진 채 쉰다
        Assert.True(layout.FitHeight);
        Assert.Equal(1, notifications);

        // 이미 기본 크기로 고정했으면 적지 않는다.
        sample.Editor.PinToBaseSize(id, 320, 160);
        Assert.Equal(1, notifications);

        sample.Editor.Undo();
        NodeLayout restored = sample.Project.FindNode(id)!.Layout;
        Assert.False(restored.PinnedToBase);
        Assert.Equal((520, 300), (restored.Width, restored.WritingHeight));
        Assert.Null(restored.UnpinnedWidth);
    }

    [Fact]
    public void 풀면_접기_전_크기로_돌아가고_되돌리기_한_칸이다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, null, 240);
        sample.Editor.PinToBaseSize(id, 320, 160);

        sample.Editor.UnpinBaseSize(id);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.False(layout.PinnedToBase);
        Assert.Null(layout.Width);
        Assert.Equal(240, layout.WritingHeight);
        Assert.Null(layout.UnpinnedWidth);
        Assert.Null(layout.UnpinnedWritingHeight);

        // 기본 크기로 고정하지 않은 카드를 풀면 아무것도 적지 않는다.
        int notifications = 0;
        sample.Editor.Changed += (_, _) => notifications++;
        sample.Editor.UnpinBaseSize(id);
        Assert.Equal(0, notifications);

        sample.Editor.Undo();
        Assert.True(sample.Project.FindNode(id)!.Layout.PinnedToBase);
    }

    [Fact]
    public void 기본_크기로_고정한_동안_글_맞춤은_크기를_적지_않는다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.SetNodeFit(id, fitWidth: true, fitHeight: true);
        sample.Editor.PinToBaseSize(id, 320, 160);

        sample.Editor.FitNodeSize(id, 600, 400);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.Equal((320, 160), (layout.Width, layout.WritingHeight));
    }

    [Fact]
    public void 가로만_고정하면_폭만_기본_폭으로_두고_높이는_세로_맞춤이_맡는다()
    {
        // 2026-11-26 소유자 — 「가로만 활성으로 … 가로영역은 기본크기로 두되, 세로는 세로글 맞춤을 둘 수 있도록」.
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.SetNodeFit(id, fitWidth: true, fitHeight: true);
        sample.Editor.ResizeNode(id, 480, 300);
        sample.Editor.PinToBaseSize(id, 320, 160, widthOnly: true);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.True(layout.PinnedToBase);
        Assert.True(layout.PinnedWidthOnly);
        Assert.Equal((320, 300), (layout.Width, layout.WritingHeight));   // 높이는 그대로
        Assert.Equal(480, layout.UnpinnedWidth);
        Assert.Null(layout.UnpinnedWritingHeight);

        // 글 맞춤은 높이만 적는다 — 폭은 고정한 그대로.
        sample.Editor.FitNodeSize(id, 900, 420);
        Assert.Equal((320, 420), (layout.Width, layout.WritingHeight));

        // 손잡이로 높이만 정해도 고정은 그대로다(폭을 건드리지 않았다).
        sample.Editor.ResizeNode(id, 320, 500, fitHeight: false);
        Assert.True(layout.PinnedToBase);
        Assert.Equal((320, 500), (layout.Width, layout.WritingHeight));

        // 풀면 폭만 돌아간다 — 높이는 고정한 적이 없다.
        sample.Editor.UnpinBaseSize(id);
        Assert.False(layout.PinnedToBase);
        Assert.False(layout.PinnedWidthOnly);
        Assert.Equal((480, 500), (layout.Width, layout.WritingHeight));

        // 폭을 손으로 정하면 풀린다.
        sample.Editor.PinToBaseSize(id, 320, 160, widthOnly: true);
        sample.Editor.ResizeNode(id, 400, 500, fitWidth: false);
        Assert.False(layout.PinnedToBase);
        Assert.False(layout.PinnedWidthOnly);
    }

    [Fact]
    public void 세로만_고정하면_높이만_기본_높이로_두고_폭은_가로_맞춤이_맡는다()
    {
        // 2026-12-14 소유자 — 「가로, 세로 개별로 체크박스를 둔 뒤에」. 가로만 고정의 짝이다.
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.SetNodeFit(id, fitWidth: true, fitHeight: true);
        sample.Editor.ResizeNode(id, 480, 300);
        sample.Editor.PinToBaseSize(id, 320, 160, heightOnly: true);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.True(layout.PinnedToBase);
        Assert.True(layout.PinnedHeightOnly);
        Assert.False(layout.PinnedWidthOnly);
        Assert.Equal((false, true), (layout.PinsWidth, layout.PinsHeight));
        Assert.Equal((480, 160), (layout.Width, layout.WritingHeight));   // 폭은 그대로
        Assert.Null(layout.UnpinnedWidth);
        Assert.Equal(300, layout.UnpinnedWritingHeight);

        // 글 맞춤은 폭만 적는다 — 높이는 고정한 그대로.
        sample.Editor.FitNodeSize(id, 900, 420);
        Assert.Equal((900, 160), (layout.Width, layout.WritingHeight));

        // 손잡이로 폭만 정해도 고정은 그대로다(높이를 건드리지 않았다).
        sample.Editor.ResizeNode(id, 700, 160, fitWidth: false);
        Assert.True(layout.PinnedToBase);
        Assert.Equal((700, 160), (layout.Width, layout.WritingHeight));

        // 풀면 높이만 돌아간다 — 폭은 고정한 적이 없다.
        sample.Editor.UnpinBaseSize(id);
        Assert.False(layout.PinnedToBase);
        Assert.False(layout.PinnedHeightOnly);
        Assert.Equal((700, 300), (layout.Width, layout.WritingHeight));

        // 높이를 손으로 정하면 풀린다.
        sample.Editor.PinToBaseSize(id, 320, 160, heightOnly: true);
        sample.Editor.ResizeNode(id, 700, 250, fitHeight: false);
        Assert.False(layout.PinnedToBase);
        Assert.False(layout.PinnedHeightOnly);

        // 가로만 · 세로만을 함께 줄 수는 없다.
        Assert.Throws<ArgumentException>(() => sample.Editor.PinToBaseSize(id, 320, 160, widthOnly: true, heightOnly: true));
    }

    [Fact]
    public void 세로만_고정은_파일에_적고_다시_읽으며_가로만과_함께_있으면_깨진_파일이다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, 480, 300);
        sample.Editor.PinToBaseSize(id, 320, 160, heightOnly: true);

        string json = ProjectSnapshotCodec.Encode(sample.Project);
        Assert.Matches("\"pinnedHeightOnly\":\\s*true", json);
        Assert.DoesNotContain("pinnedWidthOnly", json, StringComparison.Ordinal);
        NodeLayout reloaded = ProjectSnapshotCodec.Decode(json).FindNode(id)!.Layout;
        Assert.True(reloaded.PinnedToBase);
        Assert.True(reloaded.PinnedHeightOnly);
        Assert.Equal((480, 160), (reloaded.Width, reloaded.WritingHeight));

        string both = System.Text.RegularExpressions.Regex.Replace(
            json, "\"pinnedHeightOnly\":\\s*true", "\"pinnedHeightOnly\": true, \"pinnedWidthOnly\": true");
        Assert.NotEqual(json, both);
        Assert.ThrowsAny<Exception>(() => ProjectSnapshotCodec.Decode(both));

        string unpinned = System.Text.RegularExpressions.Regex.Replace(json, "\"pinnedToBase\":\\s*true,?", string.Empty);
        unpinned = System.Text.RegularExpressions.Regex.Replace(unpinned, "\"unpinnedWritingHeight\":\\s*300,?", string.Empty);
        Assert.ThrowsAny<Exception>(() => ProjectSnapshotCodec.Decode(unpinned));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void 새_카드는_앱이_고른_쪽을_기본_크기로_고정한_채로_선다(bool width, bool height)
    {
        // 2026-12-14 소유자 — 「그걸 체크하면 새로운 카드를 만들 때 … 자동으로 세팅되어 있도록」. 풀면 돌아갈 크기는 그 처음 크기다.
        var sample = new Sample();
        sample.Editor.NewCardSize = () => (320, 160);
        sample.Editor.NewCardPin = () => (width, height);

        DialogueNode card = sample.Editor.AddDialogueNode(sample.File.Id, "본문", name: "새 카드");
        NodeLayout made = card.Layout;

        Assert.True(made.PinnedToBase);
        Assert.Equal((width, height), (made.PinsWidth, made.PinsHeight));
        Assert.Equal((320, 160), (made.Width, made.WritingHeight));
        Assert.Equal(width ? 320d : (double?)null, made.UnpinnedWidth);
        Assert.Equal(height ? 160d : (double?)null, made.UnpinnedWritingHeight);
        Assert.True(made.FitHeight);   // 맞춤은 켜진 채(고정한 쪽은 쉰다)

        // 파일로 오가도 같다.
        NodeLayout reloaded = ProjectSnapshotCodec.Decode(ProjectSnapshotCodec.Encode(sample.Project)).FindNode(card.Id)!.Layout;
        Assert.Equal((width, height), (reloaded.PinsWidth, reloaded.PinsHeight));

        // 풀면 그 크기 그대로다.
        sample.Editor.UnpinBaseSize(card.Id);
        NodeLayout opened = sample.Project.FindNode(card.Id)!.Layout;
        Assert.False(opened.PinnedToBase);
        Assert.Equal((320, 160), (opened.Width, opened.WritingHeight));
    }

    [Fact]
    public void 새_카드를_고정할_쪽이_없으면_풀린_채로_선다()
    {
        var sample = new Sample();
        sample.Editor.NewCardPin = () => (false, false);

        NodeLayout made = sample.Editor.AddDialogueNode(sample.File.Id, "본문", name: "새 카드").Layout;

        Assert.False(made.PinnedToBase);
        Assert.Null(made.UnpinnedWidth);
    }

    [Fact]
    public void 가로만_고정은_파일에_적고_다시_읽으며_고정하지_않은_카드에_있으면_깨진_파일이다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, 480, 300);
        sample.Editor.PinToBaseSize(id, 320, 160, widthOnly: true);

        string json = ProjectSnapshotCodec.Encode(sample.Project);
        Assert.Matches("\"pinnedWidthOnly\":\\s*true", json);
        NodeLayout reloaded = ProjectSnapshotCodec.Decode(json).FindNode(id)!.Layout;
        Assert.True(reloaded.PinnedToBase);
        Assert.True(reloaded.PinnedWidthOnly);
        Assert.Equal((320, 300), (reloaded.Width, reloaded.WritingHeight));

        string broken = System.Text.RegularExpressions.Regex.Replace(json, "\"pinnedToBase\":\\s*true,?", string.Empty);
        broken = System.Text.RegularExpressions.Regex.Replace(broken, "\"unpinnedWidth\":\\s*480,?", string.Empty);
        Assert.ThrowsAny<Exception>(() => ProjectSnapshotCodec.Decode(broken));
    }

    [Fact]
    public void 손으로_크기를_정하면_기본_크기_고정이_풀린다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, 500, 260);
        sample.Editor.PinToBaseSize(id, 320, 160);

        // 같은 크기로 놓아도 기본 크기 고정은 풀린다 — 손으로 정한 크기다.
        sample.Editor.ResizeNode(id, 320, 160, fitWidth: false);

        NodeLayout layout = sample.Project.FindNode(id)!.Layout;
        Assert.False(layout.PinnedToBase);
        Assert.Equal((320, 160), (layout.Width, layout.WritingHeight));
        Assert.Null(layout.UnpinnedWidth);
        Assert.Null(layout.UnpinnedWritingHeight);
    }

    [Fact]
    public void 기본_크기로_고정한_카드만_파일에_적고_다시_읽는다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;

        string plain = ProjectSnapshotCodec.Encode(sample.Project);
        Assert.DoesNotContain("pinnedToBase", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("unpinned", plain, StringComparison.Ordinal);

        sample.Editor.ResizeNode(id, 480, null);
        sample.Editor.PinToBaseSize(id, 320, 160);
        string json = ProjectSnapshotCodec.Encode(sample.Project);
        Assert.Matches("\"pinnedToBase\":\\s*true", json);
        Assert.Matches("\"unpinnedWidth\":\\s*480", json);
        Assert.DoesNotContain("unpinnedWritingHeight", json, StringComparison.Ordinal);   // 풀면 가장 작은 높이다

        NodeLayout reloaded = ProjectSnapshotCodec.Decode(json).FindNode(id)!.Layout;
        Assert.True(reloaded.PinnedToBase);
        Assert.Equal((320, 160), (reloaded.Width, reloaded.WritingHeight));
        Assert.Equal(480, reloaded.UnpinnedWidth);
        Assert.Null(reloaded.UnpinnedWritingHeight);
    }

    [Fact]
    public void 기본_크기로_고정하지_않은_카드에_풀면_돌아갈_크기가_있으면_깨진_파일이다()
    {
        var sample = new Sample();
        string id = sample.Dialogue.Id;
        sample.Editor.ResizeNode(id, 480, null);
        sample.Editor.PinToBaseSize(id, 320, 160);
        string json = ProjectSnapshotCodec.Encode(sample.Project);
        string broken = System.Text.RegularExpressions.Regex.Replace(json, "\"pinnedToBase\":\\s*true,?", string.Empty);

        Assert.ThrowsAny<Exception>(() => ProjectSnapshotCodec.Decode(broken));
    }
}
