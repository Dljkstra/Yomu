using MangaReader.Domain.Models;
using Xunit;

namespace MangaReader.Tests;

public class EntityModelTests
{
    [Fact]
    public void Book_ProgressCalculations_AreAccurate()
    {
        var book = new Book
        {
            TotalPages = 100,
            CurrentPage = 50,
            ReadingPosition = 50.0
        };

        Assert.Equal("50%", book.FormattedProgress);
        Assert.Equal("Pág. 50 de 100 (50%)", book.PageProgressText);
        Assert.False(book.IsCompleted);

        // Al llegar a la última página o >= 99%
        book.CurrentPage = 100;
        book.ReadingPosition = 100.0;
        Assert.True(book.IsCompleted);
        Assert.Equal("Pág. 100 de 100 (100%)", book.PageProgressText);
    }

    [Fact]
    public void Book_PropertyChangeNotifications_AreRaised()
    {
        var book = new Book { TotalPages = 20 };
        var triggeredProperties = new List<string>();
        book.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName != null)
            {
                triggeredProperties.Add(args.PropertyName);
            }
        };

        book.CurrentPage = 10;

        Assert.Contains(nameof(Book.CurrentPage), triggeredProperties);
        Assert.Contains(nameof(Book.PageProgressText), triggeredProperties);
        Assert.Contains(nameof(Book.IsCompleted), triggeredProperties);
    }

    [Fact]
    public void WatchedFolder_ReactiveProperties_TriggerNotifications()
    {
        var folder = new WatchedFolder();
        bool pausedChanged = false;
        folder.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(WatchedFolder.IsPaused))
            {
                pausedChanged = true;
            }
        };

        folder.IsPaused = true;
        Assert.True(pausedChanged);
    }
}
