using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;

namespace Vn.App.Views;

public partial class GraphEditorView
{
    private readonly Dictionary<string, Grid> _itemVisuals = new(StringComparer.Ordinal);
    private bool _hideBoardItems;
    private ItemDrag? _itemDrag;

    private sealed record ItemDrag(StoryFile File, BoardItem Item, Point Origin, bool Resize, IPointer Pointer, PinView? Linked)
    {
        public BoardItem Preview { get; set; } = Item;
    }

    private MenuItem ItemCommand(string name, Action run)
    {
        var command = new MenuItem { Header = name };
        command.Click += (_, _) =>
        {
            BoardMenu?.Close();
            UiGuard.Run(_session, name, run);
        };
        return command;
    }

    private MenuItem? AuthorTools(Point at)
    {
        if (_session is null)
        {
            return null;
        }

        // 챕터의 여백에서는 그 챕터, 바깥에서는 콤보가 가리키는 판에 쓴다.
        StoryFile? file = ChapterAt(at) is { } chapter
            ? EpisodeNaming.BoardOf(_session.Project, chapter)
            : _session.ActiveFile;
        if (file is null)
        {
            return null;
        }

        var menu = new MenuItem { Header = Ui.Author_Tools, Tag = "author-tools" };
        if (!_hideBoardItems)
        {
            void Add(string label, BoardItemKind kind)
            {
                menu.Items.Add(ItemCommand(label, () => EditBoardItem(file, Draft(kind, at))));
            }

            Add(Ui.Author_AddHeading, BoardItemKind.Heading);
            Add(Ui.Author_AddNote, BoardItemKind.Note);
            Add(Ui.Author_AddFrame, BoardItemKind.Frame);
            var available = AvailableMembers(file, null)
                .Where(pair => _multiSelected.Contains(pair.Id) || _pickedItems.Contains(pair.Id)).ToList();
            if (available.Count > 0)
            {
                var area = available.Select(pair => pair.Rect).Aggregate((a, b) => a.Union(b));
                var group = Draft(BoardItemKind.Frame, new Point(area.X - 24, area.Y - 68)) with
                {
                    Width = area.Width + 48, Height = area.Height + 100,
                    Members = [.. available.Select(pair => pair.Id)]
                };
                menu.Items.Add(ItemCommand(Ui.Author_Selected, () => EditBoardItem(file, group)));
            }
        }

        if (_hideBoardItems || _session.Project.Files.Any(board => board.BoardItems.Count > 0 || board.NotePins.Count > 0))
        {
            menu.Items.Add(ItemCommand(_hideBoardItems ? Ui.Author_Show : Ui.Author_Hide, () =>
            {
                ClearItemSelection();
                _hideBoardItems = !_hideBoardItems;
                DrawChapterFrames();
                DrawBoardItems();
            }));
        }

        if (PlacementMenu() is { } placement)
        {
            menu.Items.Add(placement);
        }

        var snap = ItemCommand(_snapToGrid ? Ui.Place_GridOff : Ui.Place_GridOn, () =>
        {
            _snapToGrid = !_snapToGrid;
            _session.SetStatus(_snapToGrid ? Ui.Place_Snapped : Ui.Place_Free);
        });
        snap.Tag = "grid-snap";
        menu.Items.Add(snap);
        menu.Items.Add(ItemCommand(Ui.Board_FitAll, FitAll));
        return menu;
    }

    private BoardItem Draft(BoardItemKind kind, Point at)
    {
        var (width, height) = kind switch
        {
            BoardItemKind.Frame => (640, 420),
            BoardItemKind.Heading => (420, 90),
            _ => (330, 184)
        };
        return new BoardItem("", kind, "", "", kind == BoardItemKind.Note ? BoardTone.Amber : BoardTone.Blue,
            Math.Clamp(at.X, 0, CanvasWidth - width), Math.Clamp(at.Y, 0, CanvasHeight - height), width, height, []);
    }

