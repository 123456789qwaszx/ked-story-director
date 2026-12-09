using System.Diagnostics;
using System.Text;
using Vn.App.Services;

namespace Vn.App.Tests;

/// <summary>
/// <b>느린 일 기록</b>(2026-12-09) — 다시 일으키지 못하는 멈춤의 원인을 그 일이 일어난 PC의 기록으로 확인하는 재료다. 한 줄의 꼴 · 멈춘 길이의
/// 셈 · 기록기가 하던 일을 막지 않는다는 것을 본다.
/// </summary>
public class SlowLogTests
{
    [Fact]
    public void 한_줄에_끝난_시각과_길이와_무엇과_자세히가_든다()
    {
        var at = new DateTimeOffset(2026, 12, 9, 14, 2, 11, 348, TimeSpan.FromHours(9));

        string line = SlowLog.Compose(at, TimeSpan.FromMilliseconds(1834.7), "바뀐 파일 확인", "9 files · 323009 bytes");

        Assert.Equal("2026-12-09 14:02:11.348 +09:00 · 1834 ms · 바뀐 파일 확인 · 9 files · 323009 bytes" + Environment.NewLine, line);
        Assert.Equal("2026-12-09 14:02:11.348 +09:00 · 600 ms · UI stalled" + Environment.NewLine,
            SlowLog.Compose(at, TimeSpan.FromMilliseconds(600), "UI stalled", null));
    }

    [Fact]
    public void 줄을_이어_쓰고_경로를_돌려준다()
    {
        string path = Path.Combine(Path.GetTempPath(), $"VnTool.SlowLog.{Guid.NewGuid():N}", "slow.log");

        try
        {
            Assert.Equal(path, SlowLog.TryWriteTo(path, TimeSpan.FromMilliseconds(300), "첫째", null));
            Assert.Equal(path, SlowLog.TryWriteTo(path, TimeSpan.FromMilliseconds(900), "둘째", "자세히"));

            string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));

            Assert.Equal(2, lines.Length);
            Assert.EndsWith(" · 300 ms · 첫째", lines[0], StringComparison.Ordinal);
            Assert.EndsWith(" · 900 ms · 둘째 · 자세히", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            string? directory = Path.GetDirectoryName(path);

            if (directory is not null && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void 쓰지_못해도_예외를_던지지_않는다()
    {
        // 파일 이름 자리에 폴더가 있다 — 이어 쓰기가 실패한다.
        string directory = Path.Combine(Path.GetTempPath(), $"VnTool.SlowLog.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            Assert.Null(SlowLog.TryWriteTo(directory, TimeSpan.FromSeconds(1), "막힌 자리", null));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void 멈춘_길이는_타이머가_늦은_만큼이고_짧거나_잠든_것은_적지_않는다()
    {
        static long At(double milliseconds) => (long)(milliseconds * Stopwatch.Frequency / 1000);

        var watch = new UiStallWatch(At(0));

        Assert.Null(watch.Tick(At(250)));                                     // 제때
        Assert.Null(watch.Tick(At(250 + 250 + 400)));                         // 400ms 늦음 — 문턱(500) 아래

        Assert.Equal(1500, watch.Tick(At(900 + 250 + 1500))?.TotalMilliseconds ?? 0, precision: 0);   // 1.5초 붙잡혔다

        Assert.Null(watch.Tick(At(2650 + 250 + TimeSpan.FromMinutes(5).TotalMilliseconds)));   // PC가 잠들었다
    }
}
