using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Vn.App.Strings;
using Vn.Authoring.Serialization;

namespace Vn.App;

public partial class MainWindow
{
    // 작품 폴더를 선택해도 game/이나 내보낸 파일은 원고 후보가 아니다.
    // 단독 원고 폴더는 기존 ProjectFolder.Find 경로를 그대로 사용한다.
    private async void OpenKedStory(string root)
    {
        try
        {
            if (_savePort != null || PendingWorkspace)
            {
                _session.SetStatus(Ui.Main_SaveBeforeChangingStory);
                return;
            }
            var stories = Path.Combine(root, KedProject.StoriesFolderName);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            string[] folders = Directory.Exists(stories) && !File.GetAttributes(stories).HasFlag(FileAttributes.ReparsePoint)
                ? Directory.EnumerateDirectories(stories, "*", options)
                    .Where(f => !Path.GetFileName(f).StartsWith('.') &&
                        Directory.EnumerateFiles(f, "*" + ProjectManifestJson.FileExtension).Any())
                    .Order(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
            if (folders.Length == 0)
            {
                _session.SetStatus(Ui.Main_NoStoryInProject);
                return;
            }
            string? folder = folders.Length == 1 ? folders[0] : await PickKedStory(root, folders);
            if (folder == null || !IsVisible) return;
            var found = ProjectFolder.Find(folder);
            if (found.ManifestPath is not { } file || !File.Exists(Path.Combine(root, KedProject.FileName)))
            {
                _session.SetStatus(found.Problem ?? Ui.Main_NoStoryInProject);
                return;
            }
            _session.Open(file);
            NewMenuItem.Header = Ui.Main_StandaloneManuscript;
            ToolTip.SetTip(NewMenuItem, Ui.Main_StandaloneHint);
        }
        catch (Exception e) { Report(Ui.Main_OpenProject, e); }
    }

    private Task<string?> PickKedStory(string root, string[] folders)
    {
        var dialog = new Window
        {
            Width = 440, Height = 350, MinWidth = 320, MinHeight = 200,
            Title = Ui.Main_PickKedStory, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var title = new TextBlock { Text = root, TextTrimming = Avalonia.Media.TextTrimming.PrefixCharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 10) };
        ToolTip.SetTip(title, root);
        var list = new ListBox { ItemsSource = folders.Select(f => Path.GetFileName(f)).ToArray() };
        var open = new Button { Content = Ui.Main_OpenProject, IsDefault = true, IsEnabled = false };
        var cancel = new Button { Content = Ui.Confirm_Cancel, IsCancel = true };
        list.SelectionChanged += (_, _) => open.IsEnabled = list.SelectedIndex >= 0;
        open.Click += (_, _) => { if (list.SelectedIndex >= 0) dialog.Close(folders[list.SelectedIndex]); };
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Margin = new Thickness(0, 12, 0, 0), Children = { cancel, open } };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dialog.Content = new DockPanel { Margin = new Thickness(16), Children = { title, buttons, list } };
        return dialog.ShowDialog<string?>(this);
    }
}
