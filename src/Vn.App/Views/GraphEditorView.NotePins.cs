using Avalonia;
using Avalonia.Controls;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.Authoring.Chapters;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;

namespace Vn.App.Views;

public partial class GraphEditorView
{
    // 화면을 그릴 동안만 작가 메모의 외형을 빌린다. 원문이나 파생 제목을 BoardItems에 넣지 않는다.
    private sealed record PinView(NotePin Pin, string SceneId, string? EpisodeId, Point Anchor, BoardItem Item);

    private PinView? ResolvePin(StoryFile file, NotePin pin)
    {
        if (_session is null)
        {
            return null;
        }

        ChapterDocument chapter = EpisodeNaming.ChapterOfBoard(_session.Project, file);
        NoteTarget target = pin.Target;
        Point Position(StoryNode node) => _dragPositions.TryGetValue(node.Id, out Point at)
            ? at : new Point(node.Layout.X, node.Layout.Y);
        string sceneId, title, body;
        string? episodeId = null;
        Point anchor;
        if (target.Scope == NoteScope.Scene)
        {
            sceneId = target.Id;
            var ids = chapter.Episodes.Where(ep => ep.SceneId == sceneId).Select(ep => ep.EpisodeId).ToHashSet();
            var points = file.Nodes.OfType<DialogueNode>()
                .Where(card => !card.IsBranchCard && ids.Contains(EpisodeNaming.EpisodeIdOf(card))).Select(Position).ToList();
            if (points.Count == 0)
            {
                return null;
            }

            anchor = new Point(points.Min(p => p.X), points.Min(p => p.Y));
            title = Ui.Notes_SceneNote;
            if (chapter.SceneNotes.FirstOrDefault(n => n.SceneId == sceneId) is { Additional.Length: > 0 } note)
            {
                int number = target.MemoId is null ? 1 : 2 + note.Additional.ToList().FindIndex(m => m.Id == target.MemoId);
                title += " " + number;
            }

            title += " · " + (ChapterSceneNotes.NameOf(chapter.SceneNotes, sceneId) ?? sceneId);
            body = ChapterSceneNotes.MemoText(chapter.SceneNotes, sceneId, target.MemoId) ?? "";
        }
        else
        {
            if (file.Nodes.FirstOrDefault(n => n.Id == target.Id) is not DialogueNode card ||
                EpisodeNaming.EpisodeFor(chapter, card) is not { HasNoteCard: true } episode)
            {
                return null;
            }

            sceneId = episode.SceneId;
            episodeId = episode.EpisodeId;
            anchor = Position(card);
            title = Ui.Notes_EpisodeDirection + " · " + episode.ShownTitle;
            body = episode.Memo ?? "";
        }

        string key = $"pin:{file.Id}:{target.Scope}:{target.Id}" + (target.MemoId is null ? "" : ":" + target.MemoId);
        var item = new BoardItem(key, BoardItemKind.Note, title, body,
            pin.Tone, Math.Clamp(anchor.X + pin.OffsetX, 0, BoardSize.Maximum - pin.Width),
            Math.Clamp(anchor.Y + pin.OffsetY, 0, BoardSize.Maximum - pin.Height), pin.Width, pin.Height, [])
        {
            AccentColor = pin.AccentColor
        };
        return new PinView(pin, sceneId, episodeId, anchor, item);
    }

    private IEnumerable<PinView> VisiblePins(StoryFile file)
    {
        if (_session is null || _hideBoardItems || !_session.ExpandedFileIds.Contains(file.Id))
        {
            yield break;
        }

        foreach (NotePin pin in file.NotePins)
        {
            if (pin.Visible && ResolvePin(file, pin) is { } view &&
                !_session.CollapsedScenes.Contains(new GraphSceneKey(file.Id, view.SceneId)))
            {
                yield return view;
            }
        }
    }

