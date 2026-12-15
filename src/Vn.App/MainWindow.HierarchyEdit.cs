using Avalonia.Controls;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Text;
using Vn.App.Strings;
using Vn.Authoring.Strings;

namespace Vn.App;

/// <summary>
/// <b>하이어아키에서 고치기</b> — 우클릭 차림표(챕터 · 장면 · 에피소드 추가, 에피소드 지우기)와 두 번 눌러 이름 바꾸기, 에피소드를 다른
/// 장면 줄로 끌어 옮기기, 고른 챕터 · 장면을 [대본] 툴바의 [삭제]로 지우기. 두 탭의 하이어아키가 이 한 벌을 쓴다(고치는 것은 [대본] 탭뿐 — [구성] 탭 하이어아키는 읽기 전용이다).
///
/// 주의: 규칙은 여기 없다 — 만들기는 <c>ProjectEditor</c>, 지우기는 <see cref="EpisodeDeleter"/>, 개명은
/// <see cref="EpisodeRenamer"/> · <see cref="ChapterRenamer"/>. 이 자리는 <b>누른 줄이 무엇을 어디에 하자는지</b>를 풀고
/// 결과를 말한다.
/// </summary>
public partial class MainWindow
{
    private void OnHierarchyCommand(HierarchyCommand command, HierarchyRow row)
    {
        if (command == HierarchyCommand.AddChapter)
        {
            CreateChapterNow(at: null);
            return;
        }

        if (row.ChapterId is not { } chapterId ||
            _chapters.FirstOrDefault(entry => string.Equals(entry.ChapterId, chapterId, StringComparison.Ordinal))
                is not { } chapter)
        {
            return;
        }

        IReadOnlyList<ChapterScene> scenes = ChapterSceneGrouping.Of(chapter.Model);
        ChapterScene? scene = scenes.FirstOrDefault(item =>
            string.Equals(item.SceneId, row.SceneId, StringComparison.Ordinal));

        switch (command)
        {
            case HierarchyCommand.AddScene:
            {
                // 장면은 에피소드가 들어야 있다 — 새 장면은 첫 에피소드와 함께 선다.
                // 그 에피소드에 간선을 저절로 잇지 않는다 — 새 장면이 어디서 들어오는지는 사람이 잇는다.
                // 장면ID는 자동이고(작가는 보지 않는다) 이름은 「새 장면」이다 — 한 되돌리기 칸(display-names N2).
                CreateEpisode(chapter, NewNames.NextSceneId(_session.Editor.FindChapter(chapter.ChapterId)!), sceneName: NewNames.Scene);
                break;
            }

            case HierarchyCommand.AddSceneMemo when scene is not null:
                Graph.AddSceneMemo(chapterId, scene.SceneId);
                break;
            case HierarchyCommand.AddSceneGroup when scene is not null:
                Graph.AddSceneGroup(chapterId, scene.SceneId);
                break;

            // 장면 줄에서만 — 그 장면에 길 없이 선다(2026-11-18 소유자 · ⛔ 에피소드 줄에서 그 뒤에 「계속」 길로 잇던 것은 걷었다).
            case HierarchyCommand.AddEpisode when row.Kind == HierarchyKind.Scene && scene is not null:
                CreateEpisode(chapter, scene.SceneId);
                break;

            case HierarchyCommand.DeleteEpisode when row.EpisodeId is { } episodeId:
            {
                EpisodeDeleter.Result result = EpisodeDeleter.Delete(_session.Editor, chapterId, episodeId);
                _session.SetStatus(result.Ok ? result.Describe(episodeId) : result.Failure!);
                break;
            }
        }
    }

