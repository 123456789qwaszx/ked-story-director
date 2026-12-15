using Avalonia.Controls;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;

namespace Vn.App.Tests;

public sealed class BoardRefreshTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();
    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    public void 표시만_바꾸면_구성을_다시_읽지_않고_글과_저장은_내보낸다() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var structure = window.FindControl<ChapterGraphView>("ChapterGraph")!;
            var editor = session.Editor;
            string file = session.Project.Files[0].Id;
            var target = new NoteTarget(NoteScope.Scene, "opening");
            var pin = new NotePin(target, 0, 600, 360, 140, BoardTone.Green);
            string yarn = Path.Combine(_temp.FullName, "exported", "yarn", "ch01_opening.yarn");
            int reloads = structure.ReloadCount;
            void Display(Action change)
            {
                change();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(reloads, structure.ReloadCount);
            }

            var frame = editor.AddBoardItem(file, BoardItemKind.Frame, "그룹", "", BoardTone.Blue,
                1500, 100, 400, 230, sceneId: "opening");
            Display(() => editor.UpdateBoardItem(file, frame with { Title = "새 이름" }));
            Display(() => editor.UpdateBoardItem(file, frame with { X = 1650, AccentColor = 3 }));
            Display(() => editor.SetNotePin(file, pin));
            Display(() => editor.SetNotePin(file, pin with { OffsetX = 160 }));
            Display(() => editor.SetNotePin(file, pin with { AccentColor = 2 }));
            Display(() => editor.SetNotePin(file, pin with { Visible = false }));
            Display(() => editor.SetNotePin(file, pin));
            Display(() => editor.RemoveBoardItem(file, frame.Id));
            Assert.True(session.IsDirty);

            // 이미 요청된 본문 내보내기를 이어진 표시 변경이 취소해서는 안 된다.
            editor.EditSceneMemo("ch01", target, "새 장면 메모");
            editor.SetNotePin(file, pin with { OffsetX = 230 });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(++reloads, structure.ReloadCount);
            Assert.Contains("새 장면 메모", File.ReadAllText(yarn));

            editor.Batch(() =>
            {
                editor.UpdateEpisodeMemo("ch01", "a", "에피소드 지시");
                editor.RemoveNotePin(file, target);
            });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(++reloads, structure.ReloadCount);
            Assert.Contains("에피소드 지시", File.ReadAllText(yarn));

            session.Save();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(++reloads, structure.ReloadCount);
            Assert.False(session.IsDirty);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void 그룹과_메모만_바꾸면_다른_그룹과_선택지_연결을_유지한다() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            Grid Visual(string id) => canvas.Children.OfType<Grid>().Single(g => g.Tag as string == id);
            var editor = session.Editor;
            string file = session.Project.Files[0].Id;
            editor.AddEdge("ch01", "root", "a", optionLabel: "간다");
            var first = editor.AddBoardItem(file, BoardItemKind.Frame, "첫 그룹", "", BoardTone.Blue,
                1500, 100, 400, 230, sceneId: "opening");
            var other = editor.AddBoardItem(file, BoardItemKind.Frame, "다른 그룹", "", BoardTone.Green,
                2400, 100, 400, 230, sceneId: "hall");
            var target = new NoteTarget(NoteScope.Scene, "opening");
            var extra = editor.AddSceneMemo("ch01", "opening");
            var pin = new NotePin(target, 10, 530, 400, 200, BoardTone.Blue);
            editor.SetNotePin(file, pin);
            editor.SetNotePin(file, pin with { Target = extra, OffsetX = 470 });
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            graph.RefreshPositions();
            Dispatcher.UIThread.RunJobs();

            string memoId = $"pin:{file}:Scene:opening";
            var untouched = Visual(other.Id);
            var rails = graph.RailVisuals.ToArray();
            int drawings = graph.RailDrawCount;
            void Check(Action edit)
            {
                edit();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Same(untouched, Visual(other.Id));
                Assert.Equal(drawings, graph.RailDrawCount);
                Assert.Equal([("root", "간다")], graph.ArrivalsInto("a"));
                Assert.All(rails, rail => Assert.Contains(rail, graph.RailVisuals));
            }

            var original = Visual(memoId);
            Check(() => editor.UpdateBoardItem(file, first with { X = 1650, AccentColor = 3 }));
            Assert.Equal(1650, Canvas.GetLeft(Visual(first.Id)));
            Assert.Same(original, Visual(memoId));
            Check(() => editor.EditSceneMemo("ch01", extra, "두 번째"));
            Assert.Same(original, Visual(memoId));
            Check(() => editor.EditSceneMemo("ch01", target, "첫 번째"));
            Assert.NotSame(original, Visual(memoId));
            double left = Canvas.GetLeft(Visual(memoId));
            Check(() => editor.SetNotePin(file, pin with { OffsetX = 180 }));
            Assert.Equal(left + 170, Canvas.GetLeft(Visual(memoId)));
            Check(() => editor.SetNotePin(file, pin with { Visible = false }));
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == memoId);
            // 선택지 끌기처럼 판 맨 위에 임시 표시가 있어도 다시 펼친 메모의 순서가 같아야 한다.
            var overlay = new Border();
            canvas.Children.Add(overlay);
            Check(() => editor.SetNotePin(file, pin));
            int Index(string id) => canvas.Children.IndexOf(Visual(id));
            Assert.True(Index(first.Id) < Index(other.Id));
            Assert.True(Index(other.Id) < canvas.Children.IndexOf(rails[0]));
            Assert.True(canvas.Children.IndexOf(rails[^1]) < Index(memoId));
            int extraIndex = Index(memoId + ":" + extra.MemoId);
            Assert.True(Index(memoId) < extraIndex);
            Assert.True(extraIndex < canvas.Children.IndexOf(overlay));
            canvas.Children.Remove(overlay);

            editor.Undo();
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == memoId);
            editor.Redo();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(left, Canvas.GetLeft(Visual(memoId)));
            Assert.NotSame(untouched, Visual(other.Id));
        }
        finally
        {
            window.Close();
        }
    });
}