    private void EditBoardItem(StoryFile file, BoardItem draft)
    {
        // 팝업이 초점을 돌려 준 뒤 열어야 새 창에서 곧바로 글을 쓸 수 있다.
        Dispatcher.UIThread.Post(() => _ = UiGuard.RunAsync(_session, Ui.Author_Tools, async () =>
        {
            if (_session is null || TopLevel.GetTopLevel(this) is not Window owner ||
                _session.Project.FindFile(file.Id) != file)
            {
                return;
            }

            var dialog = new BoardItemWindow(draft, file.BoardItems.Count == 0, boardFont: FontFamily);
            if (await dialog.ShowDialog<BoardItem?>(owner) is not { } updated || _session.Project.FindFile(file.Id) != file)
            {
                return;
            }

            if (draft.Id.Length == 0)
            {
                ClearStoryPick();
                _session.SetFileExpanded(file.Id, true);
                _session.Editor.AddBoardItem(file.Id, updated.Kind, updated.Title, updated.Body, updated.Tone,
                    updated.X, updated.Y, updated.Width, updated.Height, updated.Members);
                if (_zoom < 0.4)
                {
                    FitRect(ItemBounds(updated).Inflate(52));
                }
            }
            else
            {
                _session.Editor.UpdateBoardItem(file.Id, updated);
            }

            WarnIfCoveringCards(draft, updated);
        }), DispatcherPriority.Input);
    }

    private IEnumerable<(string Id, Rect Rect)> AvailableMembers(StoryFile file, string? groupId)
    {
        var taken = file.BoardItems.Where(item => item.Id != groupId)
            .SelectMany(item => item.Members).ToHashSet(StringComparer.Ordinal);
        foreach (var node in file.Nodes)
        {
            if (!taken.Contains(node.Id) && FindCard(node.Id) is { } card)
            {
                yield return (node.Id, new Rect(node.Layout.X, node.Layout.Y, card.Visual.Width, CardHeightOf(card)));
            }
        }

        foreach (var item in file.BoardItems.Where(item => item.Kind != BoardItemKind.Frame && !taken.Contains(item.Id)))
        {
            yield return (item.Id, ItemBounds(item));
        }
    }

    private static Rect ItemBounds(BoardItem item) => new(item.X, item.Y, item.Width, item.Height);

    private void WarnIfCoveringCards(BoardItem before, BoardItem after)
    {
        if (_session is null || after.Kind == BoardItemKind.Frame || after.Height <= before.Height)
        {
            return;
        }

        var extra = new Rect(after.X, after.Y + before.Height, after.Width, after.Height - before.Height);
        if (_cards.Any(card => extra.Intersects(new Rect(Canvas.GetLeft(card.Visual), Canvas.GetTop(card.Visual),
                card.Visual.Width, CardHeightOf(card)))))
        {
            _session.SetStatus(Ui.Author_Overlap);
        }
    }

    private void FitBoardText(StoryFile file, BoardItem item, NotePin? pin = null)
    {
        if (_session is null)
        {
            return;
        }

        var updated = BoardItemText.Fit(item, FontFamily, pin is not null);
        if (pin is null)
        {
            _session.Editor.UpdateBoardItem(file.Id, updated);
        }
        else
        {
            _session.Editor.SetNotePin(file.Id, pin with { Height = updated.Height });
        }

        WarnIfCoveringCards(item, updated);
    }

