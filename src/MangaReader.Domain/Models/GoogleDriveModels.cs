namespace MangaReader.Domain.Models;

/// <summary>Naturaleza de un nodo devuelto por el visor de carpetas de Google Drive.</summary>
public enum DriveNodeKind
{
    Folder = 0,
    File = 1
}

/// <summary>
/// Elemento (carpeta o archivo) detectado dentro de una carpeta pública de Google Drive.
/// Es un DTO de solo lectura: la lógica de red vive en <see cref="MangaReader.Domain.Interfaces.IGoogleDriveService"/>.
/// </summary>
public sealed class DriveNode
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DriveNodeKind Kind { get; init; }

    /// <summary>MIME tal como lo reporta el icono del visor (p. ej. "application/epub+zip").</summary>
    public string MimeType { get; init; } = string.Empty;

    /// <summary>Extensión derivada del MIME (con punto) para nombrar la descarga; vacía si no se reconoce.</summary>
    public string Extension { get; init; } = string.Empty;

    public string? LastModified { get; init; }

    /// <summary>Verdadero si es un documento importable (epub/pdf/cb*); las imágenes sueltas no lo son.</summary>
    public bool IsSupportedDocument { get; init; }

    public bool IsFolder => Kind == DriveNodeKind.Folder;
}
