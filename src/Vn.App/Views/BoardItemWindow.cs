using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Model;

namespace Vn.App.Views;

/// <summary>글을 확정할 때만 한 번 편집한다. 취소하거나 창을 닫으면 새 요소도 남지 않는다.</summary>
internal sealed class BoardItemWindow : Window
{
    internal TextBox TitleBox { get; }
    internal TextBox BodyBox { get; }
    internal ComboBox ToneBox { get; }
    internal Button ApplyButton { get; }
    internal CheckBox FitBox { get; }
    internal TextBlock Count { get; } = new() { FontSize = Skin.Font(12), Opacity = 0.78 };

    internal BoardItemWindow(BoardItem draft, bool first, bool linked = false, FontFamily? boardFont = null)
    {
        Title = linked ? Ui.Pin_Edit : KindName(draft.Kind);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Width = Math.Clamp(640 * Skin.FontScale, 580, 820);
        Height = Math.Clamp(590 * Skin.FontScale, 560, 720);
        MinWidth = 470;
        MinHeight = 470;
        CanResize = true;

        TitleBox = new TextBox { Text = draft.Title, IsReadOnly = linked };
        BodyBox = new TextBox
        {
            Text = draft.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            FontSize = Skin.Font(15), Padding = new Thickness(12, 10),
            VerticalContentAlignment = VerticalAlignment.Top
        };
        ScrollViewer.SetVerticalScrollBarVisibility(BodyBox, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        ToneBox = new ComboBox
        {
            ItemsSource = new[] { Ui.Author_Blue, Ui.Author_Green, Ui.Author_Amber },
            SelectedIndex = (int)draft.Tone, MinWidth = 108
        };
        FitBox = new CheckBox
        {
            Content = Ui.Author_FitOnApply,
            IsVisible = draft.Kind != BoardItemKind.Frame,
            IsChecked = draft.Kind != BoardItemKind.Frame && draft.Id.Length == 0
        };
        var cancel = new Button { Content = Ui.Settings_Cancel, IsCancel = true };
        cancel.Click += (_, _) => Close();
        ApplyButton = new Button { Content = Ui.Author_Apply, IsDefault = true, Classes = { "primary" } };
        void Apply()
        {
            if (!ApplyButton.IsEnabled)
            {
                return;
            }

            var result = draft with
            {
                Title = TitleBox.Text!.Trim(), Body = BodyBox.Text ?? "", Tone = (BoardTone)ToneBox.SelectedIndex
            };
            Close(FitBox.IsChecked == true ? BoardItemText.Fit(result, boardFont ?? FontFamily, linked) : result);
        }

        ApplyButton.Click += (_, _) => Apply();
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Enter && PlatformKeys.HasCommand(args.KeyModifiers))
            {
                args.Handled = true;
                Apply();
            }
        }, RoutingStrategies.Tunnel);
        void Check() => ApplyButton.IsEnabled = !string.IsNullOrWhiteSpace(TitleBox.Text);
        void CountText()
        {
            string value = BodyBox.Text ?? "";
            int lines = value.Length == 0 ? 0 : value.Count(c => c == '\n') + 1;
            Count.Text = string.Format(Ui.Author_TextCount, lines,
                System.Globalization.StringInfo.ParseCombiningCharacters(value).Length);
        }

        TitleBox.TextChanged += (_, _) => Check();
        BodyBox.TextChanged += (_, _) => CountText();
        Check();
        CountText();
        Opened += (_, _) =>
        {
            if (linked || draft.Id.Length > 0 && draft.Kind == BoardItemKind.Note)
            {
                BodyBox.Focus();
            }
            else
            {
                TitleBox.Focus();
                TitleBox.SelectAll();
            }
        };

        var form = new Grid
        {
            Margin = new Thickness(24), RowSpacing = 10, RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto,Auto,Auto")
        };
        Content = form;
        void Add(Control child)
        {
            Grid.SetRow(child, form.Children.Count);
            form.Children.Add(child);
        }

        Add(new TextBlock { Text = Title, FontSize = Skin.Font(20), FontWeight = FontWeight.Bold });
        Add(new TextBlock { Text = linked ? Ui.Pin_Owner : Ui.Author_Title });
        Add(TitleBox);
        DockPanel.SetDock(Count, Dock.Right);
        Add(new DockPanel
        {
            Children = { Count, new TextBlock { Text = linked ? Ui.Pin_Body : Ui.Author_Body } }
        });
        Add(BodyBox);
        DockPanel.SetDock(FitBox, Dock.Right);
        Add(new DockPanel
        {
            Children =
            {
                FitBox,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 12,
                    Children = { new TextBlock { Text = Ui.Author_Color, VerticalAlignment = VerticalAlignment.Center }, ToneBox }
                }
            }
        });
        Add(new TextBlock
        {
            Text = linked ? Ui.Pin_Usage : Ui.Author_Usage + (first ? "\n" + Ui.Author_Compatibility : ""),
            FontSize = Skin.Font(12), TextWrapping = TextWrapping.Wrap, Opacity = 0.82
        });
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, ApplyButton }
        };
        DockPanel.SetDock(actions, Dock.Right);
        Add(new DockPanel
        {
            Children =
            {
                actions,
                new TextBlock
                {
                    Text = string.Format(Ui.Author_ApplyKeys, PlatformKeys.IsMac ? "⌘" : "Ctrl"),
                    FontSize = Skin.Font(12), Opacity = 0.74, TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        });
    }

    internal static string KindName(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Frame => Ui.Author_Frame,
        BoardItemKind.Heading => Ui.Author_Heading,
        _ => Ui.Author_Note
    };
}
