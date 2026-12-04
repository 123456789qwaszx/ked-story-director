using Vn.App.Services;

namespace Vn.App.Views;

/// <summary>
/// <b>[대본] 판 이름표의 「챕터」 · 「장면」 낱말</b>(2026-12-04 소유자 — 「그래프 표기의 '챕터'와 '장면'을 원한다면 끌 수 있게 하면 좋겠다」). 켜져 있으면(처음)
/// 이름표가 「챕터 이름 ⌄」 · 「장면 이름」이고, 끄면 이름만 선다(챕터의 접기 표시 ⌄ · ›는 남는다). 이 PC의 앱 설정이다(설정 창 「기타」).
/// </summary>
internal static class BoardLabelWords
{
    private static bool? _shown;

    /// <summary>이름표에 낱말을 붙이는가.</summary>
    internal static bool Shown => _shown ??= AppSettingsService.LoadFrameLabelKindWords();

    /// <summary>바뀌었다 — 판이 이름표를 다시 단다.</summary>
    internal static event Action? Changed;

    /// <summary>고르고 기억한다 — 같으면 아무것도 하지 않는다.</summary>
    internal static void Set(bool shown)
    {
        if (shown == Shown)
        {
            return;
        }

        _shown = shown;
        AppSettingsService.SaveFrameLabelKindWords(shown);
        Changed?.Invoke();
    }
}