    /// <summary>
    /// [대본] 툴바의 [삭제]를 고른 챕터 · 장면에 눌렀다(2026-11-18 소유자 — ⛔ 하이어아키 차림표의 「챕터 지우기」 · 「장면 지우기」를 갈음한다). 단추
    /// 옆에 확인 칸이 선다. 에피소드 · 분기 카드는 단추가 스스로 지운다(<see cref="GraphEditorView"/>).
    /// </summary>
    private void OnDirectorRemoveRequested(HierarchyPick pick, Control anchor)
    {
        if (pick.ChapterId is not { } chapterId ||
            _chapters.FirstOrDefault(entry => string.Equals(entry.ChapterId, chapterId, StringComparison.Ordinal))
                is not { } chapter)
        {
            return;
        }

        if (pick.Kind == HierarchyKind.Chapter)
        {
            ConfirmChapterRemoval(anchor, chapterId);
        }
        else if (pick.Kind == HierarchyKind.Scene &&
                 ChapterSceneGrouping.Of(chapter.Model).FirstOrDefault(item =>
                     string.Equals(item.SceneId, pick.SceneId, StringComparison.Ordinal)) is { } scene)
        {
            ConfirmSceneRemoval(anchor, chapter, scene);
        }
    }

    /// <summary>
    /// 고른 장면을 지운다([삭제] → 「장면 삭제」) — 확인 한 번 뒤에 그 장면의 에피소드(카드 · 간선째)와 그 에피소드들이 부르던 분기 카드, 장면 항목
    /// (이름 · 메모)을 걷는다(<see cref="Vn.Authoring.Editing.ProjectEditor.RemoveScene"/> — 되돌리기 한 칸). 에피소드 여럿이 함께 사라지므로 챕터
    /// 지우기와 같이 묻는다. 분기 카드 수는 확인 문구에 미리 센다(<see cref="ChapterBranchCards.GoingWithScene"/>).
    /// </summary>
    private void ConfirmSceneRemoval(Control anchor, ChapterEntry chapter, ChapterScene scene)
    {
        string chapterId = chapter.ChapterId;
        string sceneId = scene.SceneId;
        int branchCards = ChapterBranchCards.GoingWithScene(_session.Project, chapterId, sceneId).Count;

        RemoveConfirmButton = ConfirmFlyout.Show(
            anchor,
            _session,
            string.Format(Ui.Confirm_DeleteScene, scene.DisplayName),
            Ui.Board_Delete,
            () =>
            {
                Vn.Authoring.Editing.ProjectEditor.RemovedScene removed = _session.Editor.RemoveScene(chapterId, sceneId);
                _session.SetStatus(removed.BranchCards > 0
                    ? Plural.Format(Ui.Side_DeletedSceneEpisodesBranchCards, scene.DisplayName, removed.Episodes, removed.BranchCards)
                    : Plural.Format(Ui.Side_DeletedSceneEpisodesUndoCtrl, scene.DisplayName, removed.Episodes));
                ForgetRemovedPick();
            },
            detail: branchCards > 0
                ? Plural.Format(Ui.Confirm_SceneTakesEpisodesAndBranches, scene.Episodes.Count, branchCards)
                : Plural.Format(Ui.Confirm_SceneTakesEpisodes, scene.Episodes.Count),
            closed: () => RemoveConfirmButton = null);
    }

    /// <summary>
    /// 지운 챕터 · 장면을 고른 채로 두지 않는다 — 인스펙터는 빈 안내로, [삭제]는 다시 「삭제」(꺼짐)로 돌아간다.
    /// </summary>
    private void ForgetRemovedPick()
    {
        _directorSummary = null;
        ShowSelectedNode();
    }

