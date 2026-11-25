namespace MangaReader.Domain.Models;

/// <summary>
/// Sesión de lectura local registrada para calcular tiempo invertido y racha diaria.
/// </summary>
public class ReadingSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string BookId { get; set; } = string.Empty;
    public DateTime SessionDate { get; set; } = DateTime.UtcNow.Date;
    public int DurationSeconds { get; set; }
    public int PagesRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ReadingStatsSummary
{
    public int TotalSecondsThisWeek { get; set; }
    public int PagesReadThisWeek { get; set; }
    public int CurrentStreakDays { get; set; }
    public int TotalSessionsAllTime { get; set; }

    public int TotalMinutesThisWeek => (int)Math.Round(TotalSecondsThisWeek / 60.0);
}
