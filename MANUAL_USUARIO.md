# Manual de Usuario — Yomu

**Yomu** es un lector nativo para Windows 10 y 11 diseñado para organizar y leer **manga, cómics, documentos PDF y libros electrónicos (EPUB)** de forma 100% local, privada y sin conexión.

---

## 1. Primeros Pasos e Importación de Biblioteca

Puedes incorporar tus archivos de cuatro maneras:

### A. Carpetas supervisadas (recomendado)
1. Ve a **Configuración** (ícono de engranaje en la barra superior o menú lateral).
2. En **Carpetas Supervisadas**, haz clic en **Añadir carpeta** y selecciona tu carpeta de mangas o libros.
3. Yomu vigilará esa carpeta automáticamente en segundo plano: cualquier archivo nuevo que descargues o guardes allí se añadirá solo a tu biblioteca.
4. Desde esta misma sección puedes **Pausar**, **Reanudar** o **Quitar** carpetas, y definir **Patrones Excluidos** (nombres de carpetas o archivos a ignorar).

### B. Arrastrar y soltar (Drag & Drop)
* Arrastra cualquier archivo `.cbz`, `.cbr`, `.cb7`, `.zip`, `.rar`, `.7z`, `.pdf` o `.epub` directamente sobre la ventana de Yomu para abrirlo al instante.

### C. Abrir archivo o carpeta manualmente
* Usa el botón **Abrir archivo** en la barra superior, o los botones **Importar manga / PDF**, **Importar libro EPUB** e **Importar carpeta** dentro de cada biblioteca.

### D. Importar desde Google Drive
1. Abre **Importar desde Drive** en el menú lateral.
2. Pega el enlace de una carpeta pública de Google Drive y pulsa **Analizar**.
3. Navega por sus subcarpetas, elige el destino (**Preguntar al descargar**, **Libros** o **Manga**) y descarga los títulos directamente a tu biblioteca.

### E. Integración con Windows ("Abrir con...")
* En **Configuración → Integración con Windows**, pulsa **Vincular con 'Abrir con...' de Windows** para registrar Yomu en el Explorador de Archivos sin necesitar permisos de administrador.

---

## 2. Pantalla de Inicio y Estadísticas de Lectura

La pantalla **Inicio** concentra tu actividad reciente:
* **Carrusel destacado**: muestra tus lecturas en curso, favoritos y títulos recientes.
* **Resumen de actividad**: muestra total de títulos, lecturas en curso, completados, favoritos, añadidos esta semana y **Lectura esta semana** (minutos/horas reales leídos en los últimos 7 días junto a tu **racha diaria** de días consecutivos).
* **Continuar leyendo** y **Añadidos recientemente**: puedes desplazarte horizontalmente haciendo **clic izquierdo y arrastrando** con el ratón (o manteniendo `Shift` + rueda del ratón).

---

## 3. Bibliotecas, Filtros Inteligentes y Categorías

Yomu separa tu colección en **Biblioteca Manga** (`.cbz`, `.cbr`, `.cb7`, `.pdf`, carpetas de imágenes) y **Biblioteca Libros** (`.epub`, `.pdf`).

### Filtros disponibles
* **Todos**: muestra toda tu biblioteca visible.
* **En curso**: títulos empezados sin finalizar.
* **Favoritos**: marcados con corazón.
* **Terminados**: lecturas completadas al 100%.
* **Sin empezar**: títulos aún sin abrir.
* **Casi terminados (>50%)**: lecturas que superan la mitad del contenido.
* **Ocultos**: títulos ocultados manualmente.

### Categorías y menú contextual
* Pulsa **Nueva categoría** para crear colecciones propias (con posibilidad de asignarles portada personalizada, renombrarlas o eliminarlas).
* Haz **clic derecho** sobre cualquier tarjeta para marcar como favorito, asignar categoría, mover entre bibliotecas (Manga ⇄ Libros), ocultar o quitar de Yomu (sin borrar el archivo de tu disco).

### Ficha de detalle
* Al hacer clic en un título se abre su ficha con sinopsis, autor, formato, progreso, marcadores y búsqueda OCR (en cómics/PDF). Desde ahí puedes iniciar o reanudar la lectura.

---

## 4. Lector de Manga, Cómics y PDF

### Modos de lectura y dirección
* **Dirección (`R`)**: alterna entre:
  * **RTL (Manga)**: de derecha a izquierda (avance con flecha izquierda / clic izquierdo).
  * **LTR (Occidental)**: de izquierda a derecha (avance con flecha derecha / clic izquierdo).
  * **Vertical (Webtoon)**: lectura vertical continua con ancho ergonómico centrado; al llegar al fondo avanza automáticamente a la siguiente página.
