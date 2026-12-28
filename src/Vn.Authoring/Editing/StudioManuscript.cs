using System.Text.RegularExpressions;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Rendering;

namespace Vn.Authoring.Editing;

/// <summary>Studio sends dialogue only. The caller owns a disposable working copy.</summary>
public sealed record StudioLine(string? Id, string Speaker, string Body);

public sealed class StudioManuscript
{
    private readonly ProjectEditor _editor;
    private readonly Dictionary<string, DialogueNode> _cards = new(StringComparer.Ordinal);

    public StudioManuscript(StoryProject project)
    {
        _editor = new ProjectEditor(project);
        foreach (var chapter in project.Chapters)
        {
            var board = ChapterBoard.For(project, chapter.ChapterId);
            foreach (var episode in chapter.ToGraphModel(chapter.ChapterId).Episodes)
                if (board.EpisodeNodeFor(episode) is { } card)
                    _cards.Add(ChapterProgressionExporter.DialogueEntryIdOf(episode), card);
            foreach (var branch in ChapterBranchCards.HomesOf(project, chapter.ChapterId))
                _cards.Add(YarnNaming.StoryNodeTitleOf(branch.Card.Name, branch.Card.Id), branch.Card);
        }
    }

    // Never reconstruct a graph from Yarn. Reuse the same commands as the inspector.
    public string[] Apply(string title, IReadOnlyList<StudioLine> rows)
    {
        if (!_cards.TryGetValue(title, out var card))
        {
            if (rows.Count == 0) return [];
            throw new InvalidDataException($"디렉터에서 먼저 대사 카드를 만드세요 · {title}");
        }
        var original = card.Script.ActiveLines.Select(l => l.Id).ToList();
        var keep = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (row.Id is { } id && (!keep.Add(id) || !original.Contains(id)))
                throw new InvalidDataException($"줄 ID 중복 또는 다른 카드의 줄입니다 · {id}");

        foreach (var id in original.Where(id => !keep.Contains(id)))
        {
            if (card.LineExtensions.Any(x => x.LineId == id))
                throw new InvalidDataException($"분기·조건이 있는 줄은 디렉터에서 삭제하세요 · {id}");
            _editor.RetireScriptLine(card.Id, id);
        }

        var ids = new List<string>();
        foreach (var row in rows)
        {
            var id = row.Id ?? _editor.InsertScriptLine(card.Id).Id;
            var at = card.Script.ActiveLines.ToList().FindIndex(l => l.Id == id);
            if (at != ids.Count) _editor.MoveScriptLine(card.Id, id, ids.Count - at);
            var body = row.Body == ChapterYarnExporter.EmptyLineBody ? "" :
                Regex.Replace(row.Body, @"\\([\\#<>/])", "$1");
            var current = card.Script.Text(id, card.Script.PrimaryLocale);
            if (current.Speaker != row.Speaker || current.Text != body)
            {
                var refusal = _editor.SetScriptLineText(card.Id, id, row.Speaker, body);
                if (refusal != null) throw new InvalidDataException(refusal);
            }
            ids.Add(id);
        }
        return ids.ToArray();
    }
}
