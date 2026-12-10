using Vn.Authoring.Serialization;

namespace Vn.Authoring.Tests;

/// <summary>
/// <b>한 번에 바꿔 쓰기</b>(2026-12-10) — 플레이어가 읽는 자리에 쓸 때. 임시 파일(<c>.tmp</c>)에 쓰고 이름을 바꾼다 — 읽는 쪽이 잠깐 열고
/// 있으면 기다렸다 다시 하고, 끝내 못 쓰면 제자리의 파일을 그대로 둔 채 알린다.
/// </summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vn-atomic", Guid.NewGuid().ToString("N"));

    public AtomicFileTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void 새_파일을_쓰고_임시_파일을_남기지_않는다()
    {
        string path = Path.Combine(_root, "a.yarn");

        AtomicFile.WriteAllText(path, "첫 글\n");

        Assert.Equal("첫 글\n", File.ReadAllText(path));
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);   // BOM 없이
        Assert.False(File.Exists(AtomicFile.TempOf(path)));
    }

    [Fact]
    public void 있는_파일을_바꿔_쓰고_앞선_쓰기가_남긴_임시_파일도_덮는다()
    {
        string path = Path.Combine(_root, "a.json");
        File.WriteAllText(path, "옛것");
        File.WriteAllText(AtomicFile.TempOf(path), "죽은 쓰기가 남긴 것");

        AtomicFile.WriteAllBytes(path, [1, 2, 3]);

        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.False(File.Exists(AtomicFile.TempOf(path)));
    }

    [Fact]
    public void 임시_파일의_이름은_tmp로_끝난다()
    {
        // 플레이어는 .yarn · .json으로 끝나는 것을 읽는다 — 임시 파일은 그렇게 끝나면 안 된다.
        Assert.Equal(Path.Combine(_root, "a.yarn.tmp"), AtomicFile.TempOf(Path.Combine(_root, "a.yarn")));
    }

    [Fact]
    public async Task 읽는_쪽이_잠깐_열고_있으면_기다렸다_쓴다()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;   // 열린 파일 위로 이름을 바꾸지 못하는 것은 Windows의 일이다
        }

        string path = Path.Combine(_root, "a.yarn");
        File.WriteAllText(path, "옛것");

        Task reader = Task.Run(() =>
        {
            using FileStream held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Thread.Sleep(200);
        });
        await Task.Delay(50);

        AtomicFile.WriteAllText(path, "새것");
        await reader;

        Assert.Equal("새것", File.ReadAllText(path));
    }
}
