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

    private Point CardPosition(StoryNode node) => _dragPositions.TryGetValue(node.Id, out Point at)
        ? at : new Point(node.Layout.X, node.Layout.Y);

    private Point? SceneAnchor(StoryFile file, ChapterDocument chapter, string sceneId)
    {
        var ids = chapter.Episodes.Where(ep => ep.SceneId == sceneId).Select(ep => ep.EpisodeId).ToHashSet();
        Point? anchor = null;
        foreach (var card in file.Nodes.OfType<DialogueNode>())
        {
            if (card.IsBranchCard || !ids.Contains(EpisodeNaming.EpisodeIdOf(card))) continue;
            var point = CardPosition(card);
            anchor = anchor is { } prior ? new Point(Math.Min(prior.X, point.X), Math.Min(prior.Y, point.Y)) : point;
        }

        return anchor;
    }

    private static Point ClampToBoard(Point at, Size size) => new(
        Math.Clamp(at.X, 0, BoardSize.Maximum - size.Width),
        Math.Clamp(at.Y, 0, BoardSize.Maximum - size.Height));

    private PinView? ResolvePin(StoryFile file, NotePin pin)
    {
        if (_session is null)
        {
            return null;
        }

        ChapterDocument chapter = EpisodeNaming.ChapterOfBoard(_session.Project, file);
        NoteTarget target = pin.Target;
        string sceneId, title, body;
        string? episodeId = null;
        Point anchor;
        if (target.Scope == NoteScope.Scene)
        {
            sceneId = target.Id;
            if (SceneAnchor(file, chapter, sceneId) is not { } corner) return null;
            anchor = corner;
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
            anchor = CardPosition(card);
            title = Ui.Notes_EpisodeDirection + " · " + episode.ShownTitle;
            body = episode.Memo ?? "";
        }

        string key = $"pin:{file.Id}:{target.Scope}:{target.Id}" + (target.MemoId is null ? "" : ":" + target.MemoId);
        var at = ClampToBoard(anchor + new Vector(pin.OffsetX, pin.OffsetY), new Size(pin.Width, pin.Height));
        var item = new BoardItem(key, BoardItemKind.Note, title, body, pin.Tone, at.X, at.Y, pin.Width, pin.Height, [])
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
            if (ItemRoot(view.Item.Id) is { } visual)
            {
                SetBounds(visual, view.Item);
            }
        }
    }

    private Rect BoardViewport => new(GraphScroll.Offset.X / _zoom, GraphScroll.Offset.Y / _zoom,
        GraphScroll.Viewport.Width / _zoom, GraphScroll.Viewport.Height / _zoom);

    internal void ToggleNotePin(StoryFile file, NoteTarget target, bool reveal = true)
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
            var episode = view.EpisodeId is null ? null : file.Nodes.First(node => node.Id == target.Id);
            var offset = FindFreePosition(view.Anchor, new Size(pin.Width, pin.Height), episode, preferVisible: !reveal) - view.Anchor;
            pin = pin with { OffsetX = offset.X, OffsetY = offset.Y };
        }

        _session.Editor.SetNotePin(file.Id, pin);
        if (reveal && ResolvePin(file, pin) is { } shown)
        {
            var rect = ItemBounds(shown.Item);
            if (_zoom < 0.4 || !BoardViewport.Contains(rect))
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
    private Point FindFreePosition(Point origin, Size size, StoryNode? episode = null, bool preferVisible = false)
    {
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

        var owner = episode is null ? new Rect(origin, new Size(BoardSize.CardWidth, BoardSize.CardHeight)) : CardRect(episode);
        var above = new Point(origin.X, origin.Y - size.Height - 52);
        var right = new Point(owner.Right + 64, origin.Y);
        var left = new Point(origin.X - size.Width - 48, origin.Y);
        var below = new Point(origin.X, owner.Bottom + 56);
        Point[] candidates = episode is null ? [above, left, right, below] : [right, left, above, below];
        var nearby = occupied.Where(r => r.Right >= origin.X - 24 && r.Left <= origin.X + size.Width + 24)
            .SelectMany(r => new[] { new Point(origin.X, r.Bottom + 48), new Point(origin.X, r.Top - size.Height - 48) })
            .OrderBy(at => Math.Abs(at.Y - origin.Y));
        // 새 메모는 현재 화면 안에서 먼저 찾는다. 자리가 없으면 원래의 가장 가까운 빈 곳을 쓴다.
        var viewport = BoardViewport;
        Point? fallback = null;
        foreach (var at in candidates.Concat(nearby))
        {
            var rect = new Rect(at, size);
            if (fallback is not null && !viewport.Contains(rect)) continue;
            if (rect.X >= 0 && rect.Y >= 0 && rect.Right <= BoardSize.Maximum && rect.Bottom <= BoardSize.Maximum &&
                !occupied.Any(r => r.Inflate(24).Intersects(rect)))
            {
                if (!preferVisible || viewport.Contains(rect)) return at;
                fallback ??= at;
            }
        }

        return fallback ?? right;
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

            // 추가는 화면을 유지한다. 인스펙터의 명시적인 「판에 표시」만 메모를 찾아간다.
            ToggleNotePin(file, target, reveal: false);
        });
    }

    internal void AddSceneGroup(string chapterId, string sceneId)
    {
        if (PrepareScene(chapterId, sceneId) is not { } file || _session is null) return;
        var chapter = EpisodeNaming.ChapterOfBoard(_session.Project, file);
        if (SceneAnchor(file, chapter, sceneId) is not { } origin) return;
        var size = new Size(460, 256);
        var at = ClampToBoard(FindFreePosition(origin, size), size);

        int number = 1;
        string name;
        do
        {
            name = string.Format(Ui.Notes_NewGroup, number++);
        }
        while (file.BoardItems.Any(item => item.SceneId == sceneId && item.Title == name));

        var group = _session.Editor.AddBoardItem(file.Id, BoardItemKind.Frame, name, "", BoardTone.Blue,
            at.X, at.Y, size.Width, size.Height, sceneId: sceneId);
        PickItem(file, group, null);
        if (!BoardViewport.Contains(ItemBounds(group))) CenterOn(ItemBounds(group).Center);
    }

    internal void FitPin(StoryFile file, NotePin pin)
    {
        if (ResolvePin(file, pin) is { } view) FitBoardText(file, view.Item, pin);
    }
}
