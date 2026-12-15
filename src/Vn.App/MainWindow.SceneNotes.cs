using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Vn.Authoring.Model;
using Avalonia.Threading;
using Vn.App.Services;
using Vn.App.Theming;
using Vn.App.Views;
using Vn.Authoring.Chapters;
using Vn.App.Strings;

namespace Vn.App;

/// <summary>판의 메모와 인스펙터가 같은 장면 메모 및 에피소드 지시를 편집한다.</summary>
public partial class MainWindow
{
    internal static string SceneNoteGuide =>
        Ui.Notes_WriteFreelyAboutThisScene;

    internal static string EpisodeNoteGuide => Ui.Notes_NotesDirectionsForThisEpisode;

    /// <summary>장면 요약 칸의 메모 공간 — 장면 메모 칸, 에피소드 카드, [+ 에피소드].</summary>
    private void SceneNoteSpace(string chapterId, ChapterScene scene)
    {
        string sceneId = scene.SceneId;

        var entry = _session.Editor.FindChapter(chapterId)?.SceneNotes.Find(n => n.SceneId == sceneId);
        var memos = entry?.Additional ?? [];
        for (int index = 0; index <= memos.Length; index++)
        {
            string? id = index == 0 ? null : memos[index - 1].Id;
            var target = new NoteTarget(NoteScope.Scene, sceneId) { MemoId = id };
            var head = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (index == 0)
            {
                var addMemo = SmallButton("＋", "scene-memo-add", () => Graph.AddSceneMemo(chapterId, sceneId, additional: true));
                ToolTip.SetTip(addMemo, Ui.Notes_AddSceneMemo);
                DockPanel.SetDock(addMemo, Dock.Right);
                head.Children.Add(addMemo);
            }

            AddPinButton(head, chapterId, target);
            head.Children.Add(new TextBlock
            {
                Text = Ui.Notes_SceneNote + (memos.IsEmpty ? "" : $" {index + 1}"),
                FontSize = Skin.Font(12), FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            });
            _sheet.Children.Add(head);

            string? Now() => SceneNoteNow(chapterId, sceneId, id);
            var box = NoteBox(id is null ? "scene-note" : "scene-note:" + id, Now(), SceneNoteGuide, minHeight: 72);
            WireNote(box, Ui.Notes_SceneNote, Now, text => _session.Editor.EditSceneMemo(chapterId, target, text), null);
            _sheet.Children.Add(box);
        }

        Heading(Ui.Notes_EpisodeDirection);
        Guide(Ui.Notes_ChooseEpisodeInSceneAnd);

        var cards = new StackPanel { Spacing = 6 };
        var shown = new List<string>();   // 카드가 선 에피소드 — 장면 안 차례로
        var add = new ComboBox
        {
            PlaceholderText = Ui.Notes_Episode,
            FontSize = Skin.Font(11),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Tag = "scene-note-add"
        };
        bool refilling = false;

        int OrderOf(string episodeId) =>
            scene.Episodes.ToList().FindIndex(episode => string.Equals(episode.EpisodeId, episodeId, StringComparison.Ordinal));

        void RefillAdd()
        {
            refilling = true;

            try
            {
                List<ComboBoxItem> items = scene.Episodes
                    .Where(episode => !shown.Contains(episode.EpisodeId))
                    .Select(episode => new ComboBoxItem
                    {
                        Content = episode.ShownTitle,
                        Tag = "scene-note-add:" + episode.EpisodeId
                    })
                    .ToList();

                add.SelectedIndex = -1;
                add.ItemsSource = items;
                add.IsEnabled = items.Count > 0;
                add.PlaceholderText = add.IsEnabled ? Ui.Notes_Episode : Ui.Notes_EveryEpisodeInSceneHas;
            }
            finally
            {
                refilling = false;
            }
        }

        void Drop(string episodeId, Control card)
        {
            cards.Children.Remove(card);
            shown.Remove(episodeId);
            RefillAdd();
        }

        TextBox Card(ChapterEpisode episode)
        {
            string episodeId = episode.EpisodeId;
            int at = shown.Count(id => OrderOf(id) < OrderOf(episodeId));
            shown.Insert(at, episodeId);

            bool root = string.Equals(scene.RootEpisodeId, episodeId, StringComparison.Ordinal);
            TextBox box = NoteBox("episode-note:" + episodeId, EpisodeMemoNow(chapterId, episodeId), EpisodeNoteGuide, minHeight: 44);

            var remove = new Button
            {
                Content = Ui.Notes_Remove,
                FontSize = Skin.Font(10),
                Padding = new Thickness(6, 1),
                Tag = "episode-note-remove:" + episodeId
            };
            ToolTip.SetTip(remove, Ui.Notes_DeletesThisEpisodeSDirection);
            DockPanel.SetDock(remove, Dock.Right);

            var head = new DockPanel { LastChildFill = true };
            head.Children.Add(remove);
            if (EpisodeNaming.CardFor(_session.Project, chapterId, episodeId) is { } owner)
            {
                AddPinButton(head, chapterId, new NoteTarget(NoteScope.Episode, owner.Id));
            }

            head.Children.Add(new TextBlock
            {
                Text = (root ? "⌂ " : "· ") + episode.ShownTitle,
                FontSize = Skin.Font(11),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var card = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = Skin.Hairline.Brush(70),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6),
                Tag = "episode-note-card:" + episodeId,
                Child = new StackPanel { Spacing = 4, Children = { head, box } }
            };

            WireNote(box, Ui.Notes_EpisodeDirection,
                () => EpisodeMemoNow(chapterId, episodeId),
                text => _session.Editor.UpdateEpisodeMemo(chapterId, episodeId, text),
                committed: null);   // 지시를 비워도 카드는 남는다 — [빼기]만 뗀다

            remove.Click += (_, _) => UiGuard.Run(_session, Ui.Notes_RemoveEpisodeDirection, () =>
            {
                _session.Editor.RemoveEpisodeNoteCard(chapterId, episodeId);
                Drop(episodeId, card);
                _session.SetStatus(string.Format(Ui.Notes_RemovedDirectionCardForUndo, episode.ShownTitle));
            });

            cards.Children.Insert(at, card);
            return box;
        }

        foreach (ChapterEpisode episode in scene.Episodes.Where(episode => HasCardNow(chapterId, episode.EpisodeId)))
        {
            Card(episode);
        }

        add.SelectionChanged += (_, _) => UiGuard.Run(_session, Ui.Notes_EpisodeCard, () =>
        {
            if (refilling || add.SelectedItem is not ComboBoxItem { Tag: string tag } ||
                scene.Episodes.FirstOrDefault(episode => "scene-note-add:" + episode.EpisodeId == tag) is not { } picked)
            {
                return;
            }

            // 고르기가 끝난 뒤에 세운다 — 고르는 중에 목록을 바꾸면 고르기가 엉킨다.
            Dispatcher.UIThread.Post(() => UiGuard.Run(_session, Ui.Notes_EpisodeCard, () =>
            {
                if (shown.Contains(picked.EpisodeId))
                {
                    return;
                }

                _session.Editor.AddEpisodeNoteCard(chapterId, picked.EpisodeId);   // 비어도 남는다 — 저장된다
                TextBox box = Card(picked);
                RefillAdd();
                box.Focus();
            }));
        });

        RefillAdd();
        _sheet.Children.Add(cards);
        _sheet.Children.Add(add);
    }

