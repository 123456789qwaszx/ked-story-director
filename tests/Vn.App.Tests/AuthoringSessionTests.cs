using System.Text;
using Vn.App.Services;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App.Tests;

public class AuthoringSessionTests : IDisposable
{
    [Fact]
    public void 새_프로젝트는_판_없이_시작한다()
    {
        // 2026-11-17 소유자 — 낙서판(「기본 파일」)을 걷었다. 판은 챕터가 세운다 — 판 한가운데의 [＋ 첫 챕터 만들기]가 챕터 · 장면과 함께 세운다
        // (2026-11-18 · first-chapter F3 — ⛔ 그 전에는 상태줄이 챕터 없이는 꺼져 있는 [＋ 에피소드]를 가리켰다). 저장 전의 새 프로젝트에서는
        // 챕터를 만들 수 없어 상태줄은 판 한가운데의 [열기…] · [새 프로젝트…]를 가리킨다(usability UX35 — ⛔ 그 전에는 눌러도 안 되는
        // [＋ 첫 챕터 만들기]를 가리켰다).
        var session = new AuthoringSession();

        Assert.Empty(session.Project.Files);
        Assert.Null(session.ActiveFile);
        Assert.Null(session.ProjectPath);
        Assert.Equal(AuthoringSession.NoProjectStatus, session.StatusMessage);
        Assert.Contains("[열기…]", session.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("[새 프로젝트…]", session.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void 프로젝트를_열면_시작_노드가_속한_파일이_현재_파일이_된다()
    {
        var project = new StoryProject { Title = "테스트" };
        project.Chapters.Add(new global::Vn.Authoring.Chapters.ChapterDocument { ChapterId = "A" });
        project.Chapters.Add(new global::Vn.Authoring.Chapters.ChapterDocument { ChapterId = "B" });
        var first = new StoryFile("sf_a", "A", "story/a.vnstory.json");
        var second = new StoryFile("sf_b", "B", "story/b.vnstory.json");
        project.Files.Add(first);
        project.Files.Add(second);
        first.Nodes.Add(new DialogueNode("nd_a", "A") { IsBranchCard = true });   // 에피소드가 아닌 카드는 분기 카드뿐이다
        second.Nodes.Add(new DialogueNode("nd_b", "B") { IsBranchCard = true });
        project.StartNodeId = "nd_b";

        string directory = TempDirectory();
        string path = Path.Combine(directory, "project" + ProjectManifestJson.FileExtension);

        try
        {
            ProjectStore.Save(path, project);
            var session = new AuthoringSession();

            session.Open(path);

            Assert.Equal(second.Id, session.ActiveFileId);
            Assert.Equal("nd_b", session.SelectedNodeId);
            Assert.All(session.Project.Files, file => Assert.True(session.ExpandedFileIds.Contains(file.Id)));
            Assert.Equal(Path.GetFullPath(path), session.ProjectPath);
            Assert.False(session.IsDirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void dirty_비교는_디스크가_아니라_ProjectSnapshotCodec을_사용한다()
    {
        AuthoringSession session = OpenWithChapters("ch01");
        StoryFile file = session.ActiveFile!;

        Assert.False(session.IsDirty);

        DialogueNode node = session.Editor.AddDialogueNode(file.Id, "scene01", name: "새 장면");
        Assert.True(session.IsDirty);

        session.Editor.Undo();
        Assert.False(session.IsDirty);

        session.Editor.Redo();
        Assert.True(session.IsDirty);
        Assert.NotNull(session.Project.FindNode(node.Id));
    }

    [Fact]
    public void 이전_형식을_열면_거부하고_세션은_그대로_남는다()
    {
        string directory = TempDirectory();
        string legacyPath = Path.Combine(directory, "legacy.vnproject.json");
        File.WriteAllText(legacyPath, """
            {
              "formatVersion": 2,
              "title": "이전",
              "files": []
            }
            """, new UTF8Encoding(false));

        try
        {
            var session = new AuthoringSession();
            string? pathBefore = session.ProjectPath;
            int nodesBefore = session.Project.EnumerateNodes().Count();

            InvalidDataException error = Assert.Throws<InvalidDataException>(
                () => session.Open(legacyPath));

            Assert.Contains("열지 않습니다", error.Message, StringComparison.Ordinal);
            Assert.Equal(pathBefore, session.ProjectPath);
            Assert.Equal(nodesBefore, session.Project.EnumerateNodes().Count());
            Assert.False(session.IsDirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public void 연_프로젝트의_모든_판은_기본적으로_그래프에_펼쳐지고_새_판도_펼쳐진다()
    {
        AuthoringSession session = OpenWithChapters("ch01");
        StoryFile first = Assert.Single(session.Project.Files);
        session.Editor.EnsureChapter("ch02");
        StoryFile second = session.Project.FindFile(session.Editor.EnsureChapterBoard("ch02"))!;

        Assert.True(session.ExpandedFileIds.Contains(first.Id));
        Assert.True(session.ExpandedFileIds.Contains(second.Id));
        Assert.Equal(
            new[] { first.Id, second.Id },
            session.ExpandedFileIds.OrderBy(id => session.Project.Files.FindIndex(file => file.Id == id)));
    }

    [Fact]
    public void 파일_선택은_펼침을_접지_않는다_여러_파일을_함께_본다()
    {
        // 선택과 펼침은 독립이다 — "선택=그 파일만 펼침"이면 여러 파일을 오가며 함께
        // 볼 수 없다. 접힌 파일을 고르면 펴 주기만 한다.
        AuthoringSession session = OpenWithChapters("ch01", "ch02");
        StoryFile first = session.ActiveFile!;
        StoryFile second = session.Project.Files.Single(file => file.Id != first.Id);
        session.Editor.AddDialogueNode(first.Id, "첫 파일", name: "첫 파일");
        session.Editor.AddDialogueNode(second.Id, "둘째 파일", name: "둘째 파일");

        session.SelectFile(second.Id);

        Assert.Equal(second.Id, session.ActiveFileId);
        Assert.True(session.ExpandedFileIds.Contains(first.Id));  // 다른 파일은 접히지 않는다
        Assert.True(session.ExpandedFileIds.Contains(second.Id));

        // 접어 둔 파일을 고르면 펴 주기만 한다 — 고른 파일이 안 보이는 일은 없다.
        session.SetFileExpanded(first.Id, expanded: false);
        session.SelectFile(first.Id);
        Assert.True(session.ExpandedFileIds.Contains(first.Id));
        Assert.True(session.ExpandedFileIds.Contains(second.Id));
    }

    [Fact]
    public void 펼침_체크는_프로젝트_dirty와_Undo에_영향을_주지_않는다()
    {
        AuthoringSession session = OpenWithChapters("ch01");
        StoryFile file = session.ActiveFile!;

        session.SetFileExpanded(file.Id, expanded: false);

        Assert.False(session.IsDirty);
        Assert.False(session.Editor.CanUndo);
        Assert.False(session.ExpandedFileIds.Contains(file.Id));
    }

    [Fact]
    public void 새_노드는_ActiveFile의_마지막에_추가된다()
    {
        AuthoringSession session = OpenWithChapters("ch01", "ch02");
        StoryFile first = session.ActiveFile!;
        StoryFile second = session.Project.Files.Single(file => file.Id != first.Id);
        DialogueNode existing = session.Editor.AddDialogueNode(second.Id, "기존", name: "기존");

        session.SelectFile(second.Id);
        DialogueNode added = session.Editor.AddDialogueNode(session.ActiveFileId!, "추가", name: "추가");

        Assert.Empty(first.Nodes);
        Assert.Same(added, second.Nodes[^1]);
        Assert.Equal(new[] { existing.Id, added.Id }, second.Nodes.Select(node => node.Id));
    }

    [Fact]
    public void 파일_상태_변경_이벤트는_현재_선택과_펼침_변경을_구분한다()
    {
        AuthoringSession session = OpenWithChapters("ch01", "ch02");
        StoryFile first = session.ActiveFile!;
        StoryFile second = session.Project.Files.Single(file => file.Id != first.Id);
        var changes = new List<FileGraphStateChangedEventArgs>();
        session.FileGraphStateChanged += (_, e) => changes.Add(e);

        session.SelectFile(second.Id);
        session.SetFileExpanded(first.Id, expanded: false);

        Assert.Collection(
            changes,
            active =>
            {
                // 이미 펼쳐진 파일의 선택은 펼침을 건드리지 않는다 (선택과 펼침은 독립이다).
                Assert.True(active.ActiveFileChanged);
                Assert.False(active.ExpandedFilesChanged);
                Assert.False(active.FileListChanged);
            },
            expanded =>
            {
                Assert.False(expanded.ActiveFileChanged);
                Assert.True(expanded.ExpandedFilesChanged);
                Assert.False(expanded.FileListChanged);
            });
    }

    [Fact]
    public void 파일_추가와_노드_개수_변경은_파일_목록_갱신으로_알린다()
    {
        var session = new AuthoringSession();
        var changes = new List<FileGraphStateChangedEventArgs>();
        session.FileGraphStateChanged += (_, e) => changes.Add(e);

        StoryFile added = NewBoard(session, "ch09");
        session.Editor.AddDialogueNode(added.Id, "장면", name: "장면");

        Assert.Equal(2, changes.Count);
        Assert.All(changes, change => Assert.True(change.FileListChanged));
        Assert.True(changes[0].ExpandedFilesChanged);
        Assert.False(changes[1].ExpandedFilesChanged);
    }


    [Fact]
    public void 접어_둔_파일은_다른_프로젝트_편집_뒤에도_접힌_상태를_유지한다()
    {
        AuthoringSession session = OpenWithChapters("ch01", "ch02");
        StoryFile first = session.ActiveFile!;
        StoryFile second = session.Project.Files.Single(file => file.Id != first.Id);
        DialogueNode node = session.Editor.AddDialogueNode(first.Id, "장면", name: "장면");

        session.SetFileExpanded(second.Id, expanded: false);
        session.Editor.UpdateEpisode(first.Name, node.Name, title: "수정된 장면");   // 다른 프로젝트 편집(판 이름 = 챕터 ID)

        Assert.False(session.ExpandedFileIds.Contains(second.Id));
        Assert.True(session.ExpandedFileIds.Contains(first.Id));
    }

    [Fact]
    public void Undo로_파일이_사라지면_workspace_상태에서_정리되고_Redo시_다시_펼쳐진다()
    {
        var session = new AuthoringSession();
        StoryFile added = NewBoard(session, "ch09");

        Assert.True(session.ExpandedFileIds.Contains(added.Id));

        session.Editor.Undo();

        Assert.Null(session.Project.FindFile(added.Id));
        Assert.DoesNotContain(added.Id, session.ExpandedFileIds);

        session.Editor.Redo();

        Assert.NotNull(session.Project.FindFile(added.Id));
        Assert.Contains(added.Id, session.ExpandedFileIds);
    }

    // ── 튜닝 관리 ───────────────────────────────────────────────────

    /// <summary>
    /// 화자는 프로젝트의 것이다(2026-11-17 · definition-split S3) — 고칠 때마다 되돌리기 한 칸이고, 저장하면 매니페스트에 남는다.
    /// 정의 파일은 만들지 않는다. ⛔ 그 전에는 고칠 때 바로 game.definition.json에 썼다(되돌리기 밖).
    /// </summary>
    [Fact]
    public void 화자는_프로젝트의_것이라_되돌리기_한_칸이고_저장하면_매니페스트에_남는다()
    {
        string directory = TempDirectory();

        try
        {
            string manifest = Path.Combine(directory, "project.vnproject.json");
            var session = new AuthoringSession();
            long before = session.Editor.Revision;

            // 저장 전 프로젝트에서도 고친다.
            Assert.Null(session.AddSpeakerName("라루"));
            Assert.Null(session.AddSpeakerName("윌로우"));
            Assert.True(session.RemoveSpeakerName("윌로우"));
            Assert.False(session.SetSpeakerCharacterId("라루", "temp_raru"));   // 같은 값은 기록하지 않는다(더할 때 선 임시 키 — UX29)
            Assert.Equal(before + 3, session.Editor.Revision);
            Assert.Equal("라루", Assert.Single(session.Project.Speakers).Name);

            session.Editor.Undo();
            Assert.Equal(["라루", "윌로우"], session.Project.Speakers.Select(speaker => speaker.Name));

            session.Save(manifest);
            Assert.Contains("\"speakers\"", File.ReadAllText(manifest));
            Assert.False(File.Exists(Path.Combine(directory, "game.definition.json")));

            var reopened = new AuthoringSession();
            reopened.Open(manifest);
            Assert.Equal(["라루", "윌로우"], reopened.Project.Speakers.Select(speaker => speaker.Name));
            Assert.False(reopened.IsDirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ── 저장 · 보낼 곳 ──────────────────────────────────────────────

    /// <summary>
    /// 저장은 프로젝트만 쓴다 — 정의 파일도 에셋 폴더도 만들지 않고, 옆에 있는 <c>game.definition.json</c>은 건드리지 않는다.
    /// ⛔ 2026-11-17까지는 정의 파일의 뼈대를 깔았고, 잠깐 이 툴의 옛 칸을 걷기도 했다(소유자 — 옛 데이터를 다루는 길은 두지 않는다).
    /// </summary>
    [Fact]
    public void 저장은_프로젝트만_쓰고_정의_파일은_만들지도_건드리지도_않는다()
    {
        string directory = TempDirectory();

        try
        {
            var session = new AuthoringSession();
            session.Save(Path.Combine(directory, "project.vnproject.json"));

            string definition = Path.Combine(directory, "game.definition.json");
            Assert.False(File.Exists(definition));
            Assert.False(Directory.Exists(Path.Combine(directory, "assets")));

            const string Theirs = """{ "variables": [], "speakers": [ { "name": "라루" } ], "presentationCommands": [] }""";
            File.WriteAllText(definition, Theirs);
            session.Save();
            Assert.Equal(Theirs, File.ReadAllText(definition));
            Assert.Empty(session.Project.Speakers);   // 읽지도 않는다
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ked_프로젝트_안의_이야기는_보낼_곳을_적지_않아도_저장이_보내기를_부탁한다()
    {
        // ked 프로젝트(ked-project.json) 안의 stories/<이야기>는 게임 폴더의 자리가 정해져 있다(2026-12-10 · KedProject). 연출 층이 있으면
        // 대사 Yarn은 보내지 않지만, 그렇다고 알리려고 보내기를 부탁한다.
        string work = TempDirectory();

        try
        {
            File.WriteAllText(Path.Combine(work, KedProject.FileName), "{}");
            string story = Path.Combine(work, "stories", "tale");
            Directory.CreateDirectory(story);

            var session = new AuthoringSession();
            session.Save(Path.Combine(story, "project.vnproject.json"));

            Assert.True(session.Destinations.IsEmpty);   // 적힌 것은 없다
            string game = Path.Combine(work, "game", "story", "tale");
            Assert.All(session.Places, place => Assert.Equal(game, place.Folder));   // 진행 JSON도 대사 Yarn도(연출 층이 없다)
            Assert.Contains("게임 폴더(game/story/tale)에도 복제합니다", session.StatusMessage);
            Assert.True(session.TakeDeliveryRequest());
            Assert.False(File.Exists(ExportDestinations.PathFor(session.ProjectPath!)));

            Directory.CreateDirectory(Path.Combine(story, "staging"));
            session.Save();
            Assert.Null(session.Places[1].Folder);
            Assert.True(session.Places[1].HeldForStaging);
            Assert.True(session.TakeDeliveryRequest());

            var reopened = new AuthoringSession();
            reopened.Open(session.ProjectPath!);
            Assert.Contains("저장할 때 복제합니다: 진행 JSON", reopened.StatusMessage);
            Assert.DoesNotContain("대사 Yarn", reopened.StatusMessage);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact]
    public void 보낼_곳은_프로젝트_폴더에_살고_저장만이_보내기를_부탁한다()
    {
        // 프로젝트는 폴더다 — 폴더의 runtime.target.json이 형식마다 보낼 곳을 든다(2026-11-17 · export-destinations G1). 보내기는 저장할
        // 때만이다 — 세션은 부탁만 하고 [구성]의 다시 읽기가 exported/를 새로 쓴 뒤에 보낸다.
        string project = TempDirectory();
        string game = TempDirectory();

        try
        {
            var session = new AuthoringSession();
            session.Save(Path.Combine(project, "project.vnproject.json"));
            Assert.True(session.Destinations.IsEmpty);
            Assert.False(session.TakeDeliveryRequest());   // 보낼 곳이 없으면 부탁하지 않는다
            Assert.DoesNotContain("게임 폴더", session.StatusMessage);

            ExportDestinations.SaveBeside(
                session.ProjectPath!,
                ExportDestinations.None.With(ExportFormat.Progression, ExportDestinations.Relativize(session.ProjectPath!, game)));
            session.ReloadDestinations();
            Assert.Equal(Path.GetFullPath(game), session.Destinations.ResolveExisting(session.ProjectPath!, ExportFormat.Progression));

            // 고치기만으로는 부탁하지 않는다 — 저장이 부탁하고, 한 번 물으면 내린다.
            session.Editor.EnsureChapter("ch01");
            Assert.False(session.TakeDeliveryRequest());
            session.Save();
            Assert.Contains("고른 폴더에도 복제합니다", session.StatusMessage);
            Assert.True(session.TakeDeliveryRequest());
            Assert.False(session.TakeDeliveryRequest());

            // 다시 열어도 설정이 따라온다 — 파일이 프로젝트 폴더에 산다. 열기는 부탁하지 않는다.
            var reopened = new AuthoringSession();
            reopened.Open(session.ProjectPath!);
            Assert.Equal(Path.GetFullPath(game), reopened.Destinations.ResolveExisting(reopened.ProjectPath!, ExportFormat.Progression));
            Assert.Contains("저장할 때 복제합니다: 진행 JSON", reopened.StatusMessage);
            Assert.False(reopened.TakeDeliveryRequest());
        }
        finally
        {
            Directory.Delete(project, recursive: true);
            Directory.Delete(game, recursive: true);
        }
    }

    private AuthoringSession OpenWithChapters(params string[] chapterIds)
    {
        var editor = new Vn.Authoring.Editing.ProjectEditor(new StoryProject { Title = "판" });

        foreach (string chapterId in chapterIds)
        {
            editor.EnsureChapter(chapterId);
            editor.EnsureChapterBoard(chapterId);
        }

        string directory = TempDirectory();
        _directories.Add(directory);
        string path = Path.Combine(directory, "project" + ProjectManifestJson.FileExtension);
        ProjectStore.Save(path, editor.Project);

        var session = new AuthoringSession();
        session.Open(path);
        session.SelectFile(EpisodeNamingBoard(session, chapterIds[0]));
        return session;
    }

    /// <summary>챕터와 그 판을 한 되돌리기 칸에 세운다 — 판이 생기는 일 하나.</summary>
    private static StoryFile NewBoard(AuthoringSession session, string chapterId)
    {
        string boardId = string.Empty;
        session.Editor.Batch(() =>
        {
            session.Editor.EnsureChapter(chapterId);
            boardId = session.Editor.EnsureChapterBoard(chapterId);
        });

        return session.Project.FindFile(boardId)!;
    }

    private static string EpisodeNamingBoard(AuthoringSession session, string chapterId) =>
        Vn.Authoring.Chapters.EpisodeNaming.BoardOf(session.Project, chapterId)!.Id;

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (string directory in _directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string TempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"VnTool.Session.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
