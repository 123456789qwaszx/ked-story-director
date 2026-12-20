#if K05_MODULE
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Ked.Studio.Contract;
using Vn.App.Theming;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Editing;
using Vn.Authoring.Serialization;

namespace Vn.App;

public sealed class StudioModule : IModule<Control>, IDialogueExporter
{
    public Tool Tool => Tool.Director;
    public IView<Control> Open(Project project, Action<Change> notify, PlayerPort player)
    {
        var files = Directory.GetFiles(project.StoryFolder, "*.vnproject.json");
        if (files.Length != 1) throw new InvalidDataException("원고 한 편이 있는 이야기를 선택하세요.");
        return new Hierarchy(ProjectStore.Load(files[0]).Project, player);
    }

    public void Export(Project draft, LineEdit edit)
    {
        string file = Directory.GetFiles(draft.StoryFolder, "*.vnproject.json").Single();
        var story = ProjectStore.Load(file).Project;
        var node = story.EnumerateNodes().OfType<DialogueNode>()
            .Single(n => n.Script.ActiveLines.Any(l => l.Id == edit.Id));
        var before = node.Script.Text(edit.Id);
        if (edit.Previous != before.Text || string.IsNullOrWhiteSpace(edit.Text) || edit.Text.IndexOfAny(['\r', '\n']) >= 0)
            throw new InvalidDataException("원본과 입력한 한 줄을 확인하세요.");
        var error = new ProjectEditor(story).SetScriptLineText(node.Id, edit.Id, before.Speaker, edit.Text);
        if (error != null) throw new InvalidDataException(error);
        ProjectStore.Save(file, story);
        var chapters = story.Chapters.Select(c => new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId))).ToArray();
        var result = new ChapterExportService().ExportAll(chapters, file, story);
        if (!result.AllExported || result.RemoveFailed is { Count: > 0 } || result.YarnProblems is { Count: > 0 }
            || result.YarnWritten is not { Count: > 0 })
            throw new InvalidDataException(result.Notice ?? "대사 층을 내보내지 못했습니다.");
    }

    private sealed class Hierarchy : IView<Control>, IDialogueView, ILinePosition
    {
        private readonly StoryProject _story;
        private readonly StoryHierarchy _tree;
        public Control Body { get; }
        public bool ReadOnly => false;

        private sealed record Line(string Id, string Speaker, string Text)
        {
            public override string ToString() => $"{Id}   {Speaker}";
        }

        private readonly ComboBox _lines = new() { MinWidth = 220 };
        private readonly TextBox _text = new() { PlaceholderText = "대사 한 줄", TextWrapping = TextWrapping.Wrap, ClearSelectionOnLostFocus = false };
        private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
        private readonly Button _retry = new() { Content = "백업 후 다시 합성", IsVisible = false };
        private Func<LineEdit, SaveReply>? _save;
        private Line[] _items;
        private int _index = -1;
        private string? _confirmation;
        private bool _preview;

        public string? CurrentLine => _index >= 0 ? _items[_index].Id : null;
        public bool Pending => _index >= 0 && (GraphEditorView.IsComposing(_text) || _items[_index].Text != _text.Text);
        public void Bind(Func<LineEdit, SaveReply> save) => _save = save;

        private Control Editor()
        {
            var apply = new Button { Content = "저장·합성" };
            var play = new Button { Content = "저장 후 이 줄 미리보기" };
            var revert = new Button { Content = "입력 취소" };
            _lines.ItemsSource = _items;
            _lines.SelectionChanged += (_, _) =>
            {
                int next = _lines.SelectedIndex;
                if (next < 0 || next == _index) return;
                if (Pending)
                {
                    _lines.SelectedIndex = _index;
                    _message.Text = "대사를 저장하거나 입력을 취소한 뒤 이동하세요.";
                    return;
                }
                _index = next;
                Reset();
            };
            _text.TextChanged += (_, _) =>
            {
                _retry.IsVisible = false;
                _confirmation = null;
                if (Pending) _message.Text = "미저장 · 게임에 아직 반영되지 않았습니다.";
            };
            _lines.SelectedIndex = 0;
            revert.Click += (_, _) => { if (!GraphEditorView.IsComposing(_text)) Reset(); };
            apply.Click += (_, _) => Apply(false);
            play.Click += (_, _) => Apply(true);
            _retry.Click += (_, _) => Apply(_preview, _confirmation);
            var panel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 12), Spacing = 8,
                Children =
                {
                    new WrapPanel { Children = { _lines, apply, play, revert, _retry } },
                    _text, new ScrollViewer { MaxHeight = 115, Content = _message }
                }
            };
            panel.IsVisible = _items.Length > 0;
            DockPanel.SetDock(panel, Dock.Top);
            return panel;
        }

        private void Reset()
        {
            _text.IsUndoEnabled = false;
            _text.Text = _items[_index].Text;
            _text.IsUndoEnabled = true;
            _message.Text = "대사를 수정한 뒤 저장하세요. 연출은 줄 ID로 연결됩니다.";
            _confirmation = null;
            _retry.IsVisible = false;
        }

        private void Apply(bool preview, string? confirmation = null)
        {
            if (_save == null || _index < 0 || GraphEditorView.IsComposing(_text))
            {
                _message.Text = "한글 입력을 확정한 뒤 저장하세요.";
                return;
            }
            var line = _items[_index];
            var text = _text.Text ?? "";
            var result = _save(new(line.Id, line.Text, text, preview, confirmation));
            if (result.Saved) _items[_index] = line with { Text = text };
            _message.Text = result.Message;
            _confirmation = result.Confirmation;
            _retry.IsVisible = result.Confirmation != null;
            _preview = preview;
            _text.Focus();
        }

        public Hierarchy(StoryProject story, PlayerPort player)
        {
            _story = story;
            _items = (from node in story.EnumerateNodes().OfType<DialogueNode>()
                      from line in node.Script.ActiveLines
                      let body = node.Script.Text(line.Id)
                      select new Line(line.Id, body.Speaker, body.Text)).ToArray();
            ThemeService.PrepareHierarchy();
            _tree = new StoryHierarchy { ReadOnly = true, Foreground = Brushes.Black };
            _tree.Resources["TextMd"] = 12d;
            _tree.Rebuild(story.Title, story.Chapters.Select(c =>
                new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId))).ToArray());
            var start = new Button { Content = "이야기 처음부터 재생" };
            var state = new TextBlock { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0) };
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { start, state } };
            DockPanel.SetDock(bar, Dock.Top);
            start.Loaded += (_, _) =>
            {
                var info = player.Inspect();
                start.IsEnabled = info.Problem == null;
                state.Text = info.Problem ?? $"{info.Label} · 일반 재생 시 이어하기가 바뀔 수 있습니다.";
            };
            start.Click += (_, _) => state.Text = player.Send(new StartStory()).Message;
            Body = new ThemeVariantScope
            {
                RequestedThemeVariant = ThemeVariant.Light,
                Child = new Border { Padding = new Thickness(12), Background = Brushes.White, Child = new DockPanel { Children = { bar, Editor(), _tree } } }
            };
        }

        public bool Activate(Target? target)
        {
            if (target == null) return true;
            if (target is not { Line: { } id, Resource: null }) return false;
            var matches = (from chapter in _story.Chapters
                           from node in _story.EnumerateNodes().OfType<DialogueNode>()
                           where node.Script.FindLine(id) != null
                           from episode in chapter.Episodes
                           where episode.EpisodeId == node.MarkedEpisodeId
                           select new HierarchyPick(HierarchyKind.Episode, chapter.ChapterId, episode.SceneId, episode.EpisodeId)).Take(2).ToArray();
            int index = Array.FindIndex(_items, item => item.Id == id);
            if (matches.Length != 1 || index < 0 || Array.FindLastIndex(_items, item => item.Id == id) != index ||
                (Pending && _index != index)) return false;
            _lines.SelectedIndex = index;
            _tree.Show(matches[0]);
            return true;
        }
        public ViewState Deactivate() => new(Pending);
        public bool TryClose(CloseChoice choice, CancellationToken cancellation) =>
            choice != CloseChoice.Cancel && !cancellation.IsCancellationRequested && (choice == CloseChoice.Discard || !Pending);
        public void Dispose() { }
    }
}
#endif