    /// <summary>
    /// 줄 이름 고치기 — [대본] 탭 하이어아키만 연다(보이는 이름만 고친다). [구성] 탭 하이어아키는 읽기 전용이고, ID는 [구성] 탭
    /// 인스펙터의 ID 칸에서 고친다(⛔ 2026-11-17 — ID로 세운 줄의 개명 갈래 · 「장면ID를 비워 장면 풀기」는 걷었다: 열리지 않는 길이었다).
    /// </summary>
    private void OnHierarchyRename(StoryHierarchy tree, HierarchyRow row, string name)
    {
        switch (row.Kind)
        {
            // [대본] 하이어아키의 에피소드 줄은 보이는 제목이다 — EpisodeId는 그대로 두고 제목만 고친다.
            case HierarchyKind.Episode when tree.ShowEpisodeTitles && row.ChapterId is { } chapterId && row.EpisodeId is { } episodeId:
                _session.Editor.UpdateEpisode(chapterId, episodeId, title: name);
                _session.SetStatus(name.Length == 0
                    ? string.Format(Ui.Side_ClearedTitleEpisodeIDIs, episodeId, Josa.이가(episodeId))
                    : string.Format(Ui.Side_RenamedTitleToEpisodeID, name, Josa.으로(name), episodeId, Josa.은는(episodeId)));
                break;

            // [대본] 탭은 이름만 고친다 — 챕터는 표시 이름, 장면은 장면 이름. ID는 그대로다(display-names N3).
            case HierarchyKind.Chapter when tree.ShowEpisodeTitles && row.ChapterId is { } chapterId:
                RenameChapter(chapterId, name);
                break;

            case HierarchyKind.Scene when tree.ShowEpisodeTitles && row.ChapterId is { } chapterId && row.SceneId is { } sceneId:
                RenameScene(chapterId, sceneId, name);
                break;
        }
    }

    /// <summary>챕터의 보이는 이름을 고친다 — 하이어아키 이름 칸과 [대본] 「조건 및 스탯」 탭 맨 위의 챕터 이름 칸이 이 한 벌을 쓴다. 비우면 챕터 ID가 보인다.</summary>
    /// <returns>이제 보이는 이름(비웠으면 챕터 ID).</returns>
    private string RenameChapter(string chapterId, string name)
    {
        _session.Editor.UpdateChapterDisplayName(chapterId, name);
        _session.SetStatus(name.Length == 0
            ? Ui.Side_ClearedChapterNameChapterID
            : string.Format(Ui.Side_RenamedChapterToUndoCtrl, name, Josa.으로(name)));
        return _session.Editor.FindChapter(chapterId)?.ShownName ?? chapterId;
    }

    /// <summary>장면 이름을 고친다 — 하이어아키 이름 칸과 [대본] 인스펙터 머리의 이름 칸이 이 한 벌을 쓴다. 비우면 장면 ID가 보인다.</summary>
    /// <returns>이제 보이는 이름(비웠으면 장면 ID).</returns>
    private string RenameScene(string chapterId, string sceneId, string name)
    {
        _session.Editor.SetSceneName(chapterId, sceneId, name);
        _session.SetStatus(name.Length == 0
            ? Ui.Side_ClearedSceneNameSceneID
            : string.Format(Ui.Side_RenamedSceneToScenesWith, name, Josa.으로(name)));
        return _session.Editor.FindChapter(chapterId) is { } chapter &&
               ChapterSceneNotes.NameOf(chapter.SceneNotes, sceneId) is { Length: > 0 } named
            ? named
            : sceneId;
    }

    /// <summary>
    /// 그 에피소드를 그 장면 줄로 옮기지 못하는 까닭 — 장면 입구가 둘이 되게 하는 선을 끊어도 입구가 둘인 이동(챕터 시작을 시작점이 있는 장면으로 ·
    /// <see cref="SceneMoveGuard"/>). 옮겨도 되면(끊을 선이 있어도) null.
    /// </summary>
    private string? HierarchyMoveRefusal(HierarchyRow source, HierarchyRow target) =>
        IsChapterMove(source, target)
            ? HierarchyChapterMovePlan(source, target)?.Refusal
            : HierarchyMovePlan(source, target)?.Refusal;

    /// <summary>
    /// 옮기면 함께 일어나는 일을 미리 말한다 — 같은 챕터면 끊을 선, 다른 챕터면 끊을 선 · 함께 적을 조건과 스탯 · 남는 분기 카드(2026-11-26).
    /// 아무 일도 없거나 옮기지 못하면 null.
    /// </summary>
    private string? HierarchyMoveNote(HierarchyRow source, HierarchyRow target)
    {
        if (IsChapterMove(source, target))
        {
            return HierarchyChapterMovePlan(source, target) is { Refusal: null } plan &&
                   ChapterMoveGuard.Note(_session.Project, source.ChapterId!, target.ChapterId!, plan, done: false) is { Length: > 0 } note
                ? string.Format(Ui.Side_ChapterMoveNote, note)
                : null;
        }

        return HierarchyMovePlan(source, target) is { Refusal: null, Cuts.Count: > 0 } scenePlan &&
               _session.Editor.FindChapter(source.ChapterId!) is { } chapter
            ? SceneMoveGuard.CutNote(chapter, scenePlan.Cuts, done: false)
            : null;
    }

