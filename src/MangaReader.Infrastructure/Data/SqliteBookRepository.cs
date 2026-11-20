using System.Globalization;
using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Data;

public class SqliteBookRepository : IBookRepository
{
    private readonly SqliteDatabaseContext _context;

    public SqliteBookRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task<Book?> GetByIdAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Books WHERE Id = @Id LIMIT 1";
        cmd.Parameters.AddWithValue("@Id", id);

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return MapBook(reader);
        }
        return null;
    }

    public async Task<Book?> GetByPathAsync(string filePath)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Books WHERE FilePath = @FilePath LIMIT 1";
        cmd.Parameters.AddWithValue("@FilePath", filePath);

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return MapBook(reader);
        }
        return null;
    }

    public async Task<Book?> GetByQuickHashAsync(string quickHash)
    {
        if (string.IsNullOrEmpty(quickHash)) return null;

        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Books WHERE QuickHash = @QuickHash LIMIT 1";
        cmd.Parameters.AddWithValue("@QuickHash", quickHash);

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return MapBook(reader);
        }
        return null;
    }

    public async Task<List<Book>> GetAllAsync(ContentType? contentType = null, bool includeHidden = false)
    {
        var list = new List<Book>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();

        var sql = "SELECT * FROM Books WHERE 1=1";
        if (contentType.HasValue)
        {
            sql += " AND ContentType = @ContentType";
            cmd.Parameters.AddWithValue("@ContentType", (int)contentType.Value);
        }
        if (!includeHidden)
        {
            sql += " AND IsHidden = 0";
        }
        sql += " ORDER BY Title COLLATE NOCASE ASC";
        cmd.CommandText = sql;

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(MapBook(reader));
        }
        return list;
    }

    public async Task<List<Book>> GetRecentAsync(ContentType? contentType = null, int limit = 20)
    {
        var list = new List<Book>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();

        var sql = "SELECT * FROM Books WHERE IsHidden = 0 AND LastRead IS NOT NULL";
        if (contentType.HasValue)
        {
            sql += " AND ContentType = @ContentType";
            cmd.Parameters.AddWithValue("@ContentType", (int)contentType.Value);
        }
        sql += " ORDER BY LastRead DESC LIMIT @Limit";
        cmd.Parameters.AddWithValue("@Limit", limit);
        cmd.CommandText = sql;

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(MapBook(reader));
        }
        return list;
    }

    public async Task<List<Book>> SearchAsync(string query, ContentType? contentType = null, string? categoryId = null)
    {
        var list = new List<Book>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();

        var sql = "SELECT * FROM Books WHERE IsHidden = 0";
        if (contentType.HasValue)
        {
            sql += " AND ContentType = @ContentType";
            cmd.Parameters.AddWithValue("@ContentType", (int)contentType.Value);
        }
        if (!string.IsNullOrEmpty(categoryId))
        {
            sql += " AND CategoryId = @CategoryId";
            cmd.Parameters.AddWithValue("@CategoryId", categoryId);
        }
        if (!string.IsNullOrWhiteSpace(query))
        {
            sql += " AND (Title LIKE @Query OR Author LIKE @Query OR Series LIKE @Query OR Tags LIKE @Query)";
            cmd.Parameters.AddWithValue("@Query", $"%{query}%");
        }
        sql += " ORDER BY Title COLLATE NOCASE ASC";
        cmd.CommandText = sql;

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(MapBook(reader));
        }
        return list;
    }

    public async Task AddAsync(Book book)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO Books (
                Id, FilePath, FileName, FileSize, DateAdded, LastRead, Format, ContentType,
                Title, Author, Artist, Series, Volume, Chapter, Language, Publisher,
                Genre, Description, CoverPath, Tags, CurrentPage, TotalPages, CurrentChapterId,
                ReadingPosition, ScrollOffset, IsFavorite, IsHidden, IsMissing, CategoryId, ReadingDirection,
                ViewMode, QuickHash
            ) VALUES (
                @Id, @FilePath, @FileName, @FileSize, @DateAdded, @LastRead, @Format, @ContentType,
                @Title, @Author, @Artist, @Series, @Volume, @Chapter, @Language, @Publisher,
                @Genre, @Description, @CoverPath, @Tags, @CurrentPage, @TotalPages, @CurrentChapterId,
                @ReadingPosition, @ScrollOffset, @IsFavorite, @IsHidden, @IsMissing, @CategoryId, @ReadingDirection,
                @ViewMode, @QuickHash
            );
        ";
        BindBookParameters(cmd, book);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateAsync(Book book)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE Books SET
                FilePath = @FilePath,
                FileName = @FileName,
                FileSize = @FileSize,
                DateAdded = @DateAdded,
                LastRead = @LastRead,
                Format = @Format,
                ContentType = @ContentType,
                Title = @Title,
                Author = @Author,
                Artist = @Artist,
                Series = @Series,
                Volume = @Volume,
                Chapter = @Chapter,
                Language = @Language,
                Publisher = @Publisher,
                Genre = @Genre,
                Description = @Description,
                CoverPath = @CoverPath,
                Tags = @Tags,
                CurrentPage = @CurrentPage,
                TotalPages = @TotalPages,
                CurrentChapterId = @CurrentChapterId,
                ReadingPosition = @ReadingPosition,
                ScrollOffset = @ScrollOffset,
                IsFavorite = @IsFavorite,
                IsHidden = @IsHidden,
                IsMissing = @IsMissing,
                CategoryId = @CategoryId,
                ReadingDirection = @ReadingDirection,
                ViewMode = @ViewMode,
                QuickHash = @QuickHash
            WHERE Id = @Id;
        ";
        BindBookParameters(cmd, book);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateProgressAsync(string bookId, int currentPage, int totalPages, double readingPosition, string? chapterId = null, double scrollOffset = 0.0)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE Books SET
                CurrentPage = @CurrentPage,
                TotalPages = @TotalPages,
                ReadingPosition = @ReadingPosition,
                ScrollOffset = @ScrollOffset,
                CurrentChapterId = @CurrentChapterId,
                LastRead = @LastRead
            WHERE Id = @Id;
        ";
        cmd.Parameters.AddWithValue("@Id", bookId);
        cmd.Parameters.AddWithValue("@CurrentPage", currentPage);
        cmd.Parameters.AddWithValue("@TotalPages", totalPages > 0 ? totalPages : 1);
        cmd.Parameters.AddWithValue("@ReadingPosition", readingPosition);
        cmd.Parameters.AddWithValue("@ScrollOffset", scrollOffset);
        cmd.Parameters.AddWithValue("@CurrentChapterId", (object?)chapterId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@LastRead", DateTime.UtcNow.ToString("o"));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SetHiddenAsync(string bookId, bool isHidden)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Books SET IsHidden = @IsHidden WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", bookId);
        cmd.Parameters.AddWithValue("@IsHidden", isHidden ? 1 : 0);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task MarkMissingAsync(string bookId, bool isMissing)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Books SET IsMissing = @IsMissing WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", bookId);
        cmd.Parameters.AddWithValue("@IsMissing", isMissing ? 1 : 0);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(string bookId)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Books WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", bookId);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<bool> ExistsByPathAsync(string filePath)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM Books WHERE FilePath = @FilePath";
        cmd.Parameters.AddWithValue("@FilePath", filePath);
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result) > 0;
    }

    public async Task ExportLibraryBackupAsync(string destinationFilePath)
    {
        var allBooks = await GetAllAsync(includeHidden: true);
        var json = JsonSerializer.Serialize(allBooks, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(destinationFilePath, json);
    }

    public async Task ImportLibraryBackupAsync(string sourceFilePath)
    {
        var json = await File.ReadAllTextAsync(sourceFilePath);
        var books = JsonSerializer.Deserialize<List<Book>>(json);
        if (books == null) return;

        foreach (var book in books)
        {
            var existing = await GetByPathAsync(book.FilePath);
            if (existing != null)
            {
                book.Id = existing.Id;
                await UpdateAsync(book);
            }
            else
            {
                await AddAsync(book);
            }
        }
    }

    public async Task<HashSet<string>> GetAllFilePathsAsync()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT FilePath FROM Books";

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            paths.Add(reader.GetString(0));
        }
        return paths;
    }

    private static DateTime? ParseUtcDate(string value)
    {
        //roundtrip: los timestamps se serializan con "o" en UTC; se restauran como UTC, no como hora local
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
        {
            return date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : date;
        }
        return null;
    }

    private static void BindBookParameters(SqliteCommand cmd, Book book)
    {
        cmd.Parameters.AddWithValue("@Id", book.Id);
        cmd.Parameters.AddWithValue("@FilePath", book.FilePath);
        cmd.Parameters.AddWithValue("@FileName", book.FileName);
        cmd.Parameters.AddWithValue("@FileSize", book.FileSize);
        cmd.Parameters.AddWithValue("@DateAdded", book.DateAdded.ToString("o"));
        cmd.Parameters.AddWithValue("@LastRead", (object?)book.LastRead?.ToString("o") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Format", (int)book.Format);
        cmd.Parameters.AddWithValue("@ContentType", (int)book.ContentType);
        cmd.Parameters.AddWithValue("@Title", book.Title);
        cmd.Parameters.AddWithValue("@Author", (object?)book.Author ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Artist", (object?)book.Artist ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Series", (object?)book.Series ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Volume", (object?)book.Volume ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Chapter", (object?)book.Chapter ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Language", (object?)book.Language ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Publisher", (object?)book.Publisher ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Genre", (object?)book.Genre ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Description", (object?)book.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CoverPath", (object?)book.CoverPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Tags", (object?)book.Tags ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CurrentPage", book.CurrentPage);
        cmd.Parameters.AddWithValue("@TotalPages", book.TotalPages);
        cmd.Parameters.AddWithValue("@CurrentChapterId", (object?)book.CurrentChapterId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ReadingPosition", book.ReadingPosition);
        cmd.Parameters.AddWithValue("@ScrollOffset", book.ScrollOffset);
        cmd.Parameters.AddWithValue("@IsFavorite", book.IsFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("@IsHidden", book.IsHidden ? 1 : 0);
        cmd.Parameters.AddWithValue("@IsMissing", book.IsMissing ? 1 : 0);
        cmd.Parameters.AddWithValue("@CategoryId", (object?)book.CategoryId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ReadingDirection", (int)book.ReadingDirection);
        cmd.Parameters.AddWithValue("@ViewMode", (int)book.ViewMode);
        cmd.Parameters.AddWithValue("@QuickHash", (object?)book.QuickHash ?? DBNull.Value);
    }

    public Task<int> OptimizeLibraryAsync(string? coversDirectory = null)
    {
        return _context.VacuumAndOptimizeAsync(coversDirectory);
    }

    private static Book MapBook(SqliteDataReader reader)
    {
        return new Book
        {
            Id = reader.GetString(reader.GetOrdinal("Id")),
            FilePath = reader.GetString(reader.GetOrdinal("FilePath")),
            FileName = reader.GetString(reader.GetOrdinal("FileName")),
            FileSize = reader.GetInt64(reader.GetOrdinal("FileSize")),
            DateAdded = ParseUtcDate(reader.GetString(reader.GetOrdinal("DateAdded"))) ?? DateTime.UtcNow,
            LastRead = reader.IsDBNull(reader.GetOrdinal("LastRead")) ? null : ParseUtcDate(reader.GetString(reader.GetOrdinal("LastRead"))),
            Format = (FormatType)reader.GetInt32(reader.GetOrdinal("Format")),
            ContentType = (ContentType)reader.GetInt32(reader.GetOrdinal("ContentType")),
            Title = reader.GetString(reader.GetOrdinal("Title")),
            Author = reader.IsDBNull(reader.GetOrdinal("Author")) ? null : reader.GetString(reader.GetOrdinal("Author")),
            Artist = reader.IsDBNull(reader.GetOrdinal("Artist")) ? null : reader.GetString(reader.GetOrdinal("Artist")),
            Series = reader.IsDBNull(reader.GetOrdinal("Series")) ? null : reader.GetString(reader.GetOrdinal("Series")),
            Volume = reader.IsDBNull(reader.GetOrdinal("Volume")) ? null : reader.GetInt32(reader.GetOrdinal("Volume")),
            Chapter = reader.IsDBNull(reader.GetOrdinal("Chapter")) ? null : reader.GetDouble(reader.GetOrdinal("Chapter")),
            Language = reader.IsDBNull(reader.GetOrdinal("Language")) ? null : reader.GetString(reader.GetOrdinal("Language")),
            Publisher = reader.IsDBNull(reader.GetOrdinal("Publisher")) ? null : reader.GetString(reader.GetOrdinal("Publisher")),
            Genre = reader.IsDBNull(reader.GetOrdinal("Genre")) ? null : reader.GetString(reader.GetOrdinal("Genre")),
            Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? null : reader.GetString(reader.GetOrdinal("Description")),
            CoverPath = reader.IsDBNull(reader.GetOrdinal("CoverPath")) ? null : reader.GetString(reader.GetOrdinal("CoverPath")),
            Tags = reader.IsDBNull(reader.GetOrdinal("Tags")) ? null : reader.GetString(reader.GetOrdinal("Tags")),
            CurrentPage = reader.GetInt32(reader.GetOrdinal("CurrentPage")),
            TotalPages = reader.GetInt32(reader.GetOrdinal("TotalPages")),
            CurrentChapterId = reader.IsDBNull(reader.GetOrdinal("CurrentChapterId")) ? null : reader.GetString(reader.GetOrdinal("CurrentChapterId")),
            ReadingPosition = reader.GetDouble(reader.GetOrdinal("ReadingPosition")),
            ScrollOffset = reader.IsDBNull(reader.GetOrdinal("ScrollOffset")) ? 0.0 : reader.GetDouble(reader.GetOrdinal("ScrollOffset")),
            IsFavorite = reader.GetInt32(reader.GetOrdinal("IsFavorite")) == 1,
            IsHidden = reader.GetInt32(reader.GetOrdinal("IsHidden")) == 1,
            IsMissing = reader.GetInt32(reader.GetOrdinal("IsMissing")) == 1,
            CategoryId = reader.IsDBNull(reader.GetOrdinal("CategoryId")) ? null : reader.GetString(reader.GetOrdinal("CategoryId")),
            ReadingDirection = (ReadingDirection)reader.GetInt32(reader.GetOrdinal("ReadingDirection")),
            ViewMode = (ReaderViewMode)reader.GetInt32(reader.GetOrdinal("ViewMode")),
            QuickHash = reader.IsDBNull(reader.GetOrdinal("QuickHash")) ? null : reader.GetString(reader.GetOrdinal("QuickHash"))
        };
    }
}
