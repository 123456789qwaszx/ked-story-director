using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Vn.Authoring.Chapters;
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

    [Theory]
    [InlineData(NoteScope.Scene)]
    [InlineData(NoteScope.Episode)]
    public void EditOriginalOnBoardAndKeepInspectorInSync(NoteScope scope) => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var file = session.Project.Files[0];
            var editor = session.Editor;
            editor.AddEpisodeNoteCard("ch01", "a");
            graph.HierarchyView.RowButton(StoryHierarchy.SceneKey("ch01", "opening"))!
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            string node = EpisodeNaming.CardFor(session.Project, "ch01", "a")!.Id;
            bool scene = scope == NoteScope.Scene;
            var target = new NoteTarget(scope, scene ? "opening" : node);
            var side = graph.FindControl<ContentControl>("SideHost")!;
            TextBox Box() => side.GetLogicalDescendants().OfType<TextBox>().Single(box =>
                box.Tag as string == (scene ? "scene-note" : "episode-note:a"));
            graph.ToggleNotePin(file, target);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == $"pin:{file.Id}:{scope}:{target.Id}");
            Border Face() => (Border)Visual().Children[0];
            BoardItemWindow Edit()
            {
                RightClick(window, Face(), new Point(15, 10));
                Invoke(Items(graph).First());
                return Assert.Single(window.OwnedWindows.OfType<BoardItemWindow>());
            }

            var dialog = Edit();
            Assert.True(dialog.TitleBox.IsReadOnly);
            dialog.BodyBox.Text = "창밖으로 시선을 돌린다";
            dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            Assert.Equal("창밖으로 시선을 돌린다", Box().Text);
            Assert.False(graph.DeleteSelectedCard());
            long revision = editor.Revision;
            dialog = Edit();
            Assert.Equal(Box().Text, dialog.BodyBox.Text);
            dialog.BodyBox.Text = "취소";
            dialog.Close();
            Settle();
            Assert.Equal(revision, editor.Revision);
            dialog = Edit();
            dialog.ToneBox.SelectedIndex = (int)BoardTone.Amber;
            dialog.BodyBox.Text = "한 걸음 물러선다";
            dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            Assert.Equal(revision + 1, editor.Revision);
            Assert.Equal("한 걸음 물러선다", Box().Text);
            Assert.Equal(BoardTone.Amber, Assert.Single(file.NotePins).Tone);
            editor.Undo();
            Settle();
            Assert.Equal("창밖으로 시선을 돌린다", Box().Text);
            Assert.NotEqual(BoardTone.Amber, session.Project.Files[0].NotePins[0].Tone);
            RightClick(window, Face(), new Point(15, 10));
            Invoke(Items(graph).Single(command => command.Header as string == Ui.Pin_Reset));
            Assert.Empty(session.Project.Files[0].NotePins);
            Assert.Equal("창밖으로 시선을 돌린다", Box().Text);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void DragResizeAndFollowOwnerAtReducedZoom() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var scroll = graph.FindControl<ScrollViewer>("GraphScroll")!;
            var editor = session.Editor;
            var file = session.Project.Files[0];
            var card = EpisodeNaming.CardFor(session.Project, "ch01", "root")!;
            session.SetFileExpanded(file.Id, true);
            editor.AddEpisodeNoteCard("ch01", "root");
            editor.MoveNode(card.Id, 3000, 3100);
            var pin = new NotePin(new(NoteScope.Episode, card.Id), 280, 0, 280, 150, BoardTone.Blue);
            editor.SetNotePin(file.Id, pin);
            Settle();
            graph.ZoomTo(0.75);
            Settle();
            scroll.Offset += canvas.TranslatePoint(new Point(3280, 3100), scroll)!.Value - new Point(100, 140);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == $"pin:{file.Id}:Episode:{card.Id}");
            void Drag(Point at)
            {
                window.MouseDown(at, MouseButton.Left);
                window.MouseMove(at + new Point(60, 30), RawInputModifiers.LeftMouseButton);
                window.MouseUp(at + new Point(60, 30), MouseButton.Left);
                Settle();
            }

            Drag(Visual().TranslatePoint(new Point(20, 10), window)!.Value);
            Assert.Equal(360, file.NotePins.Single().OffsetX, 1);
            Assert.Equal(40, file.NotePins.Single().OffsetY, 1);
            Drag(Visual().Children.Last().TranslatePoint(new Point(9, 9), window)!.Value);
            Assert.Equal(360, file.NotePins.Single().Width, 1);
            Assert.Equal(190, file.NotePins.Single().Height, 1);
            Assert.Equal(3000, card.Layout.X);
            editor.MoveNode(card.Id, 3140, 3150);
            Settle();
            Assert.Equal(3500, Canvas.GetLeft(Visual()), 1);
            Assert.Equal(3190, Canvas.GetTop(Visual()), 1);
            editor.UpdateEpisode("ch01", "root", title: "돌아가는 길");
            Settle();
            Assert.Contains(Visual().GetLogicalDescendants().OfType<TextBlock>(), block => block.Text!.Contains("돌아가는 길"));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void TextFitUsesActualWidthAndPreservesBlankLinesAndIdentifiers() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var file = session.Project.Files[0];
            var editor = session.Editor;
            editor.MoveNode(file.Nodes[0].Id, 3100, 3190);
            string body = "첫 줄\n\n" + new string('x', 130) + "\n결과 = (a + b) / 2";
            var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "연출과 계산", body,
                BoardTone.Blue, 3100, 3100, 196, 70);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(c => c.Tag as string == note.Id);
            void Fit()
            {
                RightClick(window, (Border)Visual().Children[0], new Point(12, 10));
                Invoke(Items(graph).Single(i => i.Header as string == Ui.Author_FitText));
            }

            long revision = editor.Revision;
            Fit();
            var fitted = file.BoardItems.Single();
            Assert.True(fitted.Height > 230);
            Assert.Equal(note with { Height = fitted.Height }, fitted);
            Assert.Equal(Ui.Author_Overlap, session.StatusMessage);
            Assert.Equal(3190, file.Nodes[0].Layout.Y);
            var block = Visual().GetLogicalDescendants().OfType<TextBlock>().Single(b => b.Text == body);
            Assert.True(block.IsVisible);
            Assert.True(block.MaxLines >= 6);
            Fit();
            Assert.Equal(revision + 1, editor.Revision);
            editor.Undo();
            Settle();
            Assert.Equal(70, Visual().Height);
            editor.Redo();
            Settle();
            Assert.Equal(fitted.Height, Visual().Height);
            var wide = BoardItemText.Fit(note with { Width = 520 }, graph.FontFamily, false);
            Assert.True(wide.Height < fitted.Height);
            Assert.Equal(BoardItem.MinHeight, BoardItemText.Fit(note with { Body = "" }, graph.FontFamily, false).Height);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void ResizeDialogAndApplyNoteTextAndHeightTogetherWithCommandEnter() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var file = session.Project.Files[0];
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var target = new NoteTarget(NoteScope.Scene, "opening");
            session.Editor.SetNotePin(file.Id, new NotePin(target, 200, 200, 255, 80, BoardTone.Green));
            Settle();
            var visual = canvas.Children.OfType<Grid>().Single(v => v.Tag as string == $"pin:{file.Id}:Scene:opening");
            RightClick(window, (Border)visual.Children[0], new Point(10, 10));
            Invoke(Items(graph).First());
            var dialog = Assert.Single(window.OwnedWindows.OfType<BoardItemWindow>());
            Assert.True(dialog.CanResize);
            Assert.False(dialog.FitBox.IsChecked);
            double h = dialog.BodyBox.Bounds.Height;
            dialog.Height += 110;
            dialog.BodyBox.Text = "조명\n\n첫 대사에 맞춰\n천천히 밝아진다.";
            dialog.FitBox.IsChecked = true;
            Settle();
            Assert.True(dialog.BodyBox.Bounds.Height > h);
            Assert.Contains("4", dialog.Count.Text);
            long revision = session.Editor.Revision;
            dialog.BodyBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter,
                KeyModifiers = KeyModifiers.Control, Source = dialog.BodyBox
            });
            Settle();
            Assert.Empty(window.OwnedWindows);
            Assert.Equal(revision + 1, session.Editor.Revision);
            Assert.True(file.NotePins[0].Height >= 140);
            Assert.Contains("첫 대사에 맞춰", session.Project.Chapters[0].SceneNotes.Single().Text);
            session.Editor.Undo();
            Settle();
            Assert.Equal(80, session.Project.Files[0].NotePins[0].Height);
            Assert.Empty(session.Project.Chapters[0].SceneNotes);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void SceneFocusIncludesItsGroupsAndTheirMovedNotesButDoesNotChangeSelectionOrHistory() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var file = session.Project.Files[0];
            session.SetFileExpanded(file.Id, true);
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var scroll = graph.FindControl<ScrollViewer>("GraphScroll")!;
            double Focus()
            {
                Settle();
                graph.HierarchyView.Fold(StoryHierarchy.ChapterKey("ch01"), collapse: false);
                var scene = graph.HierarchyView.RowButton(StoryHierarchy.SceneKey("ch01", "opening"))!;
                scene.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle();
                Assert.True(graph.FocusSelection());
                Settle();
                return graph.Zoom;
            }

            double initial = Focus();
            var editor = session.Editor;
            var root = EpisodeNaming.CardFor(session.Project, "ch01", "root")!;
            var other = EpisodeNaming.CardFor(session.Project, "ch01", "b")!;
            var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "복선", "회수", BoardTone.Green, 3200, 200, 300, 100);
            var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "무대", "", BoardTone.Blue, 0, 0, 2200, 500, [note.Id]);
            // 메모만 있는 그룹과 서로 다른 장면을 함께 묶은 그룹은 어느 한쪽에도 속하지 않는다.
            Assert.Equal(initial, Focus(), 4);
            editor.UpdateBoardItem(file.Id, frame with { Members = [root.Id, other.Id, note.Id] });
            Assert.Equal(initial, Focus(), 4);
            editor.UpdateBoardItem(file.Id, frame with { Members = [root.Id, note.Id] });
            long revision = editor.Revision;
            double withNote = Focus();
            Assert.True(withNote < initial);
            var visual = canvas.Children.OfType<Grid>().Single(v => Equals(v.Tag, note.Id));
            Point corner = visual.TranslatePoint(new Point(note.Width, note.Height), scroll)!.Value;
            Assert.InRange(corner.X, 0, scroll.Viewport.Width);
            Assert.InRange(corner.Y, 0, scroll.Viewport.Height);
            Assert.Null(session.SelectedNodeId);
            Assert.Equal(revision, editor.Revision);

            editor.UpdateBoardItem(file.Id, frame with { Members = [root.Id] });
            double withoutNote = Focus();
            Assert.InRange(withoutNote, withNote + 0.01, initial - 0.01);
            RightClick(window, canvas, new Point(4000, 3400));
            var tools = Items(graph).Single(i => i.Tag as string == "author-tools");
            Invoke(tools.Items.OfType<MenuItem>().Single(i => (string?)i.Header == Ui.Author_Hide));
            Assert.Equal(initial, Focus(), 4);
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
