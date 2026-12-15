using Avalonia;
using Avalonia.Controls;
using Vn.App.Strings;
using Vn.Authoring.Chapters;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;

namespace Vn.App.Views;

public partial class GraphEditorView
{
    // 하이어아키와 판의 추가 명령만 이 경로를 쓴다. 챕터와 첫 장면을 함께 만드는 중첩 묶음도 한 번만 알린다.
    internal bool AddingEpisode { get; private set; }

    internal void BatchEpisodeAddition(Action add)
    {
        bool outer = AddingEpisode;
        AddingEpisode = true;
        try
        {
            _session!.Editor.Batch(add);
        }
        finally
        {
            AddingEpisode = outer;
        }
    }

    /// <summary>
    /// 누른 자리(카드의 왼위)에 에피소드 카드를 세운다 — <paramref name="sceneId"/>의 장면에, 없으면 새 장면(「새 장면」)과 함께. 카드 · 장면 이름이 한 되돌리기
    /// 칸이고(<see cref="AddEpisodeCard"/>와 같은 명령), 세운 카드를 고른다.
    /// </summary>
    private void AddEpisodeAt(string chapterId, string? sceneId, Point at)
    {
        if (_session?.Editor.FindChapter(chapterId) is not { } chapter ||
            EpisodeNaming.BoardOf(_session.Project, chapterId) is not { } board)
        {
            return;
        }

        var made = CreateEpisodeCard(chapter, board, sceneId, ClampNodeX(at.X), ClampNodeY(at.Y));
        _session.Select(made.Card.Id);
        _session.SetStatus(made.SceneMade is not null
            ? string.Format(Ui.Board_CreatedSceneAndAddedEpisode, NewNames.Scene)
            : string.Format(Ui.Board_AddedEpisodeToSceneWhere, (ChapterSceneNotes.NameOf(chapter.SceneNotes, sceneId!) is { Length: > 0 } named ? named : sceneId)));
    }

    /// <summary>
    /// 새 챕터의 첫 장면 · 첫 에피소드(2026-11-18 소유자 — 「새로운 챕터를 만들 때, 1개의 장면과 1개의 에피소드는 같이」) — 셸의 「챕터 추가」가 챕터와
    /// 같은 되돌리기 칸 안에서 부른다. 카드는 판 우클릭이면 누른 자리, 아니면 판의 모든 카드 오른쪽(<see cref="NewChapterSpot"/>)에 선다.
    /// </summary>
    internal void AddFirstEpisode(string chapterId, Point? at)
    {
        if (_session?.Editor.FindChapter(chapterId) is not { } chapter ||
            EpisodeNaming.BoardOf(_session.Project, chapterId) is not { } board)
        {
            return;
        }

        // 누른 자리가 카드의 왼위다(2026-12-04 소유자 — 「우클릭 한 곳이 아니라 그것보다 조금 왼쪽에 생성되는 게 불편함」 · ⛔ 그 전에는 카드 폭의 반만큼
        // 왼쪽 · 20 위에 섰다).
        (double x, double y) = at is { } point
            ? (ClampNodeX(point.X), ClampNodeY(point.Y))
            : NewChapterSpot();

        var made = CreateEpisodeCard(chapter, board, sceneId: null, x, y);
        if (at is null) AvoidBoardItems(made.Card);
    }

    /// <summary>새 챕터의 첫 카드가 설 자리 — 판의 모든 카드와 보이는 그룹·메모 오른쪽, 맨 위 카드와 같은 높이. 챕터들은 한 판에 서므로 겹치지 않게 비켜 선다.</summary>
    private (double X, double Y) NewChapterSpot()
    {
        List<DialogueNode> cards = _session!.Project.Files.SelectMany(file => file.Nodes).OfType<DialogueNode>().ToList();

        if (cards.Count == 0)
        {
            return (ClampNodeX(NewChapterGap / 2), ClampNodeY(NewChapterGap / 2));
        }

        double right = cards.Max(card => card.Layout.X + (card.Layout.Width ?? CardWidth));
        foreach (var item in ShownItems())
        {
            right = Math.Max(right, item.Bounds.Right);
        }

        return (ClampNodeX(right + NewChapterGap), ClampNodeY(cards.Min(card => card.Layout.Y)));
    }

