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
        while (await reader.ReadAsync())
        {
            list.Add(new Category
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                TargetType = (ContentType)reader.GetInt32(reader.GetOrdinal("TargetType")),
                DisplayOrder = reader.GetInt32(reader.GetOrdinal("DisplayOrder"))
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
            return new Category
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                TargetType = (ContentType)reader.GetInt32(reader.GetOrdinal("TargetType")),
                DisplayOrder = reader.GetInt32(reader.GetOrdinal("DisplayOrder"))
            };
        }
        return null;
    }

    public async Task AddAsync(Category category)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Categories (Id, Name, TargetType, DisplayOrder)
            VALUES (@Id, @Name, @TargetType, @DisplayOrder);
        ";
        cmd.Parameters.AddWithValue("@Id", category.Id);
        cmd.Parameters.AddWithValue("@Name", category.Name);
        cmd.Parameters.AddWithValue("@TargetType", (int)category.TargetType);
        cmd.Parameters.AddWithValue("@DisplayOrder", category.DisplayOrder);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateAsync(Category category)
    {
        using var connection = _context.CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            UPDATE Categories SET Name = @Name, TargetType = @TargetType, DisplayOrder = @DisplayOrder
            WHERE Id = @Id;
        ";
        cmd.Parameters.AddWithValue("@Id", category.Id);
        cmd.Parameters.AddWithValue("@Name", category.Name);
        cmd.Parameters.AddWithValue("@TargetType", (int)category.TargetType);
        cmd.Parameters.AddWithValue("@DisplayOrder", category.DisplayOrder);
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
