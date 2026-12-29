using Ked.Presentation.Core;
using St.Authoring.Composing;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Composing;

// Only used for independent saves, on DirectorSave's private copy.
// A hosted export hands the copy back to Workbench before this step.
internal static class StandaloneComposition
{
    internal static string Run(string root)
    {
        var settings = ComposeSettings.FromRoot(root);
        var outcome = ComposeFolder.Run(settings.Staging, settings, false, StageCommandSpecTable.Default);
        if (!outcome.Result.Ok)
            throw new InvalidDataException(string.Format(Msg.Compose_Refused, string.Join(" · ", outcome.Result.Errors)));
        if (outcome.Held)
            throw new IOException(string.Format(Msg.Compose_Held, string.Join(" · ", outcome.Files
                .Where(f => f.Change == FileChange.Held).Select(f => f.Name))));
        if (outcome.Result.Notes.FirstOrDefault(n => n.BeatsMoved) is { } moved)
            throw new InvalidDataException(string.Format(Msg.Compose_MovedBeat, moved.File, moved.LineId));
        int written = outcome.Files.Count(f => f.Layer == ComposeFolder.GameLayer && f.Change == FileChange.Written);
        int reviews = outcome.Result.Notes.Count(n => n.Kind == LineNoteKind.Review);
        string result = written == 0 ? Msg.Compose_NothingChanged : string.Format(Msg.Compose_Composed, written);
        return reviews == 0 ? result : result + " · " + string.Format(Msg.Compose_Review, reviews);
    }
}
