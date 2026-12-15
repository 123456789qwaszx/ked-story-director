using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Vn.App.Services;
using Vn.App.Strings;
using Vn.App.Theming;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Text;
using Vn.Authoring.Strings;

namespace Vn.App.Views;

/// <summary>장면 색은 인스펙터에서 고른다. 판과 하이어아키는 같은 색을 표시한다.</summary>
internal static class SceneColorMenu
{
    internal const string ItemTag = "scene-color:";

    /// <summary>그 칸의 이름(세이지 · 장미 · 민트 · 연두 · 라일락) — RGB로 고른 색이면 <c>#RRGGBB</c>.</summary>
    internal static string NameOf(int color) => color switch
    {
        _ when SceneColors.IsCustom(color) => SceneColors.HexOf(color),
        2 => Ui.SceneColor_2,
        3 => Ui.SceneColor_3,
        4 => Ui.SceneColor_4,
        5 => Ui.SceneColor_5,
        _ => Ui.SceneColor_1
    };

    /// <summary>그 칸의 점 — 메뉴 · 하이어아키 · 인스펙터가 같은 모양을 쓴다.</summary>
    internal static Ellipse Dot(int color, double size) => new()
    {
        Width = size,
        Height = size,
        Fill = Skin.SceneMarkOf(color).Brush(),
        VerticalAlignment = VerticalAlignment.Center
    };

    // ── 색 차림 (RGB · 2026-11-27) ─────────────────────────────────────────────

    /// <summary>이 실행에서 장면 색으로 고른 RGB — 최근 것이 앞(열 개까지). 색 차림의 「이 프로젝트에 쓴 색」 맨 앞에 선다.</summary>
    private static readonly List<WriterRgb> Recent = new();

    /// <summary>마지막으로 지은 장면 색 차림 — 화면 시험이 찾는다.</summary>
    internal static WriterColorChooser? LastChooser { get; private set; }

