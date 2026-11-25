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
    public void Book_UnmeasuredTotalPages_DoesNotMarkAsCompleted()
    {
        var book = new Book
        {
            TotalPages = 1,
            CurrentPage = 1,
            ReadingPosition = 0.0
        };

        // TotalPages == 1 means not yet scanned or single-page stub
        Assert.False(book.IsCompleted);
        Assert.Equal("0%", book.PageProgressText);
    }

    [Fact]
    public void Book_CustomLocalizerAndFormatter_AreRespected()
    {
        try
        {
            Book.Localizer = key => $"[loc:{key}]";
            Book.PageProgressFormatter = (c, t, p) => $"P.{c}/{t} - {p}";

            var book = new Book
            {
                TotalPages = 50,
                CurrentPage = 25,
                ReadingPosition = 50.0
            };

            Assert.Equal("P.25/50 - 50%", book.PageProgressText);
            Assert.Equal("[loc:Home_ResumeButton]", book.LngResumeButton);
            Assert.Equal("[loc:Home_ResumeReading]", book.LngResumeReading);
            Assert.Equal("[loc:Home_Chapters]", book.LngChapters);
            Assert.Equal("[loc:Home_ContinueBadge]", book.LngContinueBadge);
        }
        finally
        {
            Book.Localizer = null;
            Book.PageProgressFormatter = null;
        }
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
