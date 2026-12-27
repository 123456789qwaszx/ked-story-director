using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Code = Vn.Authoring.Chapters.ChapterDiagnosticCode;
using Severity = Vn.Authoring.Chapters.ChapterDiagnosticSeverity;

namespace Vn.App.Views;

public partial class ChapterGraphView
{
    private readonly List<string> _reportLines = [];
    private (int Generation, string? Chapter) _reportScope;
    private Severity? _reportFilter;
    private readonly Dictionary<(Severity, string), bool> _reportOpen = [];
    internal event Action<string, string>? OrphanNoteRequested;
    internal event Action<string, string>? UnplacedBranchRequested;

    private static string ReportCategory(Code code) => code switch
    {
        Code.EpisodeNotConnected => Ui.Report_Unlinked,
        Code.EpisodeUnreachable => Ui.Report_Unreachable,
        Code.BranchCardUnreachable => Ui.Report_BranchReach,
        Code.BranchCardOrphaned => Ui.Report_BranchOwner,
        Code.BranchCardEmpty => Ui.Report_BranchEmpty,
        Code.BranchCardBranches or Code.BranchCardNameTaken => Ui.Report_Branch,
        Code.OptionLabelBlank => Ui.Report_Option,
        Code.SceneNoteOrphaned => Ui.Report_SceneNote,
        Code.SpeakerCharacterKeyMissing or Code.SpeakerCharacterKeyInvalid => Ui.Report_Speaker,
        Code.LoopWithoutExit => Ui.Report_Cycle,
        Code.EpisodeSceneEmpty => Ui.Report_Empty,
        Code.DialogueForbiddenText => Ui.Report_Text,
        Code.AutoEdgeHasSiblings or Code.AutoEdgeHasChoiceLabel or Code.AutoEdgeHasConditions or
            Code.AutoEdgeHasStatChanges or Code.EdgeEndpointBlank or Code.EdgeEndpointUnknown or
            Code.OptionEdgeMismatch => Ui.Report_Edge,
        Code.ConditionExpressionBlank or Code.ConditionExpressionMalformed or Code.ConditionLabelUndefined or
            Code.StatKeyNotEnglish or Code.StatKeyUnknown or Code.StatRangeInvalid or Code.StatValueNotInteger => Ui.Report_Rule,
        Code.EpisodeIdBlank or Code.EpisodeIdDuplicated or Code.SceneHasManyEntries or Code.YarnNodeNameTaken => Ui.Report_Node,
        _ => Ui.Report_Other
    };

    private void DrawReportGroups(string chapterId, List<ChapterDiagnostic> all, int errors, int warnings)
    {
        var scope = (_session?.ProjectGeneration ?? 0, chapterId);
        if (_reportScope != scope)
        {
            _reportScope = scope;
            _reportOpen.Clear();
            _reportFilter = null;
            DiagnosticScroll.Offset = default;
        }

        if (_reportFilter is { } selected && all.All(d => d.Severity != selected))
        {
            _reportFilter = null;
        }

        if (all.Count == 0)
        {
            return;
        }

        var filters = new List<(Button Button, Severity? Filter)>();
        var groups = new List<Action>();
        void ApplyFilter()
        {
            foreach (var (button, filter) in filters)
            {
                if (filter == _reportFilter)
                {
                    button.Background = Skin.Accent.Brush();
                    button.Foreground = Skin.OnAccent.Brush();
                    button.FontWeight = FontWeight.Bold;
                }
                else
                {
                    button.ClearValue(BackgroundProperty);
                    button.ClearValue(ForegroundProperty);
                    button.ClearValue(FontWeightProperty);
                }
            }

            foreach (var refresh in groups)
            {
                refresh();
            }
        }

        void AddFilter(Severity? filter, string format, int count)
        {
            var button = new Button
            {
                Tag = filter ?? (object)"all", Content = string.Format(format, count),
                IsEnabled = count > 0, FontSize = Skin.Font(12), Padding = new Thickness(10, 2)
            };
            button.Click += (_, _) =>
            {
                _reportFilter = filter;
                ApplyFilter();
                DiagnosticScroll.Offset = default;
            };
            filters.Add((button, filter));
            DiagnosticFilters.Children.Add(button);
        }

        AddFilter(null, Ui.Report_All, all.Count);
        AddFilter(Severity.Error, Ui.Report_Errors, errors);
        AddFilter(Severity.Warning, Ui.Report_Warnings, warnings);

        // 기본 순서는 오류부터. 경고가 많을 때는 처음에 종류와 수부터 보여 주고, 작가가 직접 고른 상태를 지킨다.
        var ordered = all.OrderByDescending(issue => issue.Severity)
            .ThenBy(issue => issue.Code == Code.EpisodeNotConnected)
            .ThenBy(issue => issue.Sheet, StringComparer.Ordinal);
        foreach (var group in ordered.GroupBy(d => (d.Severity, Category: ReportCategory(d.Code))))
        {
            var key = group.Key;
            int count = group.Count();
            bool summarize = key.Severity == Severity.Warning &&
                (warnings > 8 || (group.First().Code == Code.EpisodeNotConnected && count > 3));
            bool open = _reportOpen.GetValueOrDefault(key, !summarize);
            var header = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 2), Margin = new Thickness(0, 4, 0, 0),
                FontSize = Skin.Font(12), FontWeight = FontWeight.SemiBold, Tag = group.First().Code
            };
            DiagnosticsPanel.Children.Add(header);
            var rows = new List<Control>();
            void RefreshGroup()
            {
                header.IsVisible = _reportFilter is null || _reportFilter == key.Severity;
                string label = key.Severity switch
                {
                    Severity.Error => string.Format(Ui.Report_Errors, count),
                    Severity.Warning => string.Format(Ui.Report_Warnings, count),
                    _ => count.ToString()
                };
                header.Content = $"{(open ? "▾" : "▸")}  {key.Category}   ·   {label}";
                foreach (var row in rows)
                {
                    row.IsVisible = header.IsVisible && open;
                }
            }

