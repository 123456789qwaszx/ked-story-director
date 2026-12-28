using Vn.Authoring.Strings;

namespace Vn.Authoring.Playing;

/// <summary>독립 실행 시 연출 합성에 필요한 Story Tools 명령줄 도구의 위치를 읽는다.</summary>
public static class ProgramLocation
{
    // 테스트에서는 설치된 명령줄 도구 대신 격리한 폴더를 사용한다.
    internal static string? FolderOverride { get; set; }

    /// <summary>프로그램마다 제 자리를 적는 곳 — <c>%LOCALAPPDATA%\Ked\programs</c>.</summary>
    public static string DefaultFolder() => FolderOverride ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "programs");

    /// <summary>
    /// 적힌 자리 — 앞뒤 공백을 걷는다. 파일이 없거나 · 비었거나 · 그 자리에 실행 파일이 없으면 찾지 못한 것이다(null — <paramref name="why"/>에 까닭).
    /// </summary>
    public static string? Find(string programsFolder, string fileName, out string why)
    {
        ArgumentNullException.ThrowIfNull(programsFolder);
        ArgumentNullException.ThrowIfNull(fileName);

        string file = Path.Combine(programsFolder, fileName);
        string written;

        try
        {
            if (!File.Exists(file))
            {
                why = string.Format(Msg.Play_NoLocationFile, file);
                return null;
            }

            written = File.ReadAllText(file).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            why = string.Format(Msg.Play_CouldNotReadLocation, file, exception.Message);
            return null;
        }

        if (written.Length == 0)
        {
            why = string.Format(Msg.Play_EmptyLocation, file);
            return null;
        }

        if (!File.Exists(written))
        {
            why = string.Format(Msg.Play_NoExecutable, written);
            return null;
        }

        why = string.Empty;
        return written;
    }
}
