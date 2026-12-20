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
using Vn.Authoring.Serialization;

namespace Vn.App;

public sealed class StudioModule : IModule<Control>
{
    public Tool Tool => Tool.Director;
    public IView<Control> Open(Project project, Action<Change> notify, PlayerPort player)
    {
        var files = Directory.GetFiles(project.StoryFolder, "*.vnproject.json");
        if (files.Length != 1) throw new InvalidDataException("원고 한 편이 있는 이야기를 선택하세요.");
        return new Hierarchy(ProjectStore.Load(files[0]).Project, player);
    }

    private sealed class Hierarchy : IView<Control>
    {
        private readonly StoryProject _story;
        private readonly StoryHierarchy _tree;
        public Control Body { get; }
        public bool ReadOnly => true;

        public Hierarchy(StoryProject story, PlayerPort player)
        {
            _story = story;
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
                Child = new Border { Padding = new Thickness(12), Background = Brushes.White, Child = new DockPanel { Children = { bar, _tree } } }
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
            if (matches.Length != 1) return false;
            _tree.Show(matches[0]);
            return true;
        }
        public ViewState Deactivate() => new();
        public bool TryClose(CloseChoice choice, CancellationToken cancellation) =>
            choice != CloseChoice.Cancel && !cancellation.IsCancellationRequested;
        public void Dispose() { }
    }
}
#endif
