using Vn.App.Strings;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    private FileStream? _independentEditor;

    private void OpenStandalone(string path)
    {
        var permit = DirectorSave.WritePermit(KedProject.Require(path));
        try { _session.OpenKed(path); }
        catch { permit.Dispose(); throw; }
        _independentEditor?.Dispose();
        _independentEditor = permit;
    }

    private void OpenFolder(string root)
    {
        if (_savePort != null || PendingWorkspace)
        {
            _session.SetStatus(Ui.Main_SaveBeforeChangingStory);
            return;
        }
        string path = new KedStory(root).Manifest;
        if (!File.Exists(path)) throw new FileNotFoundException($"{Ui.Main_NoStoryInProject} · {path}");
        OpenStandalone(path);
        RefreshShell();
    }

    private void CreateLauncherStory(string path) => CreateProjectIn(path, firstChapter: true);

    internal bool CreateProjectIn(string path, bool firstChapter = false)
    {
        var story = KedProject.Require(path);
        if (_savePort != null || PendingWorkspace || File.Exists(path))
        {
            _session.SetStatus(Ui.Main_StoryConflict);
            return false;
        }
        _session.NewProject();
        _session.Initialize(story, firstChapter ? () =>
        {
            CreateChapterNow(null);
            if (_session.Project.Chapters.Count != 1) throw new InvalidDataException(Ui.Main_CouldnTCreateChapter);
        } : null);
        _independentEditor?.Dispose();
        _independentEditor = DirectorSave.WritePermit(story);
        _session.SetStatus(firstChapter ? Ui.Main_StoryReady : Ui.Main_CreatedNewProjectPressCreate);
        RefreshShell();
        RebuildFileList();
        MainTabs.SelectedItem = GraphTabItem;
        return true;
    }
}
