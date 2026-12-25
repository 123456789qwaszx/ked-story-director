using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

public sealed class ProjectFolderTests
{
    private static string Temp()
    {
        string path = Path.Combine(Path.GetTempPath(), "vn-folder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void 내보내기는_exported에만_쓰고_나간_자리를_말한다()
    {
        // 보낼 곳(게임 폴더 등)은 저장할 때 ExportDelivery가 비춘다 — 내보내기 자체는 exported/만 쓴다(2026-11-17).
        string root = Temp();

        try
        {
            string manifest = Path.Combine(root, "project.vnproject.json");

            var editor = new ProjectEditor(new StoryProject());
            editor.EnsureChapter("ch01");
            editor.AddEpisode("ch01", "ep01", "첫 에피소드", 0, 0, sceneId: "ep01");
            ProjectStore.Save(manifest, editor.Project);

            var entries = new[] { new ChapterEntry("ch01", editor.FindChapter("ch01")!.ToGraphModel("ch01")) };
            ChapterExportRun run = new ChapterExportService().ExportAll(entries, manifest, editor.Project);

            Assert.True(run.AllExported);
            Assert.Equal([ChapterExportService.ExportPathFor(manifest, "ch01")], run.Written);
            Assert.Contains("진행 JSON → exported/ (ch01.progression.json)", run.WhereNotice);
            Assert.DoesNotContain("복제한 곳", run.WhereNotice);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
