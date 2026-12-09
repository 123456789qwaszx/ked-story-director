using System.Diagnostics;
using Avalonia.Threading;

namespace Vn.App.Services;

/// <summary>
/// <b>화면이 멈춘 때를 잰다</b>(<see cref="SlowLog"/> · 2026-12-09). 화면 스레드에 <see cref="Interval"/>마다 도는 타이머를 걸어 두면, 두 번 사이가
/// 그보다 크게 벌어진 만큼 화면 스레드가 다른 일에 붙잡혀 있었다 — 작가가 본 「멈춤」이다. 그 길이를 적는다.
///
/// 무엇이 붙잡았는지는 같은 때의 다른 줄이 말한다(오래 걸린 동작 · 프로젝트 파일 다시 찍기). 그런 줄 없이 이 줄만 있으면 붙잡은 것은 툴의
/// 동작 밖이다(그리기 · 배치 · OS · 글꼴).
/// </summary>
internal sealed class UiStallWatch
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    /// <summary>이만큼 늦으면 멈춘 것으로 적는다.</summary>
    internal static readonly TimeSpan Threshold = TimeSpan.FromMilliseconds(500);

    /// <summary>이만큼 늦은 것은 멈춤이 아니라 PC가 잠들었던 것이다 — 적지 않는다.</summary>
    internal static readonly TimeSpan Asleep = TimeSpan.FromMinutes(1);

    private static DispatcherTimer? _timer;

    private long _last;

    internal UiStallWatch(long startTimestamp) => _last = startTimestamp;

    /// <summary>앱이 켜질 때 한 번(<see cref="SlowLog.Enabled"/>일 때). 일반 차례라 그리기 · 입력보다 먼저 돈다 — 늦었다면 붙잡혀 있었던 것이다.</summary>
    public static void Start()
    {
        var watch = new UiStallWatch(Stopwatch.GetTimestamp());
        _timer = new DispatcherTimer(Interval, DispatcherPriority.Normal, (_, _) =>
        {
            if (watch.Tick(Stopwatch.GetTimestamp()) is { } stalled)
            {
                SlowLog.Write(stalled, "UI stalled");
            }
        });
        _timer.Start();
    }

    /// <summary>타이머가 돈 때(<paramref name="nowTimestamp"/>) — 늦은 만큼이 멈춘 길이다. 적을 만큼 멈췄으면 그 길이, 아니면 null.</summary>
    internal TimeSpan? Tick(long nowTimestamp)
    {
        TimeSpan late = Stopwatch.GetElapsedTime(_last, nowTimestamp) - Interval;
        _last = nowTimestamp;

        return late >= Threshold && late < Asleep ? late : null;
    }
}
