using Avalonia;
using Avalonia.Controls;
using Ked.Workspace;
using Vn.App.Services;
using Vn.Authoring.Chapters;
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
    private bool _confirmRemoval;
    private long _saveDeadline;
    private bool _discardConfirmed;
    private bool PendingWorkspace => _session.IsDirty || InComposition ||
        DialogueEditor.HasPendingText || Graph.HasPendingWriting;

    private void PrepareSave(string key, string path)
    {
        _savePort = new WorkspaceWire(key + "-save", "save", path);
        StudioSave = preview => SaveWorkspace(preview);
        MainMenu.IsVisible = WorkFolderButton.IsVisible = false;
        Graph.ProjectNewCenterButton.IsEnabled = Graph.ProjectOpenCenterButton.IsEnabled = false;
        ChapterGraph.ProjectNewCenterButton.IsEnabled = false;
        PlayButton.Content = "저장 후 미리보기";
        PlayButton.IsEnabled = true;
        ToolTip.SetTip(PlayButton, "선택한 대사를 저장하고 미리 봅니다 (F6)");
        var save = new Button { Content = "저장·합성" };
        save.Click += (_, _) => SaveWorkspace(false);
        Grid.SetColumn(save,4);
        TopBar.Children.Add(save);
        Closing += (_, e) =>
        {
            if (_discardConfirmed || (_saving == null && !PendingWorkspace)) return;
            e.Cancel = true;
            if (_saving != null || InComposition) { _session.SetStatus("저장과 입력을 마친 뒤 닫으세요."); return; }
            ConfirmDiscard();
        };
    }

    private async void ConfirmDiscard()
    {
        var cancel = new Button { Content = "계속 편집", IsDefault = true, IsCancel = true };
        var discard = new Button { Content = "저장하지 않고 닫기" };
        var dialog = new Window { Title = "저장하지 않은 변경이 있습니다", SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false, MinWidth = 320,
            Content = new StackPanel { Margin = new Thickness(18), Spacing = 10, Children =
                { new TextBlock { Text = "입력을 버리고 창을 닫을까요?" }, cancel, discard } } };
        cancel.Click += (_, _) => dialog.Close(false);
        discard.Click += (_, _) => dialog.Close(true);
        if (await dialog.ShowDialog<bool>(this)) { _discardConfirmed = true; Close(); }
    }

    private async void SaveWorkspace(bool preview, bool confirmRemoval = false)
    {
        if (_saving != null || _savePort == null || _workspacePath == null) return;
        if (InComposition) { _session.SetStatus("입력을 확정한 뒤 저장하세요."); return; }
        Graph.HierarchyView.CommitOpenRename();
        ChapterGraph.HierarchyView.CommitOpenRename();
        var refused = DialogueEditor.CommitPendingEdits();
        _commitInspectorNote?.Invoke();
        Graph.FlushWriting();
        if (refused != null || Graph.ShowUnsavedWriting() > 0 || DialogueEditor.HasPendingText || Graph.HasPendingWriting)
        { _session.SetStatus(refused ?? "입력을 확인하세요."); return; }
        if (WorkspaceLine is not { } line) { _session.SetStatus("저장할 대사를 선택하세요."); return; }
        try
        {
            var story = KedProject.Require(_workspacePath);
            if (story.ProjectHash != _session.ProjectHash) throw new InvalidDataException(KedProject.FileName);
            KedProject.CheckPath(story.StagingFolder);
            if (!confirmRemoval && File.Exists(Path.Combine(story.StagingFolder, ".composed.json")) &&
                !Directory.EnumerateFiles(story.StagingFolder, "*.yarn").Any())
            {
                ConfirmFlyout.Show(PlayButton, _session, "마지막 연출을 삭제하고 대사만 저장할까요?", "대사만 저장",
                    () => SaveWorkspace(preview, confirmRemoval: true));
                return;
            }
        }
        catch (Exception e) { _session.SetStatus(e.Message); return; }
        _confirmRemoval = confirmRemoval;
        _exported = false;
        _saving = ProjectSnapshotCodec.Encode(_session.Project);
        _session.SetStatus("저장 요청 중");
        try
        {
            var request = _savePort.Create(preview ? "preview" : "save", line, ++_saveRevision, 50000);
            _saveDeadline = request.Deadline;
            var reply = await _savePort.Send(request);
            string result = reply?.Result ?? "unknown";
            if (result is "saved" or "sent" or "shown" or "review" or "previewFailed")
            {
                if (!_exported) { _session.SetStatus("내보내기 결과 미확인"); return; }
                if (_saving != ProjectSnapshotCodec.Encode(_session.Project))
                { _session.SetStatus("요청한 내용 저장 완료 · 이어서 편집한 내용은 미저장"); return; }
                _session.AcceptStudioSave();
            }
            _session.SetStatus(result switch
            {
                "saved" => "저장·합성 완료",
                "review" => "저장·합성 완료 · 연출 도구에서 대사 기준 문구를 검토하세요.",
                "sent" => "저장·합성 완료 · 게임 표시 미확인",
                "shown" => "저장·합성 완료 · 게임 표시 확인",
                "previewFailed" => "저장·합성 완료 · 미리보기 요청 실패",
                "busy" => "연출 편집을 마친 뒤 다시 저장하세요.",
                "conflict" => "외부 변경 · 입력을 보관하고 원본과 비교하세요.",
                "tools" => "연출 도구와 합성 명령 설치를 확인하세요.",
                "failed" => "저장 보류 · 도구 모음에서 원인을 확인하세요.",
                _ => "저장 결과 미확인 · 입력을 보관하고 원본을 확인하세요."
            });
        }
        finally { _saving = null; }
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
            DirectorSave.ExportCopy(copy.Manifest, ProjectSnapshotCodec.Decode(_saving), hash, _confirmRemoval);
            _exported = Environment.TickCount64 < call.Deadline;
            return _exported;
        }
        catch (Exception e) { _session.SetStatus(e.Message); return false; }
    }
}