    private void FollowPins()
    {
        if (_session is null || _itemVisuals.Count == 0)
        {
            return;
        }

        foreach (PinView view in _session.Project.Files.SelectMany(VisiblePins))
        {
            if (_itemVisuals.TryGetValue(view.Item.Id, out Grid? visual))
            {
                SetBounds(visual, view.Item);
            }
        }
    }

    internal void ToggleNotePin(StoryFile file, NoteTarget target)
    {
        if (_session is null)
        {
            return;
        }

        var previous = file.NotePins.Find(pin => pin.Target == target);
        if (previous is { Visible: true })
        {
            _session.Editor.SetNotePin(file.Id, previous with { Visible = false });
            return;
        }

        bool scene = target.Scope == NoteScope.Scene;
        var pin = previous is null
            ? new NotePin(target, 0, 0, scene ? 380 : 320, 142, scene ? BoardTone.Blue : BoardTone.Green)
            : previous with { Visible = true };
        if (ResolvePin(file, pin) is not { } view)
        {
            return;
        }

        _hideBoardItems = false;
        _session.SetFileExpanded(file.Id, true);
        _session.SetSceneCollapsed(file.Id, view.SceneId, false);
        if (previous is null)
        {
            pin = PlacePin(file, view);
        }

        _session.Editor.SetNotePin(file.Id, pin);
        if (ResolvePin(file, pin) is { } shown)
        {
            var rect = ItemBounds(shown.Item);
            var viewport = new Rect(GraphScroll.Offset.X / _zoom, GraphScroll.Offset.Y / _zoom,
                GraphScroll.Viewport.Width / _zoom, GraphScroll.Viewport.Height / _zoom);
            if (_zoom < 0.4 || !viewport.Contains(rect))
            {
                // 가까운 에피소드는 지시와 함께 읽는다. 멀리 옮긴 메모까지 억지로 축소하지 않는다.
                if (shown.EpisodeId is not null && FindCard(target.Id) is { } owner)
                {
                    Rect both = rect.Union(new Rect(shown.Anchor, new Size(owner.Visual.Width, CardHeightOf(owner))));
                    if ((both.Width + 104) * 0.65 <= GraphScroll.Viewport.Width &&
                        (both.Height + 104) * 0.65 <= GraphScroll.Viewport.Height)
                    {
                        rect = both;
                    }
                }

                FitRect(rect.Inflate(52));
            }
        }
    }

    // 처음 펼칠 때만 주변 빈자리를 찾는다. 이후에는 카드와의 거리를 작가가 정한다.
    private NotePin PlacePin(StoryFile file, PinView view)
    {
        var pin = view.Pin;
        Rect CardRect(StoryNode node) => new(node.Layout.X, node.Layout.Y, BoardSize.CardWidthOf(node),
            FindCard(node.Id) is { } card ? Math.Max(CardHeightOf(card), BoardSize.CardHeightOf(node)) : BoardSize.CardHeightOf(node));
        var files = _session!.Project.Files.Where(board => _session.ExpandedFileIds.Contains(board.Id)).ToList();
        var occupied = files.SelectMany(board => board.Nodes.Select(CardRect)
            .Concat(board.BoardItems.Select(ItemBounds))
            .Concat(VisiblePins(board).Select(p => ItemBounds(p.Item)))).ToList();
        // 선택지 칸은 카드의 바깥에 달린다. 점과 문구, 진행선과 분기선도 첫 배치에서 피한다.
        foreach (var visual in _railVisuals.Concat(_edges.Select(edge => edge.Path)))
        {
            if (visual is Avalonia.Controls.Shapes.Path { Data: { } geometry })
            {
                occupied.Add(geometry.Bounds);
            }
            else if (double.IsFinite(Canvas.GetLeft(visual)) && double.IsFinite(Canvas.GetTop(visual)))
            {
                occupied.Add(new Rect(new Point(Canvas.GetLeft(visual), Canvas.GetTop(visual)), visual.DesiredSize));
            }
        }

        var origin = view.Anchor;
        var owner = view.EpisodeId is null ? new Rect(origin, new Size(BoardSize.CardWidth, BoardSize.CardHeight))
            : CardRect(file.Nodes.First(node => node.Id == pin.Target.Id));
        var above = new Point(origin.X, origin.Y - pin.Height - 52);
        var right = new Point(owner.Right + 64, origin.Y);
        var left = new Point(origin.X - pin.Width - 48, origin.Y);
        var below = new Point(origin.X, owner.Bottom + 56);
        Point[] candidates = view.EpisodeId is null ? [above, left, right, below] : [right, left, above, below];
        var nearby = occupied.Where(r => r.Right >= origin.X - 24 && r.Left <= origin.X + pin.Width + 24)
            .SelectMany(r => new[] { new Point(origin.X, r.Bottom + 48), new Point(origin.X, r.Top - pin.Height - 48) })
            .OrderBy(at => Math.Abs(at.Y - origin.Y));
        foreach (var at in candidates.Concat(nearby))
        {
            var rect = new Rect(at, new Size(pin.Width, pin.Height));
            if (rect.X >= 0 && rect.Y >= 0 && rect.Right <= BoardSize.Maximum && rect.Bottom <= BoardSize.Maximum &&
                !occupied.Any(r => r.Inflate(24).Intersects(rect)))
            {
                return pin with { OffsetX = at.X - origin.X, OffsetY = at.Y - origin.Y };
            }
        }

        return pin with { OffsetX = right.X - origin.X };
    }