    /// <summary>그 장면 색의 RGB — RGB로 고른 색이면 그 색, 팔레트 칸이면 그 칸의 점 색(차림의 직접 고르기가 여기서 시작한다).</summary>
    internal static WriterRgb RgbOf(int color)
    {
        if (SceneColors.IsCustom(color))
        {
            int rgb = SceneColors.RgbOf(color);
            return new WriterRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        Avalonia.Media.Color mark = Skin.SceneMarkOf(color);
        return new WriterRgb(mark.R, mark.G, mark.B);
    }

    /// <summary>RGB를 장면 색 값으로(<see cref="SceneColors.Custom"/>).</summary>
    internal static int ColorOf(WriterRgb rgb) => SceneColors.Custom((rgb.R << 16) | (rgb.G << 8) | rgb.B);

    /// <summary>프로젝트의 장면, 그룹, 메모와 지시에 쓴 RGB.</summary>
    internal static IEnumerable<WriterRgb> UsedInProject(StoryProject project) =>
        project.Chapters
            .SelectMany(chapter => chapter.SceneNotes)
            .Select(note => note.Color)
            .Concat(project.Files.SelectMany(file => file.BoardItems.Select(item => item.AccentColor)
                .Concat(file.NotePins.Select(pin => pin.AccentColor))))
            .OfType<int>()
            .Where(SceneColors.IsCustom)
            .Select(RgbOf)
            .Distinct();

    /// <summary>그 장면의 지금 색 — 고른 색이 먼저, 그 밖은 자동(프로젝트의 지금 값으로 센다).</summary>
    internal static int ColorNow(AuthoringSession session, string chapterId, string sceneId)
    {
        if (session.Editor.FindChapter(chapterId) is not { } chapter)
        {
            return 1;
        }

        return SceneColors.ColorOf(SceneColors.Of(ChapterSceneGrouping.Of(chapter.ToGraphModel(chapterId)), chapter.SceneNotes), sceneId);
    }

    /// <summary>
    /// 장면 색의 <b>색 차림</b>(2026-11-27 소유자 — 「장면색을 원한다면, RGB 표에서 선택도 할 수 있게 해줄래? 그게 최근 사용한 항목에 반영이 되도록 해주고, 또 특정
    /// 장면색을 선택한 상태에서 열면 그 색이 선택된 상태로 RGB가 열리도록」) — [대본] 서식 도구의 글자색 · 「화자」 탭의 이름 색과 같은 차림(<see cref="WriterColorChooser"/> —
    /// 정해 둔 열 가지 · 이 프로젝트에 쓴 색 · 직접 고르기 RGB)이다. 「이 프로젝트에 쓴 색」의 맨 앞은 장면 색으로 최근에 고른 RGB, 그다음 이 프로젝트의 장면들이
    /// 쓰는 RGB, 그다음 서식 · 화자의 색이다. 열 때마다 직접 고르기가 그 장면의 지금 색(<paramref name="current"/>)에서 시작한다. 「자동」은 고른 색을 걷는다.
    /// 고른 RGB의 판 면 · 점은 테마가 짓는다(<see cref="Skin.CustomSceneTint"/> · <see cref="Skin.CustomSceneMark"/>).
    /// </summary>
    internal static Flyout Chooser(AuthoringSession session, Func<int> current, Action<int?> pick)
    {
        var chooser = new WriterColorChooser(fill: false, Ui.SceneColor_ChooserAutoTip, Ui.SceneColor_Auto);
        var flyout = new Flyout { Content = chooser.Content, Placement = PlacementMode.BottomEdgeAlignedLeft };

        flyout.Opening += (_, _) =>
        {
            LastChooser = chooser;
            chooser.Prepare(Recent.Concat(UsedInProject(session.Project)).Concat(GraphEditorView.ProjectColors(session.Project, fill: false)), RgbOf(current()));
        };
        chooser.Picked += rgb =>
        {
            flyout.Hide();
            pick(rgb is { } picked ? ColorOf(picked) : null);
        };

        LastChooser = chooser;
        return flyout;
    }

    /// <summary>
    /// 장면들의 색을 넣는다 — 하나면 그 장면, 여럿이면 함께(되돌리기 한 칸). <paramref name="color"/>가 null이면 자동으로 돌린다. 상태줄이 한 일을 말한다.
    /// </summary>
    internal static void Apply(AuthoringSession session, IReadOnlyList<(string ChapterId, string SceneId, string Name)> scenes, int? color)
    {
        if (scenes.Count == 0)
        {
            return;
        }

        if (scenes.Count == 1)
        {
            session.Editor.SetSceneColor(scenes[0].ChapterId, scenes[0].SceneId, color);
        }
        else
        {
            session.Editor.Batch(() =>
            {
                foreach ((string ChapterId, string SceneId, string Name) scene in scenes)
                {
                    session.Editor.SetSceneColor(scene.ChapterId, scene.SceneId, color);
                }
            });
        }

        Remember(color);
        string? name = color is int slot ? NameOf(slot) : null;
        session.SetStatus((scenes.Count, name) switch
        {
            (1, null) => string.Format(Ui.SceneColor_BackToAuto, scenes[0].Name),
            (1, { } picked) => string.Format(Ui.SceneColor_Set, scenes[0].Name, picked, Josa.으로(picked)),
            (_, null) => Plural.Format(Ui.SceneColor_ManyBackToAuto, scenes.Count),
            (_, { } picked) => Plural.Format(Ui.SceneColor_SetMany, scenes.Count, picked, Josa.으로(picked))
        });
    }

    internal static void Remember(int? color)
    {
        // RGB로 고른 색은 최근 고른 색의 맨 앞으로 — 색 차림의 「이 프로젝트에 쓴 색」 맨 앞에 선다.
        if (color is int custom && SceneColors.IsCustom(custom))
        {
            WriterRgb rgb = RgbOf(custom);
            Recent.Remove(rgb);
            Recent.Insert(0, rgb);

            if (Recent.Count > 10)
            {
                Recent.RemoveAt(Recent.Count - 1);
            }
        }
    }
}
