using System.IO.Compression;
using System.Xml.Serialization;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Readers;
using VersOne.Epub;

namespace MangaReader.Infrastructure.Services;

public class FolderScannerService : IFolderScannerService
{
    private readonly IBookRepository _bookRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IFileDetectionService _detectionService;
    private readonly ICoverService _coverService;

    public FolderScannerService(
        IBookRepository bookRepository,
        ISettingsRepository settingsRepository,
        IFileDetectionService detectionService,
        ICoverService coverService)
    {
        _bookRepository = bookRepository;
        _settingsRepository = settingsRepository;
        _detectionService = detectionService;
        _coverService = coverService;
    }

    // Unica fuente de verdad: solo documentos (PDF/EPUB/cómics). Las imágenes sueltas
    // no se indexan durante el escaneo (ver FileDetectionService.DocumentExtensions).
    private static readonly HashSet<string> ScannerSupportedExtensions = FileDetectionService.DocumentExtensions;

    private static readonly string[] IgnoredDirectories = new[]
    {
        "$recycle.bin", "system volume information", "appdata", "node_modules",
        ".git", ".vs", ".idea", ".vscode", "windows", "program files", "temp", "tmp"
    };

    // XmlSerializer genera ensamblados dinámicos: se reutiliza la misma instancia (es thread-safe)
    private static readonly XmlSerializer ComicInfoSerializer = new(typeof(ComicInfo));

