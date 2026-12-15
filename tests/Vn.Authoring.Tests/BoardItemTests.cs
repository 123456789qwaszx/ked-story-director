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
}
