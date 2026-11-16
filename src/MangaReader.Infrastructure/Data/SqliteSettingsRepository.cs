using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.Data;

public class SqliteSettingsRepository : ISettingsRepository
{
    private readonly SqliteDatabaseContext _context;
    private const string SettingsKey = "GlobalAppSettings";

    public SqliteSettingsRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task<AppSettings> GetSettingsAsync()
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = @Key LIMIT 1";
        cmd.Parameters.AddWithValue("@Key", SettingsKey);

        var result = await cmd.ExecuteScalarAsync();
        if (result != null && result != DBNull.Value)
        {
            var json = (string)result;
            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null) return settings;
            }
            catch
            {
                // Fallback to default if corrupted
            }
        }

        return new AppSettings();
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings);
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO AppSettings (Key, Value) VALUES (@Key, @Value)
            ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
        ";
        cmd.Parameters.AddWithValue("@Key", SettingsKey);
        cmd.Parameters.AddWithValue("@Value", json);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<WatchedFolder>> GetWatchedFoldersAsync()
    {
        var list = new List<WatchedFolder>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM WatchedFolders ORDER BY Path ASC";

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new WatchedFolder
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Path = reader.GetString(reader.GetOrdinal("Path")),
                IsPaused = reader.GetInt32(reader.GetOrdinal("IsPaused")) == 1,
                Recursive = reader.GetInt32(reader.GetOrdinal("Recursive")) == 1,
                LastScanned = reader.IsDBNull(reader.GetOrdinal("LastScanned")) ? null : DateTime.Parse(reader.GetString(reader.GetOrdinal("LastScanned")))
            });
        }
        return list;
    }

    public async Task AddWatchedFolderAsync(WatchedFolder folder)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO WatchedFolders (Id, Path, IsPaused, Recursive, LastScanned)
            VALUES (@Id, @Path, @IsPaused, @Recursive, @LastScanned)
            ON CONFLICT(Path) DO UPDATE SET
                IsPaused = excluded.IsPaused,
                Recursive = excluded.Recursive,
                LastScanned = excluded.LastScanned;
        ";
        cmd.Parameters.AddWithValue("@Id", folder.Id);
        cmd.Parameters.AddWithValue("@Path", folder.Path);
        cmd.Parameters.AddWithValue("@IsPaused", folder.IsPaused ? 1 : 0);
        cmd.Parameters.AddWithValue("@Recursive", folder.Recursive ? 1 : 0);
        cmd.Parameters.AddWithValue("@LastScanned", (object?)folder.LastScanned?.ToString("o") ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateWatchedFolderAsync(WatchedFolder folder)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE WatchedFolders SET
                Path = @Path,
                IsPaused = @IsPaused,
                Recursive = @Recursive,
                LastScanned = @LastScanned
            WHERE Id = @Id;
        ";
        cmd.Parameters.AddWithValue("@Id", folder.Id);
        cmd.Parameters.AddWithValue("@Path", folder.Path);
        cmd.Parameters.AddWithValue("@IsPaused", folder.IsPaused ? 1 : 0);
        cmd.Parameters.AddWithValue("@Recursive", folder.Recursive ? 1 : 0);
        cmd.Parameters.AddWithValue("@LastScanned", (object?)folder.LastScanned?.ToString("o") ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteWatchedFolderAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM WatchedFolders WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<ExcludedPattern>> GetExcludedPatternsAsync()
    {
        var list = new List<ExcludedPattern>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM ExcludedPatterns";

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new ExcludedPattern
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Pattern = reader.GetString(reader.GetOrdinal("Pattern")),
                Type = (ExclusionType)reader.GetInt32(reader.GetOrdinal("Type"))
            });
        }
        return list;
    }

    public async Task AddExcludedPatternAsync(ExcludedPattern pattern)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT INTO ExcludedPatterns (Id, Pattern, Type) VALUES (@Id, @Pattern, @Type)";
        cmd.Parameters.AddWithValue("@Id", pattern.Id);
        cmd.Parameters.AddWithValue("@Pattern", pattern.Pattern);
        cmd.Parameters.AddWithValue("@Type", (int)pattern.Type);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteExcludedPatternAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM ExcludedPatterns WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}
