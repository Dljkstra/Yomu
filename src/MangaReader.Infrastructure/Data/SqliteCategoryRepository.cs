using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.Data;

public class SqliteCategoryRepository : ICategoryRepository
{
    private readonly SqliteDatabaseContext _context;

    public SqliteCategoryRepository(SqliteDatabaseContext context)
    {
        _context = context;
    }

    public async Task<List<Category>> GetAllAsync(ContentType? targetType = null)
    {
        var list = new List<Category>();
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();

        var sql = "SELECT * FROM Categories";
        if (targetType.HasValue)
        {
            sql += " WHERE TargetType = @TargetType";
            cmd.Parameters.AddWithValue("@TargetType", (int)targetType.Value);
        }
        sql += " ORDER BY DisplayOrder ASC, Name ASC";
        cmd.CommandText = sql;

        using var reader = await cmd.ExecuteReaderAsync();
        int ordId = reader.GetOrdinal("Id");
        int ordName = reader.GetOrdinal("Name");
        int ordTarget = reader.GetOrdinal("TargetType");
        int ordOrder = reader.GetOrdinal("DisplayOrder");
        int ordCover = -1;
        try { ordCover = reader.GetOrdinal("CoverPath"); } catch { }

        while (await reader.ReadAsync())
        {
            list.Add(new Category
            {
                Id = reader.GetString(ordId),
                Name = reader.GetString(ordName),
                TargetType = (ContentType)reader.GetInt32(ordTarget),
                DisplayOrder = reader.GetInt32(ordOrder),
                CoverPath = ordCover >= 0 && !reader.IsDBNull(ordCover) ? reader.GetString(ordCover) : null
            });
        }
        return list;
    }

    public async Task<Category?> GetByIdAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Categories WHERE Id = @Id LIMIT 1";
        cmd.Parameters.AddWithValue("@Id", id);

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            int ordCover = -1;
            try { ordCover = reader.GetOrdinal("CoverPath"); } catch { }

            return new Category
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                TargetType = (ContentType)reader.GetInt32(reader.GetOrdinal("TargetType")),
                DisplayOrder = reader.GetInt32(reader.GetOrdinal("DisplayOrder")),
                CoverPath = ordCover >= 0 && !reader.IsDBNull(ordCover) ? reader.GetString(ordCover) : null
            };
        }
        return null;
    }

    public async Task AddAsync(Category category)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Categories (Id, Name, TargetType, DisplayOrder, CoverPath)
            VALUES (@Id, @Name, @TargetType, @DisplayOrder, @CoverPath);
        ";
        cmd.Parameters.AddWithValue("@Id", category.Id);
        cmd.Parameters.AddWithValue("@Name", category.Name);
        cmd.Parameters.AddWithValue("@TargetType", (int)category.TargetType);
        cmd.Parameters.AddWithValue("@DisplayOrder", category.DisplayOrder);
        cmd.Parameters.AddWithValue("@CoverPath", (object?)category.CoverPath ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateAsync(Category category)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE Categories SET Name = @Name, TargetType = @TargetType, DisplayOrder = @DisplayOrder, CoverPath = @CoverPath
            WHERE Id = @Id;
        ";
        cmd.Parameters.AddWithValue("@Id", category.Id);
        cmd.Parameters.AddWithValue("@Name", category.Name);
        cmd.Parameters.AddWithValue("@TargetType", (int)category.TargetType);
        cmd.Parameters.AddWithValue("@DisplayOrder", category.DisplayOrder);
        cmd.Parameters.AddWithValue("@CoverPath", (object?)category.CoverPath ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(string id)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Categories WHERE Id = @Id;";
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}
