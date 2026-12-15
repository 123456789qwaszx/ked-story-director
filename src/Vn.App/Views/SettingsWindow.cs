using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Chapters;
using Vn.Authoring.Graph;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;
using Vn.Authoring.Text;
using Vn.Authoring.Strings;

namespace Vn.App.Views;

/// <summary>
/// <b>[⚙ 설정] 창</b> (2026-11-17 · settings C3) — 앞으로 필요할 설정을 한 창에 모은다.
///
/// 묶음은 넷이다 — ⛔ 묶음마다 어디에 저장되는가를 머리에 적던 것(C3)은 2026-11-18에 걷었다(소유자 — 「이런 설명은 필요없어」 ·
/// settings-wording Z2). [이 프로젝트](「[대본] 판 크기」 — 프로젝트 파일)와
/// 「내보내기 (복제할 폴더 선택)」(형식마다 보낼 곳 — 프로젝트 폴더의 <c>runtime.target.json</c>, 2026-11-17 · export-destinations
/// G2 · ⛔ 위 띠의 [🎮 게임 폴더…]를 여기로 옮겼다), [단축키](읽기만 — <see cref="Shortcuts"/> · K2), [대본 글 칸](이 PC의 앱 설정 — 새 카드 글 칸의 글꼴 ·
/// 글자 크기 · 줄 간격 · 굵기 · 글자색, <see cref="ScriptFont"/> · writer-comfort WC5 · writer-formatting WF-D13 · WF-D16 · WF-D19), [기타](이 PC의 앱 설정 — [대본] 미니맵 감추기 · 2026-11-18 소유자 ·
/// side-fold-settings K3, 설명 간소화 · 같은 날 brief-guides G1, 휠로 판 옮기기 · 2026-11-19 writer-app WA3).
///
/// [확인]이 반영하고(<see cref="Confirm"/> — 판 크기는 <see cref="Vn.Authoring.Editing.ProjectEditor.SetBoardSize"/> 한 번, 되돌리기 한
/// 칸 · 보낼 곳은 그 파일에 바로), [취소] · Esc는 버린다. 「대본 글 칸」과 「기타」는 [확인]을 기다리지 않고 고치는 즉시 앱 설정에 반영한다 — [취소]로
/// 돌아가지 않는다(2026-11-18 소유자 · inspector-boxes-pan J3). 줄여서 카드가 움직이면 [확인] 전에 미리 말한다(<see cref="BoardResize.Plan"/> — 바꾸기와 같은 계산).
/// </summary>
internal sealed class SettingsWindow : Window
{
    private readonly AuthoringSession _session;

    public SettingsWindow(AuthoringSession session)
    {
        _session = session;
        _destinations = session.Destinations;

        Title = Ui.Main_Settings;
        Width = Math.Round(560 * Skin.FontScale);   // 틀의 글자가 커지는 테마에서는 창도 그만큼 넓다(긴 안내 글이 잘리지 않게 · themes)

        // 크기 — 끌어서 바꾼다(2026-11-19 소유자 · usability UX1 · ⛔ 그 전에는 고정이었다). 처음 세로는 내용에 맞추되 화면을 넘지 않는다
        // (FitScreen이 MaxHeight를 준다) — 넘는 만큼은 묶음들이 스크롤한다. 사람이 끌어 바꾸면 Avalonia가 내용 맞춤을 끈다 — 그 뒤로는
        // 묶음을 펴도 창이 자라지 않고 스크롤한다.
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        MinWidth = 420;
        MinHeight = 320;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BoardSize board = session.Project.Board;
        BoardWidthBox = SideBox(board.Width);
        BoardHeightBox = SideBox(board.Height);
        BoardNote = new TextBlock { FontSize = Skin.Font(11), TextWrapping = TextWrapping.Wrap, IsVisible = false };

        DefaultButton = new Button
        {
            Content = string.Format(Ui.Settings_ResetToDefault, BoardSize.Default.Width, BoardSize.Default.Height),
            FontSize = Skin.Font(11),
            Margin = new Thickness(0, 2, 0, 0)
        };
        DefaultButton.Click += (_, _) =>
        {
            BoardWidthBox.Value = (decimal)BoardSize.Default.Width;
            BoardHeightBox.Value = (decimal)BoardSize.Default.Height;
        };

        // 「미니맵 감추기」 — 처음 꺼져 있다(지도가 보인다), 켜면 걷힌다(2026-11-18 소유자 · settings-wording Z1 — ⛔ 그 전에는 「[대본] 탭 미니맵
        // 보이기」가 처음 켜져 있었다). 앱 설정은 그대로 ShowMinimap이고 체크가 거꾸로 비춘다.
        HideMinimapCheck = new CheckBox
        {
            Content = Ui.Settings_HideMinimap,
            FontSize = Skin.Font(12),
            IsChecked = !session.ShowMinimap
        };
        ToolTip.SetTip(HideMinimapCheck, Ui.Settings_HidesOverviewMapAndZoom);

        // 설명 간소화 — 오른쪽 기둥의 안내글을 걷고 「없습니다 — …」 줄은 상태만 남긴다(2026-11-18 소유자 · brief-guides G1). 누르는 즉시.
        BriefGuidesCheck = new CheckBox
        {
            Content = Ui.Settings_FewerHints,
            FontSize = Skin.Font(12),
            IsChecked = GuideMode.Brief
        };
        ToolTip.SetTip(BriefGuidesCheck,
            Ui.Settings_WhenOnHowToHints);
        BriefGuidesCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_FewerHints, () =>
            GuideMode.Set(BriefGuidesCheck.IsChecked == true));

