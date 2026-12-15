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
            if (_itemVisuals.TryGetValue(item.Id, out Grid? visual))
            {
                Canvas.SetLeft(visual, item.X + delta.X);
                Canvas.SetTop(visual, item.Y + delta.Y);
            }
        }

        return delta;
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
            foreach (BoardItem item in VisibleBoardItems(file))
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
        _itemOutlines.Add(item.Id, outline);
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

        if (!_itemVisuals.TryGetValue(item.Id, out var root)) return;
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
