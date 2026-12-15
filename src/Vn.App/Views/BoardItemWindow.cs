using Avalonia;
using Avalonia.Controls;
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

    internal BoardItemWindow(BoardItem draft, bool first, bool linked = false)
    {
        Title = linked ? Ui.Pin_Edit : KindName(draft.Kind);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Width = 460 * Skin.FontScale;
        SizeToContent = SizeToContent.Height;
        CanResize = false;

        TitleBox = new TextBox { Text = draft.Title, IsReadOnly = linked };
        BodyBox = new TextBox
        {
            Text = draft.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 124
        };
        ToneBox = new ComboBox
        {
            ItemsSource = new[] { Ui.Author_Blue, Ui.Author_Green, Ui.Author_Amber },
            SelectedIndex = (int)draft.Tone, MinWidth = 120
        };
        var cancel = new Button { Content = Ui.Settings_Cancel, IsCancel = true };
        cancel.Click += (_, _) => Close();
        ApplyButton = new Button { Content = Ui.Author_Apply, IsDefault = true, Classes = { "primary" } };
        ApplyButton.Click += (_, _) => Close(draft with
        {
            Title = TitleBox.Text!.Trim(), Body = BodyBox.Text ?? "", Tone = (BoardTone)ToneBox.SelectedIndex
        });
        void Check() => ApplyButton.IsEnabled = !string.IsNullOrWhiteSpace(TitleBox.Text);
        TitleBox.TextChanged += (_, _) => Check();
        Check();
        Opened += (_, _) =>
        {
            if (linked)
            {
                BodyBox.Focus();
            }
            else
            {
                TitleBox.Focus();
                TitleBox.SelectAll();
            }
        };

        var form = new StackPanel { Margin = new Thickness(22), Spacing = 9 };
        Content = form;
        form.Children.Add(new TextBlock { Text = Title, FontSize = Skin.Font(19), FontWeight = FontWeight.Bold });
        form.Children.Add(new TextBlock { Text = linked ? Ui.Pin_Owner : Ui.Author_Title });
        form.Children.Add(TitleBox);
        form.Children.Add(new TextBlock { Text = linked ? Ui.Pin_Body : Ui.Author_Body });
        form.Children.Add(BodyBox);
        form.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 16,
            Children = { new TextBlock { Text = Ui.Author_Color, VerticalAlignment = VerticalAlignment.Center }, ToneBox }
        });
        form.Children.Add(new TextBlock
        {
            Text = linked ? Ui.Pin_Usage : Ui.Author_Usage + (first ? "\n" + Ui.Author_Compatibility : ""),
            FontSize = Skin.Font(12), TextWrapping = TextWrapping.Wrap, Opacity = 0.82
        });
        form.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, ApplyButton }
        });
    }

    internal static string KindName(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Frame => Ui.Author_Frame,
        BoardItemKind.Heading => Ui.Author_Heading,
        _ => Ui.Author_Note
    };
}
