using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Vn.App.Services;

/// <summary>
/// <b>느린 일 기록</b>(2026-12-09) — 화면이 멈춘 때(<see cref="UiStallWatch"/>), 오래 걸린 화면 동작(<see cref="UiGuard.Run"/>), 프로젝트 파일을
/// 다시 찍는 데 걸린 시간과 다른 곳에서 바뀐 파일(<see cref="AuthoringSession.ChangedOutside"/>)을 <c>logs/slow.log</c>(시작 실패 기록 곁)에
/// 한 줄씩 남긴다. 작가가 말한 「Alt+Tab으로 돌아오면 멈춘다」처럼 이 PC에서는 다시 일으키지 못하는 멈춤의 원인을, 그 일이 일어난 PC의
/// 기록으로 확인하려고 둔다 — 원인을 모른 채 고치지 않는다.
///
/// 앱으로 켰을 때만 쓴다(<see cref="Enabled"/> — <c>Program.Main</c>이 켠다). 시험은 사용자 폴더에 쓰지 않는다.
/// 기록기는 예외를 던지지 않는다(<see cref="StartupLog"/>와 같다) — 기록하지 못해도 하던 일은 그대로 간다.
/// </summary>
internal static class SlowLog
{
    /// <summary>이보다 오래 걸린 화면 동작을 적는다 — 사람이 「걸린다」고 느끼기 시작하는 길이.</summary>
    internal static readonly TimeSpan ActionThreshold = TimeSpan.FromMilliseconds(200);

    /// <summary>적는가. 앱의 입구(<c>Program.Main</c>)만 켠다.</summary>
    public static bool Enabled { get; set; }

    public static string FilePath { get; } = Path.Combine(StartupLog.Directory, "slow.log");

    /// <summary><paramref name="startTimestamp"/>(<see cref="Stopwatch.GetTimestamp"/>)부터 지금까지가 문턱을 넘었으면 적는다.</summary>
    public static void NoteIfSlow(long startTimestamp, string what, string? detail = null)
    {
        if (!Enabled)
        {
            return;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(startTimestamp);

        if (elapsed >= ActionThreshold)
        {
            TryWriteTo(FilePath, elapsed, what, detail);
        }
    }

    /// <summary>길이와 상관없이 적는다(화면이 멈춘 때 · 다른 곳에서 바뀐 파일).</summary>
    public static void Write(TimeSpan elapsed, string what, string? detail = null)
    {
        if (Enabled)
        {
            TryWriteTo(FilePath, elapsed, what, detail);
        }
    }

    /// <summary>한 줄을 이어 쓰고 그 경로를 돌려준다. 쓰지 못하면 null — 예외를 던지지 않는다.</summary>
    internal static string? TryWriteTo(string path, TimeSpan elapsed, string what, string? detail)
    {
        try
        {
            string? directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            StartupLog.TrimIfTooLarge(path);
            File.AppendAllText(path, Compose(DateTimeOffset.Now, elapsed, what, detail), new UTF8Encoding(false));
            return path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 한 줄 — <c>2026-12-09 14:02:11.348 +09:00 · 1834 ms · 무엇 · 자세히</c>. 시각은 그 일이 <b>끝난</b> 때다(멈춘 줄과 동작 줄을 시각으로 맞댄다).
    /// </summary>
    internal static string Compose(DateTimeOffset at, TimeSpan elapsed, string what, string? detail)
    {
        var builder = new StringBuilder()
            .Append(at.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append(" · ")
            .Append(((long)elapsed.TotalMilliseconds).ToString(CultureInfo.InvariantCulture))
            .Append(" ms · ")
            .Append(what);

        if (!string.IsNullOrEmpty(detail))
        {
            builder.Append(" · ").Append(detail);
        }

        return builder.AppendLine().ToString();
    }
}
