using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    private sealed record WriterDraft(string Project, string Basis, string Snapshot);
    private string? _draftPath;
    private string? _draftFingerprint;
    private bool _choosingDraft;
    private CancellationTokenSource? _draftDelay;

    private static string Fingerprint(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private void TrackWorkspaceDraft()
    {
        _session.Changed += (_, _) => QueueDraft();
        Closed += (_, _) => _draftDelay?.Cancel();
    }

    private async void QueueDraft()
    {
        _draftDelay?.Cancel();
        if (_draftPath == null || _choosingDraft || _studioLock != null) return;
        using var next = _draftDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(2000,next.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (next.IsCancellationRequested || _saving != null || _studioLock != null || _choosingDraft || !IsVisible) return;
                // Only the committed model is serializable. A later commit schedules its own checkpoint.
                if (!Checkpoint(out var error)) _session.SetStatus(error);
            });
        }
        catch (OperationCanceledException) when (next.IsCancellationRequested) { }
        finally { if (_draftDelay == next) _draftDelay = null; }
    }

    private void VerifyDraft(string path)
    {
        KedProject.CheckPath(path);
        string? current = File.Exists(path) ? Fingerprint(File.ReadAllText(path)) : null;
        if (current != _draftFingerprint) throw new IOException("다른 창에서 복구 파일을 변경했습니다.");
    }

    // The snapshot includes scene structure, IDs and translations. Never copy the
    // Workbench preview back into the manuscript or replace a different session's draft.
    private bool Checkpoint(out string error, string? snapshot = null)
    {
        error = "";
        try
        {
            if (_draftPath is not { } path || _session.ProjectHash == null)
                throw new IOException("작품 경로를 확인하세요.");
            snapshot ??= ProjectSnapshotCodec.Encode(_session.Project);
            VerifyDraft(path);
            if (snapshot == _session.SavedSnapshot)
            {
                if (_draftFingerprint != null) File.Delete(path);
                _draftFingerprint = null;
                return true;
            }
            var data = JsonSerializer.Serialize(new WriterDraft(_session.ProjectHash,
                Fingerprint(_session.SavedSnapshot),snapshot));
            string stamp = Fingerprint(data);
            if (_draftFingerprint == stamp) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    output.Write(Encoding.UTF8.GetBytes(data));
                    output.Flush(true);
                }
                VerifyDraft(path);
                File.Move(temp,path,_draftFingerprint != null);
                _draftFingerprint = stamp;
            }
            finally { File.Delete(temp); }
            return true;
        }
        catch (Exception e)
        {
            error = "초안 보관 실패 · 창을 닫지 말고 원고를 확인하세요. "+e.Message;
            return false;
        }
    }

    private static Window DraftDialog(string title,string message,params Button[] buttons)
    {
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 400 });
        foreach (var button in buttons) panel.Children.Add(button);
        return new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, Content = panel,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false, MinWidth = 340 };
    }

    private async void OfferWorkspaceDraft()
    {
        _choosingDraft = true;
        try
        {
            var story = KedProject.Require(_workspacePath!);
            string path = _draftPath = Path.Combine(story.Project,".ked","director-draft.json");
            KedProject.CheckPath(path);
            if (!File.Exists(path)) return;
            string json = File.ReadAllText(path);
            _draftFingerprint = Fingerprint(json);
            var draft = JsonSerializer.Deserialize<WriterDraft>(json) ?? throw new InvalidDataException(path);
            if (draft.Project == story.ProjectHash && draft.Snapshot == _session.SavedSnapshot)
            {
                if (!Checkpoint(out string error)) _session.SetStatus(error);
                return;
            }
            if (draft.Project == story.ProjectHash && draft.Basis == Fingerprint(_session.SavedSnapshot))
            {
                var restore = new Button { Content = "초안 복구", IsDefault = true };
                var skip = new Button { Content = "저장본 열기 · 초안 별도 보관", IsCancel = true };
                var dialog = DraftDialog("저장되지 않은 Director 원고",
                    "이 작품의 미저장 초안이 있습니다. 복구한 뒤 Ctrl+S로 저장하면 완본에 반영됩니다.",restore,skip);
                restore.Click += (_,_) => dialog.Close(true);
                skip.Click += (_,_) => dialog.Close(false);
                bool recover = await dialog.ShowDialog<bool>(this);
                VerifyDraft(path);
                if (recover)
                {
                    _session.RecoverStudioDraft(draft.Snapshot);
                    _displayDirty = null;
                    _workingRevision++;
                    _session.SetStatus("초안 복구 완료 · 원고를 확인하고 Ctrl+S로 저장하세요.");
                    return;
                }
            }
            string archive = Path.Combine(story.Project,".ked",$"director-draft-{Guid.NewGuid():N}.json");
            VerifyDraft(path);
            File.Move(path,archive);
            _draftFingerprint = null;
            _session.SetStatus("기존 초안을 별도 보관하고 저장본을 열었습니다 · "+archive);
        }
        catch (Exception e)
        {
            // Preserve unreadable evidence. Never overwrite it on a later edit.
            _draftPath = null;
            _session.SetStatus("이전 원고 초안을 확인하세요 · "+e.Message);
        }
        finally { _choosingDraft = false; }
    }
}