    private SceneMovePlan? HierarchyMovePlan(HierarchyRow source, HierarchyRow target) =>
        source.ChapterId is { } chapterId && source.EpisodeId is { } episodeId && target.SceneId is { } sceneId &&
        _session.Editor.FindChapter(chapterId) is { } chapter
            ? SceneMoveGuard.Plan(chapter, episodeId, sceneId)
            : null;

    /// <summary>다른 챕터의 장면 줄로 끄는가(2026-11-26).</summary>
    private static bool IsChapterMove(HierarchyRow source, HierarchyRow target) =>
        source.ChapterId is { } from && target.ChapterId is { } to && !string.Equals(from, to, StringComparison.Ordinal);

    private ChapterMovePlan? HierarchyChapterMovePlan(HierarchyRow source, HierarchyRow target) =>
        source.ChapterId is { } fromChapterId && source.EpisodeId is { } episodeId &&
        target.ChapterId is { } toChapterId && target.SceneId is { } sceneId
            ? ChapterMoveGuard.Plan(_session.Project, fromChapterId, episodeId, toChapterId, sceneId, IsReleased(fromChapterId))
            : null;

    /// <summary>그 챕터에 출시 기준선이 있는가 — 서버에 낸 뒤 사람이 승격한 것(<see cref="ChapterReleaseBaseline"/>). 저장 전 프로젝트는 없다.</summary>
    private bool IsReleased(string chapterId) =>
        _session.ProjectPath is { } path && File.Exists(ChapterReleaseBaseline.PathFor(path, chapterId));

    /// <summary>
    /// 에피소드를 끌어 놓았다 — 다른 장면 줄이면 그 장면으로(장면ID가 그 장면의 것이 된다). 장면 입구가 둘이 되게 하는 선은 끊고(2026-11-26 ·
    /// <see cref="SceneMoveGuard.Plan"/>) 그 문구는 출발 카드 칸에 적힌 채 남는다. 되돌리기 한 칸. 장면 줄에만 놓는다(<see cref="StoryHierarchy.Accepts"/>).
    /// </summary>
    private void OnHierarchyDropped(StoryHierarchy tree, HierarchyRow source, HierarchyRow target)
    {
        if (source.ChapterId is not { } chapterId || source.EpisodeId is not { } episodeId)
        {
            return;
        }

        if (target.SceneId is not { } sceneId)
        {
            return;
        }

        // Ctrl · Shift로 함께 고른 에피소드 줄 가운데 하나를 끌었으면 고른 에피소드 모두를 옮긴다(2026-12-04 소유자 — 「여러개의 에피소드의 소속 장면을
        // 한번에 옮길 때. 같이 가면 좋겠음」 · ⛔ 그 전에는 끈 줄 하나만 옮겼다).
        IReadOnlyList<(string ChapterId, string EpisodeId)> group = DraggedEpisodes(tree, chapterId, episodeId);

        if (group.Count > 1)
        {
            MoveSeveral(group, target.ChapterId ?? chapterId, sceneId);
            return;
        }

        if (IsChapterMove(source, target))
        {
            MoveToChapter(chapterId, episodeId, target.ChapterId!, sceneId);
            return;
        }

        if (_session.Editor.FindChapter(chapterId) is not { } chapter)
        {
            return;
        }

        SceneMovePlan plan = SceneMoveGuard.Plan(chapter, episodeId, sceneId);

        if (plan.Refusal is { } refusal)
        {
            _session.SetStatus(refusal);
            return;
        }

        // 끊을 선의 문구는 출발 카드 칸에 적힌 채 남긴다 — 선을 걷기 전에(빈 곳에 놓아 끊기와 같다).
        string note = SceneMoveGuard.CutNote(chapter, plan.Cuts, done: true);
        Graph.KeepCutChoiceTexts(chapterId, plan.Cuts);

        // 자동 모양 그대로인 ID는 새 장면의 이름으로 따라간다(분기 카드도 — AutoIdFollower, 같은 되돌리기 칸).
        string moved = AutoIdFollower.MoveEpisodeToScene(_session.Editor, chapterId, episodeId, sceneId).EpisodeId;
        Graph.FollowChoiceRows(chapterId, episodeId, moved);
        _session.SetStatus(note.Length == 0
            ? moved == episodeId
                ? string.Format(Ui.Side_MovedToSceneUndoCtrl, episodeId, sceneId)
                : string.Format(Ui.Side_MovedToSceneItsEpisode, episodeId, sceneId, moved)
            : moved == episodeId
                ? string.Format(Ui.Side_MovedToSceneCut, episodeId, sceneId, note)
                : string.Format(Ui.Side_MovedToSceneItsEpisodeCut, episodeId, sceneId, moved, note));
    }

