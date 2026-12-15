using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

public class SceneMemoTests
{
    private static (ProjectEditor Editor, StoryFile File) Setup()
    {
        var editor = new ProjectEditor(new StoryProject());
        editor.EnsureChapter("a");
        editor.EnsureChapterBoard("a");
        editor.AddEpisode("a", "first", "입장", 0, 0, "opening");
        editor.AddEpisode("a", "end", "퇴장", 0, 0, "exit");
        return (editor, editor.Project.Files.Single());
    }

    [Fact]
    public void CustomAccentsUseBoardVersionSevenOnlyWhenNeededAndSurviveTransfer()
    {
        var (editor, file) = Setup();
        var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "배경", "", BoardTone.Green,
            100, 200, 460, 310, sceneId: "opening");
        var target = new NoteTarget(NoteScope.Scene, "opening");
        var pin = new NotePin(target, 320, 400, 340, 145, BoardTone.Amber);
        editor.SetNotePin(file.Id, pin);
        string old = StoryFileJson.Write(file);
        Assert.Contains("\"formatVersion\": 6", old);
        Assert.DoesNotContain("accentColor", old);

        editor.UpdateBoardItem(file.Id, frame with { AccentColor = 5 });
        Assert.Contains("\"formatVersion\": 7", StoryFileJson.Write(file));
        int rgb = SceneColors.Custom(0xAB24FE);
        editor.SetNotePin(file.Id, pin with { AccentColor = rgb });
        string saved = StoryFileJson.Write(file);
        var opened = StoryFileJson.Read(saved);
        Assert.Equal(5, opened.BoardItems.Single().AccentColor);
        Assert.Equal(rgb, opened.NotePins.Single().AccentColor);
        Assert.Equal(saved, StoryFileJson.Write(opened));
        Assert.Throws<InvalidDataException>(() => StoryFileJson.Read(saved.Replace("\"formatVersion\": 7", "\"formatVersion\": 6")));
        Assert.Throws<InvalidDataException>(() => editor.UpdateBoardItem(file.Id, frame with { AccentColor = 6 }));
        Assert.Throws<InvalidDataException>(() => editor.SetNotePin(file.Id, pin with { AccentColor = -1 }));
        Assert.Equal(saved, StoryFileJson.Write(file));

        editor.SendSceneMemo("a", target, "first");
        var sent = Assert.Single(file.NotePins);
        Assert.Equal(NoteScope.Episode, sent.Target.Scope);
        Assert.Equal(rgb, sent.AccentColor);
        editor.Undo();
        Assert.Equal(saved, StoryFileJson.Write(editor.Project.Files.Single()));
        editor.UpdateBoardItem(file.Id, frame);
        Assert.Contains("\"formatVersion\": 7", StoryFileJson.Write(editor.Project.Files.Single()));
        editor.SetNotePin(file.Id, pin);
        Assert.Equal(old, StoryFileJson.Write(editor.Project.Files.Single()));
    }

    [Fact]
    public void IndependentNotesRoundTripAndFollowOnlyTheirOwner()
    {
        var (editor, file) = Setup();
        editor.SetSceneNote("a", "opening", "첫째");
        var a = editor.AddSceneMemo("a", "opening");
        var b = editor.AddSceneMemo("a", "opening");
        editor.EditSceneMemo("a", a, "둘째");
        foreach (var target in new[] { a, b })
        {
            editor.SetNotePin(file.Id, new NotePin(target, 0, 400, 300, 100, BoardTone.Blue));
        }
        editor.DeleteSceneMemo("a", a);
        Assert.Equal(b, Assert.Single(file.NotePins).Target);
        editor.RenameScene("a", "opening", "new");
        Assert.Equal(b with { Id = "new" }, Assert.Single(file.NotePins).Target);
        string manifest = ProjectManifestJson.Write(editor.Project);
        Assert.Contains("\"formatVersion\": 6", manifest);
        var notes = ProjectManifestJson.Read(manifest).Chapters.Single().SceneNotes;
        Assert.Equal("첫째", ChapterSceneNotes.TextOf(notes, "new"));
        Assert.Equal("", ChapterSceneNotes.MemoText(notes, "new", b.MemoId));
        Assert.Equal(file.NotePins, StoryFileJson.Read(StoryFileJson.Write(file)).NotePins);
        editor.Undo();
        editor.Undo();
        Assert.Equal("둘째", ChapterSceneNotes.MemoText(editor.FindChapter("a")!.SceneNotes, "opening", a.MemoId));
        Assert.Equal(2, editor.Project.Files.Single().NotePins.Count);
    }

    [Fact]
    public void TransferAppendsWithoutOverwritingAndUndoRestoresBothPins()
    {
        var (editor, file) = Setup();
        editor.SetSceneNote("a", "opening", "첫째");
        var source = editor.AddSceneMemo("a", "opening");
        editor.EditSceneMemo("a", source, "둘째");
        editor.UpdateEpisodeMemo("a", "first", "이미 있던 지시");
        var dest = new NoteTarget(NoteScope.Episode, file.Nodes[0].Id);
        editor.SetNotePin(file.Id, new NotePin(dest, 120, 300, 300, 100, BoardTone.Green, false));
        editor.SetNotePin(file.Id, new NotePin(source, 0, 200, 300, 100, BoardTone.Blue));
        string before = ProjectSnapshotCodec.Encode(editor.Project);
        Assert.Throws<InvalidOperationException>(() => editor.SendSceneMemo("a", source, "end"));
        editor.SendSceneMemo("a", source, "first");
        Assert.Equal("이미 있던 지시\n둘째", editor.FindChapter("a")!.Episodes[0].Memo);
        Assert.True(Assert.Single(file.NotePins).Visible);
        Assert.Equal(120, file.NotePins[0].OffsetX);
        Assert.Equal("첫째", editor.FindChapter("a")!.SceneNotes[0].Text);
        Assert.Contains("\"formatVersion\": 5", ProjectManifestJson.Write(editor.Project));
        string after = ProjectSnapshotCodec.Encode(editor.Project);
        editor.Undo();
        Assert.Equal(before, ProjectSnapshotCodec.Encode(editor.Project));
        editor.Redo();
        Assert.Equal(after, ProjectSnapshotCodec.Encode(editor.Project));
    }

    [Fact]
    public void SceneGroupHasAnOwnerEvenWhenEmpty()
    {
        var (editor, file) = Setup();
        var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "그룹", "", BoardTone.Blue,
            150, 200, 300, 150, sceneId: "opening");
        Assert.Equal("opening", StoryFileJson.Read(StoryFileJson.Write(file)).BoardItems.Single().SceneId);
        editor.RenameScene("a", "opening", "new");
        Assert.Equal("new", file.BoardItems.Single().SceneId);
        editor.MoveArea(new Dictionary<string, (double, double)> { [file.Nodes[0].Id] = (220, 160) },
            file.Id, [frame.Id], 60, 40);
        Assert.Equal(210, file.BoardItems.Single().X);
        editor.Undo();
        Assert.Equal(150, editor.Project.Files[0].BoardItems.Single().X);
        editor.RemoveEpisode("a", "first");
        Assert.Null(editor.Project.Files[0].BoardItems.Single().SceneId);
        _ = ProjectSnapshotCodec.Encode(editor.Project);
    }
}