    /// <summary>새 챕터가 앞 챕터들의 카드에서 비켜 서는 거리 — 챕터 · 장면 테두리와 이름표가 들어가고도 남는다.</summary>
    private const double NewChapterGap = 240;

    /// <summary>
    /// 그 자리에 에피소드 카드를 세운다 — <paramref name="sceneId"/>의 장면에, 없으면 새 장면(「새 장면」)과 함께. 카드 · 장면 이름이 한 되돌리기
    /// 칸이다([＋ 에피소드]와 같은 명령). 고르지는 않는다 — 부른 쪽이 정한다.
    /// </summary>
    private (DialogueNode Card, string? SceneMade) CreateEpisodeCard(
        ChapterDocument chapter, StoryFile board, string? sceneId, double x, double y)
    {
        var editor = _session!.Editor;
        string? sceneMade = null;
        DialogueNode? created = null;

        BatchEpisodeAddition(() =>
        {
            string scene = sceneId ?? (sceneMade = NewNames.NextSceneId(chapter));
            created = editor.AddDialogueNode(board.Id, scene, x, y, title: NewNames.Episode);

            if (sceneMade is not null)
            {
                editor.SetSceneName(chapter.ChapterId, sceneMade, NewNames.Scene);
            }
        });

        return (created!, sceneMade);
    }

    /// <summary>
    /// <b>[＋ 에피소드]</b> — 에피소드는 늘 챕터와 장면에 속한다(2026-11-17 소유자 · scene-required E1).
    /// 챕터는 지금 판(활성 판)의 챕터다 — 활성 판이 없으면(챕터가 하나도 없을 때) 단추가 꺼져 있다(<see cref="Rebuild"/>). 첫 챕터는 판
    /// 한가운데 [＋ 첫 챕터 만들기]나 「챕터 추가」로 세운다(first-chapter F1).
    /// 장면은 고른 장면(인스펙터에 장면 요약이 서 있다) → 고른 카드의 장면(분기 카드면 그 집의 장면) → <b>새 장면</b> 차례로 정한다(빈
    /// 챕터도). 이미 있는 장면이면 그 장면 테두리 옆에(접은 장면이면 보고 있는 곳에), 새 장면이면 보고 있는 화면 가운데에 선다. 장면 ·
    /// 카드가 되돌리기 한 칸이다.
    /// </summary>
    private void AddEpisodeCard()
    {
        if (_session is null)
        {
            return;
        }

        string? failure = null;
        string? chapterMade = null;
        string? sceneMade = null;
        string? sceneName = null;
        DialogueNode? created = null;

        BatchEpisodeAddition(() =>
        {
            if (TargetChapter(out failure, out chapterMade) is not { } chapter ||
                EpisodeNaming.BoardOf(_session.Project, chapter.ChapterId) is not { } board)
            {
                return;
            }

            string? sceneId = SceneForNewCard(chapter, board);
            var (x, y) = sceneId is not null && PlaceBesideScene(board.Id, sceneId) is { } beside
                ? beside
                : ViewportSpot(board);

            (created, sceneMade) = CreateEpisodeCard(chapter, board, sceneId, x, y);
            AvoidBoardItems(created);
            string owner = sceneId ?? sceneMade!;
            sceneName = ChapterSceneNotes.NameOf(chapter.SceneNotes, owner) ?? owner;
        });

        if (created is null)
        {
            _session.SetStatus(failure ?? Ui.Board_CouldnTFindChapterTo);
            return;
        }

        _session.Select(created.Id);
        _session.SetStatus(
            chapterMade is not null
                ? string.Format(Ui.Board_CreatedChapterAndSceneAnd, NewNames.Chapter, NewNames.Scene)
                : sceneMade is not null
                    ? string.Format(Ui.Board_CreatedSceneAndAddedEpisode2, NewNames.Scene)
                    : string.Format(Ui.Board_AddedEpisodeToScene, sceneName));
    }