    /// <summary>끈 에피소드가 하이어아키에서 함께 고른 에피소드 줄에 들었으면 그 줄들(고른 차례), 아니면 끈 것 하나.</summary>
    private static IReadOnlyList<(string ChapterId, string EpisodeId)> DraggedEpisodes(StoryHierarchy tree, string chapterId, string episodeId)
    {
        List<(string ChapterId, string EpisodeId)> picked = tree.Selections
            .Where(pick => pick.Kind == HierarchyKind.Episode && pick.ChapterId is not null && pick.EpisodeId is not null)
            .Select(pick => (pick.ChapterId!, pick.EpisodeId!))
            .Distinct()
            .ToList();

        return picked.Count > 1 && picked.Contains((chapterId, episodeId)) ? picked : [(chapterId, episodeId)];
    }

    /// <summary>
    /// 고른 에피소드 여럿을 그 장면으로 — 하나씩 옮기기와 같은 규칙(같은 챕터는 <see cref="SceneMoveGuard"/>, 다른 챕터는 <see cref="ChapterMoveGuard"/>)을
    /// 차례로 적용하고 되돌리기 한 칸이다. 옮기지 못하는 것(장면 입구가 둘이 되는 이동)은 건너뛰고 그 수와 첫 까닭을 말한다. 이미 그 장면인 것은 그대로다.
    /// </summary>
    private void MoveSeveral(IReadOnlyList<(string ChapterId, string EpisodeId)> episodes, string toChapterId, string sceneId)
    {
        int moved = 0;
        var refusals = new List<string>();

        _session.Editor.Batch(() =>
        {
            foreach ((string chapterId, string episodeId) in episodes)
            {
                if (_session.Editor.FindChapter(chapterId) is not { } chapter ||
                    chapter.Episodes.FirstOrDefault(item => string.Equals(item.EpisodeId, episodeId, StringComparison.Ordinal)) is not { } episode)
                {
                    continue;
                }

                if (!string.Equals(chapterId, toChapterId, StringComparison.Ordinal))
                {
                    bool released = IsReleased(chapterId);
                    ChapterMovePlan chapterPlan = ChapterMoveGuard.Plan(_session.Project, chapterId, episodeId, toChapterId, sceneId, released);

                    if (chapterPlan.Refusal is { } chapterRefusal)
                    {
                        refusals.Add(chapterRefusal);
                        continue;
                    }

                    Graph.KeepCutChoiceTexts(chapterId, chapterPlan.Cuts);
                    string movedId = AutoIdFollower.MoveEpisodeToChapter(_session.Editor, chapterId, episodeId, toChapterId, sceneId, released).EpisodeId;
                    Graph.FollowChoiceRows(chapterId, episodeId, movedId, toChapterId);
                    moved++;
                    continue;
                }

                if (string.Equals(episode.SceneId, sceneId, StringComparison.Ordinal))
                {
                    continue;
                }

                SceneMovePlan plan = SceneMoveGuard.Plan(chapter, episodeId, sceneId);

                if (plan.Refusal is { } refusal)
                {
                    refusals.Add(refusal);
                    continue;
                }

                Graph.KeepCutChoiceTexts(chapterId, plan.Cuts);
                string moved1 = AutoIdFollower.MoveEpisodeToScene(_session.Editor, chapterId, episodeId, sceneId).EpisodeId;
                Graph.FollowChoiceRows(chapterId, episodeId, moved1);
                moved++;
            }
        });

        _session.SetStatus(string.Join(" ", new[]
        {
            Plural.Format(Ui.Side_MovedSeveralToScene, moved, sceneId),
            refusals.Count > 0 ? Plural.Format(Ui.Side_MovedSeveralSkipped, refusals.Count, refusals[0]) : string.Empty,
            moved > 0 ? Ui.Side_UndoBringsAllBack : string.Empty,
        }.Where(part => part.Length > 0)));
    }

