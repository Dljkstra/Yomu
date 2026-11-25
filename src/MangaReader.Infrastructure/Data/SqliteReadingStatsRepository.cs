using System.Globalization;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.Data;

public class SqliteReadingStatsRepository : IReadingStatsRepository
{
    private readonly SqliteDatabaseContext _context;

    public SqliteReadingStatsRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task RecordSessionAsync(string bookId, int durationSeconds, int pagesRead, DateTime? sessionDateLocal = null)
    {
        if (string.IsNullOrWhiteSpace(bookId) || durationSeconds < 5) return;

        var date = (sessionDateLocal ?? DateTime.Now).Date;
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO ReadingSessions (Id, BookId, SessionDate, DurationSeconds, PagesRead, CreatedAt)
            VALUES (@Id, @BookId, @SessionDate, @DurationSeconds, @PagesRead, @CreatedAt);";

        cmd.Parameters.AddWithValue("@Id", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@BookId", bookId);
        cmd.Parameters.AddWithValue("@SessionDate", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("@DurationSeconds", durationSeconds);
        cmd.Parameters.AddWithValue("@PagesRead", Math.Max(0, pagesRead));
        cmd.Parameters.AddWithValue("@CreatedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));

        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<ReadingStatsSummary> GetSummaryAsync(DateTime? todayLocal = null)
    {
        var today = (todayLocal ?? DateTime.Now).Date;
        var weekStart = today.AddDays(-6);
        string weekStartStr = weekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var summary = new ReadingStatsSummary();

        using var connection = _context.CreateConnection();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT
                    COALESCE(SUM(CASE WHEN SessionDate >= @WeekStart THEN DurationSeconds ELSE 0 END), 0),
                    COALESCE(SUM(CASE WHEN SessionDate >= @WeekStart THEN PagesRead ELSE 0 END), 0),
                    COUNT(*)
                FROM ReadingSessions;";
            cmd.Parameters.AddWithValue("@WeekStart", weekStartStr);

            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                summary.TotalSecondsThisWeek = reader.GetInt32(0);
                summary.PagesReadThisWeek = reader.GetInt32(1);
                summary.TotalSessionsAllTime = reader.GetInt32(2);
            }
        }

        // Calcular racha actual de días consecutivos con lectura (hoy o ayer como ancla)
        var activeDays = new HashSet<DateTime>();
        using (var daysCmd = connection.CreateCommand())
        {
            daysCmd.CommandText = "SELECT DISTINCT SessionDate FROM ReadingSessions ORDER BY SessionDate DESC LIMIT 365;";
            using var reader = await daysCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (DateTime.TryParseExact(reader.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                {
                    activeDays.Add(d.Date);
                }
            }
        }

        if (activeDays.Count > 0)
        {
            var cursor = activeDays.Contains(today) ? today : (activeDays.Contains(today.AddDays(-1)) ? today.AddDays(-1) : DateTime.MinValue);
            if (cursor != DateTime.MinValue)
            {
                int streak = 0;
                while (activeDays.Contains(cursor))
                {
                    streak++;
                    cursor = cursor.AddDays(-1);
                }
                summary.CurrentStreakDays = streak;
            }
        }

        return summary;
    }
}