    private void ShowItemMenu(StoryFile file, BoardItem item)
    {
        var commands = new List<MenuItem> { ItemCommand(Ui.Author_Edit, () => EditBoardItem(file, item)) };
        bool frame = item.Kind == BoardItemKind.Frame;
        if (frame)
        {
            // 갱신을 명시한 때만 다시 모은다. 접힌 장면에 속한 기존 카드는 소속을 잃지 않는다.
            var members = AvailableMembers(file, item.Id).Where(pair => ItemBounds(item).Contains(pair.Rect.Center))
                .Select(pair => pair.Id).Concat(item.Members.Where(id =>
                    file.Nodes.Any(node => node.Id == id) && FindCard(id) is null)).ToImmutableArray();
            var collect = ItemCommand(string.Format(Ui.Author_Collect, members.Length),
                () => _session!.Editor.UpdateBoardItem(file.Id, item with { Members = members }));
            collect.IsEnabled = !item.Members.ToHashSet().SetEquals(members);
            commands.Add(collect);
        }
        else
        {
            commands.Add(ItemCommand(Ui.Author_FitText, () => FitBoardText(file, item)));
        }

        if (PlacementMenu() is { } placement)
        {
            commands.Add(placement);
        }

        commands.Add(ItemCommand(Ui.Main_FitToScreen, () => FitRect(ItemBounds(item).Inflate(52))));
        commands.Add(ItemCommand(frame ? Ui.Author_RemoveFrame :
            string.Format(Ui.Author_Remove, BoardItemWindow.KindName(item.Kind)),
            () => _session!.Editor.RemoveBoardItem(file.Id, item.Id)));
        OpenBoardMenu([.. commands]);
    }

    // 장면 레이블과 같은 구성원 목록을 쓴다. 분기 카드는 부른 에피소드의 장면에 속한다.
    // 위치만으로 그룹의 소속을 추측하면 옆 장면이나 독립 메모까지 화면에 들어온다.
    private Rect IncludeSceneGroups(Rect focus, StoryFile file, IReadOnlyList<string> sceneCards)
    {
        if (_hideBoardItems || !file.BoardItems.Any(item => item.Kind == BoardItemKind.Frame))
        {
            return focus;
        }

        var cards = sceneCards.ToHashSet(StringComparer.Ordinal);
        var items = file.BoardItems.ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var frame in file.BoardItems.Where(item => item.Kind == BoardItemKind.Frame))
        {
            // 카드가 하나 이상이고 모든 카드가 이 장면에 속한 그룹만 포함한다.
            if (!frame.Members.Any(cards.Contains) ||
                frame.Members.Any(id => !cards.Contains(id) && !items.ContainsKey(id)))
            {
                continue;
            }

            focus = focus.Union(ItemBounds(frame));
            foreach (string id in frame.Members)
            {
                if (items.TryGetValue(id, out var member))
                {
                    focus = focus.Union(ItemBounds(member));
                }
            }
        }