            header.Click += (_, _) =>
            {
                open = !open;
                _reportOpen[key] = open;
                RefreshGroup();
            };
            groups.Add(RefreshGroup);
            foreach (var issue in group)
            {
                string text = issue.Describe();
                _reportLines.Add(text);
                rows.Add(ReportRow(issue, text));
                if (issue.Help is { } help)
                {
                    _reportLines.Add(help);
                    rows.Add(DiagnosticHelp(help));
                }
            }

            DiagnosticsPanel.Children.AddRange(rows);
        }

        ApplyFilter();
    }

    private Control ReportRow(ChapterDiagnostic issue, string text)
    {
        var line = DiagnosticLine(text, issue.Severity switch
        {
            Severity.Error => Skin.DangerText.Brush(),
            Severity.Warning => Skin.WarningText.Brush(),
            _ => null
        }, dim: issue.Severity == Severity.Info);
        line.FontSize = Skin.Font(12);
        line.VerticalAlignment = VerticalAlignment.Center;
        if (ReportAction(issue) is not { } action)
        {
            return line;
        }

        void Go() => UiGuard.Run(_session, Ui.Report_Go, action);
        var button = new Button
        {
            Content = Ui.Report_Go, FontSize = Skin.Font(11), Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Top, Tag = issue
        };
        string hint = issue.OrphanSceneId is not null ? Ui.Report_Notes : Ui.Report_Focus;
        ToolTip.SetTip(button, hint);
        ToolTip.SetTip(line, hint);
        button.Click += (_, _) => Go();

        // 줄을 드래그하여 일부만 복사하는 기존 동작을 보존한다.
        Point? pressed = null;
        line.AddHandler(PointerPressedEvent, (_, e) =>
        {
            pressed = e.GetCurrentPoint(line).Properties.IsLeftButtonPressed && e.ClickCount == 1
                ? e.GetPosition(line) : null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        line.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            Point? start = pressed;
            pressed = null;
            if (start is { } at && e.InitialPressMouseButton == MouseButton.Left &&
                ((Vector)(e.GetPosition(line) - at)).Length <= 3 &&
                line is SelectableTextBlock selectable && selectable.SelectionStart == selectable.SelectionEnd)
            {
                Go();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Grid.SetColumn(line, 1);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8,
            Margin = new Thickness(8, 1, 0, 1), Children = { button, line }
        };
    }

    // 현재 챕터뿐 아니라 내보내기를 막은 다른 챕터의 오류도 보고에 올라온다.
    private Action? ReportAction(ChapterDiagnostic issue)
    {
        string chapter = issue.FilePath;
        if (_entries.FirstOrDefault(entry => entry.ChapterId == chapter) is not { } entry)
        {
            return null;
        }

        if (issue.OrphanSceneId is { } scene)
        {
            return () => OrphanNoteRequested?.Invoke(chapter, scene);
        }

        if (issue.Code is Code.SpeakerCharacterKeyMissing or Code.SpeakerCharacterKeyInvalid)
        {
            return () =>
            {
                SelectChapter(chapter);
                SideDock.Toggle(folded: false);
                ShowSideTab(SideTab.Speakers);
            };
        }

        if (issue.Choice is { } key &&
            entry.Model.Edges.Count(e => (e.FromEpisodeId, e.ToEpisodeId, EdgeLabelKey(e)) == key) == 1 &&
            entry.Model.FindEpisode(key.From) is not null && entry.Model.FindEpisode(key.To) is not null)
        {
            return () =>
            {
                SelectChapter(chapter);
                SelectEdgeKey(key.From, key.To, key.Label);
                FocusSelection();
            };
        }

        string? episode = issue.EpisodeId;
        if (issue.NodeId is { } id && _session?.Project.FindDialogue(id) is { } node)
        {
            if (node.IsBranchCard)
            {
                return () =>
                {
                    SelectChapter(chapter);
                    if (_chipPlaced.ContainsKey(id))
                    {
                        SelectBranchCard(id);
                        FocusSelection();
                    }
                    else
                    {
                        UnplacedBranchRequested?.Invoke(chapter, id);
                    }
                };
            }

            episode = EpisodeNaming.EpisodeIdOf(node);
        }

        if (episode is null || entry.Model.Episodes.Count(e => e.EpisodeId == episode) != 1)
        {
            return null;
        }

        return () =>
        {
            SelectChapter(chapter);
            SelectEpisode(episode);
            FocusSelection();
        };
    }
}
