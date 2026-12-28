using Avalonia.Controls;
using Ked.Workspace;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    private StudioReader? _reader;
    private string? _loadedVersion;
    private string StudioVersion() => EditorVersion.Read(_workspacePath!, true);
    private string? _studioLock;
    private string? _lastStudioLock;
    private string? _previousTitle;

    private bool StudioOwnsProject()
    {
        try
        {
            using var reader = DirectorSave.WritePermit(KedProject.Require(_workspacePath!));
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private string ChangeStudioLock(WorkspaceCall call)
    {
        if (call.Command == "studioSync")
        {
            if (call.Value?.Split(':') is not [var token, var expected] || token != _studioLock || !StudioOwnsProject()) return "rejected";
            return ReadStudio(expected);
        }
        if (call.Value is not { } key || !Guid.TryParseExact(key, "N", out _)) return "rejected";
        if (call.Command == "studioUnlock")
        {
            if (_studioLock == null && _lastStudioLock == key) return "completed";
            if (_studioLock != key || StudioOwnsProject()) return "rejected";
            return ResumeStudio(key);
        }
        if (_studioLock == key) return "completed";
        if (!IsEnabled || _studioLock != null || PendingWorkspace || _saving != null ||
            OwnedWindows.Any(w => w.IsVisible) || !StudioOwnsProject()) return "busy";
        try
        {
            _loadedVersion = StudioVersion();
            var project = _session.Project;
            _reader!.ShowSnapshot(project.Chapters.SelectMany(chapter =>
                Vn.Authoring.Chapters.ChapterYarnExporter.Export(chapter.ToGraphModel(chapter.ChapterId), project))
                .Select(f => (f.FileName, f.Text)), WorkspaceLine);
        }
        catch (Exception) { _reader?.Restore(); return "failed"; }
        _studioLock = key;
        _previousTitle = Title;
        Title = "완본 편집 중 · 읽기 전용   |   " + Title;
        _ = WatchStudio(key);
        return "completed";
    }

    // Kernel handle ownership survives long edits and ends even on a host crash.
    private async Task WatchStudio(string key)
    {
        while (_studioLock == key && IsVisible)
        {
            await Task.Delay(1500);
            if (_studioLock == key && IsVisible && !StudioOwnsProject())
            {
                ResumeStudio(key);
                return;
            }
        }
    }

    // Read only, while Workbench still holds the exclusive project handle.
    private string ReadStudio(string? expected)
    {
        try
        {
            string current = StudioVersion();
            if (expected != null && current != expected) return "stale";
            if (_loadedVersion != current)
            {
                string? line = WorkspaceLine;
                _session.OpenKed(_workspacePath!, hosted: true);
                RefreshShell();
                if (line != null) LocateWorkspaceLine(line);
                if (StudioVersion() != current) return "stale";
                _loadedVersion = current;
            }
            return "completed";
        }
        catch (Exception e)
        {
            Title = "반영 보류 · 읽기 전용   |   " + e.Message;
            return "failed";
        }
    }

    private string ResumeStudio(string key)
    {
        // Also handles a dead host. Never enable an editor with unverified data.
        if (ReadStudio(null) != "completed" || StudioOwnsProject()) return "failed";
        _studioLock = null;
        _lastStudioLock = key;
        Title = _previousTitle;
        _reader!.Restore();
        return "completed";
    }
}
