using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.App.Views;
using Vn.Authoring.Chapters;

namespace Vn.App;

/// <summary>
/// <b>장면 요약의 장면 색 줄</b>(design/scene-colors.md 5.1 · 2026-11-27 소유자 — 「권고대로」) — 하이어아키에서 장면을 고르면 인스펙터의 장면 이름 칸 아래에
/// [자동] · 다섯 색 단추가 선다. 지금 색은 파란 고리다. 누르면 넣고(되돌리기 한 칸) 고리를
/// 옮긴다 — 인스펙터는 다시 세우지 않는다(<c>NodeMetadata</c>). 끝의 「직접 고르기 (RGB)…」는 색 차림을 연다(<see cref="SceneColorMenu.Chooser"/> · 2026-11-27) —
/// RGB로 고른 색은 다섯 색 뒤에 그 색의 단추 하나로 선다.
/// </summary>
public partial class MainWindow
{
    /// <summary>장면 색 줄 — 화면 시험이 찾는다.</summary>
    internal const string SceneColorRowTag = "scene-color-row";

    private void SceneColorRow(string chapterId, ChapterScene scene, ChapterGraphModel model)
    {
        int shown = SceneColors.ColorOf(SceneColors.Of(ChapterSceneGrouping.Of(model), model.SceneNotes), scene.SceneId);
        int? chosen = ChapterSceneNotes.ColorOf(model.SceneNotes, scene.SceneId);
        string sceneId = scene.SceneId;
        string name = scene.DisplayName;

        Heading(Ui.SceneColor_Menu);

        var row = new WrapPanel { Orientation = Orientation.Horizontal, Tag = SceneColorRowTag };
        var rgbButton = new Button
        {
            Content = new TextBlock { Text = Ui.SceneColor_ChooseRgb, FontSize = Skin.Font(10), VerticalAlignment = VerticalAlignment.Center },
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 4, 4),
            MinHeight = 0,
            BorderThickness = new Thickness(2),
            Background = Brushes.Transparent
        };
        ToolTip.SetTip(rgbButton, Ui.SceneColor_ChooseRgbTip);
        var palette = new InspectorColorRow(row, SceneColorMenu.ItemTag, 4, rgbButton);
        void Apply(int? color, bool keepCustom) => UiGuard.Run(_session, Ui.SceneColor_Menu, () =>
        {
            SceneColorMenu.Apply(_session, [(chapterId, sceneId, name)], color);
            palette.Refresh(color, keepCustom);
        });

        var auto = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                SceneColorMenu.Dot(shown, 8),
                new TextBlock { Text = Ui.SceneColor_Auto, FontSize = Skin.Font(10), VerticalAlignment = VerticalAlignment.Center }
            }
        };
        palette.AddPreset("auto", auto, string.Format(Ui.SceneColor_AutoNow, SceneColorMenu.NameOf(shown)),
            () => true, () => Apply(null, keepCustom: true), padding: 8);
        // 팔레트 칸을 눌러도 앞서 고른 RGB 단추는 남긴다. 색 차림에서 자동을 누르면 걷는다.
        palette.Picked += (color, fromChooser) => Apply(color, keepCustom: !fromChooser);
        palette.AddPalette(_session, () => SceneColorMenu.ColorNow(_session, chapterId, sceneId), chosen);
        _sheet.Children.Add(row);
    }
}
