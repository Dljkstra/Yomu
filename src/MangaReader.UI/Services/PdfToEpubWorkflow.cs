using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MangaReader.UI.Services;

/// <summary>
/// Flujo interactivo seguro y bilingüe para convertir un libro PDF a una copia EPUB 3 fluida.
/// </summary>
public static class PdfToEpubWorkflow
{
    private static int _isRunning;

    public static async Task RunInteractiveAsync(Book? sourceBook, XamlRoot? xamlRoot)
    {
        if (sourceBook == null || xamlRoot == null) return;
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0) return;

        try
        {
            await RunInteractiveCoreAsync(sourceBook, xamlRoot);
        }
        finally
        {
            Interlocked.Exchange(ref _isRunning, 0);
        }
    }

    public static async Task RunBatchAsync(IReadOnlyList<Book>? books, XamlRoot? xamlRoot)
    {
        if (books == null || xamlRoot == null) return;
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0) return;

        try
        {
            await RunBatchCoreAsync(books, xamlRoot);
        }
        finally
        {
            Interlocked.Exchange(ref _isRunning, 0);
        }
    }

    private static bool IsEncryptedPdfException(Exception ex)
    {
        return ex is UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException
            || ex.InnerException is UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException
            || (ex.Message?.Contains("contraseña", StringComparison.OrdinalIgnoreCase) ?? false)
            || (ex.Message?.Contains("password", StringComparison.OrdinalIgnoreCase) ?? false)
            || (ex.Message?.Contains("encrypted", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private static async Task RunInteractiveCoreAsync(Book sourceBook, XamlRoot xamlRoot)
    {
        bool isEs = AppServices.Loc.IsSpanish;

        if (sourceBook.Format != FormatType.Pdf || string.IsNullOrWhiteSpace(sourceBook.FilePath) || !File.Exists(sourceBook.FilePath))
        {
            await ShowMessageAsync(
                xamlRoot,
                isEs ? "Archivo no disponible" : "File unavailable",
                isEs ? "No se encontró el archivo PDF original en disco." : "The original PDF file could not be found on disk.");
            return;
        }

        PdfInspectionResult inspection;
        try
        {
            inspection = await AppServices.PdfToEpubConverter.InspectAsync(sourceBook.FilePath);
        }
        catch (Exception ex)
        {
            if (IsEncryptedPdfException(ex))
            {
                await ShowMessageAsync(
                    xamlRoot,
                    isEs ? "PDF protegido con contraseña" : "Password-protected PDF",
                    isEs
                        ? "Este PDF requiere una contraseña para abrirse y no puede convertirse a EPUB sin desbloquearlo primero. El archivo original permanece intacto."
                        : "This PDF is password-protected and cannot be converted to EPUB without unlocking it first. Your original file remains untouched.");
            }
            else
            {
                await ShowMessageAsync(
                    xamlRoot,
                    isEs ? "No se pudo analizar el PDF" : "Could not inspect PDF",
                    ex.Message);
            }
            return;
        }

        bool useOcr = false;

        if (!inspection.HasSelectableText)
        {
            if (!AppServices.OcrExtractor.IsAvailable)
            {
                await ShowMessageAsync(
                    xamlRoot,
                    isEs ? "PDF escaneado (solo imágenes)" : "Scanned PDF (images only)",
                    isEs
                        ? "Este PDF contiene páginas escaneadas sin texto seleccionable y el motor de Windows OCR no está disponible en este sistema. El PDF original se mantiene sin cambios."
                        : "This PDF contains scanned image pages without selectable text, and Windows OCR is not available on this system. Your original PDF remains untouched.");
                return;
            }
            useOcr = true;
        }

        string? cleanAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(sourceBook.Author)
            ?? inspection.DetectedAuthor;
        string initialRawTitle = !string.IsNullOrWhiteSpace(inspection.DetectedTitle)
            ? inspection.DetectedTitle!
            : sourceBook.Title;
        string cleanInitialTitle = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanDisplayTitle(initialRawTitle, cleanAuthor);
        if (string.IsNullOrWhiteSpace(cleanInitialTitle))
            cleanInitialTitle = Path.GetFileNameWithoutExtension(sourceBook.FilePath);

        var titleBox = new TextBox
        {
            Header = isEs ? "Título del libro" : "Book title",
            Text = cleanInitialTitle,
            PlaceholderText = isEs ? "Ej. El camino al Yo Superior" : "Book title"
        };
        var authorBox = new TextBox
        {
            Header = isEs ? "Autor" : "Author",
            Text = cleanAuthor ?? string.Empty,
            PlaceholderText = isEs ? "Opcional" : "Optional"
        };
        var languageCombo = new ComboBox
        {
            Header = isEs ? "Idioma del EPUB" : "EPUB language",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        languageCombo.Items.Add(new ComboBoxItem { Content = "Español (es)", Tag = "es" });
        languageCombo.Items.Add(new ComboBoxItem { Content = "English (en)", Tag = "en" });
        languageCombo.SelectedIndex = isEs ? 0 : 1;

        var autoOpenCheck = new CheckBox
        {
            Content = isEs ? "Abrir EPUB automáticamente al terminar" : "Open EPUB automatically when finished",
            IsChecked = false
        };

        var setupPanel = new StackPanel { Spacing = 10, MinWidth = 360 };
        if (useOcr)
        {
            setupPanel.Children.Add(new InfoBar
            {
                IsOpen = true,
                IsClosable = false,
                Severity = InfoBarSeverity.Informational,
                Title = isEs ? "PDF escaneado" : "Scanned PDF",
                Message = isEs
                    ? $"Se usará Windows OCR offline sobre {inspection.PageCount} páginas. El PDF original no se modificará."
                    : $"Offline Windows OCR will be used across {inspection.PageCount} pages. Your original PDF stays untouched."
            });
        }
        else if (inspection.IsComplexLayout)
        {
            setupPanel.Children.Add(new InfoBar
            {
                IsOpen = true,
                IsClosable = false,
                Severity = InfoBarSeverity.Informational,
                Title = isEs ? "Maquetación en columnas detectada" : "Multi-column layout detected",
                Message = isEs
                    ? "Se ordenará el texto por columnas automáticamente manteniendo intacto tu PDF original."
                    : "Columns will be reordered automatically while keeping your original PDF intact."
            });
        }

        setupPanel.Children.Add(titleBox);
        setupPanel.Children.Add(authorBox);
        setupPanel.Children.Add(languageCombo);
        setupPanel.Children.Add(autoOpenCheck);

        var setupDialog = new ContentDialog
        {
            Title = isEs ? "Convertir PDF a EPUB" : "Convert PDF to EPUB",
            Content = setupPanel,
            PrimaryButtonText = useOcr
                ? (isEs ? "Convertir con OCR" : "Convert with OCR")
                : (isEs ? "Crear copia EPUB" : "Create EPUB copy"),
            CloseButtonText = isEs ? "Cancelar" : "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        if (await setupDialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        string chosenTitle = string.IsNullOrWhiteSpace(titleBox.Text) ? cleanInitialTitle : titleBox.Text.Trim();
        string? chosenAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(authorBox.Text);
        string chosenLanguage = (languageCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? (isEs ? "es" : "en");
        bool openAutomatically = autoOpenCheck.IsChecked == true;

        string targetDir = ResolveWritableOutputDirectory(sourceBook.FilePath);
        using var cts = new CancellationTokenSource();

        var statusLabel = new TextBlock
        {
            Text = isEs ? "Preparando conversión sin conexión..." : "Preparing offline conversion...",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };
        var progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = Math.Max(1, inspection.PageCount),
            Value = 0,
            IsIndeterminate = false,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var panel = new StackPanel { Spacing = 6, MinWidth = 340 };
        panel.Children.Add(statusLabel);
        panel.Children.Add(progressBar);

        var progressDialog = new ContentDialog
        {
            Title = isEs ? "Creando versión EPUB..." : "Creating EPUB version...",
            Content = panel,
            CloseButtonText = isEs ? "Cancelar" : "Cancel",
            XamlRoot = xamlRoot
        };

        bool completedNormally = false;
        progressDialog.Closing += (s, args) =>
        {
            if (!completedNormally && !cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
        };

        var progressReporter = new Progress<PdfConversionProgress>(p =>
        {
            if (completedNormally) return;
            progressBar.Maximum = Math.Max(1, p.TotalPages);
            progressBar.Value = Math.Clamp(p.CurrentPage, 0, Math.Max(1, p.TotalPages));
            statusLabel.Text = p.Stage;
        });

        var options = new PdfConversionOptions
        {
            SourcePdfPath = sourceBook.FilePath,
            OutputDirectory = targetDir,
            TitleOverride = chosenTitle,
            AuthorOverride = chosenAuthor,
            HasExplicitAuthorOverride = true,
            CoverImagePath = sourceBook.CoverPath,
            Language = chosenLanguage,
            UseOcrFallbackIfScanned = useOcr
        };

        var dialogTask = progressDialog.ShowAsync().AsTask();
        PdfConversionResult? result = null;
        Exception? failure = null;

        try
        {
            result = await AppServices.PdfToEpubConverter.ConvertAsync(options, progressReporter, cts.Token);
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            completedNormally = true;
            try { progressDialog.Hide(); } catch { }
            try { await dialogTask; } catch { }
        }

        if (cts.IsCancellationRequested || failure is OperationCanceledException)
            return;

        if (failure != null || result == null)
        {
            if (failure != null && IsEncryptedPdfException(failure))
            {
                await ShowMessageAsync(
                    xamlRoot,
                    isEs ? "PDF protegido con contraseña" : "Password-protected PDF",
                    isEs
                        ? "Este PDF requiere una contraseña para abrirse y no puede convertirse a EPUB sin desbloquearlo primero. El archivo original permanece intacto."
                        : "This PDF is password-protected and cannot be converted to EPUB without unlocking it first. Your original file remains untouched.");
            }
            else
            {
                await ShowMessageAsync(
                    xamlRoot,
                    isEs ? "No se pudo convertir a EPUB" : "Could not convert to EPUB",
                    failure?.Message ?? (isEs ? "Error desconocido durante la conversión." : "Unknown conversion error."));
            }
            return;
        }

        // Registrar o actualizar el nuevo EPUB en la biblioteca de libros
        Book epubBook = await RegisterConvertedBookAsync(sourceBook, result, useExplicitResultAuthor: true);
        MainPage.Instance?.RequestRefreshLibraries();

        if (openAutomatically)
        {
            MainPage.Instance?.OpenConvertedEpub(epubBook);
            return;
        }

        var doneDialog = new ContentDialog
        {
            Title = isEs ? "Versión EPUB lista" : "EPUB version ready",
            Content = isEs
                ? $"Se creó «{Path.GetFileName(result.OutputEpubPath)}» ({result.ChapterCount} capítulos) y se añadió a tu Biblioteca de Libros.\nEl PDF original permanece intacto."
                : $"Created \"{Path.GetFileName(result.OutputEpubPath)}\" ({result.ChapterCount} chapters) and added it to your Book Library.\nYour original PDF remains untouched.",
            PrimaryButtonText = isEs ? "Abrir EPUB ahora" : "Open EPUB now",
            CloseButtonText = isEs ? "Cerrar" : "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        if (await doneDialog.ShowAsync() == ContentDialogResult.Primary)
        {
            MainPage.Instance?.OpenConvertedEpub(epubBook);
        }
    }

    private static async Task RunBatchCoreAsync(IReadOnlyList<Book> books, XamlRoot xamlRoot)
    {
        bool isEs = AppServices.Loc.IsSpanish;
        var pdfBooks = books
            .Where(b => b.Format == FormatType.Pdf && !string.IsNullOrWhiteSpace(b.FilePath) && File.Exists(b.FilePath))
            .ToList();

        if (pdfBooks.Count == 0)
        {
            await ShowMessageAsync(
                xamlRoot,
                isEs ? "Sin PDFs disponibles" : "No PDFs available",
                isEs ? "No se encontraron archivos PDF válidos para convertir en tu biblioteca." : "No valid PDF files were found to convert in your library.");
            return;
        }

        var existingBooks = await AppServices.BookRepository.GetAllAsync(ContentType.Book, includeHidden: true);
        var existingEpubTitles = new HashSet<string>(
            existingBooks
                .Where(b => b.Format == FormatType.Epub && !string.IsNullOrWhiteSpace(b.Title))
                .Select(b => MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanDisplayTitle(b.Title, b.Author)),
            StringComparer.OrdinalIgnoreCase);

        bool HasExistingEpub(Book pdf)
        {
            string? cleanAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(pdf.Author);
            string cleanTitle = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanDisplayTitle(pdf.Title, cleanAuthor);
            if (!string.IsNullOrWhiteSpace(cleanTitle) && existingEpubTitles.Contains(cleanTitle))
                return true;

            string safeName = MangaReader.Infrastructure.Services.PdfToEpubConverterService.SanitizeFileName(
                string.IsNullOrWhiteSpace(cleanTitle) ? Path.GetFileNameWithoutExtension(pdf.FilePath) : cleanTitle);

            string? dir = Path.GetDirectoryName(pdf.FilePath);
            if (!string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, safeName + ".epub")))
                return true;

            return File.Exists(Path.Combine(DataPaths.ConvertedBooksPath, safeName + ".epub"));
        }

        var skipExistingCheck = new CheckBox
        {
            Content = isEs ? "Omitir los que ya tienen versión EPUB" : "Skip PDFs that already have an EPUB version",
            IsChecked = true
        };

        var confirmPanel = new StackPanel { Spacing = 10, MinWidth = 360 };
        confirmPanel.Children.Add(new TextBlock
        {
            Text = isEs
                ? $"Se encontraron {pdfBooks.Count} libros PDF para convertir a EPUB 3 (100% offline).\n\n• Los PDFs originales permanecerán intactos.\n• Los PDFs escaneados sin texto o protegidos con contraseña se omitirán automáticamente."
                : $"Found {pdfBooks.Count} PDF books to convert to EPUB 3 (100% offline).\n\n• Original PDFs remain untouched.\n• Scanned image-only or password-protected PDFs will be skipped automatically.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13
        });
        confirmPanel.Children.Add(skipExistingCheck);

        var confirmDialog = new ContentDialog
        {
            Title = isEs ? "Conversión por lotes PDF → EPUB" : "Batch Convert PDF → EPUB",
            Content = confirmPanel,
            PrimaryButtonText = isEs ? "Iniciar conversión" : "Start conversion",
            CloseButtonText = isEs ? "Cancelar" : "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        if (await confirmDialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        bool skipExisting = skipExistingCheck.IsChecked == true;
        using var cts = new CancellationTokenSource();

        var statusLabel = new TextBlock
        {
            Text = isEs ? "Preparando cola de conversión..." : "Preparing conversion queue...",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };
        var progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = Math.Max(1, pdfBooks.Count),
            Value = 0,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var progressPanel = new StackPanel { Spacing = 6, MinWidth = 360 };
        progressPanel.Children.Add(statusLabel);
        progressPanel.Children.Add(progressBar);

        var progressDialog = new ContentDialog
        {
            Title = isEs ? "Convirtiendo PDFs a EPUB..." : "Converting PDFs to EPUB...",
            Content = progressPanel,
            CloseButtonText = isEs ? "Cancelar" : "Cancel",
            XamlRoot = xamlRoot
        };

        bool completedNormally = false;
        progressDialog.Closing += (_, _) =>
        {
            if (!completedNormally && !cts.IsCancellationRequested)
                cts.Cancel();
        };

        int converted = 0, skippedExisting = 0, skippedScanned = 0, failed = 0;
        var errorNotes = new List<string>();
        var dialogTask = progressDialog.ShowAsync().AsTask();

        try
        {
            for (int i = 0; i < pdfBooks.Count; i++)
            {
                if (cts.IsCancellationRequested) break;
                var pdf = pdfBooks[i];
                string displayName = string.IsNullOrWhiteSpace(pdf.Title) ? Path.GetFileNameWithoutExtension(pdf.FilePath) : pdf.Title;
                statusLabel.Text = isEs
                    ? $"Libro {i + 1} de {pdfBooks.Count}: {displayName}"
                    : $"Book {i + 1} of {pdfBooks.Count}: {displayName}";
                progressBar.Value = i;

                if (skipExisting && HasExistingEpub(pdf))
                {
                    skippedExisting++;
                    continue;
                }

                try
                {
                    var inspection = await AppServices.PdfToEpubConverter.InspectAsync(pdf.FilePath, cts.Token);
                    if (!inspection.HasSelectableText)
                    {
                        skippedScanned++;
                        continue;
                    }

                    string? cleanAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(pdf.Author)
                        ?? inspection.DetectedAuthor;
                    string rawTitle = !string.IsNullOrWhiteSpace(inspection.DetectedTitle) ? inspection.DetectedTitle! : pdf.Title;
                    string cleanTitle = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanDisplayTitle(rawTitle, cleanAuthor);

                    var options = new PdfConversionOptions
                    {
                        SourcePdfPath = pdf.FilePath,
                        OutputDirectory = ResolveWritableOutputDirectory(pdf.FilePath),
                        TitleOverride = string.IsNullOrWhiteSpace(cleanTitle) ? null : cleanTitle,
                        AuthorOverride = cleanAuthor,
                        HasExplicitAuthorOverride = false,
                        CoverImagePath = pdf.CoverPath,
                        Language = isEs ? "es" : "en",
                        UseOcrFallbackIfScanned = false
                    };

                    var res = await AppServices.PdfToEpubConverter.ConvertAsync(options, progress: null, cts.Token);
                    await RegisterConvertedBookAsync(pdf, res, useExplicitResultAuthor: false);
                    converted++;
                    if (!string.IsNullOrWhiteSpace(res.Title))
                        existingEpubTitles.Add(res.Title);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    failed++;
                    if (errorNotes.Count < 4)
                    {
                        string reason = IsEncryptedPdfException(ex)
                            ? (isEs ? "protegido con contraseña" : "password-protected")
                            : ex.Message;
                        errorNotes.Add($"• {displayName}: {reason}");
                    }
                }
            }

            progressBar.Value = pdfBooks.Count;
        }
        finally
        {
            completedNormally = true;
            try { progressDialog.Hide(); } catch { }
            try { await dialogTask; } catch { }
        }

        if (converted > 0)
            MainPage.Instance?.RequestRefreshLibraries();

        string summary = isEs
            ? $"• Convertidos: {converted}\n• Omitidos (ya tenían EPUB): {skippedExisting}\n• Omitidos (escaneados sin texto): {skippedScanned}\n• Con error o contraseña: {failed}"
            : $"• Converted: {converted}\n• Skipped (already had EPUB): {skippedExisting}\n• Skipped (scanned image-only): {skippedScanned}\n• Failed or password-protected: {failed}";

        if (cts.IsCancellationRequested)
        {
            summary = (isEs ? "Conversión detenida por el usuario.\n\n" : "Conversion stopped by user.\n\n") + summary;
        }

        if (errorNotes.Count > 0)
        {
            summary += "\n\n" + string.Join("\n", errorNotes);
        }

        await ShowMessageAsync(
            xamlRoot,
            isEs ? "Resumen de conversión por lotes" : "Batch conversion summary",
            summary);
    }

    private static async Task<Book> RegisterConvertedBookAsync(Book sourcePdf, PdfConversionResult result, bool useExplicitResultAuthor = false)
    {
        var fi = new FileInfo(result.OutputEpubPath);
        var existing = await AppServices.BookRepository.GetByPathAsync(result.OutputEpubPath);
        string? coverPath = sourcePdf.CoverPath;

        string? cleanSourceAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(sourcePdf.Author);
        string resolvedAuthor = useExplicitResultAuthor
            ? (result.Author ?? string.Empty)
            : (!string.IsNullOrWhiteSpace(cleanSourceAuthor) ? cleanSourceAuthor : (result.Author ?? string.Empty));

        if (existing != null)
        {
            existing.ContentType = ContentType.Book;
            existing.Format = FormatType.Epub;
            existing.Title = result.Title;
            if (useExplicitResultAuthor || !string.IsNullOrWhiteSpace(resolvedAuthor)) existing.Author = resolvedAuthor;
            if (!string.IsNullOrWhiteSpace(sourcePdf.Description)) existing.Description = sourcePdf.Description;
            if (!string.IsNullOrWhiteSpace(sourcePdf.CategoryId)) existing.CategoryId = sourcePdf.CategoryId;
            if (!string.IsNullOrWhiteSpace(coverPath) && File.Exists(coverPath))
            {
                existing.CoverPath = coverPath;
            }
            else if (string.IsNullOrWhiteSpace(existing.CoverPath) || !File.Exists(existing.CoverPath))
            {
                try { existing.CoverPath = await AppServices.CoverService.GetOrCreateCoverAsync(existing); } catch { }
            }
            existing.TotalPages = Math.Max(1, result.ChapterCount);
            existing.FileSize = fi.Exists ? fi.Length : 0;
            await AppServices.BookRepository.UpdateAsync(existing);
            return existing;
        }

        var book = new Book
        {
            FilePath = result.OutputEpubPath,
            FileName = fi.Name,
            FileSize = fi.Exists ? fi.Length : 0,
            DateAdded = DateTime.UtcNow,
            Format = FormatType.Epub,
            ContentType = ContentType.Book,
            Title = result.Title,
            Author = resolvedAuthor,
            Description = sourcePdf.Description,
            CategoryId = sourcePdf.CategoryId,
            CoverPath = (!string.IsNullOrWhiteSpace(coverPath) && File.Exists(coverPath)) ? coverPath : null,
            TotalPages = Math.Max(1, result.ChapterCount),
            QuickHash = AppServices.DetectionService.ComputeQuickHash(result.OutputEpubPath)
        };

        if (string.IsNullOrWhiteSpace(book.CoverPath))
        {
            try { book.CoverPath = await AppServices.CoverService.GetOrCreateCoverAsync(book); } catch { }
        }

        await AppServices.BookRepository.AddAsync(book);
        return book;
    }

    private static string ResolveWritableOutputDirectory(string sourcePdfPath)
    {
        string? dir = Path.GetDirectoryName(sourcePdfPath);
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            try
            {
                string probe = Path.Combine(dir, $".yomu_write_probe_{Guid.NewGuid():N}.tmp");
                using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
                return dir;
            }
            catch { }
        }

        return DataPaths.ConvertedBooksPath;
    }

    private static async Task ShowMessageAsync(XamlRoot xamlRoot, string title, string message)
    {
        bool isEs = AppServices.Loc.IsSpanish;
        var dlg = new ContentDialog
        {
            Title = title,
            Content = message,
            CloseButtonText = isEs ? "Entendido" : "OK",
            XamlRoot = xamlRoot
        };
        await dlg.ShowAsync();
    }
}
