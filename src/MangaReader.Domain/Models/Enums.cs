namespace MangaReader.Domain.Models;

public enum FormatType
{
    Unknown = 0,
    Cbz = 1,
    Cbr = 2,
    Cb7 = 3,
    Epub = 4,
    Pdf = 5,
    ImageFolder = 6,
    SingleImage = 7
}

public enum ContentType
{
    Manga = 1,
    Book = 2
}

public enum ReadingDirection
{
    RightToLeft = 0, // Manga tradicional (Japón)
    LeftToRight = 1, // Cómic occidental / Libros
    Vertical = 2     // Webtoon / Desplazamiento continuo vertical
}

public enum ReaderViewMode
{
    SinglePage = 0,
    DoublePage = 1,
    ContinuousVertical = 2
}

public enum AppThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2
}

public enum EpubTheme
{
    Light = 0,
    Dark = 1,
    Sepia = 2
}

public enum ExclusionType
{
    Folder = 0,
    File = 1,
    Extension = 2
}

public enum PdfBehavior
{
    Ask = 0,
    AsComic = 1,
    AsBook = 2
}

public enum AppLanguage
{
    System = 0,
    Spanish = 1,
    English = 2
}

public enum MangaImageFilter
{
    None = 0,
    PureInk = 1,       // Tinta Pura: blanquea fondos grisáceos y oscurece la tinta negra
    HighContrast = 2,  // Alto Contraste: realza contornos y sombras
    Inverted = 3,      // Modo Noche / Invertido: fondo oscuro para leer en la noche
    WarmPaper = 4      // Papel Cálido / Sepia: descanso visual suave
}
