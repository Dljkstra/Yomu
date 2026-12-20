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
            await ShowMessageAsync(
                xamlRoot,
                isEs ? "No se pudo analizar el PDF" : "Could not inspect PDF",
                ex.Message);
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
            await ShowMessageAsync(
                xamlRoot,
                isEs ? "No se pudo convertir a EPUB" : "Could not convert to EPUB",
                failure?.Message ?? (isEs ? "Error desconocido durante la conversión." : "Unknown conversion error."));
            return;
        }

        // Registrar o actualizar el nuevo EPUB en la biblioteca de libros
        Book epubBook = await RegisterConvertedBookAsync(sourceBook, result);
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

    private static async Task<Book> RegisterConvertedBookAsync(Book sourcePdf, PdfConversionResult result)
    {
        var fi = new FileInfo(result.OutputEpubPath);
        var existing = await AppServices.BookRepository.GetByPathAsync(result.OutputEpubPath);
        string? coverPath = sourcePdf.CoverPath;

        string? cleanSourceAuthor = MangaReader.Infrastructure.Services.PdfToEpubConverterService.CleanAuthorValue(sourcePdf.Author);
        string resolvedAuthor = !string.IsNullOrWhiteSpace(cleanSourceAuthor) ? cleanSourceAuthor : (result.Author ?? string.Empty);

        if (existing != null)
        {
            existing.ContentType = ContentType.Book;
            existing.Format = FormatType.Epub;
            existing.Title = result.Title;
            if (!string.IsNullOrWhiteSpace(resolvedAuthor)) existing.Author = resolvedAuthor;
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
