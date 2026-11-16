using System.Globalization;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Data;

/// <summary>
/// Persistencia y búsqueda del texto OCR. Usa FTS5 cuando el motor lo soporta
/// (rank + snippet) y, si no, cae a LIKE con snippet generado en managed.
/// </summary>
public class SqlitePageTextRepository : IPageTextRepository
{
    private readonly SqliteDatabaseContext _context;
    private bool? _ftsAvailable;

    public SqlitePageTextRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public bool FtsAvailable
    {
        get
        {
            if (_ftsAvailable.HasValue) return _ftsAvailable.Value;
            try
            {
                using var connection = _context.CreateConnection();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name='PageTextFts' LIMIT 1";
                var result = cmd.ExecuteScalar();
                _ftsAvailable = result != null && result != DBNull.Value;
            }
            catch (SqliteException)
            {
                _ftsAvailable = false;
            }
            return _ftsAvailable.Value;
        }
    }

    public async Task UpsertPageAsync(PageTextRecord record, CancellationToken cancellationToken = default)
    {
        using var connection = _context.CreateConnection();
        using var tx = connection.BeginTransaction();

        using (var page = connection.CreateCommand())
        {
            page.Transaction = tx;
            page.CommandText = @"
                INSERT OR REPLACE INTO PageText (BookId, PageIndex, Lang, Text, IndexedAt)
                VALUES (@BookId, @PageIndex, @Lang, @Text, @IndexedAt);";
            page.Parameters.AddWithValue("@BookId", record.BookId);
            page.Parameters.AddWithValue("@PageIndex", record.PageIndex);
            page.Parameters.AddWithValue("@Lang", record.Lang);
            page.Parameters.AddWithValue("@Text", record.Text);
            page.Parameters.AddWithValue("@IndexedAt", record.IndexedAt.ToString("o"));
            await page.ExecuteNonQueryAsync(cancellationToken);
        }

        if (FtsAvailable)
        {
            using var del = connection.CreateCommand();
            del.Transaction = tx;
            del.CommandText = "DELETE FROM PageTextFts WHERE BookId = @BookId AND PageIndex = @PageIndex";
            del.Parameters.AddWithValue("@BookId", record.BookId);
            del.Parameters.AddWithValue("@PageIndex", record.PageIndex);
            await del.ExecuteNonQueryAsync(cancellationToken);

            using var ins = connection.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO PageTextFts (Text, BookId, PageIndex) VALUES (@Text, @BookId, @PageIndex)";
            ins.Parameters.AddWithValue("@Text", record.Text);
            ins.Parameters.AddWithValue("@BookId", record.BookId);
            ins.Parameters.AddWithValue("@PageIndex", record.PageIndex);
            await ins.ExecuteNonQueryAsync(cancellationToken);
        }

        tx.Commit();
    }

