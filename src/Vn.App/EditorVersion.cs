using System.Security.Cryptography;
using System.Text;

namespace Ked.Workspace;

// Shared contract for the three separately packaged programs. Ignore timestamps, UI
// files and bookkeeping. Each editor acknowledges only the inputs it actually reads.
internal static class EditorVersion
{
    internal static string Read(string target, bool writer)
    {
        string root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target)))!;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Check(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("연결된 원고 경로는 읽을 수 없습니다.");
        }
        void Add(string path)
        {
            Check(path);
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root,path).Replace('\\','/') + "\0"));
            using var file = File.OpenRead(path);
            hash.AppendData(SHA256.HashData(file));
        }
        void Include(string dir, string suffix)
        {
            if (!Directory.Exists(dir)) return;
            Check(dir);
            foreach (var file in Directory.EnumerateFiles(dir).Order(StringComparer.Ordinal))
                if (!Path.GetFileName(file).StartsWith('.') && file.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                    Add(file);
        }
        Check(root);
        if (writer)
        {
            Add(target);
            Include(Path.Combine(root,"chapters"), ".vnstory.json");
        }
        else
        {
            Include(target, ".yarn");
            string exported = Path.Combine(root,"exported");
            Include(exported, ".progression.json");
            Include(Path.Combine(exported,"yarn"), ".yarn");
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
