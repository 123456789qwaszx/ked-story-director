using Avalonia;
using Avalonia.Controls;
using Ked.Workspace;
using Vn.App.Services;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    private WorkspaceWire? _savePort;
    private string? _workspacePath;
    private long _saveRevision;
    private string? _saving;
    private bool _discardConfirmed;
    private bool PendingWorkspace => _session.IsDirty || InComposition ||
        DialogueEditor.HasPendingText || Graph.HasPendingWriting;

    private void PrepareSave(string key, string path)
    {
        _savePort = new WorkspaceWire(key + "-save", "save", path);
        StudioSave = SaveWorkspace;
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

    private async void SaveWorkspace(bool preview)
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
        _saving = ProjectSnapshotCodec.Encode(_session.Project);
        _session.SetStatus("저장 요청 중");
        try
        {
            var reply = await _savePort.Send(_savePort.Create(preview ? "preview" : "save",line,++_saveRevision,50000));
            string result = reply?.Result ?? "unknown";
            if (result is "saved" or "sent" or "shown" or "review" or "previewFailed")
            {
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
        if (_workspacePath == null || _saving == null || call.Revision != _saveRevision ||
            !Guid.TryParseExact(call.Value,"N",out var id) || Environment.TickCount64 >= call.Deadline) return false;
        try
        {
            var story = new FileInfo(_workspacePath).Directory!;
            var root = story.Parent!.Parent!;
            if (story.Parent.Name != "stories") return false;
            var dir = root;
            foreach (string name in new[] { $".ked-cast-{id:N}", "copy", "stories", story.Name })
            {
                dir = new DirectoryInfo(Path.Combine(dir.FullName,name));
                if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            }
            string file = Path.Combine(dir.FullName,Path.GetFileName(_workspacePath));
            if (!File.Exists(file) || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) return false;
            var project = ProjectSnapshotCodec.Decode(_saving);
            _session.SetStatus("임시 사본에 내보내기 · 합성 중");
            ProjectStore.Save(file,project);
            var chapters = project.Chapters.Select(c => new ChapterEntry(c.ChapterId,c.ToGraphModel(c.ChapterId))).ToArray();
            var result = new ChapterExportService().ExportAll(chapters,file,project);
            return result.AllExported && result.RemoveFailed is not { Count: > 0 } &&
                result.YarnProblems is not { Count: > 0 } && result.YarnWritten is { Count: > 0 };
        }
        catch (Exception) { return false; }
    }
}