    private StoryFile? PrepareScene(string chapterId, string sceneId)
    {
        if (_session is null) return null;
        ReleaseWritingFocus();
        AreaPicked?.Invoke(new HierarchyPick(HierarchyKind.Scene, chapterId, SceneId: sceneId));
        if (EpisodeNaming.BoardOf(_session.Project, chapterId) is not { } file) return null;
        _hideBoardItems = false;
        _session.SetFileExpanded(file.Id, true);
        _session.SetSceneCollapsed(file.Id, sceneId, false);
        return file;
    }

    internal void AddSceneMemo(string chapterId, string sceneId, bool additional = false)
    {
        if (PrepareScene(chapterId, sceneId) is not { } file || _session is null) return;
        var target = new NoteTarget(NoteScope.Scene, sceneId);
        var note = _session.Editor.FindChapter(chapterId)?.SceneNotes.Find(n => n.SceneId == sceneId);
        _session.Editor.Batch(() =>
        {
            if (additional || !string.IsNullOrWhiteSpace(note?.Text) || note?.Additional.Length > 0 ||
                file.NotePins.Any(pin => pin.Target == target))
            {
                target = _session.Editor.AddSceneMemo(chapterId, sceneId);
            }

            ToggleNotePin(file, target);
        });
    }

    internal void AddSceneGroup(string chapterId, string sceneId)
    {
        if (PrepareScene(chapterId, sceneId) is not { } file || _session is null) return;
        var size = new NotePin(new NoteTarget(NoteScope.Scene, sceneId), 0, 0, 460, 256, BoardTone.Blue);
        if (ResolvePin(file, size) is not { } origin ||
            ResolvePin(file, PlacePin(file, origin)) is not { Item: var box }) return;

        int number = 1;
        string name;
        do
        {
            name = string.Format(Ui.Notes_NewGroup, number++);
        }
        while (file.BoardItems.Any(item => item.SceneId == sceneId && item.Title == name));

        var group = _session.Editor.AddBoardItem(file.Id, BoardItemKind.Frame, name, "", box.Tone,
            box.X, box.Y, box.Width, box.Height, sceneId: sceneId);
        PickItem(file, group, null);
        var view = new Rect(GraphScroll.Offset.X / _zoom, GraphScroll.Offset.Y / _zoom,
            GraphScroll.Viewport.Width / _zoom, GraphScroll.Viewport.Height / _zoom);
        if (!view.Contains(ItemBounds(group))) CenterOn(ItemBounds(group).Center);
    }

    internal void FitPin(StoryFile file, NotePin pin)
    {
        if (ResolvePin(file, pin) is { } view) FitBoardText(file, view.Item, pin);
    }
}
