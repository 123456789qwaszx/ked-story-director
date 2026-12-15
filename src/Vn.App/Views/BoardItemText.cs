using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Vn.App.Strings;
using Vn.Authoring.Model;

namespace Vn.App.Views;

/// <summary>대본 판의 제목과 메모. 화면과 높이 맞춤이 같은 글꼴, 줄 간격, 여백을 쓴다.</summary>
internal static class BoardItemText
{
    internal static readonly Thickness Padding = new(13, 9, 18, 11);
    internal static readonly Thickness Stripe = new(5, 0, 0, 0);

    internal static BoardItem Fit(BoardItem item, FontFamily family, bool linked)
    {
        if (item.Kind == BoardItemKind.Frame)
        {
            return item;
        }

        StackPanel text = Compose(item, family, linked, limit: false);
        double width = item.Width - Padding.Left - Padding.Right - Stripe.Left;
        text.Measure(new Size(Math.Floor(width), double.PositiveInfinity));
        double height = Math.Ceiling(text.DesiredSize.Height + Padding.Top + Padding.Bottom);
        return item with { Height = Math.Clamp(height, BoardItem.MinHeight, BoardSize.Maximum - item.Y) };
    }

    internal static StackPanel Compose(BoardItem item, FontFamily family, bool linked, bool limit = true)
    {
        bool frame = item.Kind == BoardItemKind.Frame;
        bool heading = item.Kind == BoardItemKind.Heading;
        var text = new StackPanel { Spacing = 5 };
        var title = new TextBlock
        {
            Text = item.Title, FontFamily = family, FontSize = heading ? 24 : linked ? 16 : 18,
            FontWeight = FontWeight.Bold, LineHeight = heading ? 32 : 25,
            TextWrapping = frame || linked ? TextWrapping.NoWrap : TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (frame)
        {
            var header = new DockPanel();
            var count = new TextBlock
            {
                Text = string.Format(Ui.Author_Count, item.Members.Length), FontSize = 13, Opacity = 0.75,
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(count, Dock.Right);
            if (item.Members.Length > 0) header.Children.Add(count);
            header.Children.Add(title);
            text.Children.Add(header);
        }
        else
        {
            text.Children.Add(title);
        }

        if (item.Body.Length > 0 || linked || item.Kind == BoardItemKind.Note)
        {
            text.Children.Add(new TextBlock
            {
                Text = item.Body.Length == 0 ? Ui.Pin_Empty : item.Body,
                FontFamily = family, FontSize = heading ? 16 : 15, LineHeight = heading ? 24 : 23,
                TextWrapping = TextWrapping.Wrap, Opacity = item.Body.Length == 0 ? 0.7 : 0.93,
                MaxLines = frame ? 1 : 0, TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        if (limit && !frame)
        {
            // 수동으로 줄인 칸에는 완전한 줄과 줄임표만 남긴다. 원문은 바꾸지 않는다.
            double width = Math.Floor(item.Width - Padding.Left - Padding.Right - Stripe.Left);
            double room = item.Height - Padding.Top - Padding.Bottom;
            foreach (TextBlock block in text.Children.OfType<TextBlock>())
            {
                int lines = (int)Math.Floor(room / block.LineHeight);
                if (lines <= 0)
                {
                    block.IsVisible = false;
                    title.Text = item.Title + " …";
                    break;
                }

                block.MaxLines = lines;
                block.Measure(new Size(width, double.PositiveInfinity));
                room -= block.DesiredSize.Height + text.Spacing;
            }
        }

        return text;
    }
}