    // 장면을 고르지 않았거나 접어 두었으면 보는 곳 가운데에 놓고, 연속 생성은 계단으로 비킨다.
    private (double X, double Y) ViewportSpot(StoryFile board)
    {
        double stagger = (board.Nodes.Count % 5) * 26;
        return (
            ClampNodeX(((GraphScroll.Offset.X + GraphScroll.Viewport.Width / 2) / _zoom) - CardDefaults.Width / 2 + stagger),
            ClampNodeY(((GraphScroll.Offset.Y + GraphScroll.Viewport.Height / 2) / _zoom) - 90 + stagger));
    }

    /// <summary>
    /// 새 카드가 설 챕터 — 지금 판의 챕터, 아니면 첫 챕터. 챕터가 하나도 없으면 「새 챕터」를 세운다(<paramref name="chapterMade"/>).
    /// </summary>
    private ChapterDocument? TargetChapter(out string? failure, out string? chapterMade)
    {
        failure = null;
        chapterMade = null;

        if (_session!.ActiveFile is { } active)
        {
            return EpisodeNaming.ChapterOfBoard(_session.Project, active);
        }

        if (_session.Project.Chapters.FirstOrDefault() is { } first)
        {
            _session.SelectFile(_session.EnsureChapterBoard(first.ChapterId));
            return first;
        }

        (string? chapterId, string? refused) = _session.CreateNamedChapter(NewNames.Chapter);
        failure = refused;
        chapterMade = chapterId;

        return chapterId is null ? null : _session.Editor.FindChapter(chapterId);
    }

    /// <summary>
    /// 이미 있는 장면 가운데 새 카드가 들 곳 — 고른 장면, 아니면 고른 카드의 장면(분기 카드면 그 집의 장면). 없으면 null(새 장면을 세운다).
    /// </summary>
    private string? SceneForNewCard(ChapterDocument chapter, StoryFile board)
    {
        if (NewNodeScene is { } target &&
            string.Equals(target.ChapterId, chapter.ChapterId, StringComparison.Ordinal) &&
            chapter.Episodes.Any(episode => string.Equals(episode.SceneId, target.SceneId, StringComparison.Ordinal)))
        {
            return target.SceneId;
        }

        if (_session!.SelectedNode is not DialogueNode selected ||
            !board.Nodes.Contains(selected))
        {
            return null;
        }

        string? episodeId = selected.IsBranchCard
            ? ChapterBranchCards.HomesOf(_session.Project, chapter.ChapterId)
                .FirstOrDefault(home => home.Card.Id == selected.Id)?.EpisodeId
            : EpisodeNaming.EpisodeFor(chapter, selected)?.EpisodeId;

        return episodeId is null
            ? null
            : chapter.Episodes.FirstOrDefault(episode => string.Equals(episode.EpisodeId, episodeId, StringComparison.Ordinal))?.SceneId;
    }

    /// <summary>
    /// 장면에 세울 새 카드의 자리 — 그 장면 테두리의 오른쪽 옆, 위를 맞춰. 다른 카드와 겹치면 아래로 비킨다. 테두리가 없으면
    /// (접은 장면) null — 보고 있는 곳에 세운다.
    /// </summary>
    private (double X, double Y)? PlaceBesideScene(string fileId, string sceneId)
    {
        if (_sceneAreas.FirstOrDefault(item =>
                string.Equals(item.FileId, fileId, StringComparison.Ordinal) &&
                string.Equals(item.SceneId, sceneId, StringComparison.Ordinal)) is not { SceneId: not null } found)
        {
            return null;
        }

        // 테두리는 카드에서 SceneFramePad만큼 나와 있다 — 새 카드가 들어가면 테두리가 그만큼 넓어진다.
        double x = found.Area.Right - SceneFramePad.Right + 40;
        double y = found.Area.Y + SceneFramePad.Top;
        List<Rect> taken = _cards
            .Select(card => new Rect(Canvas.GetLeft(card.Visual), Canvas.GetTop(card.Visual), card.Visual.Width, CardHeightOf(card)))
            .ToList();

        for (int attempt = 0; attempt < 40; attempt++)
        {
            var wanted = new Rect(x - 20, y - 20, CardDefaults.Width + 40, CardDefaults.WritingHeight + 112);

            if (!taken.Any(wanted.Intersects))
            {
                break;
            }

            y += 60;
        }

        return (ClampNodeX(x), ClampNodeY(y));
    }

