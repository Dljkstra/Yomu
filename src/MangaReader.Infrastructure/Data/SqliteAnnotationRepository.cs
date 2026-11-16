using System.Globalization;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Data;

public class SqliteAnnotationRepository : IAnnotationRepository
{
    private readonly SqliteDatabaseContext _context;

    public SqliteAnnotationRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task AddAsync(Annotation annotation)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO Annotations (
                Id, BookId, ChapterId, ChapterTitle, Text, ColorKey, Note, Locator, CreatedAt
            ) VALUES (
                @Id, @BookId, @ChapterId, @ChapterTitle, @Text, @ColorKey, @Note, @Locator, @CreatedAt
            );
        ";
        Bind(cmd, annotation);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateAsync(Annotation annotation)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE Annotations SET
                BookId = @BookId,
                ChapterId = @ChapterId,
                ChapterTitle = @ChapterTitle,
                Text = @Text,
                ColorKey = @ColorKey,
                Note = @Note,
                Locator = @Locator,
                CreatedAt = @CreatedAt
            WHERE Id = @Id;
        ";
        Bind(cmd, annotation);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Annotations WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<Annotation?> GetByIdAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Annotations WHERE Id = @Id LIMIT 1";
        cmd.Parameters.AddWithValue("@Id", id);

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return Map(reader);
        }
        return null;
    }

    public async Task<List<Annotation>> GetForBookAsync(string bookId)
    {
        var list = new List<Annotation>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Annotations WHERE BookId = @BookId ORDER BY CreatedAt ASC";
        cmd.Parameters.AddWithValue("@BookId", bookId);

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(Map(reader));
        }
        return list;
    }

    public async Task<List<Annotation>> GetForChapterAsync(string bookId, string chapterId)
    {
        var list = new List<Annotation>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Annotations WHERE BookId = @BookId AND ChapterId = @ChapterId ORDER BY CreatedAt ASC";
        cmd.Parameters.AddWithValue("@BookId", bookId);
        cmd.Parameters.AddWithValue("@ChapterId", chapterId);

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(Map(reader));
        }
        return list;
    }

    private static void Bind(SqliteCommand cmd, Annotation a)
    {
        cmd.Parameters.AddWithValue("@Id", a.Id);
        cmd.Parameters.AddWithValue("@BookId", a.BookId);
        cmd.Parameters.AddWithValue("@ChapterId", a.ChapterId);
        cmd.Parameters.AddWithValue("@ChapterTitle", (object?)a.ChapterTitle ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Text", a.Text);
        cmd.Parameters.AddWithValue("@ColorKey", (object?)a.ColorKey ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Note", (object?)a.Note ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Locator", (object?)a.Locator ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CreatedAt", a.CreatedAt.ToString("o"));
    }

    private static Annotation Map(SqliteDataReader reader)
    {
        return new Annotation
        {
            Id = reader.GetString(reader.GetOrdinal("Id")),
            BookId = reader.GetString(reader.GetOrdinal("BookId")),
            ChapterId = reader.GetString(reader.GetOrdinal("ChapterId")),
            ChapterTitle = reader.IsDBNull(reader.GetOrdinal("ChapterTitle")) ? null : reader.GetString(reader.GetOrdinal("ChapterTitle")),
            Text = reader.GetString(reader.GetOrdinal("Text")),
            ColorKey = reader.IsDBNull(reader.GetOrdinal("ColorKey")) ? null : reader.GetString(reader.GetOrdinal("ColorKey")),
            Note = reader.IsDBNull(reader.GetOrdinal("Note")) ? null : reader.GetString(reader.GetOrdinal("Note")),
            Locator = reader.IsDBNull(reader.GetOrdinal("Locator")) ? null : reader.GetString(reader.GetOrdinal("Locator")),
            CreatedAt = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt"))) ?? DateTime.UtcNow
        };
    }

    private static DateTime? ParseUtcDate(string value)
    {
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
        {
            return date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : date;
        }
        return null;
    }
}
