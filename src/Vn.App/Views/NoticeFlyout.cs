using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vn.App.Theming;

namespace Vn.App.Views;

/// <summary>
/// <b>그 자리에 붙어 뜨는 알림</b>(2026-12-04 소유자 — 「저장이 안 되는데, 그냥 아래쪽에 너무 미약하게 살짝만 보여주고, 어디가 문제인지 전혀 체크가 안됨.
/// 저장이 안 됐다는 사실조차 모르겠는 경우가 많네」). 아래 상태줄은 눈에 잘 안 띄고 다음 알림이 곧 덮는다 — 사람이 꼭 알아야 하는 일(넣지 못한 글)은
/// 그 칸 옆에 붉은 제목과 까닭 목록으로 띄운다. 묻지 않는다 — 바깥을 누르거나 Esc면 닫힌다(<see cref="ConfirmFlyout"/>와 같은 닫힘).
/// </summary>
internal static class NoticeFlyout
{
    /// <param name="anchor">붙어 뜰 자리 — 문제가 난 칸.</param>
    /// <param name="title">한 줄 제목 — 무엇이 안 됐는가.</param>
    /// <param name="lines">까닭 — 한 줄에 하나(많으면 앞의 다섯과 남은 수).</param>
    public static void Show(Control anchor, string title, IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(lines);

        var panel = new StackPanel { Spacing = 4, MaxWidth = 360 };

        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = Skin.Font(12),
            FontWeight = FontWeight.SemiBold,
            Foreground = Skin.Danger.Brush(),
            TextWrapping = TextWrapping.Wrap
        });

        foreach (string line in lines.Take(5))
        {
            panel.Children.Add(new TextBlock
            {
                Text = "• " + line,
                FontSize = Skin.Font(11),
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (lines.Count > 5)
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"… +{lines.Count - 5}",
                FontSize = Skin.Font(11),
                Opacity = Skin.Dim(0.7)
            });
        }

        var flyout = new Flyout { Content = panel, ShowMode = FlyoutShowMode.Transient };
        TopLevel? window = TopLevel.GetTopLevel(anchor);

        void OnPress(object? sender, PointerPressedEventArgs args)
        {
            if (args.Source is Visual source && (ReferenceEquals(source, panel) || panel.IsVisualAncestorOf(source)))
            {
                return;
            }

            flyout.Hide();
        }

        void OnKey(object? sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                flyout.Hide();
            }
        }

        flyout.Closed += (_, _) =>
        {
            window?.RemoveHandler(InputElement.PointerPressedEvent, OnPress);
            window?.RemoveHandler(InputElement.KeyDownEvent, OnKey);
        };

        flyout.ShowAt(anchor);

        // 띄운 뒤에 단다 — 띄운 누름이 곧바로 닫지 않게.
        window?.AddHandler(InputElement.PointerPressedEvent, OnPress, RoutingStrategies.Tunnel, handledEventsToo: true);
        window?.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}