    /// <summary>
    /// 챕터 요약 칸의 <b>주인 없는 장면 메모</b> — 그 장면의 에피소드가 모두 없어지거나 다른 장면으로 옮겨져 주인이 없어진 메모. 지우는 자리가
    /// 여기다(검증 경고 <see cref="ChapterDiagnosticCode.SceneNoteOrphaned"/>가 이리로 보낸다). 없으면 아무것도 세우지 않는다.
    /// </summary>
    private void OrphanSceneNotes(string chapterId)
    {
        if (_session.Editor.FindChapter(chapterId) is not { } chapter ||
            ChapterSceneNotes.Orphans(chapter.Episodes, chapter.SceneNotes) is not { Count: > 0 } orphans)
        {
            return;
        }

        Heading(Ui.Notes_OrphanedSceneNote);
        Guide(Ui.Notes_NoteWhoseSceneNoLonger);

        foreach (ChapterSceneNote orphan in orphans)
        {
            string sceneId = orphan.SceneId;

            var remove = new Button
            {
                Content = Ui.Main_Delete,
                FontSize = Skin.Font(10),
                Padding = new Thickness(6, 1),
                VerticalAlignment = VerticalAlignment.Top,
                Tag = "orphan-note-remove:" + sceneId
            };
            remove.Click += (_, _) => UiGuard.Run(_session, Ui.Notes_DeleteOrphanedNote, () =>
            {
                _session.Editor.RemoveSceneNote(chapterId, sceneId);
                _session.SetStatus(string.Format(Ui.Notes_DeletedNoteForSceneUndo, orphan.Name?.Trim() ?? sceneId));
                ShowSelectedNode();
            });
            DockPanel.SetDock(remove, Dock.Right);

            var row = new DockPanel { LastChildFill = true, Tag = "orphan-note:" + sceneId };
            row.Children.Add(remove);
            row.Children.Add(new SelectableTextBlock
            {
                Text = (orphan.Name?.Trim() ?? sceneId) +
                    (string.IsNullOrWhiteSpace(orphan.Text) && orphan.Additional.IsEmpty ? Ui.Notes_NameOnly :
                        " — " + string.Join("\n", orphan.Additional.Select(m => m.Text).Prepend(orphan.Text)
                            .Where(t => !string.IsNullOrWhiteSpace(t)))),
                FontSize = Skin.Font(11),
                TextWrapping = TextWrapping.Wrap
            });

            _sheet.Children.Add(row);
        }
    }

