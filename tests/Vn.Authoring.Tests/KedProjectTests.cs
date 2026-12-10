using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

/// <summary>
/// <b>ked 프로젝트</b>(2026-12-10 · 런타임 docs/PLAN_player.md §6) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 그 안의
/// <c>stories/&lt;이야기&gt;</c>에 든 프로젝트만 ked 프로젝트의 이야기다 — 게임 폴더와 연출 층의 자리가 정해져 있다.
/// </summary>
public sealed class KedProjectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vn-work", Guid.NewGuid().ToString("N"));

    public KedProjectTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Root()
    {
        string work = Path.Combine(_root, "work");
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work, KedProject.FileName), """{ "format": "ked-project/1", "name": "지어낸 프로젝트" }""");
        return work;
    }

    private static string Manifest(string folder)
    {
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, ProjectFolder.DefaultManifestName);
    }

    [Fact]
    public void 프로젝트_파일을_위로_올라가며_찾는다()
    {
        string work = Root();
        string deep = Path.Combine(work, "stories", "tale", "story");
        Directory.CreateDirectory(deep);

        Assert.Equal(work, KedProject.Find(deep));
        Assert.Equal(work, KedProject.Find(work + Path.DirectorySeparatorChar));
        Assert.Null(KedProject.Find(_root));   // ked 프로젝트 밖
    }

    [Fact]
    public void stories_아래의_것이_ked_프로젝트의_이야기다()
    {
        string work = Root();

        KedStory? story = KedProject.StoryOf(Manifest(Path.Combine(work, "stories", "tale")));

        Assert.NotNull(story);
        Assert.Equal(work, story.Project);
        Assert.Equal("tale", story.Story);
        Assert.Equal(Path.Combine(work, "game", "story", "tale"), story.GameFolder);
        Assert.Equal("game/story/tale", story.GameLabel);
        Assert.Equal(Path.Combine(work, "stories", "tale", "staging"), story.StagingFolder);
    }

    [Fact]
    public void 그_꼴이_아닌_자리의_것은_ked_프로젝트의_이야기가_아니다()
    {
        string work = Root();

        Assert.Null(KedProject.StoryOf(Manifest(work)));                                               // ked 프로젝트의 뿌리
        Assert.Null(KedProject.StoryOf(Manifest(Path.Combine(work, "drafts", "tale"))));               // stories 밖
        Assert.Null(KedProject.StoryOf(Manifest(Path.Combine(work, "stories", "tale", "old"))));       // 이야기 폴더보다 깊다
        Assert.Null(KedProject.StoryOf(Manifest(Path.Combine(_root, "stories", "tale"))));             // ked 프로젝트 밖
    }

    [Fact]
    public void 연출_층은_폴더가_있으면_있다()
    {
        KedStory story = KedProject.StoryOf(Manifest(Path.Combine(Root(), "stories", "tale")))!;
        Assert.False(story.HasStaging);

        Directory.CreateDirectory(story.StagingFolder);   // compose.json은 없어도 된다

        Assert.True(story.HasStaging);
    }
}
