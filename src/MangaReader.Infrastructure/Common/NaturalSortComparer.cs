using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MangaReader.Infrastructure.Common;

public sealed class NaturalSortComparer : IComparer<string?>
{
    public static NaturalSortComparer Instance { get; } = new();

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string? psz1, string? psz2);

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            try
            {
                return StrCmpLogicalW(x, y);
            }
            catch
            {
                // Fallback a implementación puramente gestionada
            }
        }

        return NaturalCompareFallback(x, y);
    }

    // Compilado una sola vez: instanciar el Regex por comparación degradaba el orden de miles de entradas
    private static readonly Regex ChunkRegex = new(@"(\d+)|(\D+)", RegexOptions.Compiled);

    private static int NaturalCompareFallback(string strA, string strB)
    {
        var matchesA = ChunkRegex.Matches(strA);
        var matchesB = ChunkRegex.Matches(strB);

        int count = Math.Min(matchesA.Count, matchesB.Count);
        for (int i = 0; i < count; i++)
        {
            var valA = matchesA[i].Value;
            var valB = matchesB[i].Value;

            if (char.IsDigit(valA[0]) && char.IsDigit(valB[0]))
            {
                if (ulong.TryParse(valA, out var numA) && ulong.TryParse(valB, out var numB))
                {
                    int numComp = numA.CompareTo(numB);
                    if (numComp != 0) return numComp;
                }
            }

            int strComp = string.Compare(valA, valB, StringComparison.OrdinalIgnoreCase);
            if (strComp != 0) return strComp;
        }

        return matchesA.Count.CompareTo(matchesB.Count);
    }
}
