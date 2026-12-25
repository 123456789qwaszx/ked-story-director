using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;

namespace Vn.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // 테마 — 창을 짓기 전에 한 번(앱 설정 · 없으면 처음 테마 · themes). 켜 있는 동안은 바꾸지 않는다(화면 언어와 같다).
        ThemeService.ApplyAtStartup(this);

        // 맥의 메뉴 막대 첫 칸(앱 메뉴)에 서는 이름이다 — 다른 OS에서는 보이지 않는다. 앱 메뉴를 빈 것으로 주어, Avalonia가 대신 채우는
        // 「About Avalonia」를 걷는다(가리기 · 종료 같은 맥의 기본 줄은 맥이 그대로 세운다). File 메뉴는 창 안에 그대로다(writer-app WA4).
        Name = AppIdentity.Name;
        NativeMenu.SetMenu(this, new NativeMenu());

        // 모든 창의 아이콘 — 주 창 · 설정 창 · 시작 실패 창이 같은 그림을 쓴다(writer-app WA5). 맥은 창에 아이콘을 그리지 않는다 —
        // 독의 그림은 꾸러미의 .icns다(publish-macos.sh).
        Styles.Add(new Style(selector => selector.Is<Window>())
        {
            Setters = { new Setter(Window.IconProperty, WindowIcon) }
        });
    }

    /// <summary>창의 아이콘 — 실행 파일의 것과 같은 <c>Assets/app.ico</c>(<c>tools/make-app-icons.py</c>가 원본 <c>app-icon.png</c>에서 굽는다).</summary>
    internal static WindowIcon WindowIcon { get; } = LoadWindowIcon();

    private static WindowIcon LoadWindowIcon()
    {
        using Stream stream = AssetLoader.Open(
            new Uri($"avares://{typeof(App).Assembly.GetName().Name}/Assets/app.ico"));
        return new WindowIcon(stream);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 켤 때 받은 경로가 있으면 그 프로젝트를 연 채 뜬다(런처 또는 Workbench에서 열 때). 없으면 마지막에 연 것.
            try
            {
                var session = Ked.Workspace.WorkspaceWire.Take();
                if (session != null && StartPath(desktop.Args) == null)
                    throw new InvalidDataException("Workbench 원고 경로를 확인하세요.");
                desktop.MainWindow = CreateMainWindow(desktop.Args);
                if (desktop.MainWindow is MainWindow window) window.ConnectWorkspace(session, StartPath(desktop.Args));
            }
            catch (InvalidDataException e) { desktop.MainWindow = CreateStartupFailureWindow(e); }
        }

        if (SlowLog.Enabled)
        {
            UiStallWatch.Start();   // 화면이 멈춘 때를 잰다(느린 일 기록)
        }

        base.OnFrameworkInitializationCompleted();
    }

    internal static string? StartPath(IReadOnlyList<string>? arguments)
        => arguments is [var path] && Path.IsPathFullyQualified(path) ? path : null;

    /// <summary>
    /// 주 창을 만들지 못해도 아무 말 없이 사라지지 않는다.
    /// 창이 하나도 없으면 프로세스가 그대로 끝나 작가는 원인을 알 수 없다.
    /// 그래서 실패는 파일로 남기고, 무슨 일이 있었는지 보여주는 창을 대신 띄운다.
    /// </summary>
    private static Window CreateMainWindow(string[]? args)
    {
        try
        {
            return args switch
            {
                null or [] => new MainWindow(),
                ["--create-manuscript", var path] when Path.IsPathFullyQualified(path) => new MainWindow(path, StoryStart.Create),
                _ when StartPath(args) is { } path => new MainWindow(path),
                _ => throw new ArgumentException("원고의 절대 경로를 확인하세요."),
            };
        }
        catch (Exception exception)
        {
            StartupLog.TryWrite(Ui.App_LogCreateMainWindow, exception);
            return CreateStartupFailureWindow(exception);
        }
    }

    private static Window CreateStartupFailureWindow(Exception exception)
    {
        var details = new TextBox
        {
            Text = exception.ToString(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono,Consolas"),
            FontSize = 12,
            Height = 260
        };

        ScrollViewer.SetHorizontalScrollBarVisibility(details, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(details, ScrollBarVisibility.Auto);

        return new Window
        {
            Title = string.Format(Ui.Startup_CouldnTStart, AppIdentity.Name),
            Width = 760,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        // 작가용 메시지. 개발자용 상세 내용은 아래 상자와 로그 파일에 있다.
                        Text = StartupLog.WriterMessage(string.Format(Ui.Startup_Starting, AppIdentity.Name)),
                        TextWrapping = TextWrapping.Wrap,
                        FontWeight = FontWeight.SemiBold
                    },
                    new TextBlock
                    {
                        Text = Ui.Startup_PleaseSendTextBelowTo,
                        TextWrapping = TextWrapping.Wrap,
                        Opacity = 0.7
                    },
                    details
                }
            }
        };
    }
}
