using Avalonia;
using Avalonia.Controls;
using Ked.Workspace;
using Vn.App.Services;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.App.Views;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    private WorkspaceWire? _savePort;
    private string? _workspacePath;
    private long _saveRevision;
    private string? _saving;
    private bool _exported;
    private string? _approvedRemoval;
    private long _saveDeadline;
    private bool _closeConfirmed;
    private bool _closingPrompt;
    private string? _exportError;
    private bool PendingWorkspace => _session.IsDirty || InComposition ||
        DialogueEditor.HasPendingText || Graph.HasPendingWriting;

    private void PrepareSave(string key, string path)
    {
        _savePort = new WorkspaceWire(key + "-save", "save", path);
        TrackWorkspaceDraft();
        StudioSave = () => SaveWorkspace();
        MainMenu.IsVisible = WorkFolderButton.IsVisible = false;
        Graph.ProjectNewCenterButton.IsEnabled = Graph.ProjectOpenCenterButton.IsEnabled = false;
        ChapterGraph.ProjectNewCenterButton.IsEnabled = false;
        var save = new Button { Content = "저장" };
        save.Click += (_, _) => SaveWorkspace();
        Grid.SetColumn(save,4);
        TopBar.Children.Add(save);
        Closing += (sender, e) =>
        {
            if (_closeConfirmed) return;
            if (!_choosingDraft && _saving == null && !PendingWorkspace)
            {
                if (_draftFingerprint != null) Checkpoint(out _);
                return;
            }
            e.Cancel = true;
            if (_closingPrompt || _choosingDraft) return;
            if (_saving != null || InComposition) { _session.SetStatus("저장과 입력을 마친 뒤 닫으세요."); return; }
            ConfirmClose();
        };
    }

    private async void ConfirmClose()
    {
        _closingPrompt = true;
        var cancel = new Button { Content = "계속 편집", IsCancel = true };
        var save = new Button { Content = "저장하고 닫기", IsDefault = true };
        var keep = new Button { Content = "초안 보관 후 닫기" };
        var dialog = DraftDialog("저장하지 않은 변경이 있습니다",
            "완본에는 미저장 원고의 미리보기가 표시됩니다. 초안만 보관하면 다음에 스토리를 열 때 복구할 수 있습니다.",
            save,keep,cancel);
        cancel.Click += (_, _) => dialog.Close("");
        save.Click += (_, _) => dialog.Close("save");
        keep.Click += (_, _) => dialog.Close("keep");
        string? choice;
        try { choice = await dialog.ShowDialog<string>(this); }
        finally { _closingPrompt = false; }
        if (choice == "save") SaveWorkspace(closeAfter:true);
        else if (choice == "keep" && CommitWriting())
        {
            if (!Checkpoint(out var error)) { _session.SetStatus(error); return; }
            _closeConfirmed = true;
            Close();
        }
    }

    private bool CommitWriting()
    {
        if (InComposition) { _session.SetStatus("입력을 확정한 뒤 저장하세요."); return false; }
        Graph.HierarchyView.CommitOpenRename();
        ChapterGraph.HierarchyView.CommitOpenRename();
        var refused = DialogueEditor.CommitPendingEdits();
        _commitInspectorNote?.Invoke();
        Graph.FlushWriting();
        if (refused != null || Graph.ShowUnsavedWriting() > 0 || DialogueEditor.HasPendingText || Graph.HasPendingWriting)
        { _session.SetStatus(refused ?? "입력을 확인하세요."); return false; }
        return true;
    }

    private async void SaveWorkspace(string? approvedRemoval = null, bool closeAfter = false)
    {
        if (_studioLock != null || _saving != null || _savePort == null || _workspacePath == null ||
            _choosingDraft || !CommitWriting()) return;
        string snapshot = ProjectSnapshotCodec.Encode(_session.Project);
        bool backedUp = Checkpoint(out var backupError,snapshot);
        // A save publishes the entire manuscript. Creating a scene, switching boards
        // or clicking empty space may leave the dialogue inspector without a cursor.
        string? line = WorkspaceLine ?? _session.Project.EnumerateNodes().OfType<DialogueNode>()
            .SelectMany(node => node.Script.ActiveLines).Select(item => item.Id).FirstOrDefault();
        if (string.IsNullOrEmpty(line)) { _session.SetStatus("원고에 저장할 대사를 한 줄 이상 작성하세요."); return; }
        try
        {
            var story = KedProject.Require(_workspacePath);
            if (story.ProjectHash != _session.ProjectHash) throw new InvalidDataException(KedProject.FileName);
            if (ExportDelivery.PendingRemoval(story) is { } pending && pending != approvedRemoval)
            {
                ConfirmFlyout.Show(SettingsButton, _session, "마지막 연출을 삭제하고 대사만 저장할까요?", "대사만 저장",
                    () => SaveWorkspace(pending,closeAfter));
                return;
            }
        }
        catch (Exception e) { _session.SetStatus(e.Message); return; }
        _approvedRemoval = approvedRemoval;
        _exported = false;
        _exportError = null;
        _saving = snapshot;
        _session.SetStatus("저장 요청 중");
        try
        {
            var request = _savePort.Create("save", line, ++_saveRevision, 50000);
            _saveDeadline = request.Deadline;
            var reply = await _savePort.Send(request);
            string result = reply?.Result ?? "unknown";
            if (result is "saved" or "review")
            {
                if (!_exported) { _session.SetStatus("내보내기 결과 미확인"); return; }
                _session.AcceptStudioSave(snapshot);
                _displayDirty = null;
                _workingRevision++;
                if (!Checkpoint(out string error) && _session.IsDirty) { _session.SetStatus(error); return; }
                if (PendingWorkspace)
                { _session.SetStatus("요청한 내용 저장 완료 · 이어서 편집한 내용은 미저장"); return; }
                _session.SetStatus(result == "saved" ? "저장·합성 완료" :
                    "저장·합성 완료 · Workbench 완본에서 변경한 대사의 연출을 확인하세요.");
                if (closeAfter) { _closeConfirmed = true; Close(); }
                return;
            }
            string? reason = _exportError;
            if (reason == null && reply?.Features.Contains("saveReason") == true)
            {
                var detail = await _savePort.Send(_savePort.Create("saveReason",null,request.Revision,1500));
                if (detail?.Result is { Length: > 0 } text && text != "rejected") reason = text;
            }
            reason ??= result switch
            {
                "busy" or "rejected" => "Workbench의 편집을 마친 뒤 다시 저장하세요.",
                "conflict" => "외부 변경 · 입력을 보관하고 원본과 비교하세요.",
                "failed" => "Workbench의 저장 상태를 확인하세요.",
                _ => "저장 결과를 확인하지 못했습니다."
            };
            _session.SetStatus("저장 보류 · "+reason+" · "+(backedUp ? "미저장 초안 보관됨" : backupError));
        }
        finally { _saving = null; _approvedRemoval = null; if (_session.IsDirty) QueueDraft(); }
    }

    // 임의 경로를 받지 않는다. 현재 저장 요청에 한해 같은 작품의 기존 임시 사본에 쓴다.
    internal bool ExportWorkspace(WorkspaceCall call)
    {
        if (_exported || _workspacePath == null || _saving == null || call.Revision != _saveRevision || call.Deadline > _saveDeadline ||
            !Guid.TryParseExact(call.Value,"N",out var id) || Environment.TickCount64 >= call.Deadline) return false;
        try
        {
            if (_session.ProjectHash is not { } hash || id == Guid.Empty || call.Value != id.ToString("N")) return false;
            var story = KedProject.Require(_workspacePath);
            if (story.ProjectHash != hash) return false;
            var copy = new KedStory(Path.Combine(story.Project, ".ked", id.ToString("N"), "copy"));
            _session.SetStatus("임시 사본에 내보내기 · 합성 중");
            bool confirmed = _approvedRemoval != null && _approvedRemoval == ExportDelivery.PendingRemoval(copy);
            DirectorSave.ExportCopy(copy.Manifest, ProjectSnapshotCodec.Decode(_saving), hash, confirmed);
            _exported = Environment.TickCount64 < call.Deadline;
            return _exported;
        }
        catch (Exception e) { _exportError = e.Message; _session.SetStatus(e.Message); return false; }
    }
}
