using System.Globalization;
using MangaReader.Domain.Models;

namespace MangaReader.UI.Services;

public sealed class LocalizationService
{
    private static LocalizationService? _instance;
    public static LocalizationService Instance => _instance ??= new LocalizationService();

    private AppLanguage _currentSetting = AppLanguage.System;
    private string _activeCode = "en";

    public event Action? LanguageChanged;

    public AppLanguage CurrentSetting => _currentSetting;
    public string ActiveCode => _activeCode;
    public bool IsSpanish => _activeCode == "es";

    public string this[string key] => Get(key);

    public LocalizationService()
    {
        MangaReader.Domain.Models.Book.Localizer = key => Get(key);
        MangaReader.Domain.Models.Book.PageProgressFormatter = (curr, total, prog) => Get("Home_PageProgress", curr, total, prog);
        ResolveActiveLanguage();
    }

    public void Initialize(AppLanguage language)
    {
        _currentSetting = language;
        ResolveActiveLanguage();
    }

    public void SetLanguage(AppLanguage language)
    {
        if (_currentSetting == language) return;
        _currentSetting = language;
        ResolveActiveLanguage();
        LanguageChanged?.Invoke();
    }

    private void ResolveActiveLanguage()
    {
        if (_currentSetting == AppLanguage.Spanish)
        {
            _activeCode = "es";
        }
        else if (_currentSetting == AppLanguage.English)
        {
            _activeCode = "en";
        }
        else
        {
            // System: if Windows UI culture is Spanish -> "es", otherwise "en"
            var uiLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            _activeCode = uiLang.StartsWith("es") ? "es" : "en";
        }
    }

    public string Get(string key, params object[] args)
    {
        var dict = _activeCode == "es" ? StringsEs : StringsEn;
        if (!dict.TryGetValue(key, out var val))
        {
            // Fallback to English, then to key
            if (!StringsEn.TryGetValue(key, out val))
            {
                val = key;
            }
        }

        if (args != null && args.Length > 0)
        {
            try
            {
                return string.Format(val, args);
            }
            catch
            {
                return val;
            }
        }
        return val;
    }

    // =========================================================================
    // DICCIONARIOS DE IDIOMA / LANGUAGE DICTIONARIES
    // =========================================================================