    private string? SceneNoteNow(string chapterId, string sceneId, string? memoId = null) =>
        _session.Editor.FindChapter(chapterId) is { } chapter ? ChapterSceneNotes.MemoText(chapter.SceneNotes, sceneId, memoId) : null;

    private bool HasCardNow(string chapterId, string episodeId) =>
        _session.Editor.FindChapter(chapterId)?.Episodes.FirstOrDefault(episode =>
            string.Equals(episode.EpisodeId, episodeId, StringComparison.Ordinal))?.HasNoteCard == true;

    private string? EpisodeMemoNow(string chapterId, string episodeId) =>
        _session.Editor.FindChapter(chapterId)?.Episodes.FirstOrDefault(episode =>
            string.Equals(episode.EpisodeId, episodeId, StringComparison.Ordinal))?.Memo is { } memo &&
        !string.IsNullOrWhiteSpace(memo)
            ? memo
            : null;

    private void AddPinButton(DockPanel head, string chapterId, NoteTarget target)
    {
        if (EpisodeNaming.BoardOf(_session.Project, chapterId) is not { } file)
        {
            return;
        }

        string key = $"{target.Scope}:{target.Id}" + (target.MemoId is null ? "" : ":" + target.MemoId);
        var options = new Button { Content = "…", Tag = "note-options:" + key, FontSize = Skin.Font(11), Padding = new Thickness(6, 1) };
        ToolTip.SetTip(options, Ui.Notes_More);
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) => flyout.Content = MemoOptions(chapterId, target, flyout);
        options.Flyout = flyout;
        DockPanel.SetDock(options, Dock.Right);
        options.IsVisible = target.Scope == NoteScope.Scene || file.NotePins.Any(p => p.Target == target);
        head.Children.Add(options);

