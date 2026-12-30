using Ked.Workspace;
using Vn.Authoring.Chapters;

namespace Vn.App;

public partial class MainWindow
{
    private long _workingRevision = 1;

    private string WorkingText(WorkspaceCall call)
    {
        if (InComposition || _saving != null) return "busy";
        if (DialogueEditor.HasPendingText || Graph.HasPendingWriting) return "invalid";
        string? line = IsActive ? WorkspaceLine : null;
        if (call.Revision == _workingRevision && call.Value == line) return "same";
        try
        {
            if (!_session.IsDirty) return new WorkingCopy(_workingRevision, line, null, null).Encode();
            var project = _session.Project;
            var files = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var chapter in project.Chapters)
            foreach (var file in ChapterYarnExporter.Export(chapter.ToGraphModel(chapter.ChapterId), project))
            {
                if (file.HasBlockingProblems || !files.TryAdd(file.FileName, file.Text))
                    return "invalid";
            }
            return new WorkingCopy(_workingRevision, line, files, "미저장 미리보기 · Director에서 Ctrl+S로 저장").Encode();
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return "invalid";
        }
    }
}
