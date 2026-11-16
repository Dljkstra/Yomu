using MangaReader.Infrastructure.Common;
using Xunit;

namespace MangaReader.Tests;

public class NaturalSortComparerTests
{
    [Fact]
    public void NaturalSortComparer_SortsNumbersCorrectly()
    {
        var input = new List<string>
        {
            "page10.jpg",
            "page1.jpg",
            "page2.jpg",
            "page20.jpg",
            "page3.jpg"
        };

        input.Sort(NaturalSortComparer.Instance);

        var expected = new List<string>
        {
            "page1.jpg",
            "page2.jpg",
            "page3.jpg",
            "page10.jpg",
            "page20.jpg"
        };

        Assert.Equal(expected, input);
    }

    [Fact]
    public void NaturalSortComparer_HandlesChapterNumbersAndDecimals()
    {
        var input = new List<string>
        {
            "Capítulo 10.5",
            "Capítulo 1",
            "Capítulo 2",
            "Capítulo 10",
            "Capítulo 2.5"
        };

        input.Sort(NaturalSortComparer.Instance);

        Assert.Equal("Capítulo 1", input[0]);
        Assert.Equal("Capítulo 2", input[1]);
        Assert.Equal("Capítulo 2.5", input[2]);
        Assert.Equal("Capítulo 10", input[3]);
        Assert.Equal("Capítulo 10.5", input[4]);
    }
}