        return focus;
    }

    private void DrawBoardItems()
    {
        if (_session is null)
        {
            return;
        }

        foreach (Grid visual in _itemVisuals.Values)
        {
            GraphCanvas.Children.Remove(visual);
        }

        _itemVisuals.Clear();
        _itemOutlines.Clear();
        if (_hideBoardItems)
        {
            return;
        }

        int behind = _frames.Count;
        foreach (StoryFile file in _session.Project.Files.Where(file => _session.ExpandedFileIds.Contains(file.Id)))
        {
            foreach (BoardItem item in file.BoardItems)
            {
                Grid visual = ItemVisual(file, item);
                _itemVisuals.Add(item.Id, visual);
                if (item.Kind == BoardItemKind.Frame)
                {
                    GraphCanvas.Children.Insert(behind++, visual);
                }
                else
                {
                    GraphCanvas.Children.Add(visual);
                }
            }

            foreach (var view in VisiblePins(file))
            {
                var visual = ItemVisual(file, view.Item, view);
                _itemVisuals.Add(view.Item.Id, visual);
                GraphCanvas.Children.Add(visual);
            }
        }

        _pickedItems.IntersectWith(_itemVisuals.Keys);
        HighlightItems();
    }

    private Grid ItemVisual(StoryFile file, BoardItem item, PinView? linked = null)
    {
        bool frame = item.Kind == BoardItemKind.Frame;
        Color color = item.Tone switch
        {
            BoardTone.Green => Skin.Success,
            BoardTone.Amber => Skin.Warning,
            _ => Skin.Accent
        };
        var root = new Grid { Tag = item.Id, ClipToBounds = true };
        SetBounds(root, item);
        if (frame)
        {
            // 면은 포인터를 가로채지 않는다. 안쪽의 대사·선·빈 판은 원래대로 누를 수 있다.
            root.Children.Add(new Border
            {
                Background = color.Brush(23), BorderBrush = color.Brush(155), BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(10), IsHitTestVisible = false
            });
        }

        var text = BoardItemText.Compose(item, FontFamily, linked is not null);
        var face = new Border
        {
            Background = Skin.Surface.Brush(), BorderBrush = color.Brush(), BorderThickness = BoardItemText.Stripe,
            CornerRadius = new CornerRadius(6), Padding = BoardItemText.Padding,
            Child = text, HorizontalAlignment = frame ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
            VerticalAlignment = frame ? VerticalAlignment.Top : VerticalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        ToolTip.SetTip(face, new TextBlock
        {
            Text = item.Title + (item.Body.Length > 0 ? "\n" + item.Body : "") +
                "\n" + Ui.Author_Hint + (linked is null ? "" : "\n" + Ui.Pin_Usage) + (frame ? "\n" + Ui.Author_GroupHint : ""),
            TextWrapping = TextWrapping.Wrap, MaxWidth = 460, MaxLines = 12
        });
        var grip = new Border
        {
            Width = 19, Height = 19, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom, Cursor = new Cursor(StandardCursorType.BottomRightCorner),
            Background = Brushes.Transparent, Padding = new Thickness(4),
            Child = new Border { BorderBrush = color.Brush(), BorderThickness = new Thickness(0, 0, 3, 3) },
            Tag = "resize:" + item.Id
        };
        root.Children.Add(face);
        var outline = new Border
        {
            BorderBrush = Skin.Selection.Brush(), BorderThickness = new Thickness(3),
            CornerRadius = new CornerRadius(frame ? 10 : 6), IsHitTestVisible = false,
            IsVisible = _pickedItems.Contains(item.Id)
        };
        _itemOutlines.Add(item.Id, outline);
        root.Children.Add(outline);
        root.Children.Add(grip);
        face.PointerPressed += (_, args) => StartItemDrag(file, item, args, false, linked);
        grip.PointerPressed += (_, args) => StartItemDrag(file, item, args, true, linked);
        return root;
    }

    private static void SetBounds(Grid visual, BoardItem item)
    {
        Canvas.SetLeft(visual, item.X);
        Canvas.SetTop(visual, item.Y);
        visual.Width = item.Width;
        visual.Height = item.Height;
    }

    private void ClearStoryPick()
    {
        // 메모를 다룬 직후 Delete가 직전에 고른 에피소드나 선에 닿지 않게 한다.
        SelectEdge(null);
        _pickedItems.Clear();
        _multiSelected.Clear();
        _session?.Select(null);
        HighlightSelection();
    }

    private void StartItemDrag(StoryFile file, BoardItem item, PointerPressedEventArgs args, bool resize, PinView? linked)
    {
        var buttons = args.GetCurrentPoint(GraphCanvas).Properties;
        if (!buttons.IsLeftButtonPressed && !buttons.IsRightButtonPressed)
        {
            return;
        }

        args.Handled = true;
        ReleaseWritingFocus();
        if (buttons.IsLeftButtonPressed && !resize && PlatformKeys.HasCommand(args.KeyModifiers))
        {
            TogglePart(item.Id, card: false);
            return;
        }

        if (_pickedItems.Contains(item.Id) && !resize && buttons.IsLeftButtonPressed &&
            args.ClickCount != 2 && _pickedItems.Count + _multiSelected.Count > 1 && StartPlacementDrag(args, item.Id, card: false))
        {
            return;
        }

        if (!_pickedItems.Contains(item.Id) || resize || (buttons.IsLeftButtonPressed && args.ClickCount == 2))
        {
            ClearStoryPick();
            _pickedItems.Add(item.Id);
            HighlightItems();
        }

        if (buttons.IsRightButtonPressed)
        {
            if (linked is null)
            {
                ShowItemMenu(file, item);
            }
            else
            {
                ShowPinMenu(file, linked);
            }
        }
        else if (args.ClickCount == 2 && !resize)
        {
            if (linked is null)
            {
                EditBoardItem(file, item);
            }
            else
            {
                EditPin(file, linked.Pin);
            }
        }
        else
        {
            _itemDrag = new ItemDrag(file, item, args.GetPosition(GraphCanvas), resize, args.Pointer, linked);
            args.Pointer.Capture(GraphCanvas);
        }
    }

    private void PreviewItemDrag(ItemDrag drag, Point at)
    {
        BoardItem item = drag.Item;
        Vector delta = at - drag.Origin;
        if (delta.Length <= ClickSlopOnBoard)
        {
            delta = default;
        }

        if (drag.Resize)
        {
            drag.Preview = item with
            {
                Width = Math.Clamp(item.Width + delta.X, BoardItem.MinWidth, Math.Min(CanvasWidth, BoardSize.Maximum) - item.X),
                Height = Math.Clamp(item.Height + delta.Y, BoardItem.MinHeight, Math.Min(CanvasHeight, BoardSize.Maximum) - item.Y)
            };
        }
        else
        {
            delta = GridMove(new Point(item.X, item.Y), delta);
            var ids = item.Members.ToHashSet(StringComparer.Ordinal);
            var cards = drag.File.Nodes.Where(node => ids.Contains(node.Id)).ToList();
            var items = drag.File.BoardItems.Where(child => child == item || ids.Contains(child.Id)).ToList();
            if (drag.Linked is not null)
            {
                items.Add(item);
            }

            Vector move = ClampDragMove(cards.Select(node => new Point(node.Layout.X, node.Layout.Y)), delta.X, delta.Y);
            foreach (BoardItem child in items)
            {
                move = new Vector(Math.Clamp(move.X, -child.X, Math.Max(0, CanvasWidth - child.X - child.Width)),
                    Math.Clamp(move.Y, -child.Y, Math.Max(0, CanvasHeight - child.Y - child.Height)));
            }

            foreach (StoryNode card in cards)
            {
                _dragPositions[card.Id] = new Point(card.Layout.X + move.X, card.Layout.Y + move.Y);
            }

            if (cards.Count > 0)
            {
                PreviewDrag();
            }

            foreach (BoardItem child in items)
            {
                if (_itemVisuals.TryGetValue(child.Id, out Grid? view))
                {
                    Canvas.SetLeft(view, child.X + move.X);
                    Canvas.SetTop(view, child.Y + move.Y);
                }
            }

            drag.Preview = item with { X = item.X + move.X, Y = item.Y + move.Y };
        }

        if (_itemVisuals.TryGetValue(item.Id, out Grid? visual))
        {
            SetBounds(visual, drag.Preview);
        }
    }

    private void FinishItemDrag()
    {
        if (_itemDrag is not { } drag)
        {
            return;
        }

        _itemDrag = null;
        _dragPositions.Clear();
        drag.Pointer.Capture(null);
        if (drag.Item == drag.Preview || _session?.Project.FindFile(drag.File.Id) != drag.File)
        {
            return;
        }

        if (!UiGuard.Run(_session, Ui.Author_Tools, () =>
        {
            if (drag.Linked is { } linked && drag.File.NotePins.Contains(linked.Pin))
            {
                var preview = drag.Preview;
                _session.Editor.SetNotePin(drag.File.Id, linked.Pin with
                {
                    OffsetX = drag.Resize ? linked.Pin.OffsetX : preview.X - linked.Anchor.X,
                    OffsetY = drag.Resize ? linked.Pin.OffsetY : preview.Y - linked.Anchor.Y,
                    Width = preview.Width, Height = preview.Height
                });
            }
            else if (drag.File.BoardItems.Contains(drag.Item))
            {
                _session.Editor.UpdateBoardItem(drag.File.Id, drag.Preview);
            }
        }))
        {
            RefreshPositions();
        }
    }
}
