using System.Text.Json.Nodes;
using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

public sealed class BoardItemTests
{
    private const string Festival = "tests/fixtures/festival-eve/festival_eve.vnproject.json";
    private static StoryProject Load(string path = Festival) => ProjectStore.Load(Path.GetFullPath("../../../../../" + path)).Project;

    private static BoardItem Note => new("bi_note", BoardItemKind.Note, "복선", "수첩의 필체\n<<jump END>>",
        BoardTone.Amber, 210, 320, 280, 120, []);

    private static IEnumerable<string> Delivery(StoryProject project)
    {
        foreach (var chapter in project.Chapters)
        {
            var graph = chapter.ToGraphModel(chapter.ChapterId);
            var validation = ChapterValidator.Validate(graph, project);
            var result = ChapterProgressionExporter.ExportValidated(graph, validation, project);
            Assert.False(result.Refused);
            Assert.NotNull(result.Json);
            yield return result.Json;
            foreach (var yarn in ChapterYarnExporter.Export(graph, project))
            {
                Assert.False(yarn.HasBlockingProblems);
                yield return yarn.FileName;
                yield return yarn.Text;
            }
        }
    }

    [Theory]
    [InlineData(Festival)]
    [InlineData("samples/RuntimeSamples/PresentationDemo/presentation_demo.vnproject.json")]
    public void NarrativeAndDeliveryStayIntactAcrossDiskAndUndoSnapshots(string path)
    {
        StoryProject project = Load(path);
        string[] output = Delivery(project).ToArray();
        Assert.True(output.Length >= 3);
        var file = project.Files.First();
        string old = StoryFileJson.Write(file);
        Assert.Equal(3, (int)JsonNode.Parse(old)!["formatVersion"]!);
        string manifest = ProjectManifestJson.Write(project);
        file.BoardItems.AddRange([Note,
            new("bi_heading", BoardItemKind.Heading, "회수", "", BoardTone.Blue, 210, 205, 290, 75, []),
            new("bi_frame", BoardItemKind.Frame, "수첩", "마지막 장", BoardTone.Green, 100, 100, 500, 500,
                [file.Nodes[0].Id, Note.Id, "bi_heading"])]);
        string saved = StoryFileJson.Write(file);
        Assert.Equal(4, (int)JsonNode.Parse(saved)!["formatVersion"]!);
        Assert.Equal(saved, StoryFileJson.Write(StoryFileJson.Read(saved)));
        string snapshot = ProjectSnapshotCodec.Encode(project);
        Assert.Equal(snapshot, ProjectSnapshotCodec.Encode(ProjectSnapshotCodec.Decode(snapshot)));

        DirectoryInfo temp = Directory.CreateTempSubdirectory();
        try
        {
            string copy = Path.Combine(temp.FullName, "p.vnproject.json");
            ProjectStore.Save(copy, project);
            StoryProject opened = ProjectStore.Load(copy).Project;
            Assert.Equal(snapshot, ProjectSnapshotCodec.Encode(opened));
            Assert.Equal(manifest, ProjectManifestJson.Write(opened));
            Assert.Equal(output, Delivery(opened).ToArray());
            opened.Files.First().BoardItems.Clear();
            Assert.Equal(old, StoryFileJson.Write(opened.Files.First()));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("id", "nd_collision")]
    [InlineData("kind", "speaker")]
    [InlineData("tone", "unknown")]
    [InlineData("width", -42)]
    [InlineData("body", null)]
    [InlineData("futureAttribute", "future")]
    public void BrokenOrUnknownDataIsNeverSilentlyDropped(string field, object? value)
    {
        var file = Load().Files[0];
        file.BoardItems.Add(Note);
        var root = JsonNode.Parse(StoryFileJson.Write(file))!;
        root["boardItems"]![0]![field] = JsonValue.Create(value);
        Assert.Throws<InvalidDataException>(() => StoryFileJson.Read(root.ToJsonString()));
    }

    [Fact]
    public void NoMissingDuplicateOrNestedMembers()
    {
        var file = Load().Files[0];
        var frame = Note with { Id = "bi_group", Kind = BoardItemKind.Frame, Members = [Note.Id] };
        file.BoardItems.AddRange([frame, Note]);
        foreach (var invalid in new[] { Note, frame with { Id = "bi_other" },
                     frame with { Id = "bi_nested", Members = [frame.Id] },
                     frame with { Id = "bi_bad", Members = ["absent"] } })
        {
            file.BoardItems.Add(invalid);
            Assert.Throws<InvalidDataException>(() => StoryFileJson.Write(file));
            file.BoardItems.RemoveAt(2);
        }
    }

    [Fact]
    public void MovingAGroupIsOneEditAndDeletingItLeavesMembersInPlace()
    {
        var project = Load();
        var file = project.Files[0];
        var editor = new ProjectEditor(project);
        var card = file.Nodes[0];
        var other = file.Nodes[1];
        double x = card.Layout.X, y = card.Layout.Y, untouched = other.Layout.X;
        var output = Delivery(project).ToArray();
        var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "암호", "세 글자", BoardTone.Green, 40, 70, 220, 130);
        var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "도서관", "", BoardTone.Blue, 20, 20, 800, 600,
            [note.Id, card.Id]);
        string before = ProjectSnapshotCodec.Encode(project);
        editor.UpdateBoardItem(file.Id, frame with { X = 120, Y = 90 });
        Assert.Equal((x + 100, y + 70), (card.Layout.X, card.Layout.Y));
        Assert.Equal(untouched, other.Layout.X);
        Assert.Equal((140, 140), (file.BoardItems[0].X, file.BoardItems[0].Y));
        Assert.Equal(output, Delivery(project).ToArray());
        string moved = ProjectSnapshotCodec.Encode(project);
        editor.Undo();
        Assert.Equal(before, ProjectSnapshotCodec.Encode(editor.Project));
        editor.Redo();
        Assert.Equal(moved, ProjectSnapshotCodec.Encode(editor.Project));