    // Mismo criterio de imagen que el motor de lectura para que TotalPages coincida
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".avif"
    };

    public async Task ScanFolderAsync(
        string folderPath,
        bool recursive,
        IProgress<ScanProgressReport>? progress = null,
        CancellationToken cancellationToken = default,
        ContentType? targetContentType = null)
    {
        if (!Directory.Exists(folderPath)) return;

        var exclusions = await _settingsRepository.GetExcludedPatternsAsync();
        var report = new ScanProgressReport();
        var candidates = new List<string>();

        // Precarga masiva de rutas ya indexadas: evita una consulta SQLite por archivo
        var knownPaths = await _bookRepository.GetAllFilePathsAsync();

        await Task.Run(() =>
        {
            try
            {
                var enumOptions = new EnumerationOptions
                {
                    RecurseSubdirectories = recursive,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden
                };
                // MaxRecursionDepth solo es válido con RecurseSubdirectories=true; asignarlo
                // en otro caso lanza ArgumentOutOfRangeException (y el escaneo no importaba nada).
                if (recursive) enumOptions.MaxRecursionDepth = 8;

                var files = Directory.EnumerateFiles(folderPath, "*.*", enumOptions);
                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // 1. Descartar archivos temporales o incompletos
                    if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                        file.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
                        file.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
                        file.EndsWith(".download", StringComparison.OrdinalIgnoreCase))
                    {
                        report.FilesSkipped++;
                        continue;
                    }

                    // 2. Comprobar extensión soportada
                    var ext = Path.GetExtension(file);
                    if (string.IsNullOrEmpty(ext) || !ScannerSupportedExtensions.Contains(ext))
                    {
                        report.FilesSkipped++;
                        continue;
                    }

                    // 3. Comprobar si está en carpetas del sistema / ignoradas
                    if (ContainsIgnoredDirectory(file))
                    {
                        report.FilesSkipped++;
                        continue;
                    }

                    // 4. Comprobar patrones de exclusión del usuario
                    if (IsExcluded(file, exclusions))
                    {
                        report.FilesSkipped++;
                        continue;
                    }

                    // 5. Si ya está indexado por ruta, evitar I/O extra de FileInfo/tamaño
                    if (knownPaths.Contains(file))
                    {
                        report.FilesProcessed++;
                        report.FilesSkipped++;
                        continue;
                    }

                    // 6. Comprobar tamaño para archivos genéricos comprimidos (.zip, .rar, .7z > 1.5 GB se ignoran por ser instaladores/juegos)
                    if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".rar", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".7z", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var info = new FileInfo(file);
                            if (info.Length > 1500L * 1024 * 1024)
                            {
                                report.FilesSkipped++;
                                continue;
                            }
                        }
                        catch
                        {
                            continue;
                        }
                    }

                    candidates.Add(file);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Omitir carpetas con permisos restringidos
            }
        }, cancellationToken);

        report.FilesDiscovered = candidates.Count;
        progress?.Report(report);

        // Limitar la frecuencia de reportes a la UI: con miles de archivos, publicar por
        // cada uno saturaría la cola del hilo de interfaz y volvería a producir lag.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void ReportThrottled()
        {
            if (clock.ElapsedMilliseconds >= 150)
            {
                progress?.Report(report);
                clock.Restart();
            }
        }

        foreach (var file in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            report.CurrentFilePath = file;
            report.FilesProcessed++;

            // Verificar si ya existe por ruta (HashSet precargado) para evitar I/O redundante
            if (knownPaths.Contains(file))
            {
                report.FilesSkipped++;
                ReportThrottled();
                continue;
            }

            // Detección real con inspección rápida
            var detection = await _detectionService.DetectFileAsync(file);
            if (detection.Format == FormatType.Unknown)
            {
                report.FilesSkipped++;
                ReportThrottled();
                continue;
            }

            string quickHash = _detectionService.ComputeQuickHash(file);
            var existingByHash = await _bookRepository.GetByQuickHashAsync(quickHash);
            if (existingByHash != null)
            {
                // Duplicado detectado por huella
                report.FilesSkipped++;
                ReportThrottled();
                continue;
            }

            var assignedContentType = targetContentType ?? detection.SuggestedContentType;
            if (!targetContentType.HasValue && detection.Format == FormatType.Pdf)
            {
                if (file.Contains("Libro", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains("Book", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains("Novel", StringComparison.OrdinalIgnoreCase))
                {
                    assignedContentType = ContentType.Book;
                }
            }

            var fileInfo = new FileInfo(file);
            var book = new Book
            {
                FilePath = file,
                FileName = fileInfo.Name,
                FileSize = fileInfo.Length,
                DateAdded = DateTime.UtcNow,
                Format = detection.Format,
                ContentType = assignedContentType,
                Title = Path.GetFileNameWithoutExtension(fileInfo.Name),
                QuickHash = quickHash
            };

            // Extracción de metadatos según formato
            await PopulateMetadataAsync(book);

            // Generación de portada
            await _coverService.GetOrCreateCoverAsync(book, cancellationToken);

            await _bookRepository.AddAsync(book);
            knownPaths.Add(file);
            report.FilesAdded++;
            ReportThrottled();
        }

        report.IsCompleted = true;
        progress?.Report(report);
    }

    private static int CountArchiveImageEntries(string path, FormatType format)
    {
        try
        {
            IArchive archive = format == FormatType.Cbr
                ? (IArchive)RarArchive.OpenArchive(path, ReaderOptions.ForFilePath)
                : SevenZipArchive.OpenArchive(path, ReaderOptions.ForFilePath);
            using (archive)
            {
                return archive.Entries.Count(e =>
                    !e.IsDirectory &&
                    !(e.Key?.Contains("..") ?? true) &&
                    ImageExtensions.Contains(Path.GetExtension(e.Key ?? string.Empty)));
            }
        }
        catch
        {
            // Archivo protegido con contraseña o dañado: dejar TotalPages por defecto
            return 0;
        }
    }

    private static bool ContainsIgnoredDirectory(string path)
    {
        // Se compara por segmento de carpeta: "temp" no debe descartar "C:\Biblioteca\temporadas"
        var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, Path.VolumeSeparatorChar);

        for (int i = 0; i < segments.Length - 1; i++) // el último segmento es el archivo, no una carpeta
        {
            var segment = segments[i];
            foreach (var ignored in IgnoredDirectories)
            {
                // coincidencia exacta del segmento, o parcial solo para nombres con espacio ("program files")
                if (segment.Equals(ignored, StringComparison.OrdinalIgnoreCase) ||
                    (ignored.Contains(' ') && segment.IndexOf(ignored, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public async Task ScanAllWatchedFoldersAsync(
        IProgress<ScanProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var watchedFolders = await _settingsRepository.GetWatchedFoldersAsync();
        foreach (var folder in watchedFolders.Where(f => !f.IsPaused))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ScanFolderAsync(folder.Path, folder.Recursive, progress, cancellationToken);

            folder.LastScanned = DateTime.UtcNow;
            await _settingsRepository.UpdateWatchedFolderAsync(folder);
        }
    }

    private static bool IsExcluded(string path, List<ExcludedPattern> exclusions)
    {
        string fileName = Path.GetFileName(path);
        string extension = Path.GetExtension(path);

        foreach (var exc in exclusions)
        {
            if (exc.Type == ExclusionType.Folder && path.StartsWith(exc.Pattern, StringComparison.OrdinalIgnoreCase))
                return true;
            if (exc.Type == ExclusionType.File && path.Equals(exc.Pattern, StringComparison.OrdinalIgnoreCase))
                return true;
            if (exc.Type == ExclusionType.Extension && extension.Equals(exc.Pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public async Task PopulateMetadataAsync(Book book, CancellationToken cancellationToken = default)
    {
        try
        {
            if (book.Format == FormatType.Epub)
            {
                var epub = await EpubReader.ReadBookAsync(book.FilePath);
                if (!string.IsNullOrWhiteSpace(epub.Title)) book.Title = epub.Title;
                if (!string.IsNullOrWhiteSpace(epub.Author)) book.Author = epub.Author;
                if (!string.IsNullOrWhiteSpace(epub.Description)) book.Description = epub.Description;
                book.TotalPages = epub.ReadingOrder?.Count ?? 1;
            }
            else if (book.Format == FormatType.Cbz)
            {
                await Task.Run(() =>
                {
                    using var archive = ZipFile.OpenRead(book.FilePath);
                    var comicInfoEntry = archive.GetEntry("ComicInfo.xml");
                    if (comicInfoEntry != null)
                    {
                        using var stream = comicInfoEntry.Open();
                        if (ComicInfoSerializer.Deserialize(stream) is ComicInfo ci)
                        {
                            if (!string.IsNullOrWhiteSpace(ci.Title)) book.Title = ci.Title;
                            if (!string.IsNullOrWhiteSpace(ci.Series)) book.Series = ci.Series;
                            if (!string.IsNullOrWhiteSpace(ci.Writer)) book.Author = ci.Writer;
                            if (!string.IsNullOrWhiteSpace(ci.Penciller)) book.Artist = ci.Penciller;
                            if (!string.IsNullOrWhiteSpace(ci.Publisher)) book.Publisher = ci.Publisher;
                            if (!string.IsNullOrWhiteSpace(ci.Genre)) book.Genre = ci.Genre;
                            if (!string.IsNullOrWhiteSpace(ci.Summary)) book.Description = ci.Summary;
                            if (ci.Volume.HasValue) book.Volume = ci.Volume;
                            if (double.TryParse(ci.Number, out var ch)) book.Chapter = ch;
                            if (ci.Manga?.Equals("YesAndRightToLeft", StringComparison.OrdinalIgnoreCase) == true)
                            {
                                book.ReadingDirection = ReadingDirection.RightToLeft;
                            }
                        }
                    }

                    // Contar páginas de imagen reales (mismo criterio que el motor de lectura)
                    int pageCount = archive.Entries.Count(e =>
                        !e.FullName.Contains("..") &&
                        ImageExtensions.Contains(Path.GetExtension(e.FullName)));

                    if (pageCount > 0) book.TotalPages = pageCount;
                }, cancellationToken);
            }
            else if (book.Format == FormatType.Cbr || book.Format == FormatType.Cb7)
            {
                // CBR/CB7: contar imágenes con SharpCompress (mismo criterio de imagen
                // que el lector) para que TotalPages sea correcto desde el escaneo y no
                // quede en 1 (lo que distorsionaría progreso y "completado").
                int pageCount = await Task.Run(() => CountArchiveImageEntries(book.FilePath, book.Format), cancellationToken);
                if (pageCount > 0) book.TotalPages = pageCount;
            }
            // PDF: el conteo exacto de páginas exige el decodificador del lector
            // (Windows.Data.Pdf, no disponible en Infrastructure); se persiste la
            // primera vez que se abre el archivo vía UpdateProgressAsync.
        }
        catch
        {
            // Mantener metadatos por defecto derivados del archivo
        }
    }
}
