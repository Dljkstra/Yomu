using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Data;

public class SqliteDatabaseContext
{
    private readonly string _connectionString;

    public SqliteDatabaseContext(string? dbPath = null)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string folder = Path.Combine(appData, "MangaEpubReader");
            Directory.CreateDirectory(folder);
            dbPath = Path.Combine(folder, "library.db");
        }
        else
        {
            string? dir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeDatabase();
    }

    public SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON; PRAGMA temp_store = MEMORY; PRAGMA mmap_size = 67108864; PRAGMA busy_timeout = 5000;";
        cmd.ExecuteNonQuery();

        return connection;
    }

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            PRAGMA foreign_keys = ON;
            PRAGMA temp_store = MEMORY;
            PRAGMA mmap_size = 67108864;
            PRAGMA busy_timeout = 5000;
            PRAGMA wal_autocheckpoint = 1000;

            CREATE TABLE IF NOT EXISTS Categories (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                TargetType INTEGER NOT NULL,
                DisplayOrder INTEGER NOT NULL DEFAULT 0,
                CoverPath TEXT
            );

            CREATE TABLE IF NOT EXISTS Books (
                Id TEXT PRIMARY KEY,
                FilePath TEXT NOT NULL UNIQUE,
                FileName TEXT NOT NULL,
                FileSize INTEGER NOT NULL,
                DateAdded TEXT NOT NULL,
                LastRead TEXT,
                Format INTEGER NOT NULL,
                ContentType INTEGER NOT NULL,
                Title TEXT NOT NULL,
                Author TEXT,
                Artist TEXT,
                Series TEXT,
                Volume INTEGER,
                Chapter REAL,
                Language TEXT,
                Publisher TEXT,
                Genre TEXT,
                Description TEXT,
                CoverPath TEXT,
                Tags TEXT,
                CurrentPage INTEGER NOT NULL DEFAULT 1,
                TotalPages INTEGER NOT NULL DEFAULT 1,
                CurrentChapterId TEXT,
                ReadingPosition REAL NOT NULL DEFAULT 0.0,
                ScrollOffset REAL NOT NULL DEFAULT 0.0,
                IsFavorite INTEGER NOT NULL DEFAULT 0,
                IsHidden INTEGER NOT NULL DEFAULT 0,
                IsMissing INTEGER NOT NULL DEFAULT 0,
                CategoryId TEXT,
                ReadingDirection INTEGER NOT NULL DEFAULT 0,
                ViewMode INTEGER NOT NULL DEFAULT 0,
                QuickHash TEXT,
                FOREIGN KEY (CategoryId) REFERENCES Categories(Id) ON DELETE SET NULL
            );

            -- IX_Books_FilePath eliminado: la restricción UNIQUE de FilePath ya crea su propio índice.
            CREATE INDEX IF NOT EXISTS IX_Books_QuickHash ON Books(QuickHash);
            CREATE INDEX IF NOT EXISTS IX_Books_ContentType ON Books(ContentType);
            CREATE INDEX IF NOT EXISTS IX_Books_IsHidden ON Books(IsHidden);
            CREATE INDEX IF NOT EXISTS IX_Books_IsFavorite ON Books(IsFavorite);
            CREATE INDEX IF NOT EXISTS IX_Books_Series ON Books(Series);
            CREATE INDEX IF NOT EXISTS IX_Books_LastRead ON Books(LastRead);

            CREATE TABLE IF NOT EXISTS WatchedFolders (
                Id TEXT PRIMARY KEY,
                Path TEXT NOT NULL UNIQUE,
                IsPaused INTEGER NOT NULL DEFAULT 0,
                Recursive INTEGER NOT NULL DEFAULT 1,
                LastScanned TEXT
            );

            CREATE TABLE IF NOT EXISTS ExcludedPatterns (
                Id TEXT PRIMARY KEY,
                Pattern TEXT NOT NULL,
                Type INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AppSettings (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Annotations (
                Id TEXT PRIMARY KEY,
                BookId TEXT NOT NULL,
                ChapterId TEXT NOT NULL,
                ChapterTitle TEXT,
                Text TEXT NOT NULL,
                ColorKey TEXT,
                Note TEXT,
                Locator TEXT,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Annotations_Book ON Annotations(BookId);
            CREATE INDEX IF NOT EXISTS IX_Annotations_BookChap ON Annotations(BookId, ChapterId);

            CREATE TABLE IF NOT EXISTS Bookmarks (
                Id TEXT PRIMARY KEY,
                BookId TEXT NOT NULL,
                PageNumber INTEGER NOT NULL,
                Note TEXT,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Bookmarks_BookId ON Bookmarks(BookId);
            CREATE INDEX IF NOT EXISTS IX_Bookmarks_BookPage ON Bookmarks(BookId, PageNumber);

            CREATE TABLE IF NOT EXISTS PageText (
                BookId    TEXT NOT NULL,
                PageIndex INTEGER NOT NULL,
                Lang      TEXT NOT NULL,
                Text      TEXT NOT NULL,
                IndexedAt TEXT NOT NULL,
                PRIMARY KEY (BookId, PageIndex),
                FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_PageText_Book ON PageText(BookId);

            CREATE TABLE IF NOT EXISTS OcrState (
                BookId       TEXT PRIMARY KEY,
                Lang         TEXT,
                TotalPages   INTEGER NOT NULL DEFAULT 0,
                IndexedPages INTEGER NOT NULL DEFAULT 0,
                Status       INTEGER NOT NULL DEFAULT 0,
                UpdatedAt    TEXT NOT NULL,
                FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS ReadingSessions (
                Id              TEXT PRIMARY KEY,
                BookId          TEXT NOT NULL,
                SessionDate     TEXT NOT NULL,
                DurationSeconds INTEGER NOT NULL DEFAULT 0,
                PagesRead       INTEGER NOT NULL DEFAULT 0,
                CreatedAt       TEXT NOT NULL,
                FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_ReadingSessions_Date ON ReadingSessions(SessionDate);
        ";
        cmd.ExecuteNonQuery();

        // Migración: añadir CoverPath a Categories si la base de datos ya existía
        try
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Categories ADD COLUMN CoverPath TEXT;";
            alter.ExecuteNonQuery();
        }
        catch (SqliteException) { }

        // Migración: añadir ScrollOffset a Books si la base de datos ya existía
        try
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Books ADD COLUMN ScrollOffset REAL NOT NULL DEFAULT 0.0;";
            alter.ExecuteNonQuery();
        }
        catch (SqliteException) { }

        // Sanación retroactiva: limpiar etiquetas HTML residuales (<p>, <div>, etc.) en libros ya registrados
        try
        {
            using var healCmd = connection.CreateCommand();
            healCmd.CommandText = "SELECT Id, Description FROM Books WHERE Description LIKE '%<%' OR Description LIKE '%&lt;%';";
            using var rdr = healCmd.ExecuteReader();
            var toHeal = new List<(string Id, string Cleaned)>();
            while (rdr.Read())
            {
                var id = rdr.GetString(0);
                var raw = rdr.GetString(1);
                var cleaned = Domain.Common.SynopsisSanitizer.Clean(raw);
                if (cleaned != raw)
                {
                    toHeal.Add((id, cleaned ?? string.Empty));
                }
            }
            rdr.Close();

            if (toHeal.Count > 0)
            {
                using var updateCmd = connection.CreateCommand();
                updateCmd.CommandText = "UPDATE Books SET Description = @desc WHERE Id = @id;";
                var pDesc = updateCmd.Parameters.Add("@desc", SqliteType.Text);
                var pId = updateCmd.Parameters.Add("@id", SqliteType.Text);
                foreach (var (bookId, cleanDesc) in toHeal)
                {
                    pDesc.Value = cleanDesc;
                    pId.Value = bookId;
                    updateCmd.ExecuteNonQuery();
                }
            }
        }
        catch { }

        // FTS5 se crea aparte: si el proveedor SQLite no lo trae compilado, la app
        // debe seguir funcionando (el repositorio caerá a búsqueda LIKE).
        try
        {
            using var fts = connection.CreateCommand();
            fts.CommandText = @"
                CREATE VIRTUAL TABLE IF NOT EXISTS PageTextFts USING fts5(
                    Text,
                    BookId UNINDEXED,
                    PageIndex UNINDEXED,
                    tokenize = 'unicode61 remove_diacritics 2'
                );
            ";
            fts.ExecuteNonQuery();
        }
        catch (SqliteException)
        {
            // Sin FTS5: se usará el respaldo LIKE.
        }
    }

    public async Task<int> VacuumAndOptimizeAsync(string? coversDirectory = null)
    {
        return await Task.Run(() =>
        {
            int deletedCovers = 0;
            using (var connection = new SqliteConnection(_connectionString))
            {
                connection.Open();

                var activeCoverPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT CoverPath FROM Books WHERE CoverPath IS NOT NULL AND CoverPath != '';";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        var path = reader.GetString(0);
                        if (!string.IsNullOrEmpty(path))
                        {
                            activeCoverPaths.Add(path);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(coversDirectory) && Directory.Exists(coversDirectory))
                {
                    try
                    {
                        var files = Directory.GetFiles(coversDirectory);
                        foreach (var f in files)
                        {
                            if (!activeCoverPaths.Contains(f))
                            {
                                try
                                {
                                    File.Delete(f);
                                    deletedCovers++;
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }

                using (var cmdOpt = connection.CreateCommand())
                {
                    cmdOpt.CommandText = "PRAGMA optimize; VACUUM;";
                    cmdOpt.ExecuteNonQuery();
                }
            }

            return deletedCovers;
        });
    }

}
