# Yomu - Lector de Manga, Cómics y Libros EPUB para Windows

<p align="center">
  <b>Yomu (読む)</b> es una aplicación de escritorio nativa para Windows (10/11) construida con <b>C# .NET 10</b> y <b>WinUI 3 (Windows App SDK)</b>, diseñada para ser rápida, elegante, privada (<i>offline-first</i>) y bilingüe (Español / English).
</p>

<p align="center">
  <a href="https://ko-fi.com/d1jkstra"><img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="Support on Ko-fi" /></a>
</p>

---

## ✨ Características Principales

### 1. Centro de Inicio Dinámico (Home)
- **Carrusel Hero Slider**: Destaca automáticamente tus lecturas recientes, en progreso o marcadas como favoritas.
- **Resumen de actividad**: Estadísticas en tiempo real de títulos totales, en curso, completados, favoritos y volumen indexado.
- **Continuar leyendo y Añadidos recientemente**: Acceso directo con progreso visual y badges de formato.

### 2. Biblioteca Dual Unificada
- **Biblioteca de Manga y Cómics**: Soporta `CBZ`, `CBR`, `CB7`, `ZIP`, `RAR`, `7Z` y carpetas de imágenes (`JPG`, `PNG`, `WebP`).
- **Biblioteca de Libros EPUB**: Soporta `EPUB 2` y `EPUB 3` con extracción completa de metadatos (autor, título, sinopsis, editorial).
- **Filtros rápidos**: *Todos*, *En curso*, *Favoritos*, *Terminados* y *Ocultos*.
- **Búsqueda instantánea en tiempo real**: Por título, autor o etiquetas.

### 3. Motores de Lectura Especializados
- **Lector de Manga**:
  - Lectura de derecha a izquierda (**RTL**, tradicional japonés) o izquierda a derecha (**LTR**, occidental).
  - Modo 1 página o doble página.
  - Streaming y caché en memoria LRU (sin descompresiones lentas en disco).
  - Búsqueda por OCR en páginas indexadas.
- **Lector de EPUB**:
  - Renderizado seguro basado en `WebView2` y `VersOne.Epub`.
  - Ajuste dinámico de tipografía, tamaño de fuente, interlineado y márgenes.
  - Temas de lectura: Claro, Oscuro y Sepia.
  - Tabla de contenidos interactiva y panel de anotaciones.

### 4. Soporte Bilingüe Dinámico (i18n)
- Conmutación en tiempo real entre **Español** e **English** sin necesidad de reiniciar la aplicación.
- Selección manual o detección automática según el idioma del sistema Windows.

### 5. Importación desde Google Drive
- Descarga e indexación directa de mangas y libros mediante enlaces compartidos o públicos de Google Drive sin necesidad de autenticación OAuth ni almacenamiento de credenciales.

### 6. 100% Privado y Seguro (*Offline-First*)
- Persistencia local ACID mediante **SQLite (WAL mode)** en `%LocalAppData%\Yomu\`.
- Cero telemetría de usuario, cero rastreo y cero publicidad.
- Consulta nuestra [Política de Privacidad](PRIVACY_POLICY.md).

---

## 🛠️ Requisitos del Sistema

- **Sistema Operativo**: Windows 10 (versión 1809 / Build 17763 o superior) o Windows 11.
- **Entorno de desarrollo**: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
- **Arquitecturas**: `x64`, `ARM64`.

---

## 🚀 Compilación y Ejecución

### Compilar la solución
```powershell
dotnet build MangaReader.slnx -c Release
```

### Ejecutar la aplicación
```powershell
dotnet run --project src/MangaReader.UI/MangaReader.UI.csproj
```

### Ejecutar la suite de pruebas unitarias
```powershell
dotnet test tests/MangaReader.Tests/MangaReader.Tests.csproj
```

### Generar el paquete MSIX para distribución / Microsoft Store
```powershell
dotnet build src/MangaReader.UI/MangaReader.UI.csproj -c Release -p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true -p:AppxPackageDir="AppPackages\"
```

---

## ☕ Apoyar al Desarrollador / Support the Developer

Si disfrutas usando **Yomu** y deseas apoyar su desarrollo independiente, puedes invitarme a un café en Ko-fi:

<p align="center">
  <a href="https://ko-fi.com/d1jkstra">
    <img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="Support on Ko-fi" />
  </a>
</p>

---

## 📄 Licencia

Este proyecto está distribuido bajo la licencia **MIT**. Consulta el archivo [LICENSE](LICENSE) para más detalles.
