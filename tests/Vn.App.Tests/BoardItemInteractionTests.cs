using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Vn.App.Theming;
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
            RightClick(window, canvas, new Point(3200, 3200));
            Assert.Single(Items(graph));
            graph.BoardMenu!.Close();
            var item = session.Editor.AddBoardItem(file.Id, BoardItemKind.Note, "복선", "첫 대사", BoardTone.Green,
                3100, 3100, 280, 140);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == item.Id);
            Border Face() => (Border)Visual().Children[0];
            RightClick(window, Face(), new Point(15, 10));
            Assert.False(graph.BoardMenu.IsOpen);
            LeftClick(window, Face(), new Point(15, 62));
            var box = Assert.Single(Visual().Children.OfType<TextBox>());
            box.Text = "마지막 날에 회수";
            graph.FlushWriting();
            Settle();
            Assert.Equal("마지막 날에 회수", Assert.Single(file.BoardItems).Body);
            Assert.Null(session.SelectedNodeId);
            Assert.False(graph.DeleteSelectedCard());
            var settings = window.OpenSettings();
            settings.HideBoardItemsCheck.IsChecked = true;
            Settle();
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == item.Id);
            settings.HideBoardItemsCheck.IsChecked = false;
            settings.Close();
            Settle();
            session.SetFileExpanded(file.Id, false);
            Settle();
            Assert.DoesNotContain(canvas.Children, c => c.Tag as string == item.Id);
            session.SetFileExpanded(file.Id, true);
            Settle();
            LeftClick(window, Face(), new Point(15, 62));
            KeyPress(Assert.Single(Visual().Children.OfType<TextBox>()), Key.Escape);
            InspectorButton(graph, "item-remove");
            Assert.Empty(file.BoardItems);
            session.Editor.Undo();
            Assert.Equal("마지막 날에 회수", Assert.Single(session.Project.Files[0].BoardItems).Body);
            Assert.Equal(ids, session.Project.EnumerateNodes().Select(n => n.Id).ToArray());
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData("group", true)]
    [InlineData("group", false)]
    [InlineData("scene", true)]
    [InlineData("scene", false)]
    [InlineData("additional", true)]
    [InlineData("additional", false)]
    [InlineData("direction", true)]
    [InlineData("direction", false)]
    public void HeaderSelectionDeletesOnlyThatItemAndUndoRestoresIt(string kind, bool keyboard) => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            var delete = graph.FindControl<Button>("DeleteButton")!;
            var editor = session.Editor;
            var file = session.Project.Files[0];
            session.SetFileExpanded(file.Id, true);
            var owner = EpisodeNaming.CardFor(session.Project, "ch01", "root")!;
            var other = EpisodeNaming.CardFor(session.Project, "ch01", "a")!;
            var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "그룹", "", BoardTone.Green,
                3000, 3000, 500, 300, [owner.Id], "opening");
            var first = new NoteTarget(NoteScope.Scene, "opening");
            editor.EditSceneMemo("ch01", first, "첫 메모");
            var second = editor.AddSceneMemo("ch01", "opening");
            editor.EditSceneMemo("ch01", second, "둘째 메모");
            var direction = new NoteTarget(NoteScope.Episode, owner.Id);
            editor.UpdateEpisodeMemo("ch01", "root", "지시");
            foreach (var note in new[] { first, second, direction })
                editor.SetNotePin(file.Id, new NotePin(note, 80, 90, 310, 140, BoardTone.Blue));

            session.Select(other.Id);
            Settle();
            var target = kind switch { "scene" => first, "additional" => second, _ => direction };
            string id = kind == "group" ? frame.Id : $"pin:{file.Id}:{target.Scope}:{target.Id}" +
                (target.MemoId is null ? "" : ":" + target.MemoId);
            var visual = canvas.Children.OfType<Grid>().Single(g => Equals(g.Tag, id));
            LeftClick(window, visual.Children[kind == "group" ? 1 : 0], new Point(15, 10));
            var label = kind switch
            {
                "group" => Ui.Author_Frame, "direction" => Ui.Notes_EpisodeDirection, _ => Ui.Notes_SceneNote
            };
            Assert.True(delete.IsEnabled);
            Assert.Equal(string.Format(Ui.Author_Remove, label), delete.Content);
            var before = editor.Revision;
            if (keyboard) window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            else delete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            Assert.Equal(before + 1, editor.Revision);
            Assert.False(delete.IsEnabled);
            Assert.Null(window.RemoveConfirmButton);
            Assert.NotNull(session.Project.FindNode(owner.Id));
            Assert.NotNull(session.Project.FindNode(other.Id));
            Assert.Equal(kind == "group" ? 0 : 1, file.BoardItems.Count);
            Assert.Equal(kind == "group" ? 3 : 2, file.NotePins.Count);
            if (kind != "group") Assert.DoesNotContain(file.NotePins, p => p.Target == target);
            var chapter = editor.FindChapter("ch01")!;
            Assert.Equal(kind == "scene" ? null : "첫 메모", ChapterSceneNotes.MemoText(chapter.SceneNotes, "opening", null));
            Assert.Equal(kind == "additional" ? null : "둘째 메모", ChapterSceneNotes.MemoText(chapter.SceneNotes, "opening", second.MemoId));
            Assert.Equal(kind != "direction", chapter.Episodes.Single(ep => ep.EpisodeId == "root").HasNoteCard);
            editor.Undo();
            Settle();
            Assert.Single(session.Project.Files[0].BoardItems);
            Assert.Equal(3, session.Project.Files[0].NotePins.Count);
            Assert.Equal("지시", editor.FindChapter("ch01")!.Episodes.Single(ep => ep.EpisodeId == "root").Memo);
            editor.Redo();
            Settle();
            Assert.Equal(kind == "group" ? 3 : 2, session.Project.Files[0].NotePins.Count);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void DeleteInsideMemoEditsTextAndToolbarRemovalCanRestoreTheEdit() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            graph.AddSceneMemo("ch01", "opening");
            Settle();
            var file = session.Project.Files[0];
            var visual = graph.FindControl<Canvas>("GraphCanvas")!.Children.OfType<Grid>()
                .Single(g => Equals(g.Tag, $"pin:{file.Id}:Scene:opening"));
            LeftClick(window, visual.Children[0], new Point(15, 70));
            var box = Assert.Single(visual.Children.OfType<TextBox>());
            Assert.True(box.IsFocused);
            box.Text = "ABC";
            box.UpdateLayout();
            box.SelectionStart = 1;
            box.SelectionEnd = 2;
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Settle();
            Assert.Equal("AC", box.Text);
            Assert.Single(file.NotePins);
            graph.FindControl<Button>("DeleteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
            Assert.Empty(file.NotePins);
            session.Editor.Undo();
            Assert.Equal("AC", ChapterSceneNotes.MemoText(session.Editor.FindChapter("ch01")!.SceneNotes, "opening", null));
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData("group")]
    [InlineData("scene")]
    [InlineData("direction")]
    public void AccentPaletteAndRgbChangeOnlyTheSelectedItem(string kind) => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var file = session.Project.Files[0];
            var editor = session.Editor;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            bool group = kind == "group";
            var owner = EpisodeNaming.CardFor(session.Project, "ch01", "root")!;
            var target = kind == "direction" ? new NoteTarget(NoteScope.Episode, owner.Id)
                : new NoteTarget(NoteScope.Scene, "opening");
            string id;
            if (group)
            {
                graph.AddSceneGroup("ch01", "opening");
                id = file.BoardItems.Single().Id;
            }
            else
            {
                editor.UpdateEpisodeMemo("ch01", "root", "동작");
                graph.ToggleNotePin(file, target);
                Settle();
                id = $"pin:{file.Id}:{target.Scope}:{target.Id}";
                var face = canvas.Children.OfType<Grid>().Single(g => Equals(g.Tag, id)).Children[0];
                LeftClick(window, face, new Point(12, 8));
            }
            Settle();

            Control Options()
            {
                if (group) return graph.ShownSideHost;
                var more = graph.ShownSideHost.GetLogicalDescendants().OfType<Button>().Single(b =>
                    Equals(b.Tag, $"note-options:{target.Scope}:{target.Id}"));
                var flyout = Assert.IsType<Flyout>(more.Flyout);
                flyout.ShowAt(more);
                Settle();
                return Assert.IsType<StackPanel>(flyout.Content);
            }

            Button Pick(string key) => Options().GetLogicalDescendants().OfType<Button>()
                .Single(button => Equals(button.Tag, "board-tone:" + key));
            void Click(Button button)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle();
            }

            int? Accent() => group ? file.BoardItems.Single().AccentColor : file.NotePins.Single().AccentColor;
            Color Rendered()
            {
                var root = canvas.Children.OfType<Grid>().Single(g => Equals(g.Tag, id));
                var face = (Border)root.Children[group ? 1 : 0];
                return ((ISolidColorBrush)face.BorderBrush!).Color;
            }

            Click(Pick("5"));
            Assert.Equal(5, Accent());
            Assert.Equal(Skin.SceneMarkOf(5), Rendered());
            var rgb = Pick("rgb");
            rgb.Flyout!.ShowAt(rgb);
            Settle();
            var chooser = SceneColorMenu.LastChooser!;
            Assert.Equal(SceneColorMenu.RgbOf(5).Hex, chooser.Hex.Text);
            chooser.Hex.Text = "#3366CC";
            Settle();
            Click(chooser.Apply);
            int color = SceneColors.Custom(0x3366CC);
            Assert.Equal(color, Accent());
            Assert.Equal(Skin.SceneMarkOf(color), Rendered());
            Assert.Contains(SceneColorMenu.RgbOf(color), SceneColorMenu.UsedInProject(session.Project));
            Assert.Null(ChapterSceneNotes.ColorOf(editor.FindChapter("ch01")!.SceneNotes, "opening"));

            Click(Pick("amber"));
            Assert.Null(Accent());
            Assert.Equal(Skin.Warning, Rendered());
            editor.Undo();
            Settle();
            Assert.Equal(Skin.SceneMarkOf(color), Rendered());
            editor.Redo();
            Settle();
            Assert.Equal(Skin.Warning, Rendered());
        }
        finally
        {
            window.Close();
        }
    });

    // 위와 왼쪽 배치 후보가 화면 밖이 되도록 장면을 화면 왼쪽 위에 둔다.
    private static Vector PlaceSceneAtViewportCorner(AuthoringSession session, GraphEditorView graph, ScrollViewer scroll, double zoom)
    {
        session.SetFileExpanded(session.Project.Files[0].Id, true);
        session.Editor.MoveNode(EpisodeNaming.CardFor(session.Project, "ch01", "root")!.Id, 3000, 3000);
        session.Editor.MoveNode(EpisodeNaming.CardFor(session.Project, "ch01", "a")!.Id, 3000, 4100);
        Settle();
        graph.ZoomTo(zoom);
        Settle();
        scroll.Offset = new Vector(3000 * zoom - 35, 3000 * zoom - 60);
        Settle();
        return scroll.Offset;
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.75)]
    public void AddingSceneMemosKeepsZoomAndScrollAndUsesVisibleSpace(double zoom) => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var scroll = graph.FindControl<ScrollViewer>("GraphScroll")!;
            var file = session.Project.Files[0];
            var before = PlaceSceneAtViewportCorner(session, graph, scroll, zoom);
            foreach (bool additional in new[] { false, true })
            {
                graph.AddSceneMemo("ch01", "opening", additional);
                Settle();
                Assert.Equal(zoom, graph.Zoom, 5);
                Assert.Equal(before, scroll.Offset);
            }

            Assert.Equal(2, file.NotePins.Count);
            var first = file.NotePins[0];
            var bounds = new Rect((3000 + first.OffsetX) * zoom, (3000 + first.OffsetY) * zoom,
                first.Width * zoom, first.Height * zoom);
            Assert.True(new Rect(before.X, before.Y, scroll.Viewport.Width, scroll.Viewport.Height).Contains(bounds));
            session.Editor.Undo();
            Settle();
            Assert.Single(session.Project.Files[0].NotePins);
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData(0.75)]
    [InlineData(2.0)]
    public void AddingSceneGroupKeepsViewportEvenWhenGroupDoesNotFit(double zoom) => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var scroll = graph.FindControl<ScrollViewer>("GraphScroll")!;
            var file = session.Project.Files[0];
            var before = PlaceSceneAtViewportCorner(session, graph, scroll, zoom);

            graph.AddSceneGroup("ch01", "opening");
            Settle();
            Assert.Equal(before, scroll.Offset);
            Assert.Equal(zoom, graph.Zoom, 5);
            var group = Assert.Single(file.BoardItems);
            Assert.Equal(group.Id, graph.PickedStandalone()?.Item.Id);
            Assert.Equal("opening", group.SceneId);
            var bounds = new Rect(group.X * zoom, group.Y * zoom, group.Width * zoom, group.Height * zoom);
            if (zoom == 0.75)
                Assert.True(new Rect(before.X, before.Y, scroll.Viewport.Width, scroll.Viewport.Height).Contains(bounds));
            else
                Assert.True(bounds.Width > scroll.Viewport.Width);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void SceneMemoAndGroupUseTheSameAnchorAndKeepTheirFirstFreePositions() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var file = session.Project.Files[0];
            var editor = session.Editor;
            // 서로 다른 두 카드의 가장 왼쪽과 가장 위쪽을 기준으로 삼는다.
            editor.MoveNode(EpisodeNaming.CardFor(session.Project, "ch01", "root")!.Id, 8000, 8300);
            editor.MoveNode(EpisodeNaming.CardFor(session.Project, "ch01", "a")!.Id, 9000, 8000);
            Settle();
            graph.AddSceneMemo("ch01", "opening");
            Settle();
            var pin = Assert.Single(file.NotePins);
            Assert.Equal(new Vector(0, -142 - 52), new Vector(pin.OffsetX, pin.OffsetY));
            Assert.Equal(new Size(380, 142), new Size(pin.Width, pin.Height));

            // 위에는 메모가 있어 다음 후보인 왼쪽에 그룹을 놓는다.
            graph.AddSceneGroup("ch01", "opening");
            Settle();
            var group = Assert.Single(file.BoardItems);
            Assert.Equal(new Rect(8000 - 460 - 48, 8000, 460, 256), new Rect(group.X, group.Y, group.Width, group.Height));
            Assert.Equal(BoardTone.Blue, group.Tone);
            Assert.Equal(pin, Assert.Single(file.NotePins));
            Assert.Empty(editor.FindChapter("ch01")!.SceneNotes);

            // 한 번 놓은 메모는 빈자리를 다시 찾지 않는다.
            var moved = pin with { OffsetX = 710, OffsetY = -410 };
            editor.SetNotePin(file.Id, moved);
            graph.ToggleNotePin(file, moved.Target);
            graph.ToggleNotePin(file, moved.Target);
            Settle();
            Assert.Equal(moved, Assert.Single(file.NotePins));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void GroupTitleIsEditedInPlaceAndItsRightClickDoesNothing() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var canvas = graph.FindControl<Canvas>("GraphCanvas")!;
            graph.AddSceneGroup("ch01", "opening");
            Settle();
            Assert.Empty(window.OwnedWindows);
            var file = session.Project.Files[0];
            var group = Assert.Single(file.BoardItems);
            Grid Visual() => canvas.Children.OfType<Grid>().Single(g => Equals(g.Tag, group.Id));
            var header = (Border)Visual().Children[1];
            RightClick(window, header, new Point(14, 10));
            RightClick(window, canvas, new Point(group.X + 140, group.Y + 80));
            Assert.Null(graph.BoardMenu);
            LeftClick(window, header, new Point(14, 10), 2);
            var box = Assert.Single(Visual().Children.OfType<TextBox>());
            box.Text = "복선 정리";
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = box });
            Settle();
            Assert.Equal("복선 정리", file.BoardItems[0].Title);
            Assert.Empty(file.BoardItems[0].Members);
            Assert.Equal("opening", file.BoardItems[0].SceneId);
            Assert.Empty(window.OwnedWindows);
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
            editor.UpdateBoardItem(file.Id, group with { Members = [card.Id, heading.Id] });
            Settle();
            graph.ZoomTo(0.75);
            Settle();
            scroll.Offset += canvas.TranslatePoint(new Point(3000, 3000), scroll)!.Value - new Point(80, 110);
            Settle();
            Grid Visual() => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == group.Id);
            Border Face() => (Border)Visual().Children[1];
            RightClick(window, Face(), new Point(10, 10));
            Assert.Null(graph.BoardMenu);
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
            Assert.True(graph.FindControl<Button>("DeleteButton")!.IsEnabled);
            var grip = Visual().Children.Last();
            Drag(grip.TranslatePoint(new Point(9, 9), window)!.Value);
            Assert.Equal(640, file.BoardItems[0].Width, 1);
            Assert.Equal(460, file.BoardItems[0].Height, 1);
            Assert.Equal(3200, card.Layout.X, 1);
            RightClick(window, Face(), new Point(10, 10));
            Assert.Null(graph.BoardMenu);
            InspectorButton(graph, "item-remove");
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
            TextBox Edit()
            {
                RightClick(window, Face(), new Point(15, 10));
                RightClick(window, Face(), new Point(15, 65));
                Assert.Null(graph.BoardMenu);
                LeftClick(window, Face(), new Point(15, 65));
                Assert.Empty(window.OwnedWindows);
                return Assert.Single(Visual().Children.OfType<TextBox>());
            }

            var edit = Edit();
            edit.Text = "창밖으로 시선을 돌린다";
            KeyPress(edit, Key.Enter);
            Assert.Equal("창밖으로 시선을 돌린다", Box().Text);
            Assert.True(graph.FindControl<Button>("DeleteButton")!.IsEnabled);
            long revision = editor.Revision;
            edit = Edit();
            Assert.Equal(Box().Text, edit.Text);
            edit.Text = "취소";
            KeyPress(edit, Key.Escape);
            Assert.Equal(revision, editor.Revision);
            edit = Edit();
            edit.Text = "한 걸음 물러선다";
            Box().Focus();
            Settle();
            Assert.Equal(revision + 1, editor.Revision);
            Assert.Equal("한 걸음 물러선다", Box().Text);
            editor.Undo();
            Settle();
            Assert.Equal("창밖으로 시선을 돌린다", Box().Text);
            InspectorButton(graph, $"note-pin:{scope}:{target.Id}");
            Assert.False(Assert.Single(session.Project.Files[0].NotePins).Visible);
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
                graph.FitBoardText(file, file.BoardItems.Single());
                Settle();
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
            Assert.True(BoardItemText.Fit(note with { Body = "" }, graph.FontFamily, false).Height < wide.Height);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void AdditionalMemoMovesToExistingDirectionThroughInspectorAndUndoRestoresBoth() => HeadlessUi.Run(() =>
    {
        var (window, session) = HierarchyFixture.Open(_temp.FullName, MainTab.Script);
        try
        {
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            var editor = session.Editor;
            editor.UpdateEpisodeMemo("ch01", "root", "기존 지시");
            graph.AddSceneMemo("ch01", "opening");
            Settle();
            InspectorButton(graph, "scene-memo-add");
            var file = session.Project.Files[0];
            Assert.Equal(2, file.NotePins.Count);
            var target = file.NotePins[1].Target;
            Assert.NotNull(target.MemoId);
            var side = graph.ShownSideHost;
            var note = side.GetLogicalDescendants().OfType<TextBox>().Single(b => Equals(b.Tag, "scene-note:" + target.MemoId));
            note.Text = "두 번째 메모";
            KeyPress(note, Key.Enter);
            var options = side.GetLogicalDescendants().OfType<Button>().Single(b =>
                Equals(b.Tag, "note-options:Scene:opening:" + target.MemoId));
            var menu = Assert.IsType<Flyout>(options.Flyout);
            menu.ShowAt(options);
            Settle();
            var controls = Assert.IsType<StackPanel>(menu.Content);
            var picker = controls.Children.OfType<ComboBox>().Single();
            picker.SelectedItem = picker.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "root"));
            Settle();
            Assert.Equal("기존 지시\n두 번째 메모", editor.FindChapter("ch01")!.Episodes.Single(e => e.EpisodeId == "root").Memo);
            Assert.Contains(file.NotePins, p => p.Target.Scope == NoteScope.Episode);
            Assert.DoesNotContain(file.NotePins, p => p.Target == target);
            editor.Undo();
            Settle();
            Assert.Equal("두 번째 메모", ChapterSceneNotes.MemoText(editor.FindChapter("ch01")!.SceneNotes, "opening", target.MemoId));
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
            graph.HideBoardItems = true;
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

    private static void LeftClick(Window window, Control control, Point at, int count = 1)
    {
        control.RaiseEvent(new PointerPressedEventArgs(control, new Pointer(0, PointerType.Mouse, true),
            window, control.TranslatePoint(at, window)!.Value, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None, count));
        Settle();
    }

    private static void KeyPress(TextBox box, Key key)
    {
        box.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = KeyModifiers.Control, Source = box
        });
        Settle();
    }

    private static void InspectorButton(GraphEditorView graph, string tag)
    {
        var command = graph.ShownSideHost.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Tag, tag));
        command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle();
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }
}
