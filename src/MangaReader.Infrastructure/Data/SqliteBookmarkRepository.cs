using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Data;

public class SqliteBookmarkRepository : IBookmarkRepository
{
    private readonly SqliteDatabaseContext _context;

    public SqliteBookmarkRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task AddAsync(Bookmark bookmark)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO Bookmarks (Id, BookId, PageNumber, Note, CreatedAt)
            VALUES (@Id, @BookId, @PageNumber, @Note, @CreatedAt);
        ";
        cmd.Parameters.AddWithValue("@Id", bookmark.Id);
        cmd.Parameters.AddWithValue("@BookId", bookmark.BookId);
        cmd.Parameters.AddWithValue("@PageNumber", bookmark.PageNumber);
        cmd.Parameters.AddWithValue("@Note", (object?)bookmark.Note ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CreatedAt", bookmark.CreatedAt.ToString("o"));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Bookmarks WHERE Id = @Id;";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Bookmark>> GetForBookAsync(string bookId)
    {
        var list = new List<Bookmark>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT Id, BookId, PageNumber, Note, CreatedAt
            FROM Bookmarks
            WHERE BookId = @BookId
            ORDER BY PageNumber ASC, CreatedAt DESC;
        ";
        cmd.Parameters.AddWithValue("@BookId", bookId);
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new Bookmark
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                BookId = reader.GetString(reader.GetOrdinal("BookId")),
                PageNumber = reader.GetInt32(reader.GetOrdinal("PageNumber")),
                Note = reader.IsDBNull(reader.GetOrdinal("Note")) ? null : reader.GetString(reader.GetOrdinal("Note")),
                CreatedAt = DateTime.TryParse(reader.GetString(reader.GetOrdinal("CreatedAt")), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public async Task<bool> IsBookmarkedAsync(string bookId, int pageNumber)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM Bookmarks WHERE BookId = @BookId AND PageNumber = @PageNumber;";
        cmd.Parameters.AddWithValue("@BookId", bookId);
        cmd.Parameters.AddWithValue("@PageNumber", pageNumber);
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync());
        return count > 0;
    }

    public async Task<bool> ToggleBookmarkAsync(string bookId, int pageNumber, string? note = null)
    {
        using var connection = _context.CreateConnection();
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "SELECT Id FROM Bookmarks WHERE BookId = @BookId AND PageNumber = @PageNumber LIMIT 1;";
        checkCmd.Parameters.AddWithValue("@BookId", bookId);
        checkCmd.Parameters.AddWithValue("@PageNumber", pageNumber);
        var existingId = (string?)await checkCmd.ExecuteScalarAsync();

        if (existingId != null)
        {
            using var delCmd = connection.CreateCommand();
            delCmd.CommandText = "DELETE FROM Bookmarks WHERE Id = @Id;";
            delCmd.Parameters.AddWithValue("@Id", existingId);
            await delCmd.ExecuteNonQueryAsync();
            return false; // Eliminado
        }
        else
        {
            var bookmark = new Bookmark
            {
                BookId = bookId,
                PageNumber = pageNumber,
                Note = note
            };
            await AddAsync(bookmark);
            return true; // Añadido
        }
    }

    public async Task AddOrUpdateAsync(string bookId, int pageNumber, string? note = null)
    {
        using var connection = _context.CreateConnection();
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "SELECT Id FROM Bookmarks WHERE BookId = @BookId AND PageNumber = @PageNumber LIMIT 1;";
        checkCmd.Parameters.AddWithValue("@BookId", bookId);
        checkCmd.Parameters.AddWithValue("@PageNumber", pageNumber);
        var existingId = (string?)await checkCmd.ExecuteScalarAsync();

        if (existingId != null)
        {
            using var updCmd = connection.CreateCommand();
            updCmd.CommandText = "UPDATE Bookmarks SET Note = @Note WHERE Id = @Id;";
            updCmd.Parameters.AddWithValue("@Note", (object?)note ?? DBNull.Value);
            updCmd.Parameters.AddWithValue("@Id", existingId);
            await updCmd.ExecuteNonQueryAsync();
        }
        else
        {
            await AddAsync(new Bookmark
            {
                BookId = bookId,
                PageNumber = pageNumber,
                Note = note
            });
        }
    }
}
