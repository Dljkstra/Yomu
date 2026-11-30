using MangaReader.Domain.Models;

namespace MangaReader.Domain.Interfaces;

/// <summary>
/// Acceso de solo lectura a carpetas públicas de Google Drive sin OAuth ni API key,
/// usando los endpoints públicos del visor embebido (embeddedfolderview) y de descarga.
/// Prototipo: detección de árbol y descarga individual; no implementa "descargar todo".
/// </summary>
public interface IGoogleDriveService
{
    /// <summary>
    /// Extrae el ID de carpeta de un enlace público (acepta /folders/{id},
    /// ?id={id}, /embeddedfolderview?id={id} o el ID en crudo).
    /// </summary>
    bool TryExtractFolderId(string urlOrId, out string folderId);

    /// <summary>
    /// Extrae el ID de archivo de un enlace directo público (/file/d/{id}/...).
    /// </summary>
    bool TryExtractFileId(string url, out string fileId);

    /// <summary>Lista las entradas directas (carpetas e archivos) de una carpeta pública.</summary>
    Task<List<DriveNode>> ListFolderAsync(string folderId, CancellationToken cancellationToken = default);

    /// <summary>Obtiene los metadatos básicos de un archivo público individual por su ID.</summary>
    Task<DriveNode?> GetSingleFileAsync(string fileId, CancellationToken cancellationToken = default);

    /// <summary>URL de miniatura pública del archivo (usable en un Image); null si no aplica.</summary>
    string? GetThumbnailUrl(string fileId, int width = 400);

    /// <summary>
    /// Descarga un archivo a <paramref name="destinationFolder"/> y devuelve la ruta local.
    /// Resuelve el intersticial de confirmación para archivos grandes.
    /// </summary>
    Task<string> DownloadFileAsync(
        DriveNode file,
        string destinationFolder,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
