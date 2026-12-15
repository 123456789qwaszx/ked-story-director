using Vn.Authoring.Chapters;
using Vn.Authoring.Model;

namespace Vn.Authoring.Editing;

public sealed partial class ProjectEditor
{
    public void SetNotePin(string fileId, NotePin pin)
    {
        ArgumentNullException.ThrowIfNull(pin);
        StoryFile file = RequireFile(fileId);
        NotePin.Validate(file, [pin], EpisodeNaming.ChapterOfBoard(Project, file));
        int index = file.NotePins.FindIndex(existing => existing.Target == pin.Target);
        if (index < 0)
        {
            Mutate(ProjectChangeKind.Layout, () => file.NotePins.Add(pin));
        }
        else if (file.NotePins[index] != pin)
        {
            Mutate(ProjectChangeKind.Layout, () => file.NotePins[index] = pin);
        }
    }

    /// <summary>원문은 그대로 두고 판의 표시 설정만 잊는다.</summary>
    public void RemoveNotePin(string fileId, NoteTarget target)
    {
        StoryFile file = RequireFile(fileId);
        int index = file.NotePins.FindIndex(pin => pin.Target == target);
        if (index >= 0)
        {
            Mutate(ProjectChangeKind.Layout, () => file.NotePins.RemoveAt(index));
        }
    }

    // 예전 파일에는 지시 본문만 있고 NoteCard가 없을 수 있다. 원문을 비워도 판에 붙인 카드는 유지한다.
    private bool HasDirectionPin(string chapterId, string episodeId) =>
        BoardOf(chapterId) is { NotePins.Count: > 0 } file &&
        EpisodeNaming.CardFor(Project, chapterId, episodeId) is { } card &&
        file.NotePins.Any(pin => pin.Target.Scope == NoteScope.Episode && pin.Target.Id == card.Id);

    private void PruneScenePins(ChapterDocument chapter) =>
        BoardOf(chapter.ChapterId)?.NotePins.RemoveAll(pin => pin.Target.Scope == NoteScope.Scene &&
            !ChapterSceneNotes.IsOwned(chapter.Episodes, pin.Target.Id));

    private void RenameScenePin(ChapterDocument chapter, string from, string to)
    {
        var pins = BoardOf(chapter.ChapterId)?.NotePins;
        if (pins is null || from == to)
        {
            return;
        }

        int index = pins.FindIndex(pin => pin.Target == new NoteTarget(NoteScope.Scene, from));
        if (index < 0)
        {
            return;
        }

        // 장면을 합칠 때 옛 메모를 새 장면의 글로 바꾸어 보여 주지 않는다.
        var target = new NoteTarget(NoteScope.Scene, to);
        if (pins.Any(pin => pin.Target == target) || ChapterSceneNotes.Of(chapter.SceneNotes, to) is not null)
        {
            pins.RemoveAt(index);
        }
        else
        {
            pins[index] = pins[index] with { Target = target };
        }
    }
}
