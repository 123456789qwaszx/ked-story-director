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
}
