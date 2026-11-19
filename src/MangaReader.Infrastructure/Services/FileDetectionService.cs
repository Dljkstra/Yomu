using System.IO.Compression;
using System.Security.Cryptography;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;

namespace MangaReader.Infrastructure.Services;

public class FileDetectionService : IFileDetectionService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".avif"
    };

    /// <summary>
    /// Formatos de documento/libro que se indexan AUTOMÁTICAMENTE (escáner de carpetas y
    /// watcher). Excluye imágenes sueltas: solo PDF, EPUB y contenedores de cómic.
    /// </summary>
    public static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cbz", ".cbr", ".cb7", ".epub", ".pdf", ".zip", ".rar", ".7z"
    };

    /// <summary>
    /// Todas las extensiones que <see cref="DetectFileAsync"/> sabe inspeccionar, incluidas
    /// imágenes sueltas. Estas solo se aceptan al abrir un archivo MANUALMENTE (diálogo
    /// "Abrir"), nunca durante el escaneo automático (ver <see cref="DocumentExtensions"/>).
    /// </summary>
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cbz", ".cbr", ".cb7", ".epub", ".pdf", ".zip", ".rar", ".7z",
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    public async Task<DetectionResult> DetectFileAsync(string filePath)
    {
        var result = new DetectionResult();

        if (Directory.Exists(filePath))
        {
            return DetectDirectory(filePath);
        }

        if (!File.Exists(filePath))
        {
            result.ErrorMessage = "El archivo no existe en la ruta especificada.";
            return result;
        }

        // Filtro rápido por extensión: descartar de inmediato binarios, ejecutables, isos, etc.
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext) || !SupportedExtensions.Contains(ext))
        {
            result.ErrorMessage = "Extensión de archivo no compatible.";
            return result;
        }

        try
        {
            byte[] header = new byte[16];
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int read = await stream.ReadAsync(header.AsMemory(0, header.Length));
                if (read < 4)
                {
                    result.ErrorMessage = "El archivo es demasiado pequeño o está dañado.";
                    return result;
                }
            }

            // 1. PDF: %PDF- (0x25 0x50 0x44 0x46)
            if (header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46)
            {
                result.Format = FormatType.Pdf;
                bool isLikelyBook = filePath.Contains("libro", StringComparison.OrdinalIgnoreCase) ||
                                    filePath.Contains("book", StringComparison.OrdinalIgnoreCase) ||
                                    filePath.Contains("novel", StringComparison.OrdinalIgnoreCase);
                result.SuggestedContentType = isLikelyBook ? ContentType.Book : ContentType.Manga;
                result.RealMimeType = "application/pdf";
                result.IsValidArchive = false;
                return result;
            }

            // 2. Imagen individual (JPEG, PNG, WEBP, GIF, BMP)
            if (IsImageHeader(header, out var mimeType))
            {
                result.Format = FormatType.SingleImage;
                result.SuggestedContentType = ContentType.Manga;
                result.RealMimeType = mimeType;
                result.HasImages = true;
                return result;
            }

            // 3. ZIP / CBZ / EPUB: PK\x03\x04 (0x50 0x4B 0x03 0x04)
            if (header[0] == 0x50 && header[1] == 0x4B && (header[2] == 0x03 || header[2] == 0x05 || header[2] == 0x07))
            {
                return InspectZipContainer(filePath);
            }

            // 4. RAR / CBR: Rar!\x1A\x07 (0x52 0x61 0x72 0x21 0x1A 0x07)
            if (header[0] == 0x52 && header[1] == 0x61 && header[2] == 0x72 && header[3] == 0x21 && header[4] == 0x1A && header[5] == 0x07)
            {
                return InspectRarContainer(filePath);
            }

            // 5. 7Z / CB7: 7z\xBC\xAF\x27\x1C (0x37 0x7A 0xBC 0xAF 0x27 0x1C)
            if (header[0] == 0x37 && header[1] == 0x7A && header[2] == 0xBC && header[3] == 0xAF && header[4] == 0x27 && header[5] == 0x1C)
            {
                return Inspect7zContainer(filePath);
            }

            result.ErrorMessage = "Formato de archivo no reconocido o no compatible.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Error al inspeccionar archivo: {ex.Message}";
            return result;
        }
    }

    private static DetectionResult DetectDirectory(string directoryPath)
    {
        var result = new DetectionResult();
        try
        {
            var files = Directory.EnumerateFiles(directoryPath, "*.*", SearchOption.TopDirectoryOnly);
            int imageCount = files.Count(f => ImageExtensions.Contains(Path.GetExtension(f)));

            if (imageCount > 0)
            {
                result.Format = FormatType.ImageFolder;
                result.SuggestedContentType = ContentType.Manga;
                result.HasImages = true;
                result.IsValidArchive = true;
                return result;
            }

            result.ErrorMessage = "La carpeta no contiene imágenes compatibles.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Error al leer la carpeta: {ex.Message}";
            return result;
        }
    }

    private static DetectionResult InspectZipContainer(string filePath)
    {
        var result = new DetectionResult();
        try
        {
            using var archive = ZipFile.OpenRead(filePath);
            result.IsValidArchive = true;

            // Verificar si es EPUB
            var mimeEntry = archive.GetEntry("mimetype");
            if (mimeEntry != null)
            {
                using var reader = new StreamReader(mimeEntry.Open());
                var text = reader.ReadToEnd().Trim();
                if (text.Equals("application/epub+zip", StringComparison.OrdinalIgnoreCase))
                {
                    result.Format = FormatType.Epub;
                    result.SuggestedContentType = ContentType.Book;
                    result.HasEpubStructure = true;
                    result.RealMimeType = "application/epub+zip";
                    return result;
                }
            }

            // Otra comprobación de EPUB estándar
            if (archive.GetEntry("META-INF/container.xml") != null)
            {
                result.Format = FormatType.Epub;
                result.SuggestedContentType = ContentType.Book;
                result.HasEpubStructure = true;
                result.RealMimeType = "application/epub+zip";
                return result;
            }

            // Si contiene imágenes, es un CBZ / Cómic
            int imageCount = 0;
            foreach (var entry in archive.Entries)
            {
                // Seguridad básica anti-path traversal
                if (entry.FullName.Contains("..")) continue;

                var ext = Path.GetExtension(entry.FullName);
                if (ImageExtensions.Contains(ext))
                {
                    imageCount++;
                    if (imageCount >= 1) break;
                }
            }

            if (imageCount > 0)
            {
                result.Format = FormatType.Cbz;
                result.SuggestedContentType = ContentType.Manga;
                result.HasImages = true;
                result.RealMimeType = "application/vnd.comicbook+zip";
                return result;
            }

            result.ErrorMessage = "El archivo ZIP no contiene páginas de cómic ni estructura EPUB.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Archivo ZIP no válido o dañado: {ex.Message}";
            return result;
        }
    }

    private static DetectionResult InspectRarContainer(string filePath)
    {
        var result = new DetectionResult();
        try
        {
            using var archive = RarArchive.OpenArchive(filePath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            result.IsValidArchive = true;

            int imageCount = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.IsDirectory) continue;
                var ext = Path.GetExtension(entry.Key ?? "");
                if (ImageExtensions.Contains(ext))
                {
                    imageCount++;
                    break;
                }
            }

            if (imageCount > 0)
            {
                result.Format = FormatType.Cbr;
                result.SuggestedContentType = ContentType.Manga;
                result.HasImages = true;
                result.RealMimeType = "application/vnd.comicbook-rar";
                return result;
            }

            result.ErrorMessage = "El archivo RAR no contiene imágenes de cómic.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Archivo RAR dañado o protegido con contraseña: {ex.Message}";
            return result;
        }
    }

    private static DetectionResult Inspect7zContainer(string filePath)
    {
        var result = new DetectionResult();
        try
        {
            using var archive = SevenZipArchive.OpenArchive(filePath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            result.IsValidArchive = true;

            int imageCount = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.IsDirectory) continue;
                var ext = Path.GetExtension(entry.Key ?? "");
                if (ImageExtensions.Contains(ext))
                {
                    imageCount++;
                    break;
                }
            }

            if (imageCount > 0)
            {
                result.Format = FormatType.Cb7;
                result.SuggestedContentType = ContentType.Manga;
                result.HasImages = true;
                result.RealMimeType = "application/x-7z-compressed";
                return result;
            }

            result.ErrorMessage = "El archivo 7z no contiene imágenes de cómic.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Archivo 7z no válido o no legible: {ex.Message}";
            return result;
        }
    }

    private static bool IsImageHeader(byte[] header, out string mimeType)
    {
        mimeType = "application/octet-stream";

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            mimeType = "image/jpeg";
            return true;
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
        {
            mimeType = "image/png";
            return true;
        }

        // GIF: 47 49 46 38
        if (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38)
        {
            mimeType = "image/gif";
            return true;
        }

        // WEBP: RIFF....WEBP (header[0..3] == 'RIFF' && header[8..11] == 'WEBP')
        if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header.Length >= 12 && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            mimeType = "image/webp";
            return true;
        }

        // BMP: BM (0x42 0x4D)
        if (header[0] == 0x42 && header[1] == 0x4D)
        {
            mimeType = "image/bmp";
            return true;
        }

        return false;
    }

    public Task<bool> IsExcludedAsync(string path)
    {
        // El servicio de base de datos verificará los patrones persistidos
        return Task.FromResult(false);
    }

    public string ComputeQuickHash(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            if (!fileInfo.Exists) return string.Empty;

            long size = fileInfo.Length;
            DateTime lastWrite = fileInfo.LastWriteTimeUtc;

            // Para archivos grandes, calculamos el hash rápido del encabezado (primeros 64KB) + tamaño + fecha
            byte[] buffer = new byte[Math.Min(65536, size)];
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                stream.ReadExactly(buffer, 0, buffer.Length);
            }

            using var sha = SHA256.Create();
            byte[] hashBytes = sha.ComputeHash(buffer);
            string hexHash = Convert.ToHexString(hashBytes)[..16];

            return $"{size}_{lastWrite.Ticks}_{hexHash}";
        }
        catch
        {
            return $"{Path.GetFileName(filePath).GetHashCode():X8}";
        }
    }
}
