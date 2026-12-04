using Avalonia.Controls;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.Authoring.Chapters;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.App.Views;

/// <summary>
/// <b>[대본] 판 자동 정렬 단추</b>(2026-12-04 소유자 — 「AI를 활용해서 대본을 작성하고 나면 모든 프로젝트와 장면이 하나로 겹쳐져있는데, 그것을 자동으로
/// 정렬하는 기능이 시급합니다」). 자리를 정하는 규칙은 <see cref="BoardArrange"/>이고, 이 화면은 <b>무엇을</b> 정렬할지 고른 것에서 읽고 카드가 판에서
/// 차지하는 크기(선택지 칸까지 — 그린 뒤에만 안다)를 재어 넘긴다.
///
/// 무엇을 정렬할지는 [삭제]처럼 <b>단추 이름</b>이 말한다(소유자가 고름 — 「단추 하나 · 고른 것만」): 하이어아키에서 여럿 골랐으면 그것들 → 판에서 카드 무리를
/// 골랐으면 그 카드들의 장면 → 카드 하나면 그 카드의 장면 → 챕터 · 장면을 골랐으면 그것 → 아무것도 안 골랐거나 프로젝트를 골랐으면 전체. 한 번의 변경이라
/// Ctrl+Z 한 번에 돌아온다.
/// </summary>
public partial class GraphEditorView
{
    /// <summary>자동 정렬이 다시 세울 것 — 단추 이름이 된다.</summary>
    private enum ArrangeTarget
    {
        Whole,
        Chapter,
        Scene,
        Several
    }

    /// <summary>지금 고른 것에서 정렬할 범위를 읽는다.</summary>
    private (BoardArrangeScope Scope, ArrangeTarget Target) ArrangeScopeNow()
    {
        if (_session is null)
        {
            return (BoardArrangeScope.Whole, ArrangeTarget.Whole);
        }

        StoryProject project = _session.Project;
        var chapters = new List<string>();
        var scenes = new List<(string ChapterId, string SceneId)>();

        void AddChapter(string chapterId)
        {
            if (!chapters.Contains(chapterId, StringComparer.Ordinal))
            {
                chapters.Add(chapterId);
            }
        }

        void AddScene((string ChapterId, string SceneId) scene)
        {
            if (!scenes.Contains(scene))
            {
                scenes.Add(scene);
            }
        }

        void AddCard(string? nodeId)
        {
            if (project.FindNode(nodeId) is DialogueNode card && BoardArrange.SceneOf(project, card) is { } scene)
            {
                AddScene(scene);
            }
        }

        if (Hierarchy.Selections.Count > 1)
        {
            if (Hierarchy.Selections.Any(pick => pick.Kind == HierarchyKind.Project))
            {
                return (BoardArrangeScope.Whole, ArrangeTarget.Whole);
            }

            foreach (HierarchyPick pick in Hierarchy.Selections)
            {
                switch (pick)
                {
                    case { Kind: HierarchyKind.Chapter, ChapterId: { } chapterId }:
                        AddChapter(chapterId);
                        break;

                    case { Kind: HierarchyKind.Scene or HierarchyKind.Episode or HierarchyKind.Branch, ChapterId: { } chapterId, SceneId: { } sceneId }:
                        AddScene((chapterId, sceneId));
                        break;

                    case { Kind: HierarchyKind.Episode or HierarchyKind.Branch }:
                        AddCard(pick.NodeId);
                        break;
                }
            }
        }
        else if (_multiSelected.Count > 1)
        {
            foreach (string nodeId in _multiSelected)
            {
                AddCard(nodeId);
            }
        }
        else if (_session.SelectedNode is DialogueNode card)
        {
            AddCard(card.Id);
        }
        else if (_summaryPick is { Kind: HierarchyKind.Chapter, ChapterId: { } chapterId })
        {
            AddChapter(chapterId);
        }
        else if (_summaryPick is { Kind: HierarchyKind.Scene, ChapterId: { } sceneChapterId, SceneId: { } sceneId })
        {
            AddScene((sceneChapterId, sceneId));
        }

        // 챕터째 고른 것에 든 장면은 따로 세지 않는다 — 챕터가 품는다.
        scenes.RemoveAll(scene => chapters.Contains(scene.ChapterId, StringComparer.Ordinal));

        if (chapters.Count == 0 && scenes.Count == 0)
        {
            return (BoardArrangeScope.Whole, ArrangeTarget.Whole);
        }

        ArrangeTarget target = chapters.Count + scenes.Count > 1 ? ArrangeTarget.Several
            : chapters.Count == 1 ? ArrangeTarget.Chapter
            : ArrangeTarget.Scene;

        return (new BoardArrangeScope(chapters, scenes), target);
    }

