using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Servicio seguro de copia de seguridad y restauración (.yomubackup) para SQLite en modo WAL.
/// Usa BackupDatabase para obtener snapshots consistentes en caliente, valida integridad con
/// PRAGMA quick_check, protege contra Zip Slip y elimina archivos -wal/-shm huérfanos al restaurar.
/// </summary>
public static class LibraryBackupService
{
    public static async Task<bool> CreateBackupAsync(
        string databasePath,
        string coversPath,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            return false;

        return await Task.Run(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"yomu_backup_{Guid.NewGuid():N}");
            string tempZip = destinationPath + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? destDir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrWhiteSpace(destDir))
                    Directory.CreateDirectory(destDir);

                Directory.CreateDirectory(tempDir);

                string? snapshotDbPath = null;
                if (!string.IsNullOrWhiteSpace(databasePath) && File.Exists(databasePath))
                {
                    snapshotDbPath = Path.Combine(tempDir, "library.db");
                    var srcBuilder = new SqliteConnectionStringBuilder
                    {
                        DataSource = databasePath,
                        Mode = SqliteOpenMode.ReadOnly
                    };
                    var dstBuilder = new SqliteConnectionStringBuilder
                    {
                        DataSource = snapshotDbPath,
                        Mode = SqliteOpenMode.ReadWriteCreate
                    };

                    using (var sourceConn = new SqliteConnection(srcBuilder.ToString()))
                    using (var destConn = new SqliteConnection(dstBuilder.ToString()))
                    {
                        sourceConn.Open();
                        destConn.Open();
                        sourceConn.BackupDatabase(destConn);
                        SqliteConnection.ClearPool(destConn);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                using (var zip = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                {
                    if (snapshotDbPath != null && File.Exists(snapshotDbPath))
                    {
                        zip.CreateEntryFromFile(snapshotDbPath, "library.db", CompressionLevel.Optimal);
                    }

                    if (!string.IsNullOrWhiteSpace(coversPath) && Directory.Exists(coversPath))
                    {
                        var files = Directory.GetFiles(coversPath, "*.*", SearchOption.AllDirectories);
                        foreach (string file in files)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            string relative = Path.GetRelativePath(coversPath, file).Replace('\\', '/');
                            zip.CreateEntryFromFile(file, "Covers/" + relative, CompressionLevel.Optimal);
                        }
                    }
                }

                File.Move(tempZip, destinationPath, overwrite: true);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }, cancellationToken);
    }

    public static async Task<bool> RestoreBackupAsync(
        string sourcePath,
        string databasePath,
        string coversPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath) || string.IsNullOrWhiteSpace(databasePath))
            return false;

        return await Task.Run(async () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"yomu_restore_{Guid.NewGuid():N}");
            string? backupBeforeRestore = null;

            try
            {
                Directory.CreateDirectory(tempDir);
                string tempRootWithSep = Path.GetFullPath(tempDir)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;

                // Extracción segura anti-ZipSlip
                using (var archive = ZipFile.OpenRead(sourcePath))
                {
                    foreach (var entry in archive.Entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (string.IsNullOrEmpty(entry.FullName)) continue;

                        string normalizedEntry = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string fullDest = Path.GetFullPath(Path.Combine(tempDir, normalizedEntry));
                        if (!fullDest.StartsWith(tempRootWithSep, StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(fullDest);
                            continue;
                        }

                        string? parent = Path.GetDirectoryName(fullDest);
                        if (!string.IsNullOrEmpty(parent))
                            Directory.CreateDirectory(parent);

                        entry.ExtractToFile(fullDest, overwrite: true);
                    }
                }

                string candidateDb = Path.Combine(tempDir, "library.db");
                if (!File.Exists(candidateDb))
                    return false;

                // Validar integridad y esquema mínimo antes de tocar la base de datos activa
                if (!ValidateSqliteBackup(candidateDb))
                    return false;

                string? dbDir = Path.GetDirectoryName(databasePath);
                if (!string.IsNullOrEmpty(dbDir))
                    Directory.CreateDirectory(dbDir);

                SqliteConnection.ClearAllPools();
                await Task.Delay(120, cancellationToken);

                if (File.Exists(databasePath))
                {
                    backupBeforeRestore = databasePath + ".pre_restore.bak";
                    File.Copy(databasePath, backupBeforeRestore, overwrite: true);
                }

                try
                {
                    TryDeleteFile(databasePath + "-wal");
                    TryDeleteFile(databasePath + "-shm");
                    File.Copy(candidateDb, databasePath, overwrite: true);
                }
                catch
                {
                    if (backupBeforeRestore != null && File.Exists(backupBeforeRestore))
                    {
                        try { File.Copy(backupBeforeRestore, databasePath, overwrite: true); } catch { }
                    }
                    return false;
                }

                string coversSrc = Path.Combine(tempDir, "Covers");
                if (!string.IsNullOrWhiteSpace(coversPath) && Directory.Exists(coversSrc))
                {
                    Directory.CreateDirectory(coversPath);
                    string coversRootWithSep = Path.GetFullPath(coversPath)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;

                    foreach (string file in Directory.GetFiles(coversSrc, "*.*", SearchOption.AllDirectories))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string relative = Path.GetRelativePath(coversSrc, file);
                        string dest = Path.GetFullPath(Path.Combine(coversPath, relative));
                        if (!dest.StartsWith(coversRootWithSep, StringComparison.OrdinalIgnoreCase))
                            continue;

                        string? destParent = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(destParent))
                            Directory.CreateDirectory(destParent);

                        File.Copy(file, dest, overwrite: true);
                    }
                }

                if (backupBeforeRestore != null)
                    TryDeleteFile(backupBeforeRestore);

                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (backupBeforeRestore != null && File.Exists(backupBeforeRestore))
                    TryDeleteFile(backupBeforeRestore);
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }, cancellationToken);
    }

    private static bool ValidateSqliteBackup(string dbPath)
    {
        try
        {
            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadOnly
            };
            using var conn = new SqliteConnection(builder.ToString());
            conn.Open();

            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = "PRAGMA quick_check;";
                string? result = checkCmd.ExecuteScalar()?.ToString();
                if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            using (var schemaCmd = conn.CreateCommand())
            {
                schemaCmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Books';";
                long count = Convert.ToInt64(schemaCmd.ExecuteScalar() ?? 0L);
                if (count < 1)
                    return false;
            }

            SqliteConnection.ClearPool(conn);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
