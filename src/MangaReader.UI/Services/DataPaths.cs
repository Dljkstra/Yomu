using System.IO;

namespace MangaReader.UI.Services;

/// <summary>
/// Resuelve las rutas de datos de la aplicación según el modo de ejecución.
///
/// - Empaquetada (MSIX / Microsoft Store): usa <c>ApplicationData.Current.LocalFolder</c>,
///   una carpeta aislada y escribible gestionada por el sistema (requisito de la Store).
/// - Desempaquetada (desarrollo, F5, scripts): mantiene el comportamiento histórico en
///   <c>%LocalAppData%\MangaEpubReader</c> para no romper el flujo de desarrollo.
///
/// La detección y el cálculo viven aquí (capa UI, con acceso a WinRT) y se inyectan como
/// parámetros a las capas Infrastructure/Domain, que no pueden referenciar WinRT.
/// </summary>
public static class DataPaths
{
    private const string LegacyFolderName = "MangaEpubReader";
    private const string DatabaseFileName = "library.db";

    /// <summary>Carpeta base de datos de la aplicación (creada si no existe).</summary>
    public static string Root { get; } = ResolveRoot();

    /// <summary>Ruta completa de la base de datos SQLite.</summary>
    public static string DatabasePath => Path.Combine(Root, DatabaseFileName);

    /// <summary>Carpeta de caché de portadas.</summary>
    public static string CoversPath => Path.Combine(Root, "Covers");

    /// <summary>Carpeta local donde se guardan los modelos de voz neuronal offline (Piper/ONNX).</summary>
    public static string TtsVoicesPath => Path.Combine(Root, "TtsVoices");

    /// <summary>Carpeta de destino para archivos descargados desde Google Drive (prototipo de importación).</summary>
    public static string GoogleDriveImportsPath
    {
        get
        {
            string dir = Path.Combine(Root, "GoogleDriveImports");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Carpeta local de respaldo para libros PDF convertidos a EPUB cuando el directorio de origen es de solo lectura.</summary>
    public static string ConvertedBooksPath
    {
        get
        {
            string dir = Path.Combine(Root, "ConvertedBooks");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Verdadero si el proceso se ejecuta dentro de un paquete MSIX.</summary>
    public static bool IsRunningPackaged
    {
        get
        {
            try
            {
                // Package.Current lanza en procesos desempaquetados.
                return Windows.ApplicationModel.Package.Current is not null;
            }
            catch
            {
                return false;
            }
        }
    }

    private static string ResolveRoot()
    {
        string root = IsRunningPackaged
            ? Windows.Storage.ApplicationData.Current.LocalFolder.Path
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                LegacyFolderName);

        Directory.CreateDirectory(root);
        return root;
    }
}