        editor.RemoveBoardItem(file.Id, frame.Id);
        Assert.Equal(note.Id, Assert.Single(editor.Project.Files[0].BoardItems).Id);
        Assert.Equal(x + 100, editor.Project.FindNode(card.Id)!.Layout.X);
        editor.Undo();
        editor.RemoveBoardItem(file.Id, note.Id);
        Assert.Equal(card.Id, Assert.Single(Assert.Single(editor.Project.Files[0].BoardItems).Members));
        editor.Undo();
        Assert.Equal(moved, ProjectSnapshotCodec.Encode(editor.Project));
    }

    [Fact]
    public void InvalidMembersDoNotPolluteHistoryAndMovingOrDeletingAnEpisodeDetachesIt()
    {
        var editor = new ProjectEditor(new StoryProject());
        foreach (string chapter in new[] { "a", "b" })
        {
            editor.EnsureChapter(chapter);
            editor.EnsureChapterBoard(chapter);
            editor.AddEpisode(chapter, "first" + chapter, "입장", 0, 0, "start");
        }

        editor.AddEpisode("a", "second", "퇴장", 220, 0, "start");
        var file = editor.Project.Files[0];
        string id = file.Nodes[1].Id;
        var frame = editor.AddBoardItem(file.Id, BoardItemKind.Frame, "회상", "", BoardTone.Blue, 30, 30, 550, 560, [id]);
        long revision = editor.Revision;
        Assert.Throws<InvalidDataException>(() => editor.UpdateBoardItem(file.Id,
            frame with { Members = [editor.Project.Files[1].Nodes[0].Id] }));
        Assert.Equal(revision, editor.Revision);
        editor.TransferEpisode("a", "second", "b", "start", "second", []);
        Assert.Empty(file.BoardItems[0].Members);
        editor.Undo();
        Assert.Equal(id, Assert.Single(editor.Project.Files[0].BoardItems[0].Members));
        editor.RemoveEpisode("a", "second");
        Assert.Empty(editor.Project.Files[0].BoardItems[0].Members);
        _ = ProjectSnapshotCodec.Encode(editor.Project);
    }

    [Fact]
    public void ShowingAndFoldingOriginalNotesChangesNeitherManifestNorRuntimeFiles()
    {
        StoryProject project = Load();
        var editor = new ProjectEditor(project);
        StoryFile file = project.Files[0];
        var episode = EpisodeNaming.ChapterOfBoard(project, file).Episodes[0];
        var card = EpisodeNaming.CardFor(project, file.Name, episode.EpisodeId)!;
        editor.SetSceneNote(file.Name, episode.SceneId, "SCENE_ORIGINAL");
        editor.UpdateEpisodeMemo(file.Name, episode.EpisodeId, "DIRECTION_ORIGINAL");
        string before = StoryFileJson.Write(file);
        string manifest = ProjectManifestJson.Write(project);
        var output = Delivery(project).ToArray();
        Assert.Contains(output, text => text.Contains("SCENE_ORIGINAL"));
        Assert.Contains(output, text => text.Contains("DIRECTION_ORIGINAL"));

        var scene = new NotePin(new(NoteScope.Scene, episode.SceneId), -60, 120, 340, 110, BoardTone.Blue);
        var direction = new NotePin(new(NoteScope.Episode, card.Id), 240, 0, 320, 150, BoardTone.Green);
        editor.SetNotePin(file.Id, scene);
        editor.SetNotePin(file.Id, direction);
        editor.SetNotePin(file.Id, scene with { Visible = false });
        string saved = StoryFileJson.Write(file);
        Assert.Equal(5, (int)JsonNode.Parse(saved)!["formatVersion"]!);
        Assert.DoesNotContain("ORIGINAL", saved);
        Assert.Equal(saved, StoryFileJson.Write(StoryFileJson.Read(saved)));
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(temp.FullName, "p.vnproject.json");
            ProjectStore.Save(path, project);
            var opened = ProjectStore.Load(path).Project;
            Assert.Equal(saved, StoryFileJson.Write(opened.Files[0]));
            Assert.Equal(manifest, ProjectManifestJson.Write(opened));
            Assert.Equal(output, Delivery(opened).ToArray());
        }
        finally
        {
            temp.Delete(recursive: true);
        }

        editor.Undo();
        Assert.Equal(scene, editor.Project.Files[0].NotePins[0]);
        editor.Redo();
        Assert.Equal(saved, StoryFileJson.Write(editor.Project.Files[0]));
        editor.RemoveNotePin(file.Id, scene.Target);
        editor.RemoveNotePin(file.Id, direction.Target);
        Assert.Equal(before, StoryFileJson.Write(editor.Project.Files[0]));
        Assert.Equal(output, Delivery(editor.Project).ToArray());
        editor.UpdateEpisodeMemo(file.Name, episode.EpisodeId, "DIRECTION_CHANGED");
        Assert.Equal(output.Select(text => text.Replace("DIRECTION_ORIGINAL", "DIRECTION_CHANGED")),
            Delivery(editor.Project));
    }

    [Fact]
    public void MixedBoardsKeepTheSameDiagnosticsReachabilityAndDialogueCount()
    {
        var project = Load();
        var editor = new ProjectEditor(project);
        var file = project.Files[0];
        var chapter = EpisodeNaming.ChapterOfBoard(project, file);
        var episode = chapter.Episodes[0];
        editor.AddEpisode(file.Name, "unfinished", "초안", 800, 100, sceneId: episode.SceneId);

        var model = chapter.ToGraphModel(file.Name);
        var baseline = ChapterValidator.Validate(model, project);
        Assert.Contains(baseline.All, issue => issue.Code == ChapterDiagnosticCode.EpisodeNotConnected);
        var count = ChapterScripts.Count(model, project);
        var delivery = Delivery(project).ToArray();
        string body = @"{x} # // C:\work <<formula>>" + "\n" + new string('글', 5000);
        var note = editor.AddBoardItem(file.Id, BoardItemKind.Note, "계산", body, BoardTone.Blue, 500, 40, 340, 240);
        editor.AddBoardItem(file.Id, BoardItemKind.Frame, "초안", "", BoardTone.Green, 40, 20, 920, 520,
            [file.Nodes[0].Id, note.Id]);
        editor.SetNotePin(file.Id, new NotePin(new(NoteScope.Scene, episode.SceneId), 10, 20, 340, 100, BoardTone.Blue));
        var reopened = ProjectSnapshotCodec.Decode(ProjectSnapshotCodec.Encode(project));
        Assert.Equal(body, reopened.Files[0].BoardItems.Single(i => i.Id == note.Id).Body);
        var after = reopened.Chapters.Single(c => c.ChapterId == file.Name).ToGraphModel(file.Name);
        var current = ChapterValidator.Validate(after, reopened);
        Assert.Equal(baseline.All.ToArray(), current.All.ToArray());
        Assert.True(baseline.Reachability.ReachableEpisodeIds.SetEquals(current.Reachability.ReachableEpisodeIds));
        Assert.Equal(count, ChapterScripts.Count(after, reopened));
        Assert.Equal(delivery, Delivery(reopened).ToArray());
    }

    [Fact]
    public void EditingOriginalNotesOnlyChangesYarnComments()
    {
        var project = Load();
        var editor = new ProjectEditor(project);
        var chapter = project.Chapters[0];
        var episode = chapter.Episodes[0];
        string[] before = Delivery(project).ToArray();
        editor.SetSceneNote(chapter.ChapterId, episode.SceneId, "SCENE_CHECK\n<<jump END>>");
        var extra = editor.AddSceneMemo(chapter.ChapterId, episode.SceneId);
        editor.EditSceneMemo(chapter.ChapterId, extra, "SECOND_CHECK\n<<stop>>");
        editor.UpdateEpisodeMemo(chapter.ChapterId, episode.EpisodeId, "DIRECTION_CHECK\n#pause");
        string[] after = Delivery(project).ToArray();
        static string Content(string text) => string.Join('\n', text.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        Assert.Equal(before.Select(Content), after.Select(Content));
        var changed = Assert.Single(before.Zip(after), pair => pair.First != pair.Second);
        Assert.Contains("// SCENE_CHECK", changed.Second);
        Assert.Contains("// SECOND_CHECK", changed.Second);
        Assert.Contains("// DIRECTION_CHECK", changed.Second);
    }

    [Fact]
    public void AChoiceTargetingAnEditorialItemStillBlocksExport()
    {
        var project = Load();
        var file = project.Files[0];
        file.BoardItems.Add(Note);
        var chapter = EpisodeNaming.ChapterOfBoard(project, file);
        chapter.Edges.Add(new ChapterEdge(chapter.Episodes[0].EpisodeId, Note.Id, "다음", null, null));
        var graph = chapter.ToGraphModel(file.Name);
        var validation = ChapterValidator.Validate(graph, project);
        Assert.Contains(validation.All, issue => issue is
            { Code: ChapterDiagnosticCode.EdgeEndpointUnknown, Severity: ChapterDiagnosticSeverity.Error });
        Assert.True(ChapterProgressionExporter.ExportValidated(graph, validation, project).Refused);
    }
}
