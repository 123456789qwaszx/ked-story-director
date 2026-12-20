using Avalonia.Controls;
using Avalonia.Threading;
using Ked.Workspace;

namespace Vn.App;

public partial class MainWindow
{
    internal void ConnectWorkspace(string? session, string? path)
    {
        if (session == null || string.IsNullOrWhiteSpace(path)) return;
        var wire = new WorkspaceWire(session, "writer", path);
        var stop = new CancellationTokenSource();
        Closed += (_, _) => stop.Cancel();
        _ = wire.Serve(["hello", "focus"], async call =>
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (stop.IsCancellationRequested || !IsVisible || !IsEnabled || Environment.TickCount64 >= call.Deadline ||
                    !wire.Matches(_session.ProjectPath)) return "rejected";
                if (call.Command == "focus")
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                return "completed";
            }), stop.Token);
    }
}
