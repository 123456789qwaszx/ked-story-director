using Avalonia.Controls;
using Vn.App.Strings;
using Vn.App.Views;
using Vn.Authoring.Playing;
using Vn.Authoring.Serialization;

namespace Vn.App;

/// <summary>
/// <b>「재생」</b>(2026-12-10 · 런타임 docs/PLAN_player.md §5.5 · §7.4의 4) — 위 띠의 「▶ 재생」 · F6. 저장하고, 고른 줄을 플레이어
/// (KedPlayer)에서 튼다. 쓰고 바로 보는 고리다.
///
///   차례: ① 저장한다(Ctrl+S의 일 그대로 — 이 툴은 저장할 때만 게임 폴더로 보낸다) → ② 지금 보낸다([구성]의 다시 읽기를 기다리지
///   않는다 — 연출 층이 있는 이야기는 이때 합치기도 부른다) → ③ 플레이어에 알린다(<see cref="PlayerLink"/> — 켜져 있으면 요청 파일, 꺼져 있으면 켠다) → ④ 한 일 · 못 한 까닭을 상태줄에.
///
///   틀 자리: 인스펙터에서 고른 대사 줄 → 고른 카드의 첫 줄 → 이야기의 처음.
///
/// ked 프로젝트(ked-project.json이 있는 폴더)의 <c>stories/&lt;이야기&gt;</c>에 든 프로젝트에서만 켜진다 — 밖에서는 플레이어가 읽을
/// 게임 폴더의 자리가 정해져 있지 않다. 못 나간 것이 있으면(연출 층과 합치지 못한 것 포함) 플레이어는 옛 것을 튼다 — 그렇다고 덧붙인다.
/// </summary>
public partial class MainWindow
{
    private PlayerLink _player = new(new PlayerOutside());

    /// <summary>플레이어의 바깥을 갈아 끼운다 — 시험이 가짜를 준다(진짜 플레이어를 켜지 않는다).</summary>
    internal void UsePlayer(IPlayerOutside outside) => _player = new PlayerLink(outside);

    /// <summary>「재생」 단추가 켜져 있는가 — 시험의 손잡이.</summary>
    internal bool PlayEnabled => PlayButton.IsEnabled;

    /// <summary>「재생」 단추의 풍선 글 — 시험의 손잡이.</summary>
    internal string? PlayTip => ToolTip.GetTip(PlayButton) as string;

    /// <summary>인스펙터의 대사 편집기 — 시험의 손잡이(고른 줄을 옮겨 틀 줄이 따라오는지 본다).</summary>
    internal DialogueNodeEditor DialogueEditorProbe => DialogueEditor;

    private void RefreshPlayButton()
    {
        if (StudioSave != null) return;
        bool inProject = _session.ProjectPath is { } path && KedProject.StoryOf(path) is not null;

        PlayButton.IsEnabled = inProject;
        ToolTip.SetTip(PlayButton, inProject ? Ui.Main_PlayTip : Ui.Main_PlayOutsideTip);
        ToolTip.SetShowOnDisabled(PlayButton, true);   // 꺼진 까닭을 풍선이 말한다
    }

    /// <summary>저장하고, 고른 줄을 플레이어에서 튼다 — 단추와 F6이 부른다.</summary>
    internal void Play()
    {
        if (StudioSave != null)
        {
            StudioSave(true);
            return;
        }

        if (_session.ProjectPath is not { } saved || KedProject.StoryOf(saved) is null)
        {
            _session.SetStatus(Ui.Main_PlayOutsideTip);
            return;
        }

        if (!SaveNow() || _session.ProjectPath is not { } path || KedProject.StoryOf(path) is null)
        {
            return;   // 저장하지 못했다 — 상태줄 · 위 띠가 까닭을 말한다
        }

        // 저장이 부탁한 보내기(와 연출 층이 있는 이야기의 합치기)는 [구성]의 다시 읽기가 하는데, 그것은 한 박자 뒤에 돈다 —
        // 플레이어에 알리기 전에 지금 돌린다.
        ChapterGraph.Refresh();

        PlayResult result = PlayTargetLine() is { } lineId ? _player.PlayLine(path, lineId) : _player.PlayStory(path);

        // 못 나간 것이 있으면(검증에 걸린 챕터 · 못 쓴 파일 · 연출 층과 합치지 못함) 플레이어는 옛 것을 튼다 — 그렇다고 덧붙인다.
        string note = result.Ok && ChapterGraph.ExportHasProblem ? Ui.Main_PlayOldGameNote : string.Empty;

        _session.SetStatus(result.Message + note);
    }

    /// <summary>틀 줄의 ID — 인스펙터에서 고른 대사 줄, 없으면 고른 카드의 첫 줄. 고른 카드가 없거나 줄이 없으면 null(이야기의 처음).</summary>
    private string? PlayTargetLine()
    {
        if (_session.Project.FindDialogue(_session.SelectedNodeId) is not { } card)
        {
            return null;
        }

        List<string> lines = [.. card.Script.ActiveLines.Select(line => line.Id)];

        // 인스펙터의 고른 줄은 지금 카드의 것일 때만 — 다른 카드를 보던 때의 것이 남아 있을 수 있다.
        return DialogueEditor.SelectedLineId is { } picked && lines.Contains(picked, StringComparer.Ordinal)
            ? picked
            : lines.FirstOrDefault();
    }
}
