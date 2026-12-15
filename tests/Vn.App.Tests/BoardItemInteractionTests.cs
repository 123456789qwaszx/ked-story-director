using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Views;
using Vn.Authoring.Model;

namespace Vn.App.Tests;

public sealed class BoardItemInteractionTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    public void CreateEditHideAndRemoveANoteWithoutChangingEpisodes() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var file = session.Project.Files[0];
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            session.SelectFile(file.Id);
            session.SetFileExpanded(file.Id, true);
            var ids = session.Project.EnumerateNodes().Select(n => n.Id).ToArray();
            long revision = session.Editor.Revision;
            void Tools(string label)
            {
                RightClick(window, canvas, new Point(3200, 3200));
                var tools = Items(graph).Single(i => i.Tag as string == "author-tools");
                Invoke(tools.Items.OfType<MenuItem>().Single(i => (string?)i.Header == label));
            }

            Tools(Ui.Author_AddHeading);
            Assert.Single(window.OwnedWindows.OfType<BoardItemWindow>()).Close();
            Settle();
            Assert.Equal(revision, session.Editor.Revision);

            session.Select(file.Nodes[0].Id);
            graph.ZoomTo(0.11);
            Settle();
            Tools(Ui.Author_AddNote);
            var dialog = Assert.Single(window.OwnedWindows.OfType<BoardItemWindow>());
            Assert.False(dialog.ApplyButton.IsEnabled);
            dialog.TitleBox.Text = "복선";
            dialog.BodyBox.Text = "첫 대사에 등장\n마지막 날에 회수";
            dialog.ToneBox.SelectedIndex = 1;
            Settle();
            dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            BoardItem item = Assert.Single(file.BoardItems);
            Assert.Equal(BoardTone.Green, item.Tone);
            Assert.Equal(1, graph.Zoom, 2);
            Assert.Null(session.SelectedNodeId);
            Assert.False(graph.DeleteSelectedCard());
            Assert.Equal(revision + 1, session.Editor.Revision);
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == item.Id);
            Border Face() => Visual().Children.OfType<Border>().First();
            RightClick(window, Face(), new Point(15, 10));
            Invoke(Items(graph).First());
            dialog = Assert.Single(window.OwnedWindows.OfType<BoardItemWindow>());
            Assert.Contains("마지막 날", dialog.BodyBox.Text);
            dialog.TitleBox.Text = "회수";
            Settle();
            dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            Assert.Equal("회수", file.BoardItems[0].Title);
            graph.ZoomTo(0.60);
            Settle();
            RightClick(window, Face(), new Point(15, 10));
            Invoke(Items(graph).Single(c => c.Header as string == Ui.Main_FitToScreen));
            Assert.Equal(1, graph.Zoom, 2);

            Tools(Ui.Author_Hide);
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == item.Id);
            Tools(Ui.Author_Show);
            Assert.Equal(revision + 2, session.Editor.Revision);
            session.SetFileExpanded(file.Id, false);
            Settle();
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == item.Id);
            session.SetFileExpanded(file.Id, true);
            Settle();
            RightClick(window, Face(), new Point(15, 10));
            Invoke(Items(graph).Last());
            Assert.Empty(file.BoardItems);
            session.Editor.Undo();
            Assert.Equal("회수", Assert.Single(session.Project.Files[0].BoardItems).Title);
            Assert.Equal(ids, session.Project.EnumerateNodes().Select(n => n.Id).ToArray());
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void FrameDragResizeAndRemovalOnZoomedCanvas() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var scroll = graph.FindControl<ScrollViewer>("GraphScroll")!;
            var editor = session.Editor;
            var file = session.Project.Files[0];
            var card = file.Nodes[0];
            session.SetFileExpanded(file.Id, true);
            session.Select(card.Id);
            editor.MoveNode(card.Id, 3120, 3100);
            var group = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "첫 만남", "", BoardTone.Blue,
                3000, 3000, 560, 420);
            var heading = editor.AddBoardItem(file.Id, BoardItemKind.Heading, "프롤로그", "", BoardTone.Blue,
                3370, 3160, 170, 90);
            Settle();
            graph.ZoomTo(0.75);
            Settle();
            scroll.Offset += canvas.TranslatePoint(new Point(3000, 3000), scroll)!.Value - new Point(80, 110);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == group.Id);
            Border Face() => (Border)Visual().Children[1];
            RightClick(window, Face(), new Point(10, 10));
            Invoke(Items(graph)[1]);
            Assert.Equal(2, file.BoardItems[0].Members.Length);
            Assert.Contains(heading.Id, file.BoardItems[0].Members);
            Assert.Contains(card.Id, file.BoardItems[0].Members);
            long revision = editor.Revision;

            void Drag(Point at)
            {
                window.MouseDown(at, MouseButton.Left);
                window.MouseMove(at + new Point(30, 15), RawInputModifiers.LeftMouseButton);
                window.MouseMove(at + new Point(60, 30), RawInputModifiers.LeftMouseButton);
                window.MouseUp(at + new Point(60, 30), MouseButton.Left);
                Settle();
            }

            Drag(Face().TranslatePoint(new Point(20, 10), window)!.Value);
            Assert.Equal(revision + 1, editor.Revision);
            Assert.Equal(3200, card.Layout.X, 1);
            Assert.Equal(3140, card.Layout.Y, 1);
            Assert.Equal(3450, file.BoardItems[1].X, 1);
            Assert.Null(session.SelectedNodeId);
            Assert.False(graph.DeleteSelectedCard());
            var grip = Visual().Children.Last();
            Drag(grip.TranslatePoint(new Point(9, 9), window)!.Value);
            Assert.Equal(640, file.BoardItems[0].Width, 1);
            Assert.Equal(460, file.BoardItems[0].Height, 1);
            Assert.Equal(3200, card.Layout.X, 1);
            RightClick(window, Face(), new Point(10, 10));
            Invoke(Items(graph).Last());
            Assert.Equal(heading.Id, Assert.Single(file.BoardItems).Id);
            Assert.NotNull(session.Project.FindNode(card.Id));
            editor.Undo();
            editor.Undo();
            editor.Undo();
            Settle();
            Assert.Equal(3120, session.Project.FindNode(card.Id)!.Layout.X);
            Assert.Equal(560, Visual().Width);
        }
        finally
        {
            window.Close();
        }
    });

    private static List<MenuItem> Items(GraphEditorView graph) =>
        graph.BoardMenu!.ItemsSource!.OfType<MenuItem>().ToList();

    private static void RightClick(Window window, Control control, Point at)
    {
        control.RaiseEvent(new PointerPressedEventArgs(control, new Pointer(0, PointerType.Mouse, true),
            window, control.TranslatePoint(at, window)!.Value, 0,
            new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed),
            KeyModifiers.None));
        Settle();
    }

    private static void Invoke(MenuItem command)
    {
        Assert.True(command.IsEnabled);
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle();
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }
}