* **Vista (`M`)**: alterna entre **1 Pág** y **2 Págs** (en modo 2 páginas, las páginas se ordenan automáticamente según el sentido RTL o LTR).

### Herramientas visuales y marcadores
* **Recorte inteligente (`C`)**: analiza los píxeles de cada página y recorta automáticamente márgenes uniformes (blancos o negros) sin cortar viñetas.
* **Filtro visual / Tinta pura**: elige entre *Normal*, *Tinta Pura* (blancos y negros nítidos para escaneos grises), *Alto Contraste*, *Invertido (Modo Noche)* y *Papel Cálido (Sepia)*.
* **Marcadores (`B`)**: guarda marcadores en páginas concretas con una nota opcional y consúltalos o elimínalos desde el ícono de lista de marcadores.
* **Búsqueda OCR (`Ctrl + F`)**: extrae texto dentro de las páginas usando el motor OCR nativo de Windows para saltar directo a una viñeta o diálogo.
* **Zoom y Modo Zen**: usa `+`, `-`, `0` (o pellizco / `Ctrl + Rueda`) para acercar/alejar, `H` para ocultar/mostrar la barra y `F11` (o `F`) para pantalla completa.

### Atajos de teclado en el lector de Manga/PDF
| Tecla | Acción |
| :--- | :--- |
| `→` / `D` / `Espacio` / `AvPág` | Página siguiente (en LTR) o anterior (en RTL) |
| `←` / `A` / `RePág` | Página anterior (en LTR) o siguiente (en RTL) |
| `Inicio` / `Fin` | Ir a la primera o última página |
| `M` | Alternar 1 / 2 páginas |
| `R` | Cambiar dirección (RTL → LTR → Vertical) |
| `C` | Activar / desactivar recorte inteligente |
| `B` | Abrir diálogo de marcador en la página actual |
| `Ctrl + F` | Buscar texto OCR en el cómic |
| `+` / `-` / `0` | Acercar, alejar o restablecer zoom |
| `H` | Mostrar / ocultar barra superior e inferior |
| `F11` / `F` | Pantalla completa (Modo Zen) |
| `Esc` | Salir de pantalla completa o volver a la biblioteca |

---

## 5. Lector de Libros (EPUB)

* **Temas de lectura**: *Claro*, *Oscuro* y *Sepia*.
* **Tipografía**: ajusta tamaño de fuente, interlineado, márgenes y familia tipográfica.
* **Tabla de contenidos e índice**: navega entre capítulos desde el panel lateral o con `←` / `→` / `Espacio`.
* **Resaltados, notas y citas**: selecciona cualquier fragmento de texto para resaltarlo en color (amarillo, verde, azul, rosa), añadir una nota personal o guardarlo como cita. Puedes exportar todas tus anotaciones a **Markdown** o copiarlas al portapapeles.
* **Búsqueda en capítulo**: encuentra palabras o frases dentro del capítulo actual.
* **Lectura en voz alta (TTS local)**: reproduce el capítulo con voces nativas de Windows (priorizando voces **Natural** / OneCore instaladas en tu sistema), con selector de voz y velocidad (`0.75x` a `2.0x`).
* **Pantalla completa (`F11`)** y guardado automático de capítulo y posición exacta de scroll.

---

## 6. Navegación con Mando (Gamepad)

Puedes navegar desde el sofá usando un mando compatible:
* **Inicio, Bibliotecas y Detalles**: usa la **cruceta (D-Pad)** o el **stick izquierdo** para moverte entre tarjetas, filtros y botones, **A** para abrir y **B** para volver atrás desde las fichas de detalle.
* **En los lectores**: usa `D-Pad Izquierda/Derecha` o `LB/RB` para pasar página/capítulo, `A` para avanzar (en manga) y `B` para salir de pantalla completa o volver a la biblioteca.

---

## 7. Copias de Seguridad y Privacidad

* Toda tu información (progreso, categorías, marcadores, anotaciones y estadísticas) se guarda localmente en `%LocalAppData%\Yomu\` mediante **SQLite en modo WAL**.
* En **Configuración → Copia de Seguridad y Restauración** puedes **Exportar** tu biblioteca a un archivo `.json` y **Restaurar** ese respaldo en otro equipo o tras formatear Windows.

---

## 8. Solución Rápida de Problemas

* **No aparecen libros recién añadidos**: verifica en **Configuración** que la carpeta supervisada no esté pausada y que el archivo no tenga extensión temporal (`.crdownload`, `.part`, `.tmp`).
* **Un EPUB no muestra voces naturales en TTS**: en *Configuración de Windows → Hora e idioma → Voz*, descarga las voces del idioma deseado; Yomu las detectará automáticamente como `✨`.
* **Reportar un bug**: usa el botón **Sugerencias y Bugs** en la barra superior para copiar o enviar un informe técnico por correo.
