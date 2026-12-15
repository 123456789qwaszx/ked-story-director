using Avalonia.Controls;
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
        var groups = _session.Project.Files.SelectMany(f => f.BoardItems)
            .Where(i => i.Kind == BoardItemKind.Frame && _itemVisuals.ContainsKey(i.Id))
            .Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var note = GraphCanvas.Children.OfType<Grid>().FirstOrDefault(control =>
            control.Tag is string id && !groups.Contains(id) && _itemVisuals.GetValueOrDefault(id) == control);
        _cards.Insert(index, BuildCard(added, note is null ? null : GraphCanvas.Children.IndexOf(note)));

        // 새 선택지 칸도 기존 묶음과 같은 방식으로 등록해야 이후 연결·이동·높이 변경을 따라간다.
        var board = RailBoardOf(added.FileId);
        int first = _railVisuals.Count;
        RecordRailGroup(new RailOrigin.FromCard(added.FileId, episode.EpisodeId),
            board.DepsFrom(added.NodeId, episode.EpisodeId), RailAnchors(),
            () => DrawRailsFromCard(board, episode.EpisodeId, new(StringComparer.Ordinal)));
        for (int i = first; i < _railVisuals.Count; i++)
            GraphCanvas.Children.Insert(_frames.Count + groups.Count + i, _railVisuals[i]);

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