    // 줄의 ＋ 메뉴에서만 사용한다. 분기점을 직접 끌어 놓을 때는 여전히 놓은 자리가 기준이다.
    internal DialogueNode AddLineBranch(string nodeId, string lineId)
    {
        var editor = _session!.Editor;
        if (FindCard(nodeId) is not { } card || !IsVisible)
            return editor.AddBranchMarker(nodeId, lineId);

        var source = new Rect(Canvas.GetLeft(card.Visual), Canvas.GetTop(card.Visual), card.Visual.Width, CardHeightOf(card));
        double lineY = source.Top + (LineMetricsOf(card)?.Anchor(lineId).Y ?? InputHeight);
        var size = new Size(CardDefaults.Width, HeaderHeight + 2 * (CardPadding + CardBorder) + WritingBoxGap + CardDefaults.WritingHeight);
        var items = _itemVisuals.Values.Select(v => v.Source.Item)
            .Where(item => item.Kind != BoardItemKind.Frame || !ItemBounds(item).Intersects(source)).Select(ItemBounds);
        var occupied = VisibleCardBounds().Select(c => c.Bounds).Concat(items).Concat(_proxies.Select(ProxyRect));
        var limits = new Rect(new Point(Math.Min(source.X, BoardLeftFloor), Math.Min(source.Y, BoardTopFloor)),
            new Point(BoardSize.Maximum, BoardSize.Maximum));
        if (BoardPlacement.BranchSpot(source, lineY - InputHeight, size, occupied, limits) is not { } at)
            return editor.AddBranchMarker(nodeId, lineId);

        var branch = editor.AddBranchMarker(nodeId, lineId, name: null, position: (at.X, at.Y));
        // 배율은 유지한다. 화면이 좁으면 분기 전체보다 양 끝의 연결점을 함께 보여 주는 것이 우선이다.
        var view = BoardViewport;
        if (view.Intersects(source))
        {
            var header = new Rect(at, new Size(size.Width, HeaderHeight + 2 * CardPadding)).Inflate(12);
            static double Shift(double start, double end, double min, double max, double anchor)
            {
                double delta = start < min ? start - min : end > max ? end - max : 0;
                return Math.Clamp(delta, Math.Min(0, anchor - max), Math.Max(0, anchor - min));
            }
            double dx = Shift(header.Left, header.Right, view.Left, view.Right,
                at.X < source.X ? source.Left + 48 : source.Right - 48);
            double dy = Shift(header.Top, header.Bottom, view.Top, view.Bottom, lineY);
            if (dx != 0 || dy != 0) GraphScroll.Offset += new Vector(dx * _zoom, dy * _zoom);
        }

        return branch;
    }

    // 자동으로 자리를 정할 때만 생성 묶음 안에서 호출한다. 우클릭한 자리와 기존 카드는 그대로 둔다.
    internal void AvoidBoardItems(DialogueNode created)
    {
        if (_itemVisuals.Count == 0) return;

        var wanted = new Rect(created.Layout.X, created.Layout.Y,
            BoardSize.CardWidthOf(created), BoardSize.CardHeightOf(created));
        var items = _itemVisuals.Values.Select(view => ItemBounds(view.Source.Item));
        if (!items.Any(wanted.Inflate(SceneFramePad).Intersects)) return;

        // 추가 알림 전이므로 판에는 기존 카드와 메모만 있다. 자리를 피하다가 다른 카드나 접힌 장면을 덮지 않는다.
        var occupied = items.Concat(VisibleCardBounds().Select(card => card.Bounds)).Concat(_proxies.Select(ProxyRect));
        var limits = new Rect(new Point(Math.Min(wanted.X, BoardLeftFloor), Math.Min(wanted.Y, BoardTopFloor)),
            new Point(BoardSize.Maximum, BoardSize.Maximum));
        var at = BoardPlacement.FreeCardSpot(wanted, occupied, limits);
        _session!.Editor.MoveNode(created.Id, at.X, at.Y);
    }

