using Avalonia.Controls;
using Ked.Workspace;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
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
        if (call.Value is not { } key || !Guid.TryParseExact(key, "N", out _)) return "rejected";
        if (call.Command == "studioUnlock")
        {
            if (_studioLock == null && _lastStudioLock == key) return "completed";
            if (_studioLock != key || StudioOwnsProject()) return "rejected";
            return ReloadStudio(key);
        }
        if (_studioLock == key) return "completed";
        if (!IsEnabled || _studioLock != null || PendingWorkspace || _saving != null ||
            OwnedWindows.Any(w => w.IsVisible) || !StudioOwnsProject()) return "busy";
        _studioLock = key;
        _previousTitle = Title;
        IsEnabled = false;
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
                ReloadStudio(key);
                return;
            }
        }
    }

    private string ReloadStudio(string key)
    {
        try
        {
            using var permit = DirectorSave.WritePermit(KedProject.Require(_workspacePath!));
            string? line = WorkspaceLine;
            _session.OpenKed(_workspacePath!, hosted: true);
            RefreshShell();
            if (line != null) LocateWorkspaceLine(line);
            _session.SetStatus("완본에서 저장한 원고를 다시 읽었습니다.");
            _studioLock = null;
            _lastStudioLock = key;
            Title = _previousTitle;
            IsEnabled = true;
            return "completed";
        }
        catch (Exception e)
        {
            Title = "다시 열어 주세요 · 읽기 전용   |   " + e.Message;
            return "failed";
        }
    }
}
