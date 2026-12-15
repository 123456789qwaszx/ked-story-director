using System.Text.Json.Nodes;
using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

public sealed class NotePinTests
{
    private static readonly NotePin Scene = new(new(NoteScope.Scene, "opening"), 10, -230, 320, 130, BoardTone.Blue);

    private static (ProjectEditor Editor, StoryFile File, NotePin Direction) Setup()
    {
        var editor = new ProjectEditor(new StoryProject());
        foreach (string chapter in new[] { "a", "b" })
        {
            editor.EnsureChapter(chapter);
            editor.EnsureChapterBoard(chapter);
            editor.AddEpisode(chapter, "first" + chapter, "입장", 0, 0, "opening");
        }

        StoryFile file = editor.Project.Files[0];
        editor.AddEpisodeNoteCard("a", "firsta");
        var direction = new NotePin(new(NoteScope.Episode, file.Nodes[0].Id), 320, 10, 220, 90, BoardTone.Green);
        editor.SetNotePin(file.Id, Scene);
        editor.SetNotePin(file.Id, direction);
        return (editor, file, direction);
    }

    [Fact]
    public void EmptyNotesFollowRenamesAndTransfersAndLeaveNoDanglingOwners()
    {
        var (editor, file, direction) = Setup();
        editor.RenameScene("a", "opening", "arrival");
        editor.RenameEpisode("a", "firsta", "enter");
        Assert.Equal("arrival", file.NotePins[0].Target.Id);
        Assert.Equal(direction, file.NotePins[1]);
        editor.TransferEpisode("a", "enter", "b", "opening", "guest", []);
        Assert.Empty(file.NotePins);
        Assert.Equal(direction, Assert.Single(editor.Project.Files[1].NotePins));
        editor.Undo();
        Assert.Equal(2, editor.Project.Files[0].NotePins.Count);
        editor.Redo();
        editor.RemoveEpisode("b", "guest");
        Assert.Empty(editor.Project.Files[1].NotePins);
        _ = ProjectSnapshotCodec.Encode(editor.Project);
    }

    [Fact]
    public void RemovingDirectionOrMovingLastEpisodeLeavesTheSceneTextRecoverable()
    {
        var (editor, file, direction) = Setup();
        editor.SetSceneNote("a", "opening", "도착");
        editor.UpdateEpisodeMemo("a", "firsta", "잠시 정지");
        editor.UpdateEpisodeMemo("a", "firsta", "");
        Assert.Contains(direction, file.NotePins);
        editor.RemoveEpisodeNoteCard("a", "firsta");
        Assert.Equal(Scene, Assert.Single(file.NotePins));
        editor.UpdateEpisode("a", "firsta", sceneId: "next");
        Assert.Empty(file.NotePins);
        Assert.Equal("도착", ChapterSceneNotes.TextOf(editor.FindChapter("a")!.SceneNotes, "opening"));
        editor.Undo();
        editor.Undo();
        Assert.Contains(direction, editor.Project.Files[0].NotePins);
    }

    [Fact]
    public void MergeKeepsDestinationPinAndBothOriginalTexts()
    {
        var (editor, file, _) = Setup();
        editor.AddEpisode("a", "last", "퇴장", 240, 0, "exit");
        var destination = Scene with { Target = new(NoteScope.Scene, "exit"), OffsetX = 470 };
        editor.SetNotePin(file.Id, destination);
        editor.SetSceneNote("a", "opening", "도착");
        editor.SetSceneNote("a", "exit", "퇴장");
        editor.RenameScene("a", "opening", "exit");
        Assert.Equal(destination, Assert.Single(file.NotePins, pin => pin.Target.Scope == NoteScope.Scene));
        var notes = editor.FindChapter("a")!.SceneNotes;
        Assert.Equal("도착", ChapterSceneNotes.TextOf(notes, "opening"));
        Assert.Equal("퇴장", ChapterSceneNotes.TextOf(notes, "exit"));
    }

    [Fact]
    public void MalformedOrOrphanedPinsAreRejectedWithoutPollutingHistory()
    {
        var (editor, file, direction) = Setup();
        long revision = editor.Revision;
        editor.SetNotePin(file.Id, direction);
        foreach (NotePin pin in new[] { Scene with { OffsetX = double.NaN }, Scene with { Width = 20 },
            Scene with { Target = new(NoteScope.Scene, "unknown") },
            direction with { Target = new(NoteScope.Episode, editor.Project.Files[1].Nodes[0].Id) } })
        {
            Assert.Throws<InvalidDataException>(() => editor.SetNotePin(file.Id, pin));
        }

        Assert.Equal(revision, editor.Revision);
        var root = JsonNode.Parse(StoryFileJson.Write(file))!;
        root["formatVersion"] = 4;
        Assert.Throws<InvalidDataException>(() => StoryFileJson.Read(root.ToJsonString()));
        root["formatVersion"] = 5;
        root["notePins"]![0]!["text"] = "duplicate";
        Assert.Throws<InvalidDataException>(() => StoryFileJson.Read(root.ToJsonString()));
        file.NotePins.Add(direction);
        Assert.Throws<InvalidDataException>(() => StoryFileJson.Write(file));
        file.NotePins.RemoveAt(2);
        editor.RemoveEpisodeNoteCard("a", "firsta");
        file.NotePins.Add(direction);
        Assert.Throws<InvalidDataException>(() => ProjectSnapshotCodec.Encode(editor.Project));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClearingPinnedLegacyMemoKeepsItsEmptyCard(bool fromInspector)
    {
        var (editor, file, direction) = Setup();
        var chapter = editor.FindChapter("a")!;
        chapter.Episodes[0] = chapter.Episodes[0] with { Memo = "기존 지시", NoteCard = false };
        if (fromInspector)
        {
            editor.UpdateEpisodeMemo("a", "firsta", "");
        }
        else
        {
            editor.UpdateEpisode("a", "firsta", memo: "");
        }

        var opened = ProjectSnapshotCodec.Decode(ProjectSnapshotCodec.Encode(editor.Project));
        Assert.True(opened.Chapters[0].Episodes[0].NoteCard);
        Assert.Contains(direction, opened.FindFile(file.Id)!.NotePins);
        editor.Undo();
        Assert.Equal("기존 지시", editor.FindChapter("a")!.Episodes[0].Memo);
    }
}
