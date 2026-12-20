#if K05_MODULE
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Vn.App.Services;
using Ked.Studio.Contract;
using Vn.App.Theming;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;

namespace Vn.App;

public sealed class StudioModule : IModule<Control>, IDialogueExporter
{
    public Tool Tool => Tool.Director;
    public IView<Control> Open(Project project, Action<Change> notify, PlayerPort player)
    {
        var files = Directory.GetFiles(project.StoryFolder, "*.vnproject.json");
        if (files.Length != 1) throw new InvalidDataException("원고 한 편이 있는 이야기를 선택하세요.");
        return MainWindow.OpenStudio(this, files[0], player);
    }

    // 계약 4의 저장 콜백 안에서만 화면의 편집 모델을 임시 작품으로 내보낸다.
    // 원본과 합성본 교체는 호스트가 맡는다. 다른 탭의 요청이나 재진입은 받지 않는다.
    private (LineEdit Edit, StoryProject Project)? _export;

    internal SaveReply Save(StoryProject story, LineEdit edit, Func<LineEdit, SaveReply> save)
    {
        if (_export != null) return new(false, "이미 저장 중입니다.");
        _export = (edit, story);
        try { return save(edit); }
        finally { _export = null; }
    }

    public void Export(Project draft, LineEdit edit)
    {
        if (_export is not { } pending || !ReferenceEquals(pending.Edit, edit))
            throw new InvalidOperationException("현재 편집 화면에서 저장하세요.");
        string file = Directory.GetFiles(draft.StoryFolder, "*.vnproject.json").Single();
        var original = ProjectStore.Load(file).Project.EnumerateNodes().OfType<DialogueNode>()
            .SingleOrDefault(n => n.Script.ActiveLines.Any(l => l.Id == edit.Id));
        if ((original?.Script.Text(edit.Id).Text ?? string.Empty) != edit.Previous ||
            string.IsNullOrWhiteSpace(edit.Text) || edit.Text.IndexOfAny(['\r', '\n']) >= 0)
            throw new InvalidDataException("원본과 입력한 한 줄을 확인하세요.");

        var story = pending.Project;
        ProjectStore.Save(file, story);
        var chapters = story.Chapters.Select(c => new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId))).ToArray();
        var result = new ChapterExportService().ExportAll(chapters, file, story);
        if (!result.AllExported || result.RemoveFailed is { Count: > 0 } || result.YarnProblems is { Count: > 0 }
            || result.YarnWritten is not { Count: > 0 })
            throw new InvalidDataException(result.Notice ?? "대사 층을 내보내지 못했습니다.");
    }
}

public partial class MainWindow
{
    internal static IView<Control> OpenStudio(StudioModule module, string file, PlayerPort player)
    {
        var resources = ThemeService.PrepareEditor();
        var window = new MainWindow(null, StoryStart.Open, hosted: true);
        try { return new StudioEditor(window, module, file, player, resources); }
        catch { window.Close(); throw; }
    }

    // 창 자체는 표시하지 않는다. 독립판이 만든 두 판과 인스펙터, 계층을 그대로 탭에 옮긴다.
    private sealed class StudioEditor : IView<Control>, IDialogueView, ILinePosition
    {
        private readonly MainWindow _window;
        private readonly StudioModule _module;
        private readonly Button _retry = new() { Content = "백업 후 다시 합성", IsVisible = false };
        private Func<LineEdit, SaveReply>? _save;
        private (string Code, string Snapshot, bool Preview)? _offer;
        private AuthoringSession Session => _window._session;
        public bool ReadOnly => false;
        public Control Body { get; }
        public string? CurrentLine => Session.SelectedNode is DialogueNode node &&
            node.Id == _window.DialogueEditor.NodeId && _window.DialogueEditor.SelectedLineId is { } id &&
            node.Script.ActiveLines.Any(l => l.Id == id) ? id : null;
        private bool Typing => _window.DialogueEditor.HasPendingText || _window.Graph.HasPendingWriting;
        public bool Pending => Composing() || Typing || Session.IsDirty;

