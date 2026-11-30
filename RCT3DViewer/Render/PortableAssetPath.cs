using System;
using System.IO;
using System.Linq;

namespace RCT3D.Render;

internal static class PortableAssetPath
{
    // Asset manifests use Windows separators and casing. Prefer exact matches,
    // then resolve each missing component against the packaged filenames.
    public static string Resolve(string path)
    {
        string fullPath = Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath) || Directory.Exists(fullPath)) return fullPath;
        string? parent = Path.GetDirectoryName(fullPath);
        if (parent == null || parent == fullPath) return fullPath;
        string directory = Resolve(parent);
        string name = Path.GetFileName(fullPath);
        if (!Directory.Exists(directory)) return Path.Combine(directory, name);
        string[] matches = Directory.EnumerateFileSystemEntries(directory)
            .Where(candidate => string.Equals(Path.GetFileName(candidate), name, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        // Reject case collisions so the selected asset is independent of directory order.
        if (matches.Length > 1) throw new IOException("Asset path has ambiguous casing: " + path);
        return matches.Length == 1 ? matches[0] : Path.Combine(directory, name);
    }
}