    private static readonly Dictionary<string, string> StringsEs = new(StringComparer.OrdinalIgnoreCase)
    {
        // Barra Superior / Top Bar
        ["TopBar_Manga"] = "Mangas",
        ["TopBar_Books"] = "Libros",
        ["TopBar_SearchPlaceholder"] = "Buscar manga, autor o libro...",
        ["TopBar_OpenFile"] = "Abrir archivo",
        ["TopBar_OpenFileToolTip"] = "Abrir un archivo manga o libro directamente sin tener que escanear carpetas",
        ["TopBar_Suggestions"] = "Sugerencias y Bugs",
        ["TopBar_SuggestionsToolTip"] = "Enviar sugerencias, reportar errores o ver consejos de uso",
        ["TopBar_OfflineBadge"] = "100% Offline",
        ["TopBar_Theme"] = "Tema",
        ["TopBar_ThemeToolTip"] = "Cambiar tema visual (Auto/Claro/Oscuro)",
        ["TopBar_SettingsToolTip"] = "Configuración y Ajustes",
        ["TopBar_DragCaption"] = "Abrir en Yomu",

        // Navegación Lateral / Navigation
        ["Nav_Header"] = "NAVEGACIÓN",
        ["Nav_Home"] = "Inicio",
        ["Nav_Manga"] = "Biblioteca Manga",
        ["Nav_Books"] = "Biblioteca Libros",
        ["Nav_Drive"] = "Importar desde Drive",
        ["Nav_Scanner"] = "Carpetas y Escáner",
        ["Nav_Settings"] = "Ajustes",

        // Pantalla de Inicio / HomeView
        ["Home_ContinueBadge"] = "CONTINUAR",
        ["Home_ResumeReading"] = "REANUDAR LECTURA",
        ["Home_Chapters"] = "Capítulos",
        ["Home_ActivitySummary"] = "Resumen de actividad",
        ["Home_FollowUp"] = "Sigue por {0}",
        ["Home_TitlesInLibrary"] = "Títulos en biblioteca",
        ["Home_MangaAndBooksCount"] = "{0} mangas · {1} libros",
        ["Home_InProgress"] = "En curso",
        ["Home_InProgressSubtitle"] = "Lecturas empezadas sin finalizar",
        ["Home_Completed"] = "Completados",
        ["Home_CompletedSubtitle"] = "Títulos terminados al 100%",
        ["Home_Favorites"] = "Favoritos",
        ["Home_FavoritesSubtitle"] = "Marcados con corazón",
        ["Home_AddedThisWeek"] = "Añadidos esta semana",
        ["Home_ReadingThisWeek"] = "Lectura esta semana",
        ["Home_StreakDays"] = "Racha: {0} días",
        ["Home_ContinueReadingHeader"] = "Continuar leyendo",
        ["Home_RecentProgressBadge"] = "EN PROGRESO RECIENTE",
        ["Home_FullHistory"] = "Historial completo →",
        ["Home_RecentlyAddedHeader"] = "Añadidos recientemente",
        ["Home_LatestAcquisitionsBadge"] = "ÚLTIMAS ADQUISICIONES",
        ["Home_ViewAll"] = "Ver todos →",
        ["Home_EmptyTitle"] = "Tu centro de lectura está vacío",
        ["Home_EmptyDesc"] = "Añade carpetas supervisadas para que Yomu indexe tu biblioteca automáticamente, o arrastra archivos .CBZ, .CBR, .EPUB o .PDF sobre la ventana.",
        ["Home_EmptyAddButton"] = "Añadir archivos o configurar carpetas",
        ["Home_PageProgress"] = "Pág. {0} de {1} ({2})",
        ["Home_ResumeButton"] = "Reanudar",

        // Biblioteca de Manga / MangaLibraryView
        ["MangaLib_Title"] = "Biblioteca de Manga y Cómics",
        ["MangaLib_Subtitle"] = "Organiza, filtra y continúa tus lecturas de cómics (.CBZ, .CBR, .CB7) y carpetas de imágenes.",
        ["Filter_All"] = "Todos",
        ["Filter_InProgress"] = "En curso",
        ["Filter_Favorites"] = "Favoritos",
        ["Filter_Completed"] = "Terminados",
        ["Filter_Hidden"] = "Ocultos",
        ["Filter_NotStarted"] = "Sin empezar",
        ["Filter_AlmostDone"] = "Casi terminados (>50%)",
        ["Sort_Label"] = "Ordenar por:",
        ["Sort_TitleAsc"] = "Título (A-Z)",
        ["Sort_TitleDesc"] = "Título (Z-A)",
        ["Sort_Recent"] = "Más reciente",
        ["Sort_Progress"] = "Progreso de lectura",
        ["MangaLib_SearchPlaceholder"] = "Buscar en cómics...",
        ["MangaLib_Categories"] = "Categorías",
        ["MangaLib_NewCategory"] = "Nueva categoría",
        ["MangaLib_EmptyTitle"] = "No hay mangas o cómics que coincidan",
        ["MangaLib_EmptyDesc"] = "Prueba a cambiar el filtro, añadir carpetas supervisadas o arrastrar archivos .cbz/.cbr directamente.",
        ["MangaLib_Resume"] = "Reanudar",
        ["MangaLib_Start"] = "Empezar",
        ["MangaLib_OfflineStatus"] = "Modo SQLite WAL 100% Offline",

        // Biblioteca de Libros / BookLibraryView
        ["BookLib_Title"] = "Biblioteca de Libros EPUB",
        ["BookLib_Subtitle"] = "Disfruta de tus libros electrónicos (.EPUB) con control tipográfico y temas de lectura.",
        ["BookLib_SearchPlaceholder"] = "Buscar en libros...",
        ["BookLib_EmptyTitle"] = "No hay libros que coincidan",
        ["BookLib_EmptyDesc"] = "Prueba a cambiar el filtro, añadir carpetas supervisadas o arrastrar archivos .epub directamente.",

        // Importador Google Drive / GoogleDriveImportView
        ["Drive_Title"] = "Importar desde Google Drive",
        ["Drive_Desc"] = "Pega el enlace de una carpeta pública de Drive. Podrás navegar por sus subcarpetas y descargar un libro a la vez (título + portada).",
        ["Drive_Analyze"] = "Analizar",
        ["Drive_Analyzing"] = "Analizando carpeta...",
        ["Drive_Download"] = "Descargar",
        ["Drive_Downloading"] = "Descargando...",
        ["Drive_Imported"] = "Importado",
        ["Drive_Root"] = "Raíz",
        ["Drive_EmptyFolder"] = "No se encontraron cómics ni libros en esta carpeta.",
        ["Drive_InvalidUrl"] = "No se reconoció un ID de carpeta válido en el enlace.",
        ["Drive_EmptyUrl"] = "Pega un enlace de carpeta pública de Google Drive.",
        ["Drive_DestHeader"] = "Destino:",
        ["Drive_DestAsk"] = "Preguntar al descargar",
        ["Drive_DestBooks"] = "Libros",
        ["Drive_DestManga"] = "Manga",
        ["Drive_DialogTitle"] = "Destino de importación",
        ["Drive_DialogPrompt"] = "¿A qué biblioteca deseas enviar «{0}»?",
        ["Drive_BtnBooks"] = "Libros",
        ["Drive_BtnManga"] = "Manga",
        ["Lib_MoveToBooks"] = "Mover a Biblioteca de Libros",
        ["Lib_MoveToManga"] = "Mover a Biblioteca de Manga",
        ["Cat_Assign"] = "Asignar categoría",
        ["Cat_None"] = "Ninguna (Sin categoría)",
        ["Cat_New"] = "Nueva categoría...",
        ["Cat_ChangeCover"] = "Cambiar imagen / portada...",
        ["Cat_RemoveCover"] = "Quitar imagen",
        ["Cat_Rename"] = "Renombrar categoría...",
        ["Cat_Delete"] = "Eliminar categoría",
        ["Cat_SelectImage"] = "Elegir imagen de portada",
        ["Cat_ImageSelected"] = "Imagen seleccionada",

        // Detalles de Manga y Libros / Detail Views
        ["Detail_Back"] = "Volver a la biblioteca",
        ["Detail_Info"] = "Información y Detalles",
        ["Detail_Read"] = "Leer",
        ["Detail_Resume"] = "Continuar lectura",
        ["Detail_Completed"] = "Marcar como terminado",
        ["Detail_MarkCompleted"] = "Marcar terminado",
        ["Detail_Delete"] = "Eliminar de la biblioteca",
        ["Detail_ReadingDirection"] = "Sentido de lectura",
        ["Detail_RTL"] = "Derecha a izquierda (Manga)",
        ["Detail_LTR"] = "Izquierda a derecha (Cómic)",
        ["Detail_Chapters"] = "Capítulos y Archivos",
        ["Detail_OcrSearch"] = "Búsqueda OCR en páginas",
        ["Detail_OcrSearchPlaceholder"] = "Escribe texto a buscar en el cómic...",
        ["Detail_DeleteTitle"] = "Eliminar de la biblioteca",
        ["Detail_DeleteConfirm"] = "«{0}» se eliminará de Yomu. El archivo en disco no se borra.",
        ["Detail_DeleteBtn"] = "Eliminar",
        ["Detail_CancelBtn"] = "Cancelar",
        ["Detail_Author"] = "Autor",
        ["Detail_Series"] = "Serie",
        ["Detail_Volume"] = "Volumen",
        ["Detail_Format"] = "Formato",

        // Lectores / Readers
        ["Reader_SinglePage"] = "Una página",
        ["Reader_DoublePage"] = "Doble página",
        ["Reader_Vertical"] = "Vertical / Webtoon",
        ["Reader_DirectionRtl"] = "Sentido: RTL",
        ["Reader_DirectionLtr"] = "Sentido: LTR",
        ["Reader_SplitDouble"] = "Separar dobles páginas",
        ["Reader_InvertHorizontal"] = "Invertir horizontal",
        ["Reader_FullScreen"] = "Pantalla completa (F11)",
        ["Reader_ExitFullScreen"] = "Salir de pantalla completa (Esc)",
        ["Reader_FontSize"] = "Tamaño de fuente",
        ["Reader_LineHeight"] = "Interlineado",
        ["Reader_MarginWidth"] = "Márgenes",
        ["Reader_ThemeLight"] = "Claro",
        ["Reader_ThemeDark"] = "Oscuro",
        ["Reader_ThemeSepia"] = "Sepia",
        ["Reader_TableOfContents"] = "Tabla de Contenidos",
        ["Reader_SearchInBook"] = "Buscar en el libro...",

        // Configuración / SettingsView
        ["Settings_Title"] = "Configuración",
        ["Settings_LanguageHeader"] = "Idioma / Language",
        ["Settings_LanguageDesc"] = "Selecciona el idioma de la aplicación.",
        ["Settings_LangSystem"] = "Seguir el idioma de Windows (Automático)",
        ["Settings_LangSpanish"] = "Español",
        ["Settings_LangEnglish"] = "English",
        ["Settings_ThemeHeader"] = "Aspecto y Tema",
        ["Settings_ThemeDesc"] = "Sincroniza el tema visual entre la biblioteca y ambos lectores (manga y libros).",
        ["Settings_ThemeSystem"] = "Seguir el tema de Windows (Automático)",
        ["Settings_ThemeLight"] = "Modo Claro",
        ["Settings_ThemeDark"] = "Modo Oscuro",
        ["Settings_WatchedFoldersHeader"] = "Carpetas Supervisadas",
        ["Settings_WatchedFoldersDesc"] = "La aplicación solo examina las carpetas locales que tú autorices expresamente.",
        ["Settings_AddFolder"] = "Añadir carpeta",
        ["Settings_NoWatchedFolders"] = "No hay carpetas supervisadas configuradas. Haz clic en 'Añadir carpeta' para que la app indexe cómics y libros automáticamente.",
        ["Settings_PauseFolder"] = "Pausar",
        ["Settings_ResumeFolder"] = "Reanudar",
        ["Settings_RemoveFolder"] = "Quitar",
        ["Settings_ExcludedHeader"] = "Patrones Excluidos",
        ["Settings_ExcludedDesc"] = "Define carpetas o nombres de archivo que deben ignorarse en el escaneo.",
        ["Settings_BackupHeader"] = "Copia de Seguridad y Restauración",
        ["Settings_BackupDesc"] = "Exporta o importa el progreso de lectura, favoritos y categorías en formato JSON.",
        ["Settings_ExportBackup"] = "Exportar Copia de Seguridad",
        ["Settings_ImportBackup"] = "Restaurar Copia de Seguridad",
        ["Settings_WindowsIntegrationHeader"] = "Integración con Windows ('Abrir con...')",
        ["Settings_WindowsIntegrationDesc"] = "Registra Yomu en Windows para que puedas hacer clic derecho en cualquier cómic, manga o libro y abrirlo directamente desde el Explorador de Archivos sin permisos de administrador.",
        ["Settings_WindowsIntegrationButton"] = "Vincular con 'Abrir con...' de Windows",
        ["Settings_WindowsIntegrationSuccess"] = "¡Vinculado correctamente con el Explorador de Windows!",

        // Sugerencias / Suggestions Dialog
        ["Suggestions_WelcomeTitle"] = "Bienvenido a Yomu",
        ["Suggestions_TipsTitle"] = "Sugerencias y Consejos",
        ["Suggestions_Intro"] = "Envía tus comentarios directamente o consulta las recomendaciones de uso:",
        ["Suggestions_FeedbackTitle"] = "Sugerencias y reporte de errores",
        ["Suggestions_FeedbackDesc"] = "Envía un correo directamente al desarrollador para compartir tus sugerencias de mejora o reportar cualquier error.",
        ["Suggestions_FeedbackBtn"] = "Enviar correo",
        ["Suggestions_FeedbackCopyBtn"] = "Copiar correo",
        ["Suggestions_FeedbackCopied"] = "Correo copiado",
        ["Suggestions_Opt1Title"] = "1. Carpetas organizadas con escaneo automático",
        ["Suggestions_Opt1Desc"] = "Crea carpetas dedicadas para Manga y Libros. La aplicación las supervisará proactivamente como un launcher de videojuegos: todo archivo nuevo que guardes o descargues allí se añadirá solo.",
        ["Suggestions_Opt1Button"] = "Crear y supervisar carpetas recomendadas",
        ["Suggestions_Opt1Creating"] = "Creando y configurando...",
        ["Suggestions_Opt1Success"] = "Carpetas creadas y supervisadas",
        ["Suggestions_Opt2Title"] = "2. Arrastra y Suelta (Drag & Drop)",
        ["Suggestions_Opt2Desc"] = "Puedes arrastrar cualquier archivo .CBZ, .CBR, .EPUB o .PDF directamente a la ventana de Yomu y empezará a leerse al instante.",
        ["Suggestions_SupportTitle"] = "Apoyar al desarrollador",
        ["Suggestions_SupportDesc"] = "¿Disfrutas de Yomu? Puedes apoyar al desarrollador y futuras funciones en Ko-fi.",
        ["Suggestions_SupportBtn"] = "Apoyar al desarrollador en Ko-fi",
        ["Settings_SupportHeader"] = "Apoyar al desarrollador",
        ["Settings_SupportDesc"] = "Yomu es una aplicación gratuita y de código abierto. Si disfrutas de la experiencia de lectura, puedes apoyar el desarrollo continuo en Ko-fi.",
        ["Settings_SupportBtn"] = "Apoyar al desarrollador en Ko-fi",
        ["Settings_FeedbackHeader"] = "Sugerencias y Reporte de Errores",
        ["Settings_FeedbackDesc"] = "Envía un correo directamente al desarrollador para compartir tus sugerencias de mejora o reportar cualquier error.",
        ["Settings_FeedbackBtn"] = "Enviar correo",
        ["Settings_CopyEmailBtn"] = "Copiar correo",
        ["Suggestions_CloseBtn"] = "Entendido"
    };

