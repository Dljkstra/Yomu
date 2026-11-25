using System.IO.Compression;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using VersOne.Epub;

namespace MangaReader.Infrastructure.Services;

public class CoverService : ICoverService
{
    private readonly string _coversDirectory;
    private readonly SemaphoreSlim _semaphore;
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"
    };

    private readonly IPdfRendererService? _pdfRenderer;

    public CoverService(string? customCoversDir = null, int maxConcurrentTasks = 4, IPdfRendererService? pdfRenderer = null)
    {
        _pdfRenderer = pdfRenderer;
        if (string.IsNullOrWhiteSpace(customCoversDir))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _coversDirectory = Path.Combine(appData, "MangaEpubReader", "Covers");
        }
        else
        {
            _coversDirectory = customCoversDir;
        }

        Directory.CreateDirectory(_coversDirectory);
        _semaphore = new SemaphoreSlim(maxConcurrentTasks, maxConcurrentTasks);
    }

    public async Task<string?> GetOrCreateCoverAsync(Book book, CancellationToken cancellationToken = default)
    {
        // 0. Los SVG generados por versiones antiguas no los renderiza WinUI: invalidar
        if (book.CoverPath != null && book.CoverPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            book.CoverPath = null;
        }

        // 1. Si ya tiene una portada existente en disco, devolverla
        if (!string.IsNullOrEmpty(book.CoverPath) && File.Exists(book.CoverPath))
        {
            return book.CoverPath;
        }

        // Comprobar si ya existe en la carpeta de portadas bajo su ID
        string cachedPath = Path.Combine(_coversDirectory, $"{book.Id}.jpg");
        if (File.Exists(cachedPath))
        {
            book.CoverPath = cachedPath;
            return cachedPath;
        }

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(cachedPath))
            {
                book.CoverPath = cachedPath;
                return cachedPath;
            }
            if (!File.Exists(book.FilePath) && !Directory.Exists(book.FilePath)) return null;

            byte[]? coverBytes = null;

            switch (book.Format)
            {
                case FormatType.Epub:
                    coverBytes = await ExtractEpubCoverBytesAsync(book.FilePath);
                    break;
                case FormatType.Cbz:
                    coverBytes = await ExtractZipCoverBytesAsync(book.FilePath);
                    break;
                case FormatType.Cbr:
                    coverBytes = await Task.Run(() => ExtractRarCoverBytes(book.FilePath), cancellationToken);
                    break;
                case FormatType.Cb7:
                    coverBytes = await Task.Run(() => Extract7zCoverBytes(book.FilePath), cancellationToken);
                    break;
                case FormatType.ImageFolder:
                    coverBytes = await ExtractFolderCoverBytesAsync(book.FilePath);
                    break;
                case FormatType.SingleImage:
                    coverBytes = await File.ReadAllBytesAsync(book.FilePath, cancellationToken);
                    break;
                case FormatType.Pdf:
                    if (_pdfRenderer != null)
                    {
                        // Algunas portadas son páginas legales: probar las 3 primeras
                        for (int p = 0; p < 3 && (coverBytes == null || coverBytes.Length == 0); p++)
                        {
                            coverBytes = await _pdfRenderer.RenderPageBytesAsync(book.FilePath, p, targetWidth: 400, cancellationToken);
                        }
                    }
                    break;
            }

            if (coverBytes != null && coverBytes.Length > 0)
            {
                await File.WriteAllBytesAsync(cachedPath, coverBytes, cancellationToken);
                book.CoverPath = cachedPath;
                return cachedPath;
            }

            // Sin portada extraíble: la UI muestra un placeholder y, si hay internet,
            // OnlineCoverSearchService la buscará en línea.
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<string> SetCustomCoverAsync(string bookId, string sourceImagePath)
    {
        string destPath = Path.Combine(_coversDirectory, $"{bookId}_custom{Path.GetExtension(sourceImagePath)}");
        await using (var source = File.OpenRead(sourceImagePath))
        await using (var dest = File.Create(destPath))
        {
            await source.CopyToAsync(dest);
        }
        return destPath;
    }

    public Task ClearCoverCacheAsync()
    {
        if (Directory.Exists(_coversDirectory))
        {
            var files = Directory.GetFiles(_coversDirectory);
            foreach (var file in files)
            {
                try { File.Delete(file); } catch { /* ignore */ }
            }
        }
        return Task.CompletedTask;
    }

    public async Task<string?> SaveCoverBytesAsync(Book book, byte[] imageBytes, CancellationToken cancellationToken = default)
    {
        // Validación mínima: descartar respuestas vacías o corruptas
        if (imageBytes == null || imageBytes.Length < 2048) return null;
        if (!LooksLikeImage(imageBytes)) return null;

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            string cachedPath = Path.Combine(_coversDirectory, $"{book.Id}.jpg");
            await File.WriteAllBytesAsync(cachedPath, imageBytes, cancellationToken);
            book.CoverPath = cachedPath;
            return cachedPath;
        }
        catch
        {
            return null;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private static bool LooksLikeImage(byte[] bytes)
    {
        if (bytes.Length < 12) return false;
        // JPEG
        if (bytes[0] == 0xFF && bytes[1] == 0xD8) return true;
        // PNG
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true;
        // GIF
        if (bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F') return true;
        // BMP
        if (bytes[0] == 'B' && bytes[1] == 'M') return true;
        // WEBP (RIFF....WEBP)
        if (bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' &&
            bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P') return true;
        return false;
    }

    /// <summary>
    /// Prioridad de nombres de archivo como portada: cover > folder > 000 > contiene "cover" > resto.
    /// </summary>
    private static int CoverNameRank(string fullName)
    {
        var name = Path.GetFileNameWithoutExtension(fullName).ToLowerInvariant();
        if (name == "cover") return 0;
        if (name == "folder") return 1;
        if (name == "000" || name == "0000" || name == "00000") return 2;
        if (name.Contains("cover") || name.Contains("portada")) return 3;
        return 4;
    }

    /// <summary>
    /// Lee ComicInfo.xml (estándar ComicRack) y devuelve la entrada marcada como CoverImage, si existe.
    /// </summary>
    private static string? ReadComicInfoCoverEntry(Func<string?, Stream?> openEntry)
    {
        try
        {
            using var stream = openEntry("ComicInfo.xml");
            if (stream == null) return null;
            var doc = System.Xml.Linq.XDocument.Load(stream);
            var value = doc.Root?.Element("CoverImage")?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static bool EntryMatchesCoverName(string entryFullName, string coverName)
    {
        return string.Equals(entryFullName, coverName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(entryFullName), coverName, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<byte[]?> ExtractEpubCoverBytesAsync(string epubPath)
    {
        try
        {
            var book = await EpubReader.ReadBookAsync(epubPath);
            return book.CoverImage;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<byte[]?> ExtractZipCoverBytesAsync(string zipPath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var imageEntries = archive.Entries
                .Where(e => !e.FullName.Contains("..") && ImageExtensions.Contains(Path.GetExtension(e.FullName)))
                .ToList();

            if (imageEntries.Count == 0) return null;

            // 1. ComicInfo.xml dice cuál es la portada real
            var coverName = ReadComicInfoCoverEntry(name =>
                archive.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase))?.Open());

            // 2. Heurística de nombres + orden natural
            var target = (coverName != null ? imageEntries.FirstOrDefault(e => EntryMatchesCoverName(e.FullName, coverName)) : null)
                ?? imageEntries
                    .OrderBy(e => CoverNameRank(e.FullName))
                    .ThenBy(e => e.FullName, NaturalSortComparer.Instance)
                    .First();

            await using var stream = target.Open();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? ExtractRarCoverBytes(string rarPath)
    {
        try
        {
            using var archive = RarArchive.OpenArchive(rarPath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            var entries = archive.Entries.Where(e => !e.IsDirectory).ToList();
            var imageEntries = entries
                .Where(e => ImageExtensions.Contains(Path.GetExtension(e.Key ?? "")))
                .ToList();

            if (imageEntries.Count == 0) return null;

            var coverName = ReadComicInfoCoverEntry(name =>
                entries.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase))?.OpenEntryStream());

            var target = (coverName != null ? imageEntries.FirstOrDefault(e => EntryMatchesCoverName(e.Key ?? "", coverName)) : null)
                ?? imageEntries
                    .OrderBy(e => CoverNameRank(e.Key ?? ""))
                    .ThenBy(e => e.Key, NaturalSortComparer.Instance)
                    .First();

            using var stream = target.OpenEntryStream();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? Extract7zCoverBytes(string sevenZipPath)
    {
        try
        {
            using var archive = SevenZipArchive.OpenArchive(sevenZipPath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            var entries = archive.Entries.Where(e => !e.IsDirectory).ToList();
            var imageEntries = entries
                .Where(e => ImageExtensions.Contains(Path.GetExtension(e.Key ?? "")))
                .ToList();

            if (imageEntries.Count == 0) return null;

            var coverName = ReadComicInfoCoverEntry(name =>
                entries.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase))?.OpenEntryStream());

            var target = (coverName != null ? imageEntries.FirstOrDefault(e => EntryMatchesCoverName(e.Key ?? "", coverName)) : null)
                ?? imageEntries
                    .OrderBy(e => CoverNameRank(e.Key ?? ""))
                    .ThenBy(e => e.Key, NaturalSortComparer.Instance)
                    .First();

            using var stream = target.OpenEntryStream();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<byte[]?> ExtractFolderCoverBytesAsync(string folderPath)
    {
        try
        {
            var files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f)))
                .ToList();

            if (files.Count == 0) return null;

            // ComicInfo.xml también puede acompañar a carpetas de imágenes
            string comicInfoPath = files.Concat(new[] { Path.Combine(folderPath, "ComicInfo.xml") })
                .FirstOrDefault(f => string.Equals(Path.GetFileName(f), "ComicInfo.xml", StringComparison.OrdinalIgnoreCase))
                ?? Path.Combine(folderPath, "ComicInfo.xml");

            string? coverName = File.Exists(comicInfoPath)
                ? ReadComicInfoCoverEntryFromPath(comicInfoPath)
                : null;

            var target = (coverName != null
                    ? files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), coverName, StringComparison.OrdinalIgnoreCase))
                    : null)
                ?? files
                    .OrderBy(CoverNameRank)
                    .ThenBy(f => f, NaturalSortComparer.Instance)
                    .First();

            return await File.ReadAllBytesAsync(target);
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadComicInfoCoverEntryFromPath(string path)
    {
        return ReadComicInfoCoverEntry(_ => File.OpenRead(path));
    }
}
