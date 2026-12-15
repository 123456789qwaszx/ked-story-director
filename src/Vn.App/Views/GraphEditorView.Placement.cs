using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.Authoring.Model;

namespace Vn.App.Views;

public partial class GraphEditorView
{
    // 판의 메모·그룹 선택을 이야기 카드와 따로 추적한다.
    private readonly HashSet<string> _pickedItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Border> _itemOutlines = new(StringComparer.Ordinal);
    private PlacementDrag? _placementDrag;
    private sealed record Part(string Id, Rect Bounds, StoryFile File, BoardItem? Item = null, NotePin? Pin = null);

    private sealed record PlacementDrag(List<Part> Parts, Part[] Items, StoryNode[] Cards,
        Point Start, IPointer Pointer, string PressedId, bool PressedCard)
    {
        public Vector Move { get; set; }
    }

    private IEnumerable<Part> ShownItems()
    {
        if (_session is null || _hideBoardItems)
        {
            yield break;
        }

        foreach (var file in _session.Project.Files.Where(board => _session.ExpandedFileIds.Contains(board.Id)))
        {
            foreach (var item in VisibleBoardItems(file))
            {
                yield return new Part(item.Id, ItemBounds(item), file, item);
            }

            foreach (var pin in VisiblePins(file))
            {
                yield return new Part(pin.Item.Id, ItemBounds(pin.Item), file, pin.Item, pin.Pin);
            }
        }
    }

    // 그룹 머리와 내부 카드를 함께 잡았을 때도 그룹의 구성원은 한 번만 움직인다.
    private List<Part> PickedParts()
    {
        var parts = ShownItems().Where(part => _pickedItems.Contains(part.Id)).ToList();
        var members = parts.SelectMany(part => part.Item!.Members).ToHashSet(StringComparer.Ordinal);
        parts.RemoveAll(part => members.Contains(part.Id));
        foreach (var card in _cards)
        {
            if (_multiSelected.Contains(card.NodeId) && !members.Contains(card.NodeId) &&
                _session?.Project.FindFileContainingNode(card.NodeId) is { } file)
            {
                var bounds = new Rect(Canvas.GetLeft(card.Visual), Canvas.GetTop(card.Visual),
                    card.Visual.Width, CardHeightOf(card));
                parts.Add(new Part(card.NodeId, bounds, file));
            }
        }

        return parts;
    }

    private bool _hadItemSelection;

    private void HighlightItems()
    {
        // 메모에서 다른 메모로 옮겨도 세션의 SelectedNode는 계속 null이다.
        if (_hadItemSelection || _pickedItems.Count > 0)
        {
            _hadItemSelection = _pickedItems.Count > 0;
            RefreshDeleteButton();
        }

        foreach ((string id, Border outline) in _itemOutlines)
        {
            outline.IsVisible = _pickedItems.Contains(id);
        }
    }

    internal void ClearItemSelection()
    {
        if (_pickedItems.Count == 0)
        {
            return;
        }

        _pickedItems.Clear();
        _multiSelected.Clear();
        HighlightSelection();
    }

    private void TogglePart(string id, bool card)
    {
        if (_multiSelected.Count == 0 && _session?.SelectedNodeId is { } first && FindCard(first) is not null)
        {
            _multiSelected.Add(first);
        }

        var selection = card ? _multiSelected : _pickedItems;
        if (!selection.Add(id))
        {
            selection.Remove(id);
        }

        SelectEdge(null);
        _session?.Select(_pickedItems.Count == 0 ? _multiSelected.LastOrDefault() : null);
        if (_pickedItems.Count == 0 && _multiSelected.Count == 1)
        {
            _multiSelected.Clear();
        }

        HighlightSelection();
    }

    private MenuItem? PlacementMenu()
    {
        var selected = PickedParts();
        if (selected.Count < 2)
        {
            return null;
        }

        var menu = new MenuItem { Header = string.Format(Ui.Place_Selection, selected.Count), Tag = "placement" };
        foreach ((Placement command, string label) in new[]
        {
            (Placement.Left, Ui.Place_Left), (Placement.CenterX, Ui.Place_CenterX), (Placement.Right, Ui.Place_Right),
            (Placement.Top, Ui.Place_Top), (Placement.CenterY, Ui.Place_CenterY), (Placement.Bottom, Ui.Place_Bottom),
            (Placement.SpaceX, Ui.Place_SpaceX), (Placement.SpaceY, Ui.Place_SpaceY)
        })
        {
            var choice = ItemCommand(label, () => AlignPicked(command));
            choice.Tag = command;
            choice.IsEnabled = selected.Count >= 3 || command is not (Placement.SpaceX or Placement.SpaceY);
            menu.Items.Add(choice);
        }

        return menu;
    }

    private void AlignPicked(Placement command)
    {
        var parts = PickedParts();
        var positions = BoardPlacement.Plan(parts.Select(part => part.Bounds).ToArray(), command);
        ApplyPositions(parts, positions);
    }

