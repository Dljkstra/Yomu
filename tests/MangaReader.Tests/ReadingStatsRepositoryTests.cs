using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using Xunit;

namespace MangaReader.Tests;

public class ReadingStatsRepositoryTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookRepository _bookRepo;
    private readonly SqliteReadingStatsRepository _statsRepo;

    public ReadingStatsRepositoryTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"stats_test_{Guid.NewGuid():N}.db");
        _context = new SqliteDatabaseContext(_dbPath);
        _bookRepo = new SqliteBookRepository(_context);
        _statsRepo = new SqliteReadingStatsRepository(_context);
    }

    private async Task<string> SeedBookAsync(string id)
    {
        await _bookRepo.AddAsync(new Book
        {
            Id = id,
            FilePath = $"C:\\fake\\{id}.cbz",
            FileName = $"{id}.cbz",
            Title = id
        });
        return id;
    }

    [Fact]
    public async Task RecordAndGetSummary_AggregatesWeeklyMinutesAndStreak()
    {
        string bookId = await SeedBookAsync("book-stats-1");
        var today = new DateTime(2026, 11, 24);

        // Sesión demasiado corta (<5s): debe ignorarse
        await _statsRepo.RecordSessionAsync(bookId, 3, 1, today);

        // Racha de 3 días consecutivos (hoy, ayer, anteayer) + sesión antigua de hace 10 días
        await _statsRepo.RecordSessionAsync(bookId, 600, 12, today);
        await _statsRepo.RecordSessionAsync(bookId, 300, 8, today.AddDays(-1));
        await _statsRepo.RecordSessionAsync(bookId, 300, 5, today.AddDays(-2));
        await _statsRepo.RecordSessionAsync(bookId, 900, 20, today.AddDays(-10));

        var summary = await _statsRepo.GetSummaryAsync(today);

        Assert.Equal(1200, summary.TotalSecondsThisWeek);
        Assert.Equal(20, summary.TotalMinutesThisWeek);
        Assert.Equal(25, summary.PagesReadThisWeek);
        Assert.Equal(3, summary.CurrentStreakDays);
        Assert.Equal(4, summary.TotalSessionsAllTime);
    }

    [Fact]
    public async Task GetSummary_StreakBrokenMoreThanOneDayAgo_ReturnsZeroStreak()
    {
        string bookId = await SeedBookAsync("book-stats-2");
        var today = new DateTime(2026, 11, 24);

        await _statsRepo.RecordSessionAsync(bookId, 400, 10, today.AddDays(-3));

        var summary = await _statsRepo.GetSummaryAsync(today);

        Assert.Equal(0, summary.CurrentStreakDays);
        Assert.Equal(400, summary.TotalSecondsThisWeek);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (File.Exists(_dbPath)) File.Delete(_dbPath); } catch { }
    }
}
