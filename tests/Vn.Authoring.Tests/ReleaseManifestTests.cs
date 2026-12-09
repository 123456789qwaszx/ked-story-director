using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vn.Authoring.Tests;

/// <summary>
/// 저장소 뿌리의 <c>release.json</c> — 릴리스마다 붙는 설명 파일의 바탕이다(런처 ked-launcher가 읽는다 — 그쪽 docs/SPEC.md §1).
/// 판 번호 · zip의 이름과 지문은 릴리스 워크플로(<c>.github/workflows/release.yml</c>의 manifest 작업)가 채우고,
/// 짝(pins)은 진행 코어 사본을 들일 때 사람이 고친다 — 그래서 사본의 기록(<c>src/Ked.Progression/UPSTREAM.md</c>)과
/// 어긋나지 않는지를 여기서 본다. 정본은 UPSTREAM.md다.
/// </summary>
public sealed class ReleaseManifestTests
{
    [Fact]
    public void 짝의_커밋은_진행_코어_사본의_기록과_같다()
    {
        string pinned = Pin("ked-presentation-runtime", "progression-core");

        string upstream = File.ReadAllText(Path.Combine(RepoRoot, "src", "Ked.Progression", "UPSTREAM.md"));
        Match commit = Regex.Match(upstream, @"^- 커밋: `([0-9a-f]{7,40})`", RegexOptions.Multiline);
        Assert.True(commit.Success, "UPSTREAM.md의 「커밋:」 줄을 읽지 못했다.");

        Assert.StartsWith(pinned, commit.Groups[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void 바탕의_판과_zip_이름은_워크플로가_채울_자리다()
    {
        JsonElement root = Manifest();

        Assert.Equal("ked-release/1", root.GetProperty("format").GetString());
        Assert.Equal("ked-story-director", root.GetProperty("tool").GetString());
        Assert.Equal("0.0.0", root.GetProperty("version").GetString());

        JsonElement packages = root.GetProperty("packages");
        AssertPackage(packages.GetProperty("win-x64"), "StoryDirector-{version}-windows.zip", "StoryDirector.exe");
        AssertPackage(packages.GetProperty("osx-arm64"), "StoryDirector-{version}-mac.zip", "StoryDirector.app");
    }

    private static void AssertPackage(JsonElement package, string asset, string run)
    {
        Assert.Equal(asset, package.GetProperty("asset").GetString());
        Assert.Equal(run, package.GetProperty("run").GetString());
        Assert.False(package.TryGetProperty("sha256", out _), "지문은 워크플로가 zip을 만든 뒤에 채운다.");
    }

    private static string Pin(string repo, string part)
    {
        foreach (JsonElement pin in Manifest().GetProperty("pins").EnumerateArray())
        {
            if (pin.GetProperty("repo").GetString() == repo && pin.GetProperty("part").GetString() == part)
            {
                return pin.GetProperty("commit").GetString()!;
            }
        }

        throw new InvalidOperationException($"release.json에 {repo} · {part}의 짝이 없다.");
    }

    private static JsonElement Manifest()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot, "release.json")));
        return document.RootElement.Clone();
    }

    // CoreCopyInStepTests와 같은 자리 — tests/Vn.Authoring.Tests/bin/<구성>/<대상>/에서 다섯 칸 위.
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
}
