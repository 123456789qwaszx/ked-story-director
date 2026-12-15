using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vn.App.Services;
using Vn.App.Views;
using Vn.Authoring.Model;

namespace Vn.App.Tests;

public sealed class BoardPlacementTests
{
    [Fact]
    public void 분기는_같은_줄을_우선하고_양쪽이_막히면_가까운_빈틈에_선다()
    {
        var limits = new Rect(50, 80, 3000, 2200);
        var source = new Rect(1000, 750, 480, 200);
        var size = new Size(480, 210);
        Point? Place(params Rect[] obstacles) => BoardPlacement.BranchSpot(source, 800, size, obstacles, limits);
        var right = new Rect(1590, 800, 480, 210);
        var left = new Rect(410, 800, 480, 210);
        Assert.Equal(right.Position, Place());
        Assert.Equal(left.Position, Place(right));

        // 오른쪽이 세로로 다 막혀도 왼쪽은 위아래를 모두 살핀다.
        var column = new Rect(right.X, 80, 480, 2200);
        Assert.Equal(new Point(left.X, left.Bottom + 24), Place(column, left));
        var lower = new Rect(left.X, 1020, 480, 500);
        Assert.Equal(new Point(left.X, left.Top - 24 - size.Height), Place(column, left, lower));

        // 양쪽에 긴 열이 서 있으면 끝까지 내려가지 않고 같은 줄의 빈 곳으로 간다.
        var outer = new Rect(left.X, 80, 480, 2200);
        Assert.Equal(new Point(column.Right + 24, 800), Place(outer, column));
        Assert.Null(Place(limits));
    }

    [Fact]
    public void 분기는_판의_가장자리를_넘지_않고_넓은_카드와_작은_틈까지_고려한다()
    {
        var limits = new Rect(50, 80, 1750, 1120);
        var size = new Size(480, 210);
        var source = new Rect(1200, 950, 590, 220);
        var at = BoardPlacement.BranchSpot(source, 1120, size, [], limits);
        Assert.Equal(new Point(610, 990), at);

        // 출발 카드가 왼쪽 끝이라 왼쪽 열이 없다. 두 장애물 사이에는 정확히 한 장만 들어간다.
        source = new Rect(50, 290, 720, 200);
        Rect[] boxes = [new(850, 80, 630, 300), new(900, 110, 200, 90), new(840, 638, 660, 550)];
        Assert.Equal(new Point(880, 404), BoardPlacement.BranchSpot(source, 320, size, boxes, limits));
    }

    [Fact]
    public void 새_카드는_빈_자리를_유지하고_판_끝에서는_옆이나_위로_피한다()
    {
        var limits = new Rect(50, 80, 950, 920);
        var wanted = new Rect(100, 850, 200, 125);
        Point Place(params Rect[] occupied) => BoardPlacement.FreeCardSpot(wanted, occupied, limits);

        Assert.Equal(wanted.Position, Place(new Rect(500, 800, 300, 150)));
        var item = new Rect(100, 830, 240, 140);
        var beside = Place(item);
        Assert.True(beside.X > item.Right);
        Assert.Equal(wanted.Y, beside.Y);
        Assert.True(limits.Contains(new Rect(beside, wanted.Size)));

        var strip = new Rect(50, 810, 950, 190);
        Assert.Equal(new Point(wanted.X, limits.Top), Place(strip));
        Assert.Equal(wanted.Position, Place(limits));
    }

    [Fact]
    public void AlignByBoundsAndDistributeActualGapsInSpatialOrder()
    {
        Rect[] boxes = [new(600, 500, 150, 120), new(100, 50, 200, 100), new(320, 250, 100, 40)];
        Point[] Plan(Placement command) => BoardPlacement.Plan(boxes, command);
        Assert.Equal(new Point(100, 500), Plan(Placement.Left)[0]);
        Assert.Equal(new Point(325, 50), Plan(Placement.CenterX)[1]);
        Assert.Equal(new Point(650, 250), Plan(Placement.Right)[2]);
        Assert.Equal(new Point(600, 50), Plan(Placement.Top)[0]);
        Assert.Equal(new Point(100, 285), Plan(Placement.CenterY)[1]);
        Assert.Equal(new Point(320, 580), Plan(Placement.Bottom)[2]);
        var x = Plan(Placement.SpaceX);
        Assert.Equal(boxes[0].TopLeft, x[0]);
        Assert.Equal(boxes[1].TopLeft, x[1]);
        Assert.Equal(new Point(400, 250), x[2]);
        Assert.Equal(new Point(320, 305), Plan(Placement.SpaceY)[2]);
        var repeated = Enumerable.Repeat(boxes[1], 3).ToArray();
        var expanded = BoardPlacement.Plan(repeated, Placement.SpaceX);
        Assert.Equal(new Point(548, 50), expanded[2]);
        Assert.Equal(expanded, BoardPlacement.Plan(expanded.Select(p => new Rect(p, boxes[1].Size)).ToList(), Placement.SpaceX));
        Assert.Equal(new Vector(13, 0), BoardPlacement.Snap(new Point(35, 27), new Vector(16, 0)));
    }