        public StudioEditor(MainWindow window, StudioModule module, string file, PlayerPort player, ResourceDictionary resources)
        {
            _window = window;
            _module = module;
            var editor = (Control)window.Content!;
            window.Content = null;
            window.MainMenu.IsVisible = window.WorkFolderButton.IsVisible = window.SettingsButton.IsVisible = false;
            window.ProjectPathText.IsVisible = false;
            window.Graph.ProjectNewCenterButton.IsEnabled = window.Graph.ProjectOpenCenterButton.IsEnabled = false;
            window.ChapterGraph.ProjectNewCenterButton.IsEnabled = false;
            window.StudioSave = preview => Apply(preview);
            window.PlayButton.Content = "저장 후 이 줄 미리보기";
            window.PlayButton.IsEnabled = true;
            ToolTip.SetTip(window.PlayButton, "선택한 대사를 저장하고 미리 봅니다 (F6)");
            var start = new Button { Content = "이야기 처음부터 재생" };
            start.Click += (_, _) => Session.SetStatus(player.Send(new StartStory()).Message);
            start.Loaded += (_, _) =>
            {
                var info = player.Inspect();
                start.IsEnabled = info.Problem == null;
                ToolTip.SetTip(start, info.Problem ?? $"{info.Label} · 이어하기가 바뀔 수 있습니다.");
            };
            var save = new Button { Content = "저장·합성" };
            save.Click += (_, _) => Apply(false);
            _retry.Click += (_, _) => { if (_offer is { } retry) Apply(retry.Preview, retry.Code); };
            var cancel = new Button { Content = "입력 취소" };
            var discard = new Button { Content = "미저장 편집 모두 취소", IsVisible = false };
            cancel.Click += (_, _) => discard.IsVisible = Pending && !Composing() && !discard.IsVisible;
            discard.Click += (_, _) =>
            {
                discard.IsVisible = false;
                if (!Pending || Composing()) return;
                var line = CurrentLine;
                Session.DiscardStudioEdits();
                if (line != null) Activate(new Target(line));
                Session.SetStatus("마지막 저장 상태로 돌아왔습니다.");
            };
            ToolTip.SetTip(cancel, "저장하지 않은 편집을 모두 취소하려면 아래에서 확인하세요.");
            DockPanel.SetDock(discard, Dock.Bottom);
            var actions = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6,
                Children = { save, cancel, start }
            };
            Grid.SetColumn(actions, 4);
            window.TopBar.Children.Add(actions);
            DockPanel.SetDock(_retry, Dock.Bottom);
            Body = new ThemeVariantScope
            {
                RequestedThemeVariant = ThemeVariant.Light, Resources = resources,
                Child = new DockPanel { Background = Brushes.White, Children = { discard, _retry, editor } }
            };
            Session.Changed += (_, _) => { discard.IsVisible = false; _retry.IsVisible = false; _offer = null; };
            Session.OpenInStudio(file);
        }

        private bool Composing() => TopLevel.GetTopLevel(Body)?.FocusManager?.GetFocusedElement() is TextBox box &&
            GraphEditorView.IsComposing(box);

        public bool Activate(Target? target)
        {
            if (target == null) return true;
            if (target is not { Line: { } id, Resource: null } || Composing()) return false;
            var nodes = Session.Project.EnumerateNodes().OfType<DialogueNode>()
                .Where(node => node.Script.ActiveLines.Any(l => l.Id == id)).Take(2).ToArray();
            if (nodes.Length != 1 || _window.PickOf(nodes[0]) is not { } pick) return false;
            if (Pending) return CurrentLine == id;
            _window.MainTabs.SelectedItem = _window.GraphTabItem;
            _window.PickInDirector(pick);
            _window.DialogueEditor.FollowCaretLine(nodes[0].Id, id);
            return CurrentLine == id;
        }

        public void Bind(Func<LineEdit, SaveReply> save) => _save = save;

        private void Apply(bool preview, string? confirmation = null)
        {
            if (_save == null || Composing()) { Session.SetStatus("입력을 확정한 뒤 저장하세요."); return; }
            _window.Graph.HierarchyView.CommitOpenRename();
            _window.ChapterGraph.HierarchyView.CommitOpenRename();
            var refused = _window.DialogueEditor.CommitPendingEdits();
            _window._commitInspectorNote?.Invoke();
            _window.Graph.FlushWriting();
            if (refused != null || _window.Graph.ShowUnsavedWriting() > 0 || Typing)
            {
                Session.SetStatus(refused ?? "입력 중인 내용을 확인하세요.");
                return;
            }
            if (CurrentLine is not { } id || Session.SelectedNode is not DialogueNode node)
            {
                Session.SetStatus("저장할 대사를 선택하세요.");
                return;
            }
            var snapshot = ProjectSnapshotCodec.Encode(Session.Project);
            if (confirmation != null && _offer?.Snapshot != snapshot)
            {
                Session.SetStatus("편집 내용이 바뀌었습니다. 다시 비교하세요.");
                return;
            }
            string text = node.Script.Text(id).Text;
            var saved = Session.LastSavedProject().FindDialogue(node.Id);
            string previous = saved?.Script.FindLine(id) != null ? saved.Script.Text(id).Text : string.Empty;
            var reply = _module.Save(Session.Project, new LineEdit(id, previous, text, preview, confirmation), _save);
            if (reply.Saved)
            {
                Session.AcceptStudioSave();
                _window._displayDirty = null;
            }
            _offer = reply.Confirmation is { } code ? (code, snapshot, preview) : null;
            _retry.IsVisible = _offer != null;
            Session.SetStatus(reply.Message);
        }

        public ViewState Deactivate() => new(Pending);
        public bool TryClose(CloseChoice choice, CancellationToken cancellation) =>
            choice != CloseChoice.Cancel && !cancellation.IsCancellationRequested && (choice == CloseChoice.Discard || !Pending);

        public void Dispose()
        {
            _save = null;
            _window.StudioSave = null;
            _window.Close();
        }
    }
}
#endif
