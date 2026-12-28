using Vn.App.Views;
using Vn.Authoring.Model;
using Avalonia.Controls;
using Avalonia.Threading;
using Ked.Workspace;

namespace Vn.App;

public partial class MainWindow
{
    private bool InComposition => FocusManager?.GetFocusedElement() is TextBox box && GraphEditorView.IsComposing(box);
    private string? WorkspaceLine => _session.SelectedNode is DialogueNode node &&
        node.Id == DialogueEditor.NodeId && DialogueEditor.SelectedLineId is { } id &&
        node.Script.ActiveLines.Any(l => l.Id == id) ? id : null;

    internal bool LocateWorkspaceLine(string id)
    {
        if (InComposition || _session.IsDirty || DialogueEditor.HasPendingText || Graph.HasPendingWriting)
            return false;
        var nodes = _session.Project.EnumerateNodes().OfType<DialogueNode>()
            .SelectMany(n => n.Script.ActiveLines.Where(l => l.Id == id).Select(_ => n)).Take(2).ToArray();
        if (nodes.Length != 1 || PickOf(nodes[0]) is not { } pick) return false;
        MainTabs.SelectedItem = GraphTabItem;
        Graph.HierarchyView.Show(null);
        PickInDirector(pick);
        DialogueEditor.FollowCaretLine(nodes[0].Id,id);
        return WorkspaceLine == id;
    }

    internal void ConnectWorkspace(string? session, string? path)
    {
        if (session == null || string.IsNullOrWhiteSpace(path)) return;
        PrepareSave(session,path);
        _session.Changed += (_, _) => _workingRevision++;
        _reader ??= new StudioReader(this);
        var wire = new WorkspaceWire(session, "writer", path);
        var stop = new CancellationTokenSource();
        Closed += (_, _) => stop.Cancel();
        _ = wire.Serve(["hello", "working", "focus", "locate", "follow", "export", "studioLock", "studioSync", "studioUnlock"], async call =>
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (stop.IsCancellationRequested || !IsVisible || Environment.TickCount64 >= call.Deadline ||
                    !wire.Matches(_workspacePath) || _session.ProjectPath != null) return "rejected";
                if (call.Command is "studioLock" or "studioSync" or "studioUnlock") return ChangeStudioLock(call);
                if (!IsEnabled || _studioLock != null) return "busy";
                if (call.Command == "export") return ExportWorkspace(call) ? "completed" : "rejected";
                if (call.Command == "working") return WorkingText(call);
                if (call.Command is "locate" or "follow")
                {
                    if (call.Revision <= 0 || call.Value is not { Length: > 0 } id) return "rejected";
                    // Player가 진행되어도 작업 중인 창을 활성화하거나 입력을 버리지 않는다.
                    if (_saving != null || PendingWorkspace || OwnedWindows.Any(w => w.IsVisible) ||
                        (call.Command == "follow" && IsActive)) return "busy";
                    if (!LocateWorkspaceLine(id)) return "rejected";
                }
                if (call.Command is "focus" or "locate")
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                return "completed";
            }), stop.Token);
    }
}