    private static readonly Dictionary<string, string> StringsEn = new(StringComparer.OrdinalIgnoreCase)
    {
        // Barra Superior / Top Bar
        ["TopBar_Manga"] = "Manga",
        ["TopBar_Books"] = "Books",
        ["TopBar_SearchPlaceholder"] = "Search manga, author, or book...",
        ["TopBar_OpenFile"] = "Open file",
        ["TopBar_OpenFileToolTip"] = "Open a manga or book file directly without scanning folders",
        ["TopBar_Suggestions"] = "Feedback & Bugs",
        ["TopBar_SuggestionsToolTip"] = "Send suggestions, report bugs, or view tips",
        ["TopBar_OfflineBadge"] = "100% Offline",
        ["TopBar_Theme"] = "Theme",
        ["TopBar_ThemeToolTip"] = "Change visual theme (Auto/Light/Dark)",
        ["TopBar_SettingsToolTip"] = "Configuration & Settings",
        ["TopBar_DragCaption"] = "Open in Yomu",

        // Navegación Lateral / Navigation
        ["Nav_Header"] = "NAVIGATION",
        ["Nav_Home"] = "Home",
        ["Nav_Manga"] = "Manga Library",
        ["Nav_Books"] = "Books Library",
        ["Nav_Drive"] = "Import from Drive",
        ["Nav_Scanner"] = "Folders & Scanner",
        ["Nav_Settings"] = "Settings",

        // Pantalla de Inicio / HomeView
        ["Home_ContinueBadge"] = "CONTINUE",
        ["Home_ResumeReading"] = "RESUME READING",
        ["Home_Chapters"] = "Chapters",
        ["Home_ActivitySummary"] = "Activity summary",
        ["Home_FollowUp"] = "Continue with {0}",
        ["Home_TitlesInLibrary"] = "Titles in library",
        ["Home_MangaAndBooksCount"] = "{0} manga · {1} books",
        ["Home_InProgress"] = "In progress",
        ["Home_InProgressSubtitle"] = "Started readings in progress",
        ["Home_Completed"] = "Completed",
        ["Home_CompletedSubtitle"] = "Titles finished 100%",
        ["Home_Favorites"] = "Favorites",
        ["Home_FavoritesSubtitle"] = "Marked with a heart",
        ["Home_AddedThisWeek"] = "Added this week",
        ["Home_ReadingThisWeek"] = "Reading this week",
        ["Home_StreakDays"] = "Streak: {0} days",
        ["Home_ContinueReadingHeader"] = "Continue reading",
        ["Home_RecentProgressBadge"] = "RECENT PROGRESS",
        ["Home_FullHistory"] = "Full history →",
        ["Home_RecentlyAddedHeader"] = "Recently added",
        ["Home_LatestAcquisitionsBadge"] = "LATEST ACQUISITIONS",
        ["Home_ViewAll"] = "View all →",
        ["Home_EmptyTitle"] = "Your reading hub is empty",
        ["Home_EmptyDesc"] = "Add watched folders so Yomu indexes your library automatically, or drag .CBZ, .CBR, .EPUB, or .PDF files onto this window.",
        ["Home_EmptyAddButton"] = "Add files or configure folders",
        ["Home_PageProgress"] = "Page {0} of {1} ({2})",
        ["Home_ResumeButton"] = "Resume",

        // Biblioteca de Manga / MangaLibraryView
        ["MangaLib_Title"] = "Manga & Comics Library",
        ["MangaLib_Subtitle"] = "Organize, filter, and continue reading your comics (.CBZ, .CBR, .CB7) and image folders.",
        ["Filter_All"] = "All",
        ["Filter_InProgress"] = "In progress",
        ["Filter_Favorites"] = "Favorites",
        ["Filter_Completed"] = "Completed",
        ["Filter_Hidden"] = "Hidden",
        ["Filter_NotStarted"] = "Not started",
        ["Filter_AlmostDone"] = "Almost done (>50%)",
        ["Sort_Label"] = "Sort by:",
        ["Sort_TitleAsc"] = "Title (A-Z)",
        ["Sort_TitleDesc"] = "Title (Z-A)",
        ["Sort_Recent"] = "Most recent",
        ["Sort_Progress"] = "Reading progress",
        ["MangaLib_SearchPlaceholder"] = "Search comics...",
        ["MangaLib_Categories"] = "Categories",
        ["MangaLib_NewCategory"] = "New category",
        ["MangaLib_EmptyTitle"] = "No matching manga or comics found",
        ["MangaLib_EmptyDesc"] = "Try changing filters, adding watched folders, or dragging .cbz/.cbr files directly.",
        ["MangaLib_Resume"] = "Resume",
        ["MangaLib_Start"] = "Start",
        ["MangaLib_OfflineStatus"] = "SQLite WAL 100% Offline Mode",

        // Biblioteca de Libros / BookLibraryView
        ["BookLib_Title"] = "EPUB Books Library",
        ["BookLib_Subtitle"] = "Enjoy your e-books (.EPUB) with typography controls and customizable reading themes.",
        ["BookLib_SearchPlaceholder"] = "Search books...",
        ["BookLib_EmptyTitle"] = "No matching books found",
        ["BookLib_EmptyDesc"] = "Try changing filters, adding watched folders, or dragging .epub files directly.",

        // Importador Google Drive / GoogleDriveImportView
        ["Drive_Title"] = "Import from Google Drive",
        ["Drive_Desc"] = "Paste the link to a public Google Drive folder. You can browse its subfolders and download one book at a time (title + cover).",
        ["Drive_Analyze"] = "Analyze",
        ["Drive_Analyzing"] = "Analyzing folder...",
        ["Drive_Download"] = "Download",
        ["Drive_Downloading"] = "Downloading...",
        ["Drive_Imported"] = "Imported",
        ["Drive_Root"] = "Root",
        ["Drive_EmptyFolder"] = "No comics or books found in this folder.",
        ["Drive_InvalidUrl"] = "No valid folder ID was recognized in the link.",
        ["Drive_EmptyUrl"] = "Paste a public Google Drive folder link.",
        ["Drive_DestHeader"] = "Destination:",
        ["Drive_DestAsk"] = "Ask when downloading",
        ["Drive_DestBooks"] = "Books",
        ["Drive_DestManga"] = "Manga",
        ["Drive_DialogTitle"] = "Import destination",
        ["Drive_DialogPrompt"] = "Which library should «{0}» be added to?",
        ["Drive_BtnBooks"] = "Books",
        ["Drive_BtnManga"] = "Manga",
        ["Lib_MoveToBooks"] = "Move to Books Library",
        ["Lib_MoveToManga"] = "Move to Manga Library",
        ["Cat_Assign"] = "Assign category",
        ["Cat_None"] = "None (Uncategorized)",
        ["Cat_New"] = "New category...",
        ["Cat_ChangeCover"] = "Change cover image...",
        ["Cat_RemoveCover"] = "Remove cover image",
        ["Cat_Rename"] = "Rename category...",
        ["Cat_Delete"] = "Delete category",
        ["Cat_SelectImage"] = "Choose cover image",
        ["Cat_ImageSelected"] = "Image selected",

        // Detalles de Manga y Libros / Detail Views
        ["Detail_Back"] = "Back to library",
        ["Detail_Info"] = "Information & Details",
        ["Detail_Read"] = "Read",
        ["Detail_Resume"] = "Continue reading",
        ["Detail_Completed"] = "Mark as completed",
        ["Detail_MarkCompleted"] = "Mark completed",
        ["Detail_Delete"] = "Remove from library",
        ["Detail_ReadingDirection"] = "Reading direction",
        ["Detail_RTL"] = "Right to Left (Manga)",
        ["Detail_LTR"] = "Left to Right (Comic)",
        ["Detail_Chapters"] = "Chapters & Files",
        ["Detail_OcrSearch"] = "In-page OCR Search",
        ["Detail_OcrSearchPlaceholder"] = "Type text to search in comic...",
        ["Detail_DeleteTitle"] = "Remove from library",
        ["Detail_DeleteConfirm"] = "«{0}» will be removed from Yomu. The file on disk will not be deleted.",
        ["Detail_DeleteBtn"] = "Remove",
        ["Detail_CancelBtn"] = "Cancel",
        ["Detail_Author"] = "Author",
        ["Detail_Series"] = "Series",
        ["Detail_Volume"] = "Volume",
        ["Detail_Format"] = "Format",

        // Lectores / Readers
        ["Reader_SinglePage"] = "Single Page",
        ["Reader_DoublePage"] = "Double Page",
        ["Reader_Vertical"] = "Vertical / Webtoon",
        ["Reader_DirectionRtl"] = "Direction: RTL",
        ["Reader_DirectionLtr"] = "Direction: LTR",
        ["Reader_SplitDouble"] = "Split double pages",
        ["Reader_InvertHorizontal"] = "Invert horizontally",
        ["Reader_FullScreen"] = "Full Screen (F11)",
        ["Reader_ExitFullScreen"] = "Exit Full Screen (Esc)",
        ["Reader_FontSize"] = "Font size",
        ["Reader_LineHeight"] = "Line height",
        ["Reader_MarginWidth"] = "Margins",
        ["Reader_ThemeLight"] = "Light",
        ["Reader_ThemeDark"] = "Dark",
        ["Reader_ThemeSepia"] = "Sepia",
        ["Reader_TableOfContents"] = "Table of Contents",
        ["Reader_SearchInBook"] = "Search in book...",

        // Configuración / SettingsView
        ["Settings_Title"] = "Settings",
        ["Settings_LanguageHeader"] = "Language / Idioma",
        ["Settings_LanguageDesc"] = "Select the application display language.",
        ["Settings_LangSystem"] = "Match Windows language (Automatic)",
        ["Settings_LangSpanish"] = "Español (Spanish)",
        ["Settings_LangEnglish"] = "English",
        ["Settings_ThemeHeader"] = "Appearance & Theme",
        ["Settings_ThemeDesc"] = "Synchronize the visual theme across the library and both readers (manga and books).",
        ["Settings_ThemeSystem"] = "Match Windows theme (Automatic)",
        ["Settings_ThemeLight"] = "Light Mode",
        ["Settings_ThemeDark"] = "Dark Mode",
        ["Settings_WatchedFoldersHeader"] = "Watched Folders",
        ["Settings_WatchedFoldersDesc"] = "The app only scans local folders that you explicitly authorize.",
        ["Settings_AddFolder"] = "Add folder",
        ["Settings_NoWatchedFolders"] = "No watched folders configured. Click 'Add folder' so the app can index comics and books automatically.",
        ["Settings_PauseFolder"] = "Pause",
        ["Settings_ResumeFolder"] = "Resume",
        ["Settings_RemoveFolder"] = "Remove",
        ["Settings_ExcludedHeader"] = "Excluded Patterns",
        ["Settings_ExcludedDesc"] = "Define folders or file names that should be ignored during scanning.",
        ["Settings_BackupHeader"] = "Backup & Restore",
        ["Settings_BackupDesc"] = "Export or import reading progress, favorites, and categories in JSON format.",
        ["Settings_ExportBackup"] = "Export Backup",
        ["Settings_ImportBackup"] = "Restore Backup",
        ["Settings_WindowsIntegrationHeader"] = "Windows Integration ('Open with...')",
        ["Settings_WindowsIntegrationDesc"] = "Register Yomu in Windows so you can right-click any comic, manga, or book and open it directly from File Explorer without administrator rights.",
        ["Settings_WindowsIntegrationButton"] = "Link with Windows 'Open with...'",
        ["Settings_WindowsIntegrationSuccess"] = "Successfully registered with Windows File Explorer!",

        // Sugerencias / Suggestions Dialog
        ["Suggestions_WelcomeTitle"] = "Welcome to Yomu",
        ["Suggestions_TipsTitle"] = "Feedback and Tips",
        ["Suggestions_Intro"] = "Send feedback directly or explore usage recommendations:",
        ["Suggestions_FeedbackTitle"] = "Suggestions and Bug Reporting",
        ["Suggestions_FeedbackDesc"] = "Send an email directly to the developer to share your feedback or report any issue.",
        ["Suggestions_FeedbackBtn"] = "Send email",
        ["Suggestions_FeedbackCopyBtn"] = "Copy email",
        ["Suggestions_FeedbackCopied"] = "Email copied",
        ["Suggestions_Opt1Title"] = "1. Organized folders with automatic scanning",
        ["Suggestions_Opt1Desc"] = "Create dedicated folders for Manga and Books. The app will actively watch them like a game launcher: any new file you save or download there will be added automatically.",
        ["Suggestions_Opt1Button"] = "Create & watch recommended folders",
        ["Suggestions_Opt1Creating"] = "Creating and configuring...",
        ["Suggestions_Opt1Success"] = "Folders created and watched",
        ["Suggestions_Opt2Title"] = "2. Drag & Drop",
        ["Suggestions_Opt2Desc"] = "You can drag any .CBZ, .CBR, .EPUB, or .PDF file directly into the Yomu window to start reading instantly.",
        ["Suggestions_SupportTitle"] = "Support the developer",
        ["Suggestions_SupportDesc"] = "Enjoying Yomu? You can support the developer and future features on Ko-fi.",
        ["Suggestions_SupportBtn"] = "Support the developer on Ko-fi",
        ["Settings_SupportHeader"] = "Support the developer",
        ["Settings_SupportDesc"] = "Yomu is a free and open-source application. If you enjoy the reading experience, you can support ongoing development on Ko-fi.",
        ["Settings_SupportBtn"] = "Support the developer on Ko-fi",
        ["Settings_FeedbackHeader"] = "Suggestions & Bug Reporting",
        ["Settings_FeedbackDesc"] = "Send an email directly to the developer to share your feedback or report any issue.",
        ["Settings_FeedbackBtn"] = "Send email",
        ["Settings_CopyEmailBtn"] = "Copy email",
        ["Suggestions_CloseBtn"] = "Got it"
    };
}