        // 누르는 즉시 판에 반영한다(J3 · ⛔ 그 전에는 [확인]을 기다렸다).
        HideMinimapCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_Minimap, () =>
            _session.SetShowMinimap(HideMinimapCheck.IsChecked != true));

        GridSnapCheck = new CheckBox
        {
            Content = Ui.Place_GridOn, IsChecked = BoardPlacement.GridSnap, FontSize = Skin.Font(12)
        };
        GridSnapCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Place_GridOn, () =>
            BoardPlacement.GridSnap = GridSnapCheck.IsChecked == true);

        // 휠로 판 옮기기 — 두 판([구성] · [대본])의 휠이 하는 일을 가른다(2026-11-19 소유자 「트랙패드 수정」 · writer-app WA3). 맥만 처음부터 켜져 있다.
        // 누르는 즉시 — 다음 휠부터 따른다.
        WheelPansCheck = new CheckBox
        {
            Content = Ui.Settings_WheelPansBoard,
            FontSize = Skin.Font(12),
            IsChecked = BoardWheel.Pans
        };
        ToolTip.SetTip(WheelPansCheck,
            Ui.Settings_WhenOnWheelOverBoard);
        WheelPansCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_WheelPansBoard, () =>
            BoardWheel.Set(WheelPansCheck.IsChecked == true));

        // 카드 글 칸 위의 휠 — 글이 칸보다 길면 글을 스크롤한다(2026-12-04 소유자 · BoardWheel.WritingScrolls). 처음에는 꺼져 있다. 누르는 즉시.
        WritingWheelCheck = new CheckBox
        {
            Content = Ui.Settings_WritingBoxWheelScrolls,
            FontSize = Skin.Font(12),
            IsChecked = BoardWheel.WritingScrolls
        };
        ToolTip.SetTip(WritingWheelCheck, Ui.Settings_WritingBoxWheelScrollsTip);
        WritingWheelCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_WritingBoxWheelScrolls, () =>
            BoardWheel.SetWritingScrolls(WritingWheelCheck.IsChecked == true));

        // 이름표의 「챕터」 · 「장면」 낱말 — 끄면 이름만 선다(2026-12-04 소유자 · BoardLabelWords). 처음에는 붙인다. 누르는 즉시.
        LabelWordsCheck = new CheckBox
        {
            Content = Ui.Settings_LabelKindWords,
            FontSize = Skin.Font(12),
            IsChecked = BoardLabelWords.Shown
        };
        ToolTip.SetTip(LabelWordsCheck, Ui.Settings_LabelKindWordsTip);
        LabelWordsCheck.IsCheckedChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_LabelKindWords, () =>
            BoardLabelWords.Set(LabelWordsCheck.IsChecked == true));

        // 선택지 선 — [대본] 판에 선택지 길 · 분기 선이 생길 때의 꼴(2026-11-26 소유자 — 이름을 「새로 잇는 선」에서)(2026-11-23 소유자 · BoardLines). 누르는 즉시 — 다음에 잇는 선부터 따른다.
        NewLineShapeCombo = new ComboBox
        {
            FontSize = Skin.Font(12),
            ItemsSource = LineShapeNames.Select(item => item.Name).ToList(),
            SelectedIndex = Array.FindIndex(LineShapeNames, item => item.Kind == BoardLines.Kind)
        };
        ToolTip.SetTip(NewLineShapeCombo,
            Ui.Settings_ChoiceLineShapeTip);
        NewLineShapeCombo.SelectionChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_ChoiceLines, () =>
        {
            if (NewLineShapeCombo.SelectedIndex is >= 0 and var index && index < LineShapeNames.Length)
            {
                BoardLines.Set(LineShapeNames[index].Kind);
            }
        });

        // 언어 — 툴 화면의 언어(2026-11-25 소유자 · english-ui E1 — 처음은 PC 언어, 바꾸면 다시 켤 때). 고르는 즉시 앱 설정에 넣고 화면은 그대로다 —
        // 칸 아래와 상태줄이 다시 켜면 바뀐다고 말한다.
        LanguageCombo = new ComboBox
        {
            FontSize = Skin.Font(12),
            ItemsSource = LanguageItems(),
            SelectedIndex = LanguageIndex(AppSettingsService.LoadLanguage())
        };
        ToolTip.SetTip(LanguageCombo, Ui.Settings_LanguageTip);
        LanguageNote = new TextBlock { FontSize = Skin.Font(11), Opacity = Skin.Dim(0.75), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        LanguageCombo.SelectionChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_Language, () =>
        {
            string? chosen = LanguageCombo.SelectedIndex switch
            {
                1 => UiLanguage.Korean,
                2 => UiLanguage.English,
                _ => null
            };
            AppSettingsService.SaveLanguage(chosen);

            string next = UiLanguage.Resolve(chosen, UiLanguage.OsCulture);
            bool changes = next != UiLanguage.Current;
            LanguageNote.Text = changes ? string.Format(Ui.Settings_LanguageRestart, UiLanguage.NameOf(next)) : string.Empty;
            LanguageNote.IsVisible = changes;

            if (changes)
            {
                _session.SetStatus(LanguageNote.Text);
            }
        });

        // 테마 — 툴의 색 · 모양(2026-11-26 소유자 · themes — 처음은 맑은 하늘, 바꾸면 다시 켤 때). 언어 칸과 같은 꼴이다: 고르는 즉시 앱 설정에 넣고
        // 화면은 그대로 두며, 칸 아래와 상태줄이 다시 켜면 바뀐다고 말한다. 차림은 테마 목록(ThemeCatalog.All)을 그대로 돈다.
        ThemeCombo = new ComboBox
        {
            FontSize = Skin.Font(12),
            ItemsSource = ThemeCatalog.All.Select(theme => theme.Name()).ToList(),
            SelectedIndex = ThemeIndex(ThemeCatalog.Resolve(AppSettingsService.LoadTheme()))
        };
        ToolTip.SetTip(ThemeCombo, Ui.Settings_ThemeTip);
        ThemeNote = new TextBlock { FontSize = Skin.Font(11), Opacity = Skin.Dim(0.75), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        ThemeCombo.SelectionChanged += (_, _) => UiGuard.Run(_session, Ui.Settings_ThemeLabel, () =>
        {
            if (ThemeCombo.SelectedIndex is not (>= 0 and var index) || index >= ThemeCatalog.All.Count)
            {
                return;
            }

            ThemeInfo chosen = ThemeCatalog.All[index];
            AppSettingsService.SaveTheme(chosen.Id);

            bool changes = !ReferenceEquals(chosen, ThemeService.Current);
            ThemeNote.Text = changes ? string.Format(Ui.Settings_ThemeRestart, chosen.Name()) : string.Empty;
            ThemeNote.IsVisible = changes;

            if (changes)
            {
                _session.SetStatus(ThemeNote.Text);
            }
        });

        ScriptFontCombo = new ComboBox { FontSize = Skin.Font(12), HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = FontNames() };
        ScriptFontSizeBox = new NumericUpDown
        {
            Minimum = (decimal)ScriptFont.MinSize,
            Maximum = (decimal)ScriptFont.MaxSize,
            Increment = 1,
            FormatString = "0",
            FontSize = Skin.Font(12),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        ScriptLineSpacingBox = new NumericUpDown
        {
            Minimum = ScriptFont.MinLineSpacing,
            Maximum = ScriptFont.MaxLineSpacing,
            Increment = 10,
            FormatString = "0",
            FontSize = Skin.Font(12),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        ToolTip.SetTip(ScriptLineSpacingBox,
            Ui.Settings_LineSpacingForNewCards);
        ToolTip.SetTip(ScriptFontCombo, Ui.Settings_FontForNewCardsExisting);
        ToolTip.SetTip(ScriptFontSizeBox, Ui.Settings_FontSizeForNewCards);
        ScriptPreview = new TextBox
        {
            Text = Ui.Settings_WillowWindSColdToday,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 170,   // 세 줄이 다 보이게 글에 맞춰 자라되, 아주 큰 글자에서는 칸 안에서 흐른다(미리 보기가 묶음을 다 먹지 않게)
            Padding = new Thickness(4, 3)
        };
        ToolTip.SetTip(ScriptPreview, Ui.Settings_PreviewThisIsHowWriting);
        // 굵게 · 글자색 — 새로 만드는 카드의 글(2026-11-23 소유자 — 「설정 창에서 원한다면, Bold로써 굵게 하는 걸 기본값으로 쓸 수도 있게 해줘. 글자 색깔도
        // 같이 조정할 수 있으면 좋겠고」 · writer-formatting WF-D16). 글꼴 · 크기처럼 이미 있는 카드는 그대로다.
        ScriptBoldCheck = new CheckBox { Content = Ui.Settings_Bold, FontSize = Skin.Font(12) };
        ToolTip.SetTip(ScriptBoldCheck, Ui.Settings_WritesAllTextOfNew);
        ScriptColorChooser = new WriterColorChooser(fill: false, Ui.Settings_ClearTextColorUseTheme);
        var colorFlyout = new Flyout { Content = ScriptColorChooser.Content, Placement = PlacementMode.BottomEdgeAlignedLeft };
        ScriptColorButton = new Button
        {
            Flyout = colorFlyout,
            Padding = new Thickness(6, 2),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _scriptColorSwatch, _scriptColorText } }
        };
        ToolTip.SetTip(ScriptColorButton, Ui.Settings_TextColorForNewCards);
        colorFlyout.Opening += (_, _) => ScriptColorChooser.Prepare(GraphEditorView.ProjectColors(_session.Project, fill: false), ScriptFont.Color);
        ScriptColorChooser.Picked += picked =>
        {
            colorFlyout.Hide();
            UiGuard.Run(_session, Ui.Settings_ScriptWritingBox, () =>
            {
                ScriptFont.SetLook(ScriptFont.Bold, picked);
                FillScriptFont();
            });
        };
        ScriptBoldCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_fillingScript)
            {
                UiGuard.Run(_session, Ui.Settings_ScriptWritingBox, () =>
                {
                    ScriptFont.SetLook(ScriptBoldCheck.IsChecked == true, ScriptFont.Color);
                    FillScriptFont();
                });
            }
        };

        ScriptFontDefaultButton = new Button
        {
            Content = string.Format(Ui.Settings_ResetToDefaultDefaultFont, ScriptFont.DefaultSize, ScriptFont.DefaultLineSpacing),
            FontSize = Skin.Font(11)
        };
        FillScriptFont();

        // 고치는 즉시 앱 설정에 넣는다 — 「기타」의 체크와 같은 규칙([취소]로 돌아가지 않는다 · 되돌리기 없음 — 이 PC의 앱 설정이다). 모두 새로 만드는
        // 카드의 처음 값이 되고, 서 있는 카드는 그대로다(writer-formatting WF-D13 · WF-D19 — ⛔ 그 전에는 줄 간격만 모든 칸이 바로 따랐다).
        ScriptFontCombo.SelectionChanged += (_, _) => OnScriptFontEdited();
        ScriptFontSizeBox.ValueChanged += (_, _) => OnScriptFontEdited();
        ScriptLineSpacingBox.ValueChanged += (_, _) => OnScriptFontEdited();
        ScriptFontDefaultButton.Click += (_, _) => UiGuard.Run(_session, Ui.Settings_ScriptWritingBox, () =>
        {
            ScriptFont.Reset();
            FillScriptFont();
        });

        // 「[대본] 카드 기본 크기」 — 새 카드의 크기와 「글 맞춤이 이 크기를 지킨다」(2026-11-25 소유자 — 「생성 시에 세팅해주는 기본크기는 별개여야 … 가로 세로 크기
        // 맞춤은 이 기본 크기는 지켜주도록 세팅이 가능해야」). 「대본 글 칸」과 같은 규칙: 고치는 즉시 앱 설정에 넣는다.
        string sizeTip = string.Format(Ui.Settings_BaseSizeTip, CardDefaults.MinWidth, CardDefaults.MinWritingHeight);
        BaseWidthBox = CardSizeBox(CardDefaults.MinWidth, CardDefaults.MaxWidth, sizeTip);
        BaseHeightBox = CardSizeBox(CardDefaults.MinWritingHeight, CardDefaults.MaxWritingHeight, sizeTip);
        FitKeepsSizeCheck = new CheckBox { Content = Ui.Settings_FitKeepsBaseSize, FontSize = Skin.Font(12) };
        ToolTip.SetTip(FitKeepsSizeCheck, string.Format(Ui.Settings_FitKeepsBaseSizeTip, CardDefaults.MinWidth, CardDefaults.MinWritingHeight));

        // 기본 크기로 고정할 쪽 — 가로 · 세로를 따로(2026-12-14 소유자 — 「가로만 고정한다가 … 진짜 헷갈리고 … 가로, 세로 개별로 체크박스를 둔 뒤에 그걸 체크하면 새로운
        // 카드를 만들 때 … 자동으로 세팅되어 있도록」 · ⛔ 그 전에는 「기본 크기로 고정할 때 가로만 고정한다」 하나). 고른 쪽은 고정 단추가 묶고 새 카드도 그쪽을 고정한
        // 채로 선다. 누르는 즉시 — 다음에 고정하는 · 만드는 카드부터 따른다.
        PinWidthCheck = new CheckBox { Content = Ui.Settings_PinBaseWidth, FontSize = Skin.Font(12) };
        PinHeightCheck = new CheckBox { Content = Ui.Settings_PinBaseHeight, FontSize = Skin.Font(12) };
        ToolTip.SetTip(PinWidthCheck, Ui.Settings_PinBaseAxesTip);
        ToolTip.SetTip(PinHeightCheck, Ui.Settings_PinBaseAxesTip);
        BaseSizeDefaultButton = new Button
        {
            Content = string.Format(Ui.Settings_ResetBaseSize, CardDefaults.DefaultWidth, CardDefaults.DefaultWritingHeight),
            FontSize = Skin.Font(11)
        };
        FillBaseSize();
        BaseWidthBox.ValueChanged += (_, _) => OnBaseSizeEdited();
        BaseHeightBox.ValueChanged += (_, _) => OnBaseSizeEdited();
        FitKeepsSizeCheck.IsCheckedChanged += (_, _) => OnBaseSizeEdited();
        PinWidthCheck.IsCheckedChanged += (_, _) => OnPinAxesEdited();
        PinHeightCheck.IsCheckedChanged += (_, _) => OnPinAxesEdited();
        BaseSizeDefaultButton.Click += (_, _) => UiGuard.Run(_session, Ui.Settings_CardBaseSize, () =>
        {
            CardDefaults.Reset();
            FillBaseSize();
        });

        ConfirmButton = new Button { Content = Ui.Settings_OK, IsDefault = true, MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        CancelButton = new Button { Content = Ui.Settings_Cancel, IsCancel = true, MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        ConfirmButton.Click += (_, _) => Confirm();
        CancelButton.Click += (_, _) => Close(false);

        BoardWidthBox.ValueChanged += (_, _) => OnSideChanged(BoardWidthBox);
        BoardHeightBox.ValueChanged += (_, _) => OnSideChanged(BoardHeightBox);

        // 「내보내기」는 접는다 — 자주 고칠 것이 아니다(2026-11-18 소유자 — 「내보내기의 내용은 접을 수 있도록」). 머리는 「내보내기 (복제할 폴더
        // 선택)」 한 글이다(같은 날 소유자 — 「조금 더 직관적」 · Z2, ⛔ 그 전에는 지금 보내는 형식을 말했다).
        ExportGroup = new Expander
        {
            Header = ExportHeader,
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        // 무엇이 「복제」인지만 말한다 — 저장 위치(runtime.target.json)는 걷었다(Z2).
                        Text = Ui.Settings_AlwaysWrittenToWorkFolder,
                        FontSize = Skin.Font(11),
                        Opacity = Skin.Dim(0.6),
                        TextWrapping = TextWrapping.Wrap
                    },
                    ExportSection()
                }
            }
        };

        // 「단축키」 — 읽기만 하는 표다. 접어 둔다. 펼치면 길다 — 창 전체가 스크롤한다(UX1 · ⛔ 그 전에는 표가 제 안에서 380까지만 서고
        // 스크롤했다(side-fold K2) — 창이 스크롤하게 되면서 스크롤 안의 스크롤이 되어 걷었다).
        ShortcutGroup = new Expander
        {
            Header = new TextBlock { Text = Ui.Settings_Shortcuts, FontWeight = FontWeight.SemiBold, FontSize = Skin.Font(14) },
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = ShortcutSection()
        };

        // 「대사에 쓸 수 없는 글자」 — 고정 검열 문구(DialogueForbiddenText)를 읽기만 하는 표로 보인다. 사람이 바꾸는 설정이 아니다(2026-11-30 소유자).
        ForbiddenTextGroup = new Expander
        {
            Header = new TextBlock { Text = Ui.Settings_ForbiddenText, FontWeight = FontWeight.SemiBold, FontSize = Skin.Font(14) },
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = ForbiddenTextSection()
        };

        // 묶음들은 스크롤하고 [취소] · [확인]은 아래에 늘 선다(UX1) — 창을 줄이거나 묶음을 펴도 단추가 화면 밖으로 나가지 않는다.
        // 오른쪽 여백 20 — 스크롤 막대가 묶음의 테두리를 덮지 않게.
        Body = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Margin = new Thickness(16, 16, 20, 8),
                Spacing = 12,
                Children =
                {
                    Group(Ui.Settings_ThisProject, BoardSection()),
                    ExportGroup,   // 접는 묶음은 제 테두리가 있다
                    ShortcutGroup,
                    ForbiddenTextGroup,
                    Group(Ui.Settings_ScriptWritingBox, ScriptFontSection()),
                    Group(Ui.Settings_CardBaseSize, BaseSizeSection()),
                    Group(Ui.Settings_Other, new StackPanel
                    {
                        Spacing = 4,
                        Children =
                        {
                            HideMinimapCheck,
                            HideBoardItemsCheck,
                            BriefGuidesCheck,
                            GridSnapCheck,
                            WheelPansCheck,
                            WritingWheelCheck,
                            LabelWordsCheck,
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Margin = new Thickness(0, 4, 0, 0),
                                Children = { new TextBlock { Text = Ui.Settings_ChoiceLines, FontSize = Skin.Font(12), VerticalAlignment = VerticalAlignment.Center }, NewLineShapeCombo }
                            },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Margin = new Thickness(0, 4, 0, 0),
                                Children =
                                {
                                    new TextBlock { Text = Ui.Settings_LanguageLabel, FontSize = Skin.Font(12), VerticalAlignment = VerticalAlignment.Center },
                                    LanguageCombo
                                }
                            },
                            LanguageNote,
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Margin = new Thickness(0, 4, 0, 0),
                                Children =
                                {
                                    new TextBlock { Text = Ui.Settings_ThemeLabel, FontSize = Skin.Font(12), VerticalAlignment = VerticalAlignment.Center },
                                    ThemeCombo
                                }
                            },
                            ThemeNote
                        }
                    })
                }
            }
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16),
            Spacing = 8,
            Children = { CancelButton, ConfirmButton }
        };
        DockPanel.SetDock(buttons, Dock.Bottom);

        Content = new DockPanel { Children = { buttons, Body } };
    }

    /// <summary>
    /// 처음 세로가 화면을 넘지 않게 한다 — <paramref name="workingHeight"/>는 그 화면의 작업 영역 높이(작업 표시줄을 뺀 것 · 화면 단위가 아니라
    /// 앱의 단위). 열기 전에 부른다(가운데에 놓을 때 그 크기로 놓는다). 끌어서도 그보다 크게 하지 못한다 — 화면보다 큰 창은 쓸 데가 없다.
    /// </summary>
    internal void FitScreen(double workingHeight)
    {
        MaxHeight = Math.Max(MinHeight, workingHeight - ScreenMargin);
    }

    /// <summary>화면 높이에서 남기는 몫 — 창의 제목 줄 · 그림자.</summary>
    private const double ScreenMargin = 48;

    // ── 시험 손잡이 ───────────────────────────────────────────────────────────

    internal NumericUpDown BoardWidthBox { get; }

    internal NumericUpDown BoardHeightBox { get; }

    /// <summary>미리 알림 — 줄여서 카드가 움직이거나, 비켜 서느라 판이 적은 값보다 커질 때만 보인다.</summary>
    internal TextBlock BoardNote { get; }

    internal Button DefaultButton { get; }

    /// <summary>「내보내기」 묶음 — 접고 편다(처음에는 접혀 있다).</summary>
    internal Expander ExportGroup { get; }

    /// <summary>「내보내기」 머리의 글 — 무엇을 고르는 묶음인지 말한다(Z2).</summary>
    internal static string ExportTitle => Ui.Settings_ExportTitle;

    /// <summary>「내보내기」 머리 — <see cref="ExportTitle"/>.</summary>
    internal TextBlock ExportHeader { get; } = new() { Text = ExportTitle, FontWeight = FontWeight.SemiBold, FontSize = Skin.Font(14) };

    /// <summary>「단축키」 묶음 — 접고 편다(처음에는 접혀 있다). 읽기만 한다.</summary>
    internal Expander ShortcutGroup { get; }

    internal Expander ForbiddenTextGroup { get; }

    /// <summary>「대본 글 칸」의 글꼴 — 맨 위는 「기본」(테마의 글꼴), 그 아래 이 PC의 글꼴들.</summary>
    internal ComboBox ScriptFontCombo { get; }

    /// <summary>「대본 글 칸」의 글자 크기.</summary>
    internal NumericUpDown ScriptFontSizeBox { get; }

    /// <summary>「대본 글 칸」의 줄 간격 — 글자 크기에 대한 %.</summary>
    internal NumericUpDown ScriptLineSpacingBox { get; }

    /// <summary>「대본 글 칸」의 미리 보기 — 카드 글 칸과 같은 설정을 입는다.</summary>
    internal TextBox ScriptPreview { get; }

    internal Button ScriptFontDefaultButton { get; }

    /// <summary>
    /// 「[대본] 카드 기본 크기」가 어디에 쓰이는지 — 기본 크기로 고정 · 새 카드 · 크기 손잡이 두 번 누르기 · 글 맞춤의 아래 끝(2026-11-26 소유자 — 「동작에 대한
    /// 설명 역시 필요합니다. 설명 간소화를 하지 않을 때는 구체적으로 어떤 동작인지 설명」). 설명 간소화를 켜면 걷힌다(<see cref="GuideLine"/>).
    /// </summary>
    internal GuideLine BaseSizeGuide { get; } = new()
    {
        Full = Ui.Settings_BaseSizeGuide,
        FontSize = Skin.Font(11),
        Opacity = Skin.Dim(0.75),
        TextWrapping = TextWrapping.Wrap
    };

    /// <summary>「[대본] 카드 기본 크기」의 폭.</summary>
    internal NumericUpDown BaseWidthBox { get; }

    /// <summary>「[대본] 카드 기본 크기」의 글 칸 높이.</summary>
    internal NumericUpDown BaseHeightBox { get; }

    /// <summary>「[대본] 카드 기본 크기」의 「글 맞춤이 이 크기보다 작게 줄이지 않는다」.</summary>
    internal CheckBox FitKeepsSizeCheck { get; }

    /// <summary>「[대본] 카드 기본 크기」의 「가로 고정」(<see cref="CardDefaults.PinsWidth"/>).</summary>
    internal CheckBox PinWidthCheck { get; }

    /// <summary>「[대본] 카드 기본 크기」의 「세로 고정」(<see cref="CardDefaults.PinsHeight"/>).</summary>
    internal CheckBox PinHeightCheck { get; }

    internal Button BaseSizeDefaultButton { get; }

    /// <summary>「대본 글 칸」의 굵게 — 새로 만드는 카드의 글(writer-formatting WF-D16).</summary>
    internal CheckBox ScriptBoldCheck { get; }

    /// <summary>「대본 글 칸」의 글자색 단추 — 누르면 색 차림(<see cref="ScriptColorChooser"/>)이 열린다. 단추 안의 네모가 지금 색이다(WF-D16).</summary>
    internal Button ScriptColorButton { get; }

    internal WriterColorChooser ScriptColorChooser { get; }

    private readonly Border _scriptColorSwatch = new()
    {
        Width = 14,
        Height = 14,
        CornerRadius = new CornerRadius(2),
        BorderThickness = new Thickness(1),
        BorderBrush = Skin.SwatchBorder.Brush(0x66),
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly TextBlock _scriptColorText = new() { FontSize = Skin.Font(12), VerticalAlignment = VerticalAlignment.Center };

    /// <summary>글꼴 칸의 맨 위 — 테마의 글꼴을 그대로 쓴다.</summary>
    internal static string DefaultFontName => Ui.Settings_DefaultFont;

    /// <summary>「기타」의 「설명 간소화」 — 누르는 즉시 반영한다(<see cref="GuideMode"/>).</summary>
    internal CheckBox BriefGuidesCheck { get; }

    /// <summary>「기타」의 「미니맵 감추기」 — 켜면 [대본] 판의 지도와 배율 단추가 걷히고 지금 배율 글자만 남는다. 누르는 즉시 반영한다.</summary>
    internal CheckBox HideMinimapCheck { get; }

    /// <summary>「기타」의 「휠로 판 옮기기 (터치패드용)」 — 켜면 두 판의 휠이 판을 옮긴다(<see cref="BoardWheel"/>). 누르는 즉시 반영한다.</summary>
    internal CheckBox WheelPansCheck { get; }
    internal CheckBox GridSnapCheck { get; }
    internal CheckBox HideBoardItemsCheck { get; } = new() { Content = Ui.Author_Hide, FontSize = Skin.Font(12) };

    /// <summary>「카드 글 칸 위의 휠은 글을 스크롤」 — 화면 시험의 손잡이.</summary>
    internal CheckBox WritingWheelCheck { get; }

    /// <summary>「판 이름표에 「챕터」 · 「장면」 붙이기」 — 화면 시험의 손잡이.</summary>
    internal CheckBox LabelWordsCheck { get; }

    /// <summary>「기타」의 「선택지 선」 — [대본] 판에 새로 잇는 선의 꼴(<see cref="BoardLines"/>). 누르는 즉시 반영한다.</summary>
    internal ComboBox NewLineShapeCombo { get; }

    /// <summary>「기타」의 언어 칸 — PC 언어 따라 · 한국어 · English(<see cref="UiLanguage"/>). 고르는 즉시 앱 설정에 들고 다시 켤 때 바뀐다.</summary>
    internal ComboBox LanguageCombo { get; }

    /// <summary>언어 칸 아래 — 고른 언어가 지금 화면과 다르면 「다시 켜면 … 바뀝니다」.</summary>
    internal TextBlock LanguageNote { get; }

    /// <summary>「기타」의 테마 칸 — 테마 목록(<see cref="ThemeCatalog.All"/>)의 차례. 고르는 즉시 앱 설정에 들고 다시 켤 때 바뀐다.</summary>
    internal ComboBox ThemeCombo { get; }

    /// <summary>테마 칸 아래 — 고른 테마가 지금 화면과 다르면 「다시 켜면 … 바뀝니다」.</summary>
    internal TextBlock ThemeNote { get; }

    private static int ThemeIndex(ThemeInfo theme)
    {
        for (int index = 0; index < ThemeCatalog.All.Count; index++)
        {
            if (ReferenceEquals(ThemeCatalog.All[index], theme))
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>언어 칸의 차림 — 첫째는 PC 언어 따라(지금 그것이 정하는 언어를 붙인다), 그다음 언어마다 그 언어로 적은 이름.</summary>
    private static List<string> LanguageItems() =>
    [
        string.Format(Ui.Settings_LanguageAuto, UiLanguage.NameOf(UiLanguage.OsLanguage(UiLanguage.OsCulture))),
        UiLanguage.NameOf(UiLanguage.Korean),
        UiLanguage.NameOf(UiLanguage.English)
    ];

    private static int LanguageIndex(string? language) => language switch
    {
        UiLanguage.Korean => 1,
        UiLanguage.English => 2,
        _ => 0
    };

    /// <summary>「선택지 선」의 차림 — 선 위의 꼴 단추와 같은 이름 · 차례.</summary>
    internal static readonly (string Name, Vn.Authoring.Model.EdgeShapeKind Kind)[] LineShapeNames =
    [
        (Ui.Settings_Elbow, Vn.Authoring.Model.EdgeShapeKind.Elbow),
        (Ui.Settings_Curve, Vn.Authoring.Model.EdgeShapeKind.Curve),
        (Ui.Settings_Straight, Vn.Authoring.Model.EdgeShapeKind.Straight)
    ];

    /// <summary>묶음들 — [취소] · [확인]을 뺀 창의 몸통이 이 안에서 스크롤한다(UX1).</summary>
    internal ScrollViewer Body { get; }

    internal Button ConfirmButton { get; }

    internal Button CancelButton { get; }

    /// <summary>형식마다 보낼 곳의 경로 칸 — 절대 경로가 보인다. 비면 보내지 않는다.</summary>
    internal TextBox DestinationBox(ExportFormat format) => _destinationBoxes[format];

    /// <summary>형식마다 경로 칸 아래의 알림 — 없는 폴더일 때만 보인다.</summary>
    internal TextBlock MissingNote(ExportFormat format) => _missingNotes[format];

    /// <summary>
    /// 경로 칸의 글을 보낼 곳으로 — Enter · 초점 이탈 · [확인]. 비우면 보내지 않는다. 상대 경로를 적으면 프로젝트 폴더 기준이다. 지금과 같으면 아무것도 하지
    /// 않는다. 받지 않으면 그 까닭을 내고 칸은 지금 값으로 돌아간다.
    /// </summary>
    internal string? ApplyBox(ExportFormat format)
    {
        if (_session.ProjectPath is not { } projectPath)
        {
            return null;
        }

        string typed = (_destinationBoxes[format].Text ?? string.Empty).Trim().Trim('"');
        string? current = _destinations.FolderOf(format) is { } written ? ExportDestinations.ResolveFolder(projectPath, written) : null;
        string? wanted;

        try
        {
            wanted = typed.Length == 0 ? null : ExportDestinations.ResolveFolder(projectPath, typed);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            RefreshDestinations();
            return ShowRefusal(string.Format(Ui.Settings_CouldnTReadPath, typed));
        }

        if (string.Equals(wanted, current, StringComparison.OrdinalIgnoreCase))
        {
            RefreshDestinations();   // 같은 곳을 다르게 적었다(상대 경로 · 따옴표) — 칸을 절대 경로로 맞춘다
            return null;
        }

        return SetDestination(format, wanted);
    }

    /// <summary>보낼 곳을 받지 않은 까닭 — 받지 않았을 때만 보인다.</summary>
    internal TextBlock ExportNote { get; } = new()
    {
        FontSize = Skin.Font(11),
        TextWrapping = TextWrapping.Wrap,
        IsVisible = false,
        Foreground = Skin.Warning.Brush()
    };

    /// <summary>
    /// 그 형식의 보낼 곳을 정한다(폴더 고르기 창이 고른 절대 경로 · 비우면 끈다) — [확인] 전까지는 창 안에서만. 받지 않으면 그 까닭을 내고
    /// <see cref="ExportNote"/>에 보인다: <b>대사 Yarn은 게임 폴더(진행 JSON의 보낼 곳)와 같은 곳으로 보내지 않는다</b> — 게임의 Yarn 프로젝트가
    /// 연출 든 Yarn과 같은 노드 이름을 둘 읽어 컴파일이 깨진다.
    /// </summary>
    internal string? SetDestination(ExportFormat format, string? absoluteFolder)
    {
        if (_session.ProjectPath is not { } projectPath)
        {
            return Ui.Settings_SaveProjectFirstToChoose;
        }

        ExportDestinations wanted = _destinations.With(
            format, absoluteFolder is null ? null : ExportDestinations.Relativize(projectPath, absoluteFolder));

        string? refusal = SameFolder(wanted, projectPath)
            ? Ui.Settings_YarnDialogueIsnTCopied
            : null;

        if (refusal is null)
        {
            _destinations = wanted;
        }

        RefreshDestinations();   // 받지 않았으면 칸이 지금 값으로 돌아간다
        return ShowRefusal(refusal);
    }

    /// <summary>받지 않은 까닭을 보인다(없으면 걷는다) — 그 까닭을 돌려준다.</summary>
    private string? ShowRefusal(string? refusal)
    {
        ExportNote.Text = refusal ?? string.Empty;
        ExportNote.IsVisible = refusal is not null;
        return refusal;
    }

    /// <summary>[확인] — 판 크기를 바꾸고(같으면 아무것도 적지 않는다), 보낼 곳이 바뀌었으면 그 파일에 적고 창을 닫는다. 「기타」는 누를 때 이미 반영했다.</summary>
    internal void Confirm()
    {
        // 경로 칸에 적다 만 글도 반영한다 — 받지 않은 것이 있으면 창을 닫지 않고 까닭을 보인다.
        foreach (ExportFormat format in ExportDestinations.Formats)
        {
            if (ApplyBox(format) is not null)
            {
                ExportGroup.IsExpanded = true;
                return;
            }
        }

        (double width, double height) = WantedBoard();
        UiGuard.Run(_session, Ui.Main_Settings, () =>
        {
            _session.Editor.SetBoardSize(width, height);

            if (_session.ProjectPath is { } projectPath && _destinations != _session.Destinations)
            {
                ExportDestinations.SaveBeside(projectPath, _destinations);
                _session.ReloadDestinations();
                _session.SetStatus(_session.Places.Any(place => place.Folder is not null)
                    ? Ui.Settings_ChangedMirrorFoldersCopiesGo
                    : Ui.Settings_TurnedOffAllMirrorFolders);
            }
        });
        Close(true);
    }

    // ── 「내보내기」 ───────────────────────────────────────────────────────────

    private ExportDestinations _destinations;

    private readonly Dictionary<ExportFormat, TextBox> _destinationBoxes = [];

    private readonly Dictionary<ExportFormat, TextBlock> _missingNotes = [];

    private readonly Dictionary<ExportFormat, HyperlinkButton> _formatLinks = [];

    /// <summary>형식 이름의 고리 — 누르면 작업 폴더에서 그 파일을 보인다.</summary>
    internal HyperlinkButton FormatLink(ExportFormat format) => _formatLinks[format];

    /// <summary>작업 폴더에서 보이기 — 시험이 바꿔 끼워 무엇을 보였는지 잰다(탐색기를 띄우지 않고).</summary>
    internal Action<string> Reveal { get; set; } = WorkFolder.Reveal;

    /// <summary>
    /// 그 형식의 파일을 작업 폴더에서 보인다 — 진행 JSON은 지금 챕터의 파일을 고른 채, 대사 Yarn은 <c>yarn/</c> 폴더를 연다
    /// (<see cref="WorkFolder.TargetOf"/>). 아직 나간 것이 없으면 그렇다고 말한다.
    /// </summary>
    internal void ShowInWorkFolder(ExportFormat format)
    {
        string? target = _session.ProjectPath is { } projectPath
            ? WorkFolder.TargetOf(projectPath, format, _session.ActiveFile?.Name)
            : null;

        if (target is null)
        {
            string label = ExportDestinations.LabelOf(format);
            ExportNote.Text = _session.ProjectPath is null
                ? Ui.Main_SaveProjectFirstToSet
                : string.Format(Ui.Settings_NoHasBeenWrittenTo, label, Josa.이가(label));
            ExportNote.IsVisible = true;
            return;
        }

        ExportNote.IsVisible = false;
        Reveal(target);
    }

    /// <summary>형식마다 무엇인가 — 형식 이름의 툴팁.</summary>
    private static string WhatIs(ExportFormat format) => format switch
    {
        ExportFormat.Progression =>
            string.Format(Ui.Settings_OnePerChapterGameProgression, ChapterExportService.ExportFileSuffix),
        _ =>
            string.Format(Ui.Settings_OnePerSceneYarnWith, ChapterYarnExporter.FolderName)
    };

    private Control ExportSection()
    {
        var panel = new StackPanel { Spacing = 6 };

        if (_session.ProjectPath is null)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Ui.Settings_SaveProjectFirstToChoose2,
                FontSize = Skin.Font(11),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 4,
            IsEnabled = _session.ProjectPath is not null
        };

        int row = 0;

        foreach (ExportFormat format in ExportDestinations.Formats)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            // 형식 이름은 고리다 — 누르면 작업 폴더에서 그 형식의 파일을 보인다(2026-11-18 소유자 — 「뭐가 뭔지 모르겠으니 … 클릭하면 작업 폴더가
            // 열리면서 해당하는 파일이 선택되거나 열리도록」). 무엇인지는 툴팁이 말한다.
            var label = new HyperlinkButton
            {
                Content = ExportDestinations.LabelOf(format),
                FontSize = Skin.Font(12),
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Tag = $"export-show:{format}"
            };
            ToolTip.SetTip(label, WhatIs(format));
            label.Click += (_, _) => UiGuard.Run(_session, Ui.Settings_ShowInWorkFolder, () => ShowInWorkFolder(format));
            _formatLinks[format] = label;

            // 보낼 곳은 탐색기의 주소 칸처럼 — 경로가 보이고, 적거나 붙여 넣고, [찾아보기…]로 고른다(2026-11-18 소유자 — 「(보내지 않음)으로는 뭐가뭔지
            // 잘 이해가 안 가니, 다른 윈도우 탐색기처럼 경로를 연결하는 형식을」). 비우면 보내지 않는다 — 자리표시가 그렇게 말하고, 칸 안의 ✕가 비운다.
            // ⛔ 그 전에는 상대 경로 글(비면 「(보내지 않음)」) · [고르기…] · [✕]였다.
            var box = new TextBox
            {
                FontSize = Skin.Font(11),
                VerticalAlignment = VerticalAlignment.Center,
                PlaceholderText = EmptyMeans(format),
                Tag = $"export-path:{format}"
            };
            box.Classes.Add("clearButton");
            box.LostFocus += (_, _) => ApplyBox(format);
            box.KeyDown += (_, args) =>
            {
                if (args.Key == Avalonia.Input.Key.Enter)
                {
                    args.Handled = true;
                    ApplyBox(format);
                }
            };

            var browse = new Button { Content = Ui.Settings_Browse, FontSize = Skin.Font(11), Tag = $"export-browse:{format}" };
            browse.Click += async (_, _) =>
            {
                if (await PickFolderAsync(string.Format(Ui.Settings_MirrorFolder, ExportDestinations.LabelOf(format)), format) is { } folder)
                {
                    SetDestination(format, folder);
                }
            };

            // 없는 폴더는 칸 아래에 알린다(만들지 않는다).
            var missing = new TextBlock
            {
                FontSize = Skin.Font(11),
                TextWrapping = TextWrapping.Wrap,
                IsVisible = false,
                Foreground = Skin.Warning.Brush()
            };

            _destinationBoxes[format] = box;
            _missingNotes[format] = missing;
            Place(grid, label, row, 0);
            Place(grid, box, row, 1);
            Place(grid, browse, row, 2);
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, missing, row + 1, 1);
            Grid.SetColumnSpan(missing, 2);
            row += 2;
        }

        panel.Children.Add(grid);

        // ked 프로젝트 안의 이야기 — 칸을 비워 두어도 게임 폴더로 간다고 먼저 말한다(2026-12-10 · KedProject).
        if (_session.ProjectPath is { } inProject && KedProject.StoryOf(inProject) is { } story)
        {
            panel.Children.Add(new TextBlock
            {
                Text = string.Format(Ui.Settings_InKedProjectNote, story.GameLabel),
                FontSize = Skin.Font(11),
                TextWrapping = TextWrapping.Wrap,
                Tag = "export-in-ked-project"
            });
        }

        panel.Children.Add(new TextBlock
        {
            Text = Ui.Settings_MirrorFolderForProgressionJSON,
            FontSize = Skin.Font(11),
            Opacity = Skin.Dim(0.7),
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(ExportNote);

        RefreshDestinations();
        return panel;
    }

    private void RefreshDestinations()
    {
        foreach ((ExportFormat format, TextBox box) in _destinationBoxes)
        {
            string? written = _destinations.FolderOf(format);
            string? full = written is not null && _session.ProjectPath is { } project ? ExportDestinations.ResolveFolder(project, written) : null;
            bool missing = full is not null && !Directory.Exists(full);

            box.Text = full ?? string.Empty;
            ToolTip.SetTip(box, full);   // 긴 경로는 칸에서 잘린다 — 다 보이게
            _missingNotes[format].Text = missing ? Ui.Settings_ThisFolderDoesnTExist : string.Empty;
            _missingNotes[format].IsVisible = missing;
        }
    }

    /// <summary>
    /// 빈 경로 칸의 흐린 글 — 비워 두면 어떻게 되는가. 보통은 「복제하지 않음」이고, ked 프로젝트 안의 이야기는 정해진 게임 폴더로 간다
    /// (대사 Yarn은 연출 층이 없을 때만 — <see cref="ExportDestinations.PlaceOf"/>).
    /// </summary>
    private string EmptyMeans(ExportFormat format)
    {
        if (_session.ProjectPath is { } projectPath &&
            ExportDestinations.None.PlaceOf(projectPath, format) is { Story: not null } place)
        {
            return place.HeldForStaging
                ? Ui.Settings_EmptyHeldForStaging
                : string.Format(Ui.Settings_EmptyGoesToGameFolder, place.Label);
        }

        return format == ExportFormat.Progression
            ? Ui.Settings_NotCopiedBrowseToGame
            : Ui.Settings_NotCopiedBrowseToMirror;
    }

    /// <summary>
    /// 대사 Yarn의 보낼 곳을 게임 폴더(진행 JSON이 가는 곳 — 적힌 것, 없으면 ked 프로젝트의 자리)와 같게 적었는가. 적지 않은 대사 Yarn은
    /// 묻지 않는다.
    /// </summary>
    private static bool SameFolder(ExportDestinations destinations, string projectPath) =>
        destinations.PlaceOf(projectPath, ExportFormat.Progression).Folder is { } game &&
        destinations.Resolve(projectPath, ExportFormat.DialogueYarn) is { } yarn &&
        string.Equals(
            game.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            yarn.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private async Task<string?> PickFolderAsync(string title, ExportFormat format)
    {
        if (!StorageProvider.CanPickFolder)
        {
            ExportNote.Text = Ui.Main_FolderPickerCanTBe;
            ExportNote.IsVisible = true;
            return null;
        }

        // 지금 보낼 곳(있으면)에서 연다 — 탐색기처럼 지금 자리에서 시작한다.
        string? current = _destinationBoxes[format].Text is { Length: > 0 } typed && Directory.Exists(typed) ? typed : null;
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                SuggestedStartLocation = current is null ? null : await StorageProvider.TryGetFolderFromPathAsync(current)
            });

        return folders.Count == 0 ? null : folders[0].Path.LocalPath;
    }

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    // ── 「[대본] 판 크기」 ─────────────────────────────────────────────────────

    private Control BoardSection()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 10,
            RowSpacing = 6
        };

        AddRow(grid, 0, Ui.Settings_Width, BoardWidthBox);
        AddRow(grid, 1, Ui.Settings_Height, BoardHeightBox);

        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = Ui.Settings_ScriptBoardSize, FontWeight = FontWeight.SemiBold, FontSize = Skin.Font(12) },
                new TextBlock
                {
                    Text = string.Format(Ui.Settings_AllChaptersCardsSitOn, BoardSize.Minimum, BoardSize.Maximum),
                    FontSize = Skin.Font(11),
                    Opacity = Skin.Dim(0.7),
                    TextWrapping = TextWrapping.Wrap
                },
                grid,
                DefaultButton,
                BoardNote
            }
        };
    }

    /// <summary>범위 밖의 값은 칸에서 바로 들인다 — 칸이 「100,000」을 보이는데 판은 60,000으로 서면 사람이 속는다.</summary>
    private void OnSideChanged(NumericUpDown box)
    {
        if (box.Value is { } value && (value < box.Minimum || value > box.Maximum))
        {
            box.Value = Math.Clamp(value, box.Minimum, box.Maximum);   // 다시 ValueChanged가 와서 알림을 고친다
            return;
        }

        RefreshBoardNote();
    }

    private void RefreshBoardNote()
    {
        (double width, double height) = WantedBoard();
        BoardResizePlan plan = BoardResize.Plan(_session.Project, width, height);
        var notes = new List<string>();

        if (plan.MovedCards > 0)
        {
            notes.Add(Plural.Format(Ui.Settings_CardsWouldGoOffBoard, plan.MovedCards));
        }

        // 적은 값(범위 안으로 들인 것)보다 실제 크기가 크면 비켜 서느라 넓어진 것이다.
        BoardSize wanted = new BoardSize(width, height).Clamped();

        if (plan.Size.Width > wanted.Width || plan.Size.Height > wanted.Height)
        {
            notes.Add(string.Format(Ui.Settings_BoardWillBeToMake, plan.Size.Width, plan.Size.Height));
        }

        BoardNote.Text = string.Join("\n", notes);
        BoardNote.IsVisible = notes.Count > 0;
        if (plan.MovedCards > 0)
        {
            BoardNote.Foreground = Skin.Warning.Brush();
        }
        else
        {
            BoardNote.ClearValue(TextBlock.ForegroundProperty);   // null은 빈 붓이다 — 글이 사라진다
        }
    }

    /// <summary>두 칸의 값 — 적다 만 글자(아직 값으로 안 넘어온 것)도 읽는다. 못 읽으면 지금 판의 값.</summary>
    private (double Width, double Height) WantedBoard() =>
        (Side(BoardWidthBox, _session.Project.Board.Width), Side(BoardHeightBox, _session.Project.Board.Height));

    private static double Side(NumericUpDown box, double fallback) =>
        decimal.TryParse(box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal typed)
            ? (double)typed
            : box.Value is { } value ? (double)value : fallback;

    /// <summary>「대본 글 칸」 — 글꼴 · 글자 크기 · 줄 간격과 미리 보기.</summary>
    private Control ScriptFontSection()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 10,
            RowSpacing = 6
        };

        AddRow(grid, 0, Ui.Settings_Font, ScriptFontCombo);
        AddRow(grid, 1, Ui.Settings_FontSize, ScriptFontSizeBox);
        AddRow(grid, 2, Ui.Settings_LineSpacing, ScriptLineSpacingBox);
        AddRow(grid, 3, Ui.Settings_Weight, ScriptBoldCheck);
        AddRow(grid, 4, Ui.Settings_TextColor, ScriptColorButton);

        // ⛔ 머리의 설명 한 줄(「[대본] 판의 카드에서 대본을 쓰는 칸의 글자입니다. 고치면 바로 바뀝니다 — …」)은 2026-11-19에 걷었다
        //    (소유자 — 「이 설명 문구는 필요없으니 지워주십시오」 · usability UX2). 묶음 이름과 미리 보기가 말한다.
        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                grid,
                ScriptPreview,
                ScriptFontDefaultButton
            }
        };
    }

    /// <summary>「[대본] 카드 기본 크기」 — 가로 · 글 칸 높이 · 글 맞춤이 이 크기를 지킨다.</summary>
    private Control BaseSizeSection()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 10,
            RowSpacing = 6
        };

        AddRow(grid, 0, Ui.Settings_BaseWidth, BaseWidthBox);
        AddRow(grid, 1, Ui.Settings_BaseWritingHeight, BaseHeightBox);

        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                BaseSizeGuide,
                grid,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = Ui.Settings_PinBaseAxes, FontSize = Skin.Font(12), VerticalAlignment = VerticalAlignment.Center },
                        PinWidthCheck,
                        PinHeightCheck
                    }
                },
                FitKeepsSizeCheck,
                BaseSizeDefaultButton
            }
        };
    }

    private static NumericUpDown CardSizeBox(double minimum, double maximum, string tip)
    {
        var box = new NumericUpDown
        {
            Minimum = (decimal)minimum,
            Maximum = (decimal)maximum,
            Increment = 10,
            FormatString = "0",
            FontSize = Skin.Font(12),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        ToolTip.SetTip(box, tip);
        return box;
    }

    /// <summary>「[대본] 카드 기본 크기」의 칸들을 지금 설정으로 채운다 — 채우는 동안의 바뀜은 넣기로 치지 않는다.</summary>
    private void FillBaseSize()
    {
        _fillingBaseSize = true;

        try
        {
            BaseWidthBox.Value = (decimal)CardDefaults.Width;
            BaseHeightBox.Value = (decimal)CardDefaults.WritingHeight;
            FitKeepsSizeCheck.IsChecked = CardDefaults.FitKeepsSize;
            PinWidthCheck.IsChecked = CardDefaults.PinsWidth;
            PinHeightCheck.IsChecked = CardDefaults.PinsHeight;
        }
        finally
        {
            _fillingBaseSize = false;
        }
    }

    private bool _fillingBaseSize;

    /// <summary>「가로 고정」 · 「세로 고정」을 고쳤다 — 둘을 함께 넣는다.</summary>
    private void OnPinAxesEdited()
    {
        if (_fillingBaseSize)
        {
            return;
        }

        UiGuard.Run(_session, Ui.Settings_PinBaseAxes, () =>
            CardDefaults.SetPinAxes(PinWidthCheck.IsChecked == true, PinHeightCheck.IsChecked == true));
    }

    /// <summary>「[대본] 카드 기본 크기」의 칸 하나를 고쳤다 — 셋을 함께 넣는다(범위 밖은 끝으로 당겨진다). 비운 숫자 칸은 기본값이다.</summary>
    private void OnBaseSizeEdited()
    {
        if (_fillingBaseSize)
        {
            return;
        }

        UiGuard.Run(_session, Ui.Settings_CardBaseSize, () =>
        {
            CardDefaults.Set(
                (double)(BaseWidthBox.Value ?? (decimal)CardDefaults.DefaultWidth),
                (double)(BaseHeightBox.Value ?? (decimal)CardDefaults.DefaultWritingHeight),
                FitKeepsSizeCheck.IsChecked == true);
            FillBaseSize();
        });
    }

    /// <summary>칸들을 지금 설정으로 채우고 미리 보기에 입힌다 — 채우는 동안의 바뀜은 넣기로 치지 않는다.</summary>
    private void FillScriptFont()
    {
        _fillingScript = true;

        try
        {
            ScriptFontCombo.SelectedItem = ScriptFont.Family.Length == 0 ? DefaultFontName : ScriptFont.Family;
            ScriptFontSizeBox.Value = (decimal)ScriptFont.Size;
            // 줄 간격은 그 글꼴 · 크기 · 굵게에서 가장 좁은 값에서 멈춘다 — 그보다 좁으면 숫자만 내려가고 미리 보기 · 카드는 그대로다(WF-D23).
            int narrowest = ScriptFont.MinLineSpacingFor(ScriptFont.Family, ScriptFont.Size, ScriptFont.Bold);
            ScriptLineSpacingBox.Minimum = narrowest;
            ScriptLineSpacingBox.Value = Math.Max(ScriptFont.LineSpacing, narrowest);
            ScriptBoldCheck.IsChecked = ScriptFont.Bold;
            _scriptColorSwatch.Background = ScriptFont.Color is { } color ? WriterPalette.Brush(color) : Brushes.Transparent;
            _scriptColorText.Text = ScriptFont.Color?.Hex ?? Ui.Settings_Default;
            ScriptFont.Apply(ScriptPreview);
        }
        finally
        {
            _fillingScript = false;
        }
    }

    private bool _fillingScript;

    /// <summary>칸 하나를 고쳤다 — 셋을 함께 넣는다(범위 밖은 끝으로 당겨진다). 비운 숫자 칸은 기본값이다.</summary>
    private void OnScriptFontEdited()
    {
        if (_fillingScript)
        {
            return;
        }

        UiGuard.Run(_session, Ui.Settings_ScriptWritingBox, () =>
        {
            string family = ScriptFontCombo.SelectedItem as string ?? DefaultFontName;
            ScriptFont.Set(
                family == DefaultFontName ? null : family,
                (double)(ScriptFontSizeBox.Value ?? (decimal)ScriptFont.DefaultSize),
                (int)(ScriptLineSpacingBox.Value ?? ScriptFont.DefaultLineSpacing));
            FillScriptFont();
        });
    }

    /// <summary>
    /// 글꼴 칸의 목록 — 「기본」과 이 PC의 글꼴(이름 차례). 기억한 글꼴이 이 PC에 없으면(지웠다 · 다른 PC의 설정) 그 이름도 목록에 둔다 —
    /// 칸이 빈 채로 서면 무엇을 쓰고 있는지 모른다(없는 글꼴은 테마의 글꼴로 그려진다).
    /// </summary>
    private static List<string> FontNames()
    {
        List<string> names = FontManager.Current.SystemFonts
            .Select(family => family.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.Create(CultureInfo.GetCultureInfo("ko-KR"), ignoreCase: true))
            .ToList();

        if (ScriptFont.Family.Length > 0 && !names.Contains(ScriptFont.Family, StringComparer.Ordinal))
        {
            names.Insert(0, ScriptFont.Family);
        }

        names.Insert(0, DefaultFontName);
        return names;
    }

    private static NumericUpDown SideBox(double value) => new()
    {
        Minimum = (decimal)BoardSize.Minimum,
        Maximum = (decimal)BoardSize.Maximum,
        Increment = 1000,
        Value = (decimal)value,
        FormatString = "N0",
        FontSize = Skin.Font(12),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static void AddRow(Grid grid, int row, string label, Control box)
    {
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = Skin.Font(12) };
        Grid.SetRow(text, row);
        Grid.SetRow(box, row);
        Grid.SetColumn(box, 1);
        grid.Children.Add(text);
        grid.Children.Add(box);
    }

    /// <summary>「단축키」의 표 — 자리마다 제목과 「누르는 것 · 하는 일」 줄들(<see cref="Shortcuts.Table"/> 한 벌).</summary>
    private static Control ShortcutSection()
    {
        var places = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 8, 0) };

        foreach (Shortcuts.Place place in Shortcuts.Table)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*"), Tag = "shortcuts:" + place.Name };

            for (int index = 0; index < place.Entries.Count; index++)
            {
                Shortcuts.Entry entry = place.Entries[index];
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Place(grid, new TextBlock
                {
                    Text = PlatformKeys.Label(entry.Keys),   // 맥에서는 ⌘ · ⌫로 보인다
                    FontSize = Skin.Font(11),
                    FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 8, 2)
                }, index, 0);
                Place(grid, new TextBlock
                {
                    Text = entry.Does,
                    FontSize = Skin.Font(11),
                    Opacity = Skin.Dim(0.8),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2)
                }, index, 1);
            }

            places.Children.Add(new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = place.Name, FontSize = Skin.Font(12), FontWeight = FontWeight.SemiBold },
                    grid
                }
            });
        }

        return places;
    }

    /// <summary>
    /// 「대사에 쓸 수 없는 글자」의 표 — 글자 · 왜(<see cref="Vn.Authoring.Script.DialogueForbiddenText.Shown"/> 한 벌). 바꾸는 칸은 없다 — 고정 목록이다.
    /// </summary>
    private static Control ForbiddenTextSection()
    {
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 8, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = Ui.Settings_ForbiddenTextGuide,
            FontSize = Skin.Font(11),
            Opacity = Skin.Dim(0.6),
            TextWrapping = TextWrapping.Wrap
        });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("70,*"), Tag = "forbidden-text" };
        IReadOnlyList<Vn.Authoring.Script.DialogueForbiddenText.Entry> entries = Vn.Authoring.Script.DialogueForbiddenText.Shown;

        for (int index = 0; index < entries.Count; index++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, new TextBlock
            {
                Text = entries[index].Shown,
                FontSize = Skin.Font(12),
                FontWeight = FontWeight.SemiBold,
                FontFamily = new FontFamily("Consolas, Menlo, monospace"),
                Margin = new Thickness(0, 2, 8, 2)
            }, index, 0);
            Place(grid, new TextBlock
            {
                Text = entries[index].Reason,
                FontSize = Skin.Font(11),
                Opacity = Skin.Dim(0.8),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2)
            }, index, 1);
        }

        panel.Children.Add(grid);
        return panel;
    }

    /// <summary>묶음 하나 — 머리(이름)와 그 아래 설정들. ⛔ 머리 아래 「어디에 저장되는가」 줄은 2026-11-18에 걷었다(Z2).</summary>
    private static Control Group(string title, Control body) => new Border
    {
        BorderBrush = Skin.Hairline.Brush(60),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(12, 10),
        Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = Skin.Font(14) },
                body
            }
        }
    };
}