    /// <summary>단추 이름과 풍선 도움말을 지금 고른 것에 맞춘다 — 누르기 전에 무엇이 움직이는지 보인다.</summary>
    private void RefreshArrangeButton()
    {
        ArrangeTarget target = ArrangeScopeNow().Target;

        ArrangeButton.IsEnabled = _session is not null;
        ArrangeButton.Content = target switch
        {
            ArrangeTarget.Chapter => Ui.Board_ArrangeChapter,
            ArrangeTarget.Scene => Ui.Board_ArrangeScene,
            ArrangeTarget.Several => Ui.Board_ArrangePicked,
            _ => Ui.Board_ArrangeAll
        };
        ToolTip.SetTip(ArrangeButton, target switch
        {
            ArrangeTarget.Chapter => Ui.Board_ArrangeChapterTip,
            ArrangeTarget.Scene => Ui.Board_ArrangeSceneTip,
            ArrangeTarget.Several => Ui.Board_ArrangePickedTip,
            _ => Ui.Board_ArrangeAllTip
        });
    }

    /// <summary>단추를 잇는다 — 생성자가 한 번 부른다.</summary>
    private void WireArrange()
    {
        ArrangeButton.Click += (_, _) => UiGuard.Run(_session, Ui.Board_AutoArrange, ArrangeSelected);

        // 판에서 카드 무리를 고르는 길은 여럿이라 이름이 늦을 수 있다 — 포인터가 단추에 오를 때 다시 맞춘다.
        ArrangeButton.PointerEntered += (_, _) => RefreshArrangeButton();
    }

    /// <summary>고른 것을 다시 세운다 — 한 번의 변경(되돌리기 한 칸). 전체를 세웠으면 화면을 전체 보기로.</summary>
    private void ArrangeSelected()
    {
        if (_session is null)
        {
            return;
        }

        (BoardArrangeScope scope, ArrangeTarget target) = ArrangeScopeNow();
        Dictionary<string, (double Width, double Height)> measured = MeasuredFootprints();
        StoryProject project = _session.Project;

        BoardArrangePlan plan = BoardArrange.Plan(
            project,
            scope,
            (BoardLeftFloor + 20, BoardTopFloor + 20),
            card => measured.TryGetValue(card.Id, out (double Width, double Height) size) ? size : BoardArrange.DefaultFootprint(card));

        int moved = plan.Positions.Count(pair =>
            project.FindNode(pair.Key) is { } node && (node.Layout.X != pair.Value.X || node.Layout.Y != pair.Value.Y));

        _session.Editor.ArrangeBoard(plan);
        _session.SetStatus(moved == 0 ? Ui.Board_ArrangeNothingMoved : Plural.Format(Ui.Board_ArrangedCards, moved));

        if (target == ArrangeTarget.Whole && moved > 0)
        {
            // 다시 그린 카드의 자리가 화면에 선 뒤에 맞춘다.
            Dispatcher.UIThread.Post(() => UiGuard.Run(_session, Ui.Board_AutoArrange, FitAll), DispatcherPriority.Background);
        }
    }

    /// <summary>판에 그려진 카드마다 차지하는 폭 · 높이 — 카드와 그 아래 선택지 칸까지(테두리가 감싸는 자리와 같다 · <see cref="FrameRectOf"/>).</summary>
    private Dictionary<string, (double Width, double Height)> MeasuredFootprints()
    {
        var sizes = new Dictionary<string, (double Width, double Height)>(StringComparer.Ordinal);

        if (_projection is null)
        {
            return sizes;
        }

        foreach (ExpandedNodeProjection node in _projection.Items.OfType<ExpandedNodeProjection>())
        {
            if (FindCard(node.NodeId) is { } card)
            {
                Avalonia.Rect rect = FrameRectOf(node, card);
                sizes[node.NodeId] = (rect.Width, rect.Height);
            }
        }

        return sizes;
    }
}
