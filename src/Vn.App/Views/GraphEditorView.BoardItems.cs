using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Chapters;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;

namespace Vn.App.Views;

public partial class GraphEditorView
{
    // 포인터 처리기가 잡아 둔 파일과 메모 원본까지 같을 때만 기존 컨트롤을 쓴다.
    private sealed record ItemSource(StoryFile File, BoardItem Item, PinView? Linked = null);
    private sealed record ItemView(ItemSource Source, Grid Root, Border Outline);
    private readonly Dictionary<string, ItemView> _itemVisuals = new(StringComparer.Ordinal);
    private Grid? ItemRoot(string id) => _itemVisuals.GetValueOrDefault(id)?.Root;
    private int GroupCount => _itemVisuals.Values.Count(view => view.Source.Item.Kind == BoardItemKind.Frame);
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

    internal bool HideBoardItems
    {
        get => _hideBoardItems;
        set
        {
            if (value == _hideBoardItems) return;
            FinishInlineEdit(true);
            ClearItemSelection();
            _hideBoardItems = value;
            RefreshPositions();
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

    internal void FitBoardText(StoryFile file, BoardItem item, NotePin? pin = null)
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

    // 구 버전 그룹은 연결된 카드가 한 장면에만 속할 때 그 장면을 따른다.
    // 사각형이 겹친다는 이유로 대본이나 메모의 소속을 바꾸지 않는다.
    private Dictionary<string, string> ItemScenes(StoryFile file)
    {
        var owners = new Dictionary<string, string>();
        Dictionary<string, string>? cards = null;
        foreach (var group in file.BoardItems.Where(i => i.Kind == BoardItemKind.Frame))
        {
            string? scene = group.SceneId;
            if (scene is null && group.Members.Length > 0 && _session is not null)
            {
                if (cards is null)
                {
                    var chapter = EpisodeNaming.ChapterOfBoard(_session.Project, file);
                    var scenes = chapter.Episodes.ToDictionary(e => e.EpisodeId, e => e.SceneId);
                    cards = file.Nodes.OfType<DialogueNode>().Where(n => !n.IsBranchCard)
                        .ToDictionary(n => n.Id, n => scenes.GetValueOrDefault(EpisodeNaming.EpisodeIdOf(n), ""));
                    foreach (var branch in ChapterBranchCards.HomesOf(_session.Project, file.Name))
                    {
                        cards[branch.Card.Id] = scenes.GetValueOrDefault(branch.EpisodeId, "");
                    }
                }

                var matches = group.Members.Where(cards.ContainsKey).Select(id => cards[id]).Distinct().Take(2).ToArray();
                if (matches.Length == 1 && matches[0].Length != 0) scene = matches[0];
            }

            if (scene is null) continue;
            owners[group.Id] = scene;
            foreach (string id in group.Members) owners[id] = scene;
        }

        return owners;
    }

    private IEnumerable<BoardItem> VisibleBoardItems(StoryFile file)
    {
        if (_session is null || _hideBoardItems) return [];
        if (_session.CollapsedScenes.Count == 0) return file.BoardItems;
        var scenes = ItemScenes(file);
        return file.BoardItems.Where(item => !scenes.TryGetValue(item.Id, out string? owner) ||
            !_session.CollapsedScenes.Contains(new GraphSceneKey(file.Id, owner)));
    }

    private Rect IncludeSceneGroups(Rect focus, StoryFile file, string sceneId)
    {
        if (_hideBoardItems) return focus;
        var owners = ItemScenes(file);
        foreach (var item in file.BoardItems.Where(i => owners.GetValueOrDefault(i.Id) == sceneId))
        {
            focus = focus.Union(ItemBounds(item));
        }

        return focus;
    }

    private sealed record AreaFollowers(string FileId, BoardItem[] Items)
    {
        public Vector Delta { get; set; }
    }

    private AreaFollowers? _followers;

    private void FollowArea(string fileId, string? sceneId)
    {
        _followers = null;
        if (_session?.Project.FindFile(fileId) is not { BoardItems.Count: > 0 } file) return;
        var owners = sceneId is null ? null : ItemScenes(file);
        _followers = new AreaFollowers(fileId, file.BoardItems
            .Where(i => owners is null || owners.GetValueOrDefault(i.Id) == sceneId).ToArray());
    }

    private Vector PreviewFollowers(Vector delta)
    {
        if (_followers is not { } area) return delta;
        foreach (var item in area.Items)
        {
            delta = new Vector(Math.Clamp(delta.X, -item.X, Math.Max(0, BoardSize.Maximum - item.X - item.Width)),
                Math.Clamp(delta.Y, -item.Y, Math.Max(0, BoardSize.Maximum - item.Y - item.Height)));
        }

        area.Delta = delta;
        foreach (var item in area.Items)
        {
            if (ItemRoot(item.Id) is { } visual)
            {
                Canvas.SetLeft(visual, item.X + delta.X);
                Canvas.SetTop(visual, item.Y + delta.Y);
            }
        }

        return delta;
    }

    private IEnumerable<ItemSource> VisibleItems()
    {
        if (_session is null || _hideBoardItems)
        {
            yield break;
        }

        foreach (var file in _session.Project.Files.Where(board => _session.ExpandedFileIds.Contains(board.Id)))
        {
            foreach (var item in VisibleBoardItems(file))
            {
                yield return new ItemSource(file, item);
            }

            foreach (var pin in VisiblePins(file))
            {
                yield return new ItemSource(file, pin.Item, pin);
            }
        }
    }

    // 메모 위에는 선택지 끌기 등의 임시 표시가 있을 수 있다. 뒤에서 실제 메모만 세어 첫 자리를 찾는다.
    private int? FirstNoteIndex()
    {
        int remaining = _itemVisuals.Count - GroupCount;
        for (int i = GraphCanvas.Children.Count - 1; remaining > 0 && i >= 0; i--)
        {
            if (GraphCanvas.Children[i] is Grid { Tag: string id } grid &&
                _itemVisuals.TryGetValue(id, out var view) && view.Root == grid &&
                view.Source.Item.Kind != BoardItemKind.Frame)
            {
                remaining--;
                if (remaining == 0) return i;
            }
        }

        return null;
    }

    // 반환값은 테두리와 미니맵에 반영할 위치·크기·표시 여부가 달라졌는지 나타낸다.
    private bool DrawBoardItems(bool reuse = false)
    {
        var visible = VisibleItems().ToDictionary(source => source.Item.Id, StringComparer.Ordinal);
        bool boundsChanged = visible.Count != _itemVisuals.Count;
        foreach (var (id, old) in _itemVisuals.ToArray())
        {
            var current = visible.GetValueOrDefault(id);
            if (reuse && old.Source == current)
            {
                continue;
            }

            if (current is null || ItemBounds(old.Source.Item) != ItemBounds(current.Item))
            {
                boundsChanged = true;
            }

            GraphCanvas.Children.Remove(old.Root);
            _itemVisuals.Remove(id);
        }

        // 테두리 다음에 그룹, 카드 위에 메모를 원고 순서대로 끼운다. 그대로인 편집기는 떼지 않는다.
        int behind = _frames.Count;
        int front = FirstNoteIndex() ?? GraphCanvas.Children.Count;
        foreach (var source in visible.Values)
        {
            bool frame = source.Item.Kind == BoardItemKind.Frame;
            int index = frame ? behind++ : front++;
            if (_itemVisuals.ContainsKey(source.Item.Id))
            {
                continue;
            }

            var view = BuildItem(source);
            _itemVisuals.Add(source.Item.Id, view);
            GraphCanvas.Children.Insert(index, view.Root);
            if (frame)
            {
                front++;
            }
        }

        _pickedItems.IntersectWith(_itemVisuals.Keys);
        HighlightItems();
        return boundsChanged;
    }

    private ItemView BuildItem(ItemSource source)
    {
        var (file, item, linked) = source;
        bool frame = item.Kind == BoardItemKind.Frame;
        Color color = Skin.BoardAccent(item.Tone, item.AccentColor);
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
        // 장면 메모와 에피소드 지시는 왼쪽 띠 외에도 가장자리를 두른다. 선 두께는 여백에서 빼서
        // 기존 원고의 줄바꿈과 글 맞춤, 머리글을 끄는 범위는 그대로 둔다.
        double edge = linked is null ? 0 : 1.5;
        var padding = BoardItemText.Padding;
        var face = new Border
        {
            Background = linked is null ? Skin.Surface.Brush() : Skin.Over(color.Alpha(17), Skin.Surface).Brush(),
            BorderBrush = color.Brush(), BorderThickness = new Thickness(BoardItemText.Stripe.Left, edge, edge, edge),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(padding.Left, padding.Top - edge, padding.Right - edge, padding.Bottom - edge),
            Child = text, HorizontalAlignment = frame ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
            VerticalAlignment = frame ? VerticalAlignment.Top : VerticalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        ToolTip.SetTip(text.Children[0], new TextBlock
        {
            Text = item.Title + "\n" + (frame ? Ui.Author_GroupHint : Ui.Author_Hint),
            MaxWidth = 430, TextWrapping = TextWrapping.Wrap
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
        root.Children.Add(outline);
        root.Children.Add(grip);
        double HeaderBottom() => Math.Min(item.Height - 16,
            BoardItemText.Padding.Top + text.Children[0].Bounds.Height + text.Spacing);
        bool IsBody(PointerEventArgs e) => !frame && e.GetPosition(face).Y >= HeaderBottom() - 2;
        var move = face.Cursor;
        var type = new Cursor(StandardCursorType.Ibeam);
        face.PointerMoved += (_, args) => face.Cursor = IsBody(args) ? type : move;
        face.PointerPressed += (_, args) =>
        {
            if (args.GetCurrentPoint(face).Properties.IsLeftButtonPressed && !PlatformKeys.HasCommand(args.KeyModifiers) &&
                (IsBody(args) || linked is null && Clicks.IsDouble(args)))
            {
                args.Handled = true;
                bool title = !IsBody(args);
                Point at = args.GetPosition(root);
                ReleaseWritingFocus();
                PickItem(file, item, linked);
                BeginInlineEdit(file, item, linked, title, HeaderBottom(), at);
                return;
            }
            StartItemDrag(file, item, args, false, linked);
        };
        grip.PointerPressed += (_, args) => StartItemDrag(file, item, args, true, linked);
        return new ItemView(source, root, outline);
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

    internal event Action? BoardItemPicked;
    internal event Action<NoteTarget>? MemoPicked;
    internal (StoryFile File, BoardItem Item)? PickedStandalone()
    {
        if (_session is null || _pickedItems.Count != 1 || _multiSelected.Count > 0) return null;
        foreach (var file in _session.Project.Files)
        {
            if (file.BoardItems.Find(item => _pickedItems.Contains(item.Id)) is { } item) return (file, item);
        }

        return null;
    }

    private void PickItem(StoryFile file, BoardItem item, PinView? linked)
    {
        ClearStoryPick();
        if (linked is not null)
        {
            AreaPicked?.Invoke(new HierarchyPick(HierarchyKind.Scene, file.Name, SceneId: linked.SceneId));
        }
        _pickedItems.Add(item.Id);
        HighlightItems();
        if (linked is null) BoardItemPicked?.Invoke();
        else MemoPicked?.Invoke(linked.Pin.Target);
    }

    private void StartItemDrag(StoryFile file, BoardItem item, PointerPressedEventArgs args, bool resize, PinView? linked)
    {
        var buttons = args.GetCurrentPoint(GraphCanvas).Properties;
        if (!buttons.IsLeftButtonPressed && !buttons.IsRightButtonPressed) return;
        args.Handled = true;
        if (buttons.IsRightButtonPressed) return;

        ReleaseWritingFocus();
        WritingFocusSink.Focus();
        if (!resize && PlatformKeys.HasCommand(args.KeyModifiers))
        {
            TogglePart(item.Id, card: false);
            return;
        }

        if (_pickedItems.Contains(item.Id) && !resize && _pickedItems.Count + _multiSelected.Count > 1 &&
            StartPlacementDrag(args, item.Id, card: false)) return;

        if (!_pickedItems.Contains(item.Id) || resize) PickItem(file, item, linked);
        _itemDrag = new ItemDrag(file, item, args.GetPosition(GraphCanvas), resize, args.Pointer, linked);
        args.Pointer.Capture(GraphCanvas);
    }

    internal event Action? BeforeBoardEdit;
    internal bool CommittingBoardMemo { get; private set; }
    private Action<bool>? _finishInline;
    private void FinishInlineEdit(bool commit) => _finishInline?.Invoke(commit);

    private void BeginInlineEdit(StoryFile file, BoardItem item, PinView? linked, bool title, double top, Point at)
    {
        if (linked is not null)
        {
            var pin = file.NotePins.Find(p => p.Target == linked.Pin.Target);
            if (pin is null || ResolvePin(file, pin) is not { } current) return;
            item = current.Item;
        }
        else if (file.BoardItems.Find(i => i.Id == item.Id) is { } saved)
        {
            item = saved;
        }

        if (ItemRoot(item.Id) is not { } root) return;
        var box = new TextBox
        {
            Tag = "inline:" + item.Id, Text = title ? item.Title : item.Body, FontFamily = FontFamily,
            FontSize = title ? 18 : 15, FontWeight = title ? FontWeight.Bold : FontWeight.Normal,
            TextWrapping = title ? TextWrapping.NoWrap : TextWrapping.Wrap, AcceptsReturn = !title,
            Background = Skin.Surface.Brush(), Padding = new Thickness(8, 2),
            Margin = new Thickness(6, title ? 2 : Math.Min(top - 4, item.Height - 36), 5, 2),
            VerticalAlignment = title ? VerticalAlignment.Top : VerticalAlignment.Stretch,
            VerticalContentAlignment = title ? VerticalAlignment.Center : VerticalAlignment.Top,
            MinHeight = 0, ZIndex = 5
        };
        box.ContextRequested += (_, e) => e.Handled = true;
        box.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(box).Properties.IsRightButtonPressed) e.Handled = true;
        }, RoutingStrategies.Tunnel);

        void End(bool commit)
        {
            if (_finishInline != End) return;
            _finishInline = null;
            string value = box.Text ?? "";
            if (title) value = value.Trim();
            root.Children.Remove(box);
            if (!commit || _session?.Project.FindFile(file.Id) != file ||
                (title ? value.Length == 0 || value == item.Title : value == item.Body)) return;
            UiGuard.Run(_session, title ? Ui.Author_Title : Ui.Notes_SceneNote, () =>
            {
                var editor = _session.Editor;
                if (linked is null)
                {
                    if (file.BoardItems.Find(i => i.Id == item.Id) is not { } found) return;
                    editor.UpdateBoardItem(file.Id, title ? found with { Title = value } : found with { Body = value });
                    BoardItemPicked?.Invoke();
                }
                else if (file.NotePins.Any(p => p.Target == linked.Pin.Target))
                {
                    CommittingBoardMemo = true;
                    try
                    {
                        if (linked.EpisodeId is { } episode)
                            editor.UpdateEpisodeMemo(file.Name, episode, value);
                        else
                            editor.EditSceneMemo(file.Name, linked.Pin.Target, value);
                    }
                    finally
                    {
                        CommittingBoardMemo = false;
                    }
                }
            });
        }

        _finishInline = End;
        box.LostFocus += (_, _) => End(true);
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && (title || PlatformKeys.HasCommand(e.KeyModifiers)))
            {
                e.Handled = true;
                End(e.Key != Key.Escape);
            }
        }, RoutingStrategies.Tunnel);
        root.Children.Add(box);
        box.Focus();
        if (title) box.SelectAll();
        else
        {
            box.UpdateLayout();
            if (box.FindDescendantOfType<Avalonia.Controls.Presenters.TextPresenter>() is { } presenter &&
                root.TranslatePoint(at, presenter) is { } hit)
            {
                box.CaretIndex = presenter.TextLayout.HitTestPoint(hit).TextPosition;
            }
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
                if (ItemRoot(child.Id) is { } view)
                {
                    Canvas.SetLeft(view, child.X + move.X);
                    Canvas.SetTop(view, child.Y + move.Y);
                }
            }

            drag.Preview = item with { X = item.X + move.X, Y = item.Y + move.Y };
        }

        if (ItemRoot(item.Id) is { } visual)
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