    /// <summary>
    /// 에피소드를 <b>다른 챕터</b>의 장면으로 옮긴다(2026-11-26 소유자 — <see cref="ChapterMoveGuard"/>). 그 에피소드에 닿은 선은 모두 끊고(챕터끼리는
    /// 잇지 못한다), 끊은 선택지의 문구는 그 칸에 적힌 채 남는다 — 옛 챕터에 남는 카드는 그 자리에, 옮긴 카드는 새 챕터의 제 칸에. 한 되돌리기 칸.
    /// </summary>
    private void MoveToChapter(string fromChapterId, string episodeId, string toChapterId, string sceneId)
    {
        bool released = IsReleased(fromChapterId);
        ChapterMovePlan plan = ChapterMoveGuard.Plan(_session.Project, fromChapterId, episodeId, toChapterId, sceneId, released);

        if (plan.Refusal is { } refusal)
        {
            _session.SetStatus(refusal);
            return;
        }

        string note = ChapterMoveGuard.Note(_session.Project, fromChapterId, toChapterId, plan, done: true);
        string target = _session.Editor.FindChapter(toChapterId)?.ShownName ?? toChapterId;
        Graph.KeepCutChoiceTexts(fromChapterId, plan.Cuts);

        string moved = AutoIdFollower.MoveEpisodeToChapter(_session.Editor, fromChapterId, episodeId, toChapterId, sceneId, released).EpisodeId;
        Graph.FollowChoiceRows(fromChapterId, episodeId, moved, toChapterId);

        string done = moved == episodeId
            ? string.Format(Ui.Side_MovedToChapter, episodeId, target, sceneId)
            : string.Format(Ui.Side_MovedToChapterItsEpisode, episodeId, target, sceneId, moved);
        _session.SetStatus(string.Join(" ", new[]
        {
            done,
            note,
            plan.Cuts.Count > 0 ? Ui.Side_CutChoiceTextsStay : string.Empty,
            Ui.Side_UndoBringsAllBack,
        }.Where(part => part.Length > 0)));
    }

    /// <summary>
    /// 에피소드를 하나 더한다 — <paramref name="sceneId"/>의 장면에, 길 없이(<see cref="EpisodeAdder"/>).
    /// 되돌리기 한 칸(<c>Batch</c>). 더한 에피소드를 두 탭에서 고른다.
    /// </summary>
    private void CreateEpisode(ChapterEntry chapter, string sceneId, string? sceneName = null)
    {
        string chapterId = chapter.ChapterId;
        DialogueNode? created = null;
        Graph.BatchEpisodeAddition(() =>
        {
            string episodeId = EpisodeAdder.Add(_session, chapterId, sceneId);
            if (sceneName is not null)
            {
                _session.Editor.SetSceneName(chapterId, sceneId, sceneName);
            }

            created = EpisodeNaming.CardFor(_session.Project, chapterId, episodeId);
            if (created is not null) Graph.AvoidBoardItems(created);
        });

        if (created is not null)
        {
            _session.Select(created.Id);
        }

        _session.SetStatus(sceneName is null
            ? string.Format(Ui.Side_AddedRenameItByDouble, NewNames.Episode)
            : string.Format(Ui.Side_AddedSceneRenameItBy, sceneName));
    }

}