    private void ApplyPositions(List<Part> parts, Point[] positions)
    {
        if (_session is null || parts.Any(p => _session.Project.FindFile(p.File.Id) != p.File))
        {
            return;
        }

        var moves = parts.Zip(positions).Where(pair => ((Vector)(pair.First.Bounds.TopLeft - pair.Second)).Length > 0.001).ToList();
        if (moves.Count == 0)
        {
            return;
        }

        if (moves.Any(pair => pair.Second.X < 0 || pair.Second.Y < 0 ||
            pair.Second.X + pair.First.Bounds.Width > Math.Max(CanvasWidth, pair.First.Bounds.Right) ||
            pair.Second.Y + pair.First.Bounds.Height > Math.Max(CanvasHeight, pair.First.Bounds.Bottom)))
        {
            _session.SetStatus(Ui.Place_NoRoom);
            RefreshPositions();
            return;
        }

        var editor = _session.Editor;
        editor.Batch(() =>
        {
            editor.MoveNodes(moves.Where(pair => pair.First.Item is null)
                .ToDictionary(pair => pair.First.Id, pair => (pair.Second.X, pair.Second.Y)));
            foreach ((Part part, Point at) in moves)
            {
                if (part is { Item: { } item, Pin: null })
                {
                    editor.UpdateBoardItem(part.File.Id, item with { X = at.X, Y = at.Y });
                }
            }

            // 주인도 움직일 수 있다. 최종 위치에서 거리를 다시 재므로 메모를 두 번 옮기지 않는다.
            foreach ((Part part, Point at) in parts.Zip(positions))
            {
                if (part.Pin is { } pin && ResolvePin(part.File, pin) is { } view &&
                    (view.Item.X != at.X || view.Item.Y != at.Y))
                {
                    editor.SetNotePin(part.File.Id, pin with { OffsetX = at.X - view.Anchor.X, OffsetY = at.Y - view.Anchor.Y });
                }
            }
        });
    }

    private Vector GridMove(Point start, Vector delta)
    {
        if (!BoardPlacement.GridSnap)
        {
            return delta;
        }

        return delta.Length <= ClickSlopOnBoard ? default : BoardPlacement.Snap(start, delta);
    }

    private bool StartPlacementDrag(PointerPressedEventArgs args, string id, bool card)
    {
        var selected = PickedParts();
        if (selected.Count < 2 && !selected.Any(part => part.Item?.Kind == BoardItemKind.Frame))
        {
            return false;
        }

        var group = selected.SelectMany(part => part.Item?.Members ?? []).ToHashSet(StringComparer.Ordinal);
        var items = selected.Where(part => part.Item is not null)
            .Concat(ShownItems().Where(part => group.Contains(part.Id))).ToArray();
        var cards = selected.Where(part => part.Item is null).Select(part => part.Id).Concat(group)
            .Select(id => _session?.Project.FindNode(id)).OfType<StoryNode>().ToArray();
        _placementDrag = new PlacementDrag(selected, items, cards, args.GetPosition(GraphCanvas), args.Pointer, id, card);
        args.Pointer.Capture(GraphCanvas);
        args.Handled = true;
        return true;
    }

    private void PreviewPlacement(PlacementDrag drag, Point at)
    {
        var origin = new Point(drag.Parts.Min(p => p.Bounds.X), drag.Parts.Min(p => p.Bounds.Y));
        Vector delta = at - drag.Start;
        delta = delta.Length <= ClickSlopOnBoard ? default : GridMove(origin, delta);
        Vector move = ClampDragMove(drag.Cards.Select(card => new Point(card.Layout.X, card.Layout.Y)), delta.X, delta.Y);
        foreach (var part in drag.Items)
        {
            move = new Vector(
                Math.Clamp(move.X, -part.Bounds.Left, Math.Max(0, CanvasWidth - part.Bounds.Right)),
                Math.Clamp(move.Y, -part.Bounds.Top, Math.Max(0, CanvasHeight - part.Bounds.Bottom)));
        }

        drag.Move = move;
        foreach (var card in drag.Cards)
        {
            _dragPositions[card.Id] = new Point(card.Layout.X + move.X, card.Layout.Y + move.Y);
        }

        if (drag.Cards.Length != 0)
        {
            PreviewDrag();
        }

        foreach (var part in drag.Items)
        {
            if (_itemVisuals.TryGetValue(part.Id, out var visual))
            {
                Canvas.SetLeft(visual, part.Bounds.X + move.X);
                Canvas.SetTop(visual, part.Bounds.Y + move.Y);
            }
        }
    }

    private void FinishPlacementDrag()
    {
        if (_placementDrag is not { } drag)
        {
            return;
        }

        _placementDrag = null;
        _dragPositions.Clear();
        drag.Pointer.Capture(null);
        if (drag.Move == default)
        {
            // 단순히 눌렀다 놓으면 기존 카드 무리처럼 하나만 남긴다.
            ClearStoryPick();
            if (drag.PressedCard)
            {
                _session?.Select(drag.PressedId);
            }
            else
            {
                _pickedItems.Add(drag.PressedId);
                HighlightItems();
            }

            return;
        }

        if (!UiGuard.Run(_session, Ui.Author_Tools, () =>
            ApplyPositions(drag.Parts, drag.Parts.Select(part => part.Bounds.TopLeft + drag.Move).ToArray())))
        {
            RefreshPositions();
        }
    }
}
