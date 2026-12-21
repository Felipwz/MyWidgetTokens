using System.Reflection;

namespace Pill.Core;

/// <summary>Writes the collector scripts embedded in an assembly to disk.</summary>
public static class CollectorFiles
{
    public const string ResourcePrefix = "collector/";

    /// <summary>
    /// Extracts every manifest resource under <see cref="ResourcePrefix"/> to <paramref name="destDir"/>,
    /// keeping subfolders and overwriting existing files. Returns the number of files written.
    /// </summary>
    public static int Extract(Assembly asm, string destDir)
    {
        var count = 0;
        foreach (var name in asm.GetManifestResourceNames())
        {
            // %(RecursiveDir) uses the build host's separator, so normalize before matching.
            var logical = name.Replace('\\', '/');
            if (!logical.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;

            var target = Path.Combine(destDir, logical[ResourcePrefix.Length..].Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = asm.GetManifestResourceStream(name)!;
            using var file = File.Create(target);
            source.CopyTo(file);
            count++;
        }
        return count;
    }
}