    // 독립된 새 장면 하나라면 기존 선택지와 연결선은 제자리에 둔다. 접힌 판, 연결이나
    // 다른 카드가 바뀐 경우, 선을 편집 중인 경우는 전체 다시 그리기에 맡긴다.
    internal bool TryAppendScene()
    {
        if (!AddingEpisode || _session is null || _projection is null || _cards.Count == 0 ||
            _cardsGeneration != _session.ProjectGeneration || _selectedEdge is not null ||
            _selectedRail is not null || _finishSlot is not null || _finishInline is not null)
        {
            return false;
        }

        var fresh = GraphProjectionBuilder.Build(_session.Project, _session.ExpandedFileIds, _session.CollapsedScenes);
        if (fresh.Items.Count != _projection.Items.Count + 1) return false;

        var known = _cards.Select(c => c.NodeId).ToHashSet(StringComparer.Ordinal);
        var added = fresh.Items.OfType<ExpandedNodeProjection>().FirstOrDefault(n => !known.Contains(n.NodeId));
        if (added is null ||
            _session.Project.FindNode(added.NodeId) is not DialogueNode { IsBranchCard: false } card ||
            _session.Project.FindFile(added.FileId) is not { } file ||
            _session.Editor.FindChapter(file.Name) is not { } chapter ||
            EpisodeNaming.EpisodeFor(chapter, card) is not { } episode ||
            chapter.Episodes.Any(e => e.SceneId == episode.SceneId && e.EpisodeId != episode.EpisodeId) ||
            chapter.Edges.Any(e => e.FromEpisodeId == episode.EpisodeId || e.ToEpisodeId == episode.EpisodeId))
        {
            return false;
        }

        var previous = new GraphProjection(fresh.Items.Where(item => !ReferenceEquals(item, added)).ToArray(), fresh.Connections);
        if (!SameBoard(_projection, previous, exceptNodeId: null, choiceLabels: false) ||
            KeepableCards(_projection).Count != _cards.Count)
        {
            return false;
        }

        AdoptProjection(fresh);
        ApplyBoardSize();
        RefreshChapterCombo();
        RefreshDeleteButton();
        KeptCardCount = _cards.Count;
        _sceneRootNodeIds.Add(added.NodeId);
        int index = fresh.Items.OfType<ExpandedNodeProjection>().TakeWhile(n => n != added).Count();

        // 기존 그룹은 연결선 아래, 메모는 카드 위에 둔다. 그대로인 메모 편집기까지 떼었다 붙이지 않는다.
        _cards.Insert(index, BuildCard(added, FirstNoteIndex()));

        // 새 선택지 칸도 기존 묶음과 같은 방식으로 등록해야 이후 연결·이동·높이 변경을 따라간다.
        var board = RailBoardOf(added.FileId);
        int first = _railVisuals.Count;
        RecordRailGroup(new RailOrigin.FromCard(added.FileId, episode.EpisodeId),
            board.DepsFrom(added.NodeId, episode.EpisodeId), RailAnchors(),
            () => DrawRailsFromCard(board, episode.EpisodeId, new(StringComparer.Ordinal)));
        int start = _frames.Count + GroupCount;
        for (int i = first; i < _railVisuals.Count; i++)
            GraphCanvas.Children.Insert(start + i, _railVisuals[i]);

        SettleRailsLater();
        _railReachChanged = false;   // 새 선택지의 폭은 이미 계산했다. 이 폭으로 처음부터 테두리를 그린다.
        DrawChapterFrames(followRails: true);
        HighlightSelection();
        RefreshMinimap();
        AddEpisodeButton.IsEnabled = _session.ActiveFileId is not null;
        _shownRevision = _session.Editor.Revision;
        return true;
    }
}
