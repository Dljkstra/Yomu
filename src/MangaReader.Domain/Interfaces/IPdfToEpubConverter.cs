namespace MangaReader.Domain.Interfaces;

/// <summary>
/// Diagnóstico rápido previo de un archivo PDF antes de convertirlo a EPUB 3.
/// </summary>
public sealed class PdfInspectionResult
{
    public int PageCount { get; init; }
    public int SampledPages { get; init; }
    public int TotalExtractedChars { get; init; }
    public bool HasBookmarks { get; init; }
    public bool HasSelectableText { get; init; }
    public bool IsComplexLayout { get; init; }
    public string? DetectedTitle { get; init; }
    public string? DetectedAuthor { get; init; }
}

/// <summary>
/// Opciones para convertir una copia de un archivo PDF a EPUB 3 fluido (sin alterar el original).
/// </summary>
public sealed class PdfConversionOptions
{
    public required string SourcePdfPath { get; init; }
    public required string OutputDirectory { get; init; }
    public string? TitleOverride { get; init; }
    public string? AuthorOverride { get; init; }
    public bool HasExplicitAuthorOverride { get; init; }
    public string? CoverImagePath { get; init; }
    public string Language { get; init; } = "es";
    public bool UseOcrFallbackIfScanned { get; init; }
}

/// <summary>
/// Estado de avance durante la conversión PDF → EPUB.
/// </summary>
public sealed record PdfConversionProgress(int CurrentPage, int TotalPages, string Stage);

/// <summary>
/// Resultado de una conversión exitosa PDF → EPUB 3.
/// </summary>
public sealed class PdfConversionResult
{
    public required string OutputEpubPath { get; init; }
    public required string Title { get; init; }
    public string? Author { get; init; }
    public int ChapterCount { get; init; }
    public int SourcePageCount { get; init; }
    public bool UsedOcr { get; init; }
}

/// <summary>
/// Conversor 100% offline de documentos PDF a libros EPUB 3 fluidos.
/// Garantiza lectura estricta de solo lectura sobre el PDF fuente.
/// </summary>
public interface IPdfToEpubConverter
{
    Task<PdfInspectionResult> InspectAsync(string pdfPath, CancellationToken cancellationToken = default);

    Task<PdfConversionResult> ConvertAsync(
        PdfConversionOptions options,
        IProgress<PdfConversionProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