    [Fact]
    public void ControlPickCardAndNoteThenAlignOnceAndUndo() => Run((session, graph, canvas) =>
    {
        var file = session.Project.Files[0];
        var editor = session.Editor;
        string id = file.Nodes[0].Id;
        editor.MoveNode(id, 3100, 3100);
        var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "조명", "첫 대사", BoardTone.Blue, 3700, 3010, 220, 90);
        Settle();
        var title = canvas.Children.OfType<Border>().Single(c => c.Tag as string == id)
            .GetVisualDescendants().OfType<TextBlock>().First(t => t.Tag as string == GraphEditorView.CardTitleTag);
        Press(canvas, Face(canvas, note.Id), control: true);
        Press(canvas, title, control: true);
        Assert.Null(session.SelectedNodeId);
        Assert.Equal(id, Assert.Single(graph.GroupedNodeIds));
        Assert.True(graph.FocusSelection());
        Settle();
        Press(canvas, canvas, at: new Point(2900, 2900), right: true);
        var commands = Menu(graph, "placement").Items.OfType<MenuItem>();
        Assert.False(commands.Single(i => i.Tag is Placement.SpaceX).IsEnabled);
        long before = editor.Revision;
        Invoke(commands.Single(i => i.Tag is Placement.Top));
        Assert.Equal(before + 1, editor.Revision);
        Assert.Equal(3010, file.Nodes[0].Layout.Y);
        Assert.Equal(3700, file.BoardItems.Single().X);
        editor.Undo();
        Settle();
        Assert.Equal(3100, session.Project.FindNode(id)!.Layout.Y);
        editor.Redo();
        Settle();
        Assert.Equal(3010, session.Project.FindNode(id)!.Layout.Y);
    });

    [Fact]
    public void RangePickFrameWithMembersAndSnapGroupWithoutMovingMembersTwice() => Run((session, graph, canvas) =>
    {
        var file = session.Project.Files[0];
        var editor = session.Editor;
        var card = file.Nodes[0];
        editor.MoveNode(card.Id, 3100, 3130);
        var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "연출", "", BoardTone.Green, 3450, 3100, 180, 90);
        editor.AddBoardItem(file.Id, BoardItemKind.Frame, "장면", "", BoardTone.Blue,
            3001, 3001, 690, 460, [card.Id, note.Id]);
        var loose = editor.AddBoardItem(file.Id, BoardItemKind.Heading, "다음", "", BoardTone.Blue, 3700, 3100, 180, 90);
        Settle();
        Press(canvas, canvas, at: new Point(2980, 2980), by: new Point(950, 510));
        Assert.Contains(card.Id, graph.GroupedNodeIds);
        var settings = new SettingsWindow(session);
        bool previous = BoardPlacement.GridSnap;
        long before = editor.Revision;
        try
        {
            settings.GridSnapCheck.IsChecked = true;
            Assert.True(AppSettingsService.LoadGridSnap());
            Press(canvas, Face(canvas, loose.Id), by: new Point(29, 46));
        }
        finally
        {
            settings.GridSnapCheck.IsChecked = previous;
            settings.Close();
        }
        Assert.Equal(before + 1, editor.Revision);
        Assert.Equal(3123, card.Layout.X, 3);
        Assert.Equal(3177, card.Layout.Y, 3);
        Assert.Equal(3473, file.BoardItems[0].X, 3);
        Assert.Equal(3024, file.BoardItems[1].X, 3);
        Assert.Equal(3723, file.BoardItems[2].X, 3);
        editor.Undo();
        Settle();
        Assert.Equal(3100, session.Project.FindNode(card.Id)!.Layout.X);
        Assert.Equal(3700, session.Project.Files[0].BoardItems[2].X);
    });

    [Fact]
    public void ClickWithoutMotionReleasesTheGroupAndDoesNotWriteHistory() => Run((session, graph, canvas) =>
    {
        var file = session.Project.Files[0];
        var editor = session.Editor;
        var first = editor.AddBoardItem(file.Id, BoardItemKind.Note, "첫 장면", "", BoardTone.Green, 3110, 3100, 180, 90);
        var second = editor.AddBoardItem(file.Id, BoardItemKind.Note, "다음 장면", "", BoardTone.Blue, 3500, 3100, 180, 90);
        Settle();
        long before = editor.Revision;
        Press(canvas, Face(canvas, first.Id));
        Press(canvas, Face(canvas, second.Id), control: true);
        Press(canvas, Face(canvas, first.Id));
        Press(canvas, Face(canvas, first.Id), right: true);
        Assert.Null(graph.BoardMenu);
        Assert.False(graph.DeleteSelectedCard());
        Assert.Equal(before, editor.Revision);
    });

    [Fact]
    public void ASelectedPinKeepsItsPlaceWhenAligningTheOwnerToIt() => Run((session, graph, canvas) =>
    {
        var file = session.Project.Files[0];
        var editor = session.Editor;
        var card = file.Nodes[0];
        editor.MoveNode(card.Id, 3100, 3130);
        var target = new NoteTarget(NoteScope.Scene, "opening");
        editor.SetNotePin(file.Id, new NotePin(target, 600, -160, 250, 90, BoardTone.Green));
        Settle();
        string id = $"pin:{file.Id}:Scene:opening";
        double original = Canvas.GetTop(VisualFor(canvas, id));
        var title = canvas.Children.OfType<Border>().Single(c => c.Tag as string == card.Id)
            .GetVisualDescendants().OfType<TextBlock>().First(t => t.Tag as string == GraphEditorView.CardTitleTag);
        Press(canvas, title, control: true);
        Press(canvas, Face(canvas, id), control: true);
        Press(canvas, canvas, at: new Point(2900, 2900), right: true);
        long before = editor.Revision;
        Invoke(Menu(graph, "placement").Items.OfType<MenuItem>().Single(i => i.Tag is Placement.Top));
        Assert.Equal(before + 1, editor.Revision);
        Assert.Equal(original, card.Layout.Y, 3);
        Assert.Equal(original, Canvas.GetTop(VisualFor(canvas, id)), 3);
        editor.Undo();
        Settle();
        Assert.Equal(-160, session.Project.Files[0].NotePins.Single().OffsetY);
        Assert.Equal(3130, session.Project.FindNode(card.Id)!.Layout.Y);
    });

    private static void Run(Action<AuthoringSession, GraphEditorView, Canvas> test) => HeadlessUi.Run(() =>
    {
        var temp = Directory.CreateTempSubdirectory();
        var (window, session) = HierarchyFixture.Open(temp.FullName, MainTab.Script);
        try
        {
            session.SetFileExpanded(session.Project.Files[0].Id, true);
            session.Select(null);
            var graph = window.FindControl<GraphEditorView>("Graph")!;
            Settle();
            test(session, graph, graph.FindControl<Canvas>("GraphCanvas")!);
        }
        finally
        {
            window.Close();
            temp.Delete(recursive: true);
        }
    });

    private static Grid VisualFor(Canvas canvas, string id) => canvas.Children.OfType<Grid>().Single(v => v.Tag as string == id);
    private static Control Face(Canvas canvas, string id) => VisualFor(canvas, id).Children.First();
    private static MenuItem Menu(GraphEditorView graph, string tag) =>
        graph.BoardMenu!.ItemsSource!.OfType<MenuItem>().Single(i => i.Tag as string == tag);

    private static void Invoke(MenuItem item)
    {
        Assert.True(item.IsEnabled);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle();
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(Canvas canvas, Control controlTarget, Point? at = null, Point? by = null,
        bool control = false, bool right = false)
    {
        var root = TopLevel.GetTopLevel(canvas)!;
        var pointer = new Pointer(0, PointerType.Mouse, true);
        var keys = control ? KeyModifiers.Control : KeyModifiers.None;
        Point start = controlTarget.TranslatePoint(at ?? new Point(6, 7), root)!.Value;
        var props = right
            ? new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed)
            : new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        controlTarget.RaiseEvent(new PointerPressedEventArgs(controlTarget, pointer, root, start, 0, props, keys, 1));
        Settle();
        if (right)
        {
            return;
        }

        Point end = start;
        if (by is { } delta)
        {
            end = start + canvas.TranslatePoint(delta, root)!.Value - canvas.TranslatePoint(default, root)!.Value;
            canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, root, end, 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), keys));
            Settle();
        }

        canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, root, end, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), keys, MouseButton.Left));
        Settle();
    }
}