    public async Task<bool> HasPageAsync(string bookId, int pageIndex, string lang, CancellationToken cancellationToken = default)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM PageText WHERE BookId = @BookId AND PageIndex = @PageIndex AND Lang = @Lang LIMIT 1";
        cmd.Parameters.AddWithValue("@BookId", bookId);
        cmd.Parameters.AddWithValue("@PageIndex", pageIndex);
        cmd.Parameters.AddWithValue("@Lang", lang);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result != null && result != DBNull.Value;
    }

    public async Task<OcrBookState?> GetStateAsync(string bookId, CancellationToken cancellationToken = default)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM OcrState WHERE BookId = @BookId LIMIT 1";
        cmd.Parameters.AddWithValue("@BookId", bookId);

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return new OcrBookState
            {
                BookId = reader.GetString(reader.GetOrdinal("BookId")),
                Lang = reader.IsDBNull(reader.GetOrdinal("Lang")) ? null : reader.GetString(reader.GetOrdinal("Lang")),
                TotalPages = reader.GetInt32(reader.GetOrdinal("TotalPages")),
                IndexedPages = reader.GetInt32(reader.GetOrdinal("IndexedPages")),
                Status = (OcrIndexStatus)reader.GetInt32(reader.GetOrdinal("Status")),
                UpdatedAt = ParseUtcDate(reader.GetString(reader.GetOrdinal("UpdatedAt"))) ?? DateTime.UtcNow
            };
        }
        return null;
    }

    public async Task SaveStateAsync(OcrBookState state, CancellationToken cancellationToken = default)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO OcrState (BookId, Lang, TotalPages, IndexedPages, Status, UpdatedAt)
            VALUES (@BookId, @Lang, @TotalPages, @IndexedPages, @Status, @UpdatedAt);";
        cmd.Parameters.AddWithValue("@BookId", state.BookId);
        cmd.Parameters.AddWithValue("@Lang", (object?)state.Lang ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@TotalPages", state.TotalPages);
        cmd.Parameters.AddWithValue("@IndexedPages", state.IndexedPages);
        cmd.Parameters.AddWithValue("@Status", (int)state.Status);
        cmd.Parameters.AddWithValue("@UpdatedAt", state.UpdatedAt.ToString("o"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<List<PageTextHit>> SearchAsync(string query, ContentType? scope, int limit = 50, CancellationToken cancellationToken = default)
        => RunSearch(query, scope, bookId: null, limit, cancellationToken);

    public Task<List<PageTextHit>> SearchInBookAsync(string bookId, string query, int limit = 200, CancellationToken cancellationToken = default)
        => RunSearch(query, scope: null, bookId, limit, cancellationToken);

    private async Task<List<PageTextHit>> RunSearch(string query, ContentType? scope, string? bookId, int limit, CancellationToken cancellationToken)
    {
        var hits = new List<PageTextHit>();
        if (string.IsNullOrWhiteSpace(query)) return hits;

        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();

        if (FtsAvailable)
        {
            string? ftsQuery = PageTextSearch.BuildFtsQuery(query);
            if (ftsQuery == null) return hits;

            var sql = @"
                SELECT PageTextFts.BookId AS BookId, b.Title AS Title, PageTextFts.PageIndex AS PageIndex,
                       snippet(PageTextFts, 0, '<b>', '</b>', '…', 12) AS Snippet
                FROM PageTextFts
                JOIN Books b ON b.Id = PageTextFts.BookId
                WHERE PageTextFts MATCH @Q";
            if (bookId != null)
            {
                sql += " AND PageTextFts.BookId = @BookId";
                cmd.Parameters.AddWithValue("@BookId", bookId);
            }
            if (scope.HasValue)
            {
                sql += " AND b.ContentType = @Scope";
                cmd.Parameters.AddWithValue("@Scope", (int)scope.Value);
            }
            sql += " ORDER BY rank LIMIT @Limit";
            cmd.Parameters.AddWithValue("@Q", ftsQuery);
            cmd.Parameters.AddWithValue("@Limit", limit);
            cmd.CommandText = sql;
        }
        else
        {
            var sql = @"
                SELECT pt.BookId AS BookId, b.Title AS Title, pt.PageIndex AS PageIndex, pt.Text AS Text
                FROM PageText pt
                JOIN Books b ON b.Id = pt.BookId
                WHERE pt.Text LIKE @Pat ESCAPE '\'";
            if (bookId != null)
            {
                sql += " AND pt.BookId = @BookId";
                cmd.Parameters.AddWithValue("@BookId", bookId);
            }
            if (scope.HasValue)
            {
                sql += " AND b.ContentType = @Scope";
                cmd.Parameters.AddWithValue("@Scope", (int)scope.Value);
            }
            sql += " ORDER BY b.Title COLLATE NOCASE ASC, pt.PageIndex ASC LIMIT @Limit";
            cmd.Parameters.AddWithValue("@Pat", PageTextSearch.BuildLikePattern(query));
            cmd.Parameters.AddWithValue("@Limit", limit);
            cmd.CommandText = sql;
        }

        bool useFts = FtsAvailable;
        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var hit = new PageTextHit
            {
                BookId = reader.GetString(reader.GetOrdinal("BookId")),
                Title = reader.GetString(reader.GetOrdinal("Title")),
                PageIndex = reader.GetInt32(reader.GetOrdinal("PageIndex")),
            };
            if (useFts)
            {
                hit.Snippet = reader.IsDBNull(reader.GetOrdinal("Snippet")) ? string.Empty : reader.GetString(reader.GetOrdinal("Snippet"));
            }
            else
            {
                string text = reader.GetString(reader.GetOrdinal("Text"));
                hit.Snippet = PageTextSearch.MakeSnippet(text, query);
            }
            hits.Add(hit);
        }
        return hits;
    }

    public async Task ClearBookAsync(string bookId, CancellationToken cancellationToken = default)
    {
        using var connection = _context.CreateConnection();
        using var tx = connection.BeginTransaction();

        using (var del = connection.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM PageText WHERE BookId = @BookId";
            del.Parameters.AddWithValue("@BookId", bookId);
            await del.ExecuteNonQueryAsync(cancellationToken);
        }

        if (FtsAvailable)
        {
            using var delFts = connection.CreateCommand();
            delFts.Transaction = tx;
            delFts.CommandText = "DELETE FROM PageTextFts WHERE BookId = @BookId";
            delFts.Parameters.AddWithValue("@BookId", bookId);
            await delFts.ExecuteNonQueryAsync(cancellationToken);
        }

        using (var delState = connection.CreateCommand())
        {
            delState.Transaction = tx;
            delState.CommandText = "DELETE FROM OcrState WHERE BookId = @BookId";
            delState.Parameters.AddWithValue("@BookId", bookId);
            await delState.ExecuteNonQueryAsync(cancellationToken);
        }

        tx.Commit();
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