        var button = new Button
        {
            Tag = "note-pin:" + key, CommandParameter = target,
            FontSize = Skin.Font(10), Padding = new Thickness(6, 1), Margin = new Thickness(4, 0),
            Content = PinLabel(file, target)
        };
        ToolTip.SetTip(button, Ui.Pin_Hint);
        button.Click += (_, _) => UiGuard.Run(_session, Ui.Pin_Show, () =>
        {
            if (EpisodeNaming.BoardOf(_session.Project, chapterId) is { } current)
            {
                Graph.ToggleNotePin(current, target);
            }
        });
        DockPanel.SetDock(button, Dock.Right);
        head.Children.Add(button);
    }

    private Button SmallButton(string label, string tag, Action action)
    {
        var button = new Button { Content = label, Tag = tag, FontSize = Skin.Font(11), Padding = new Thickness(7, 2) };
        button.Click += (_, _) => UiGuard.Run(_session, label, action);
        return button;
    }

    // 원래 세 색은 테마를 따른다. 장면 팔레트와 RGB도 장면 색과 같은 표시·선택 규칙을 쓴다.
    private Control AccentPicker(BoardTone tone, int? accent, Action<BoardTone, int?> choose)
    {
        var row = new WrapPanel { Tag = "board-tone", HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 280 };
        var swatches = new List<(BoardTone? Tone, int? Color, Button Button)>();

        void Select(BoardTone next, int? color) => UiGuard.Run(_session, Ui.Author_Color, () =>
        {
            choose(next, color);
            tone = next;
            accent = color;
            SceneColorMenu.Remember(color);
            Refresh();
        });

        Button Swatch(BoardTone? preset, int? color, string name, string key)
        {
            var button = new Button
            {
                Tag = "board-tone:" + key,
                Content = color is int slot ? SceneColorMenu.Dot(slot, 14) : new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = 14, Height = 14, Fill = Skin.BoardAccent(preset!.Value, null).Brush()
                },
                Padding = new Thickness(5, 4), Margin = new Thickness(0, 0, 2, 4),
                MinHeight = 0, BorderThickness = new Thickness(2), Background = Brushes.Transparent
            };
            ToolTip.SetTip(button, name);
            button.Click += (_, _) => Select(preset ?? tone, color);
            swatches.Add((preset, color, button));
            return button;
        }

        int Current()
        {
            if (accent is int color) return color;
            var mark = Skin.BoardAccent(tone, null);
            return SceneColors.Custom((mark.R << 16) | (mark.G << 8) | mark.B);
        }

        var rgb = new Button
        {
            Content = Ui.SceneColor_ChooseRgb, Tag = "board-tone:rgb", FontSize = Skin.Font(10),
            Padding = new Thickness(8, 4), MinHeight = 0
        };
        Button? custom = null;
        rgb.Flyout = SceneColorMenu.Chooser(_session, Current, color => Select(tone, color));
        row.Children.Add(Swatch(BoardTone.Blue, null, Ui.Author_Blue, "blue"));
        row.Children.Add(Swatch(BoardTone.Green, null, Ui.Author_Green, "green"));
        row.Children.Add(Swatch(BoardTone.Amber, null, Ui.Author_Amber, "amber"));
        for (int slot = 1; slot <= SceneColors.Count; slot++)
            row.Children.Add(Swatch(null, slot, SceneColorMenu.NameOf(slot), slot.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        row.Children.Add(rgb);
        void Refresh()
        {
            if (custom is not null)
            {
                row.Children.Remove(custom);
                swatches.RemoveAll(s => s.Button == custom);
                custom = null;
            }
            if (accent is int picked && SceneColors.IsCustom(picked))
            {
                custom = Swatch(null, picked, SceneColorMenu.NameOf(picked), "custom");
                row.Children.Insert(row.Children.IndexOf(rgb), custom);
            }
            foreach (var s in swatches)
            {
                bool active = s.Color == accent && (s.Tone is null || s.Tone == tone);
                s.Button.BorderBrush = active ? Skin.Selection.Brush() : Brushes.Transparent;
            }
        }

        Refresh();
        return new StackPanel
        {
            Spacing = 5, Children = { new TextBlock { Text = Ui.Author_Color, FontSize = Skin.Font(12) }, row }
        };
    }

    private Control MemoOptions(string chapterId, NoteTarget target, Flyout flyout)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 290 };
        if (EpisodeNaming.BoardOf(_session.Project, chapterId) is not { } file ||
            _session.Editor.FindChapter(chapterId) is not { } chapter) return panel;

        void Apply(Action run)
        {
            flyout.Hide();
            run();
        }

        if (file.NotePins.Find(p => p.Target == target) is { } pin)
        {
            panel.Children.Add(AccentPicker(pin.Tone, pin.AccentColor, (tone, color) => Apply(() =>
            {
                if (_session.Project.FindFile(file.Id)?.NotePins.Find(p => p.Target == target) is { } latest)
                    _session.Editor.SetNotePin(file.Id, latest with { Tone = tone, AccentColor = color });
            })));
            panel.Children.Add(SmallButton(Ui.Author_FitText, "memo-fit", () => Apply(() => Graph.FitPin(file, pin))));
        }

        if (target.Scope == NoteScope.Scene)
        {
            var choose = new ComboBox
            {
                Tag = "memo-to-episode", PlaceholderText = Ui.Notes_ToEpisode, MinWidth = 205, MaxWidth = 280,
                ItemsSource = chapter.Episodes.Where(e => e.SceneId == target.Id).Select(e => new ComboBoxItem
                {
                    Tag = e.EpisodeId, Content = string.IsNullOrWhiteSpace(e.Memo) ? e.ShownTitle : string.Format(Ui.Notes_Append, e.ShownTitle)
                }).ToArray()
            };
            choose.SelectionChanged += (_, _) =>
            {
                if (choose.SelectedItem is not ComboBoxItem { Tag: string episode }) return;
                Dispatcher.UIThread.Post(() => UiGuard.Run(_session, Ui.Notes_ToEpisode, () => Apply(() =>
                {
                    _session.Editor.SendSceneMemo(chapterId, target, episode);
                    ShowSelectedNode();
                })));
            };
            panel.Children.Add(choose);
            panel.Children.Add(SmallButton(Ui.Notes_DeleteMemo, "memo-delete", () =>
                Apply(() => _session.Editor.DeleteSceneMemo(chapterId, target))));
        }

        panel.Children.Add(new TextBlock
        {
            Text = Ui.Pin_Usage, FontSize = Skin.Font(10), TextWrapping = TextWrapping.Wrap, MaxWidth = 225, Opacity = 0.8
        });
        return panel;
    }

    private void FillItemInspector(StoryFile file, BoardItem item)
    {
        DirectorSummary.Children.Clear();
        _textAmount = null;
        bool frame = item.Kind == BoardItemKind.Frame;
        string kind = item.Kind switch
        {
            BoardItemKind.Frame => Ui.Author_Frame,
            BoardItemKind.Heading => Ui.Author_Heading,
            _ => Ui.Author_Note
        };
        string owner = item.SceneId is { } scene && _session.Editor.FindChapter(file.Name) is { } chapter
            ? ChapterSceneNotes.NameOf(chapter.SceneNotes, scene) ?? scene : "";
        Graph.SetInspectorHeader(kind, owner);
        BoardItem? Latest() => _session.Project.FindFile(file.Id)?.BoardItems.Find(i => i.Id == item.Id);
        void Update(Func<BoardItem, BoardItem> change)
        {
            if (Latest() is { } current) _session.Editor.UpdateBoardItem(file.Id, change(current));
        }
        Heading(Ui.Author_Title);
        var title = new TextBox { Text = item.Title, Tag = "item-title" };
        WireNote(title, Ui.Author_Title, () => Latest()?.Title, value =>
        {
            if (!string.IsNullOrWhiteSpace(value)) Update(i => i with { Title = value.Trim() });
        }, null);
        _sheet.Children.Add(title);
        if (!frame || item.Body.Length > 0)
        {
            var body = NoteBox("item-body", item.Body, Ui.Author_Body, 72);
            WireNote(body, Ui.Author_Body, () => Latest()?.Body, value => Update(i => i with { Body = value }), null);
            _sheet.Children.Add(body);
        }
        _sheet.Children.Add(AccentPicker(item.Tone, item.AccentColor,
            (tone, color) => Update(i => i with { Tone = tone, AccentColor = color })));
        if (!frame)
            _sheet.Children.Add(SmallButton(Ui.Author_FitText, "item-fit", () =>
            {
                if (Latest() is { } found) Graph.FitBoardText(file, found);
            }));
        _sheet.Children.Add(SmallButton(frame ? Ui.Author_RemoveFrame : string.Format(Ui.Author_Remove, kind), "item-remove", () =>
        {
            _session.Editor.RemoveBoardItem(file.Id, item.Id);
            Graph.ClearItemSelection();
            ShowSelectedNode();
        }));
    }

    private static string PinLabel(StoryFile file, NoteTarget target) =>
        file.NotePins.Any(pin => pin.Target == target && pin.Visible) ? Ui.Pin_Fold : Ui.Pin_Show;

    // 판에서 편집한 원문과 표시 단추만 맞춘다. 쓰는 도중에는 초점과 아직 넣지 않은 입력을 지킨다.
    private void RefreshNoteSpace()
    {
        if (Graph.SummaryPick is not { Kind: HierarchyKind.Scene, ChapterId: { } chapter, SceneId: { } scene } ||
            EpisodeNaming.BoardOf(_session.Project, chapter) is not { } file)
        {
            return;
        }

        foreach (var child in DirectorSummary.GetLogicalDescendants())
        {
            if (child is Button { CommandParameter: NoteTarget target } button)
            {
                button.Content = PinLabel(file, target);
                if (target.Scope == NoteScope.Episode && button.Parent is DockPanel head)
                {
                    var options = head.Children.OfType<Button>().FirstOrDefault(b => b.Flyout is not null);
                    if (options is not null) options.IsVisible = file.NotePins.Any(p => p.Target == target);
                }
            }
            else if (child is TextBox { Tag: string key } box && (!box.IsKeyboardFocusWithin || Graph.CommittingBoardMemo) &&
                     (key == "scene-note" || key.StartsWith("scene-note:", StringComparison.Ordinal) ||
                      key.StartsWith("episode-note:", StringComparison.Ordinal)))
            {
                string? current = key == "scene-note" ? SceneNoteNow(chapter, scene) :
                    key.StartsWith("scene-note:", StringComparison.Ordinal) ?
                        SceneNoteNow(chapter, scene, key["scene-note:".Length..]) :
                    EpisodeMemoNow(chapter, key["episode-note:".Length..]);
                if (box.Text != (current ?? ""))
                {
                    box.Text = current ?? "";
                }
            }
        }
    }

    private static TextBox NoteBox(string tag, string? text, string guide, double minHeight) => new()
    {
        Text = text ?? string.Empty,
        PlaceholderText = guide,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = minHeight,
        FontSize = Skin.Font(12),
        Tag = tag
    };

    private Action? _commitInspectorNote;

    /// <summary>
    /// 메모 칸의 넣기 — 초점이 떠날 때 · Ctrl+Enter. Esc는 넣지 않은 글을 걷는다. 넣은 뒤 칸을 모델의 값(앞뒤 빈칸을 걷은 글)으로
    /// 맞추고 <paramref name="committed"/>를 부른다.
    /// </summary>
    private void WireNote(TextBox box, string what, Func<string?> now, Action<string> commit, Action? committed)
    {
        // 되돌리기로 교체된 프로젝트에, 사라지는 칸의 LostFocus가 이전 글을 다시 쓰지 않는다.
        var source = _session.Project;
        void Commit() => UiGuard.Run(_session, what, () =>
        {
            if (!ReferenceEquals(source, _session.Project)) return;
            if ((box.Text ?? "") != (now() ?? "")) commit(box.Text ?? string.Empty);
            string stored = now() ?? string.Empty;

            if (!string.Equals(box.Text, stored, StringComparison.Ordinal))
            {
                box.Text = stored;
            }

            committed?.Invoke();
        });

        box.GotFocus += (_, _) =>
        {
            source = _session.Project;
            _commitInspectorNote = Commit;
        };
        box.LostFocus += (_, _) =>
        {
            if (_commitInspectorNote == Commit) _commitInspectorNote = null;
            if ((box.Text ?? "") != (now() ?? "")) Commit();
        };
        box.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Enter && PlatformKeys.HasCommand(args.KeyModifiers))   // 맥은 ⌘Enter도
            {
                args.Handled = true;
                Commit();
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                box.Text = now() ?? string.Empty;
            }
        }, RoutingStrategies.Tunnel);
    }
}
