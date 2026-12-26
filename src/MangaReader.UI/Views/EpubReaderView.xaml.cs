using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

public sealed partial class EpubReaderView : UserControl
{
    public EpubReaderViewModel ViewModel { get; }
    private bool _isWebViewReady = false;
    private string? _pendingHtml;
    private Services.PcmAudioPlayer? _pcmPlayer;
    private Services.AmbientAudioService? _ambientAudio;
    private CancellationTokenSource? _neuralTtsCts;
    private bool _neuralPaused;
    private bool _isPopulatingVoices;
    private volatile float _activeTtsSpeed = 1.0f;

    public EpubReaderView()
    {
        ViewModel = new EpubReaderViewModel();
        InitializeComponent();
        WireViewModel();
        Loaded += OnViewLoaded;
        Unloaded += OnViewUnloaded;
        Services.AppServices.Loc.LanguageChanged += OnLanguageChanged;
    }

    public EpubReaderView(EpubReaderViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        WireViewModel();
        Loaded += OnViewLoaded;
        Unloaded += OnViewUnloaded;
        Services.AppServices.Loc.LanguageChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged() => DispatcherQueue.TryEnqueue(ApplyLocalization);

    private void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        Services.AppServices.Loc.LanguageChanged -= OnLanguageChanged;
        Services.AppServices.Loc.LanguageChanged += OnLanguageChanged;
        ApplyLocalization();
    }

    private void OnViewUnloaded(object sender, RoutedEventArgs e)
    {
        Services.AppServices.Loc.LanguageChanged -= OnLanguageChanged;
        StopNeuralTts();
        StopAmbientAudio();
        _ambientAudio?.Dispose();
        _ambientAudio = null;
        _pcmPlayer?.Dispose();
        _pcmPlayer = null;
    }

    public void StopAllAudio()
    {
        StopNeuralTts();
        StopAmbientAudio();
        _ = RunScript("window.stopTTS && window.stopTTS();");
        UpdateTtsUi("stopped");
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;

        if (BtnLibraryText != null) BtnLibraryText.Text = isEs ? "Biblioteca" : "Library";
        if (BtnTocText != null) BtnTocText.Text = isEs ? "Índice" : "Contents";
        if (TocHeaderText != null) TocHeaderText.Text = isEs ? "Capítulos y Secciones" : "Chapters & Sections";
        if (BtnAnnotations != null) ToolTipService.SetToolTip(BtnAnnotations, isEs ? "Citas y notas" : "Citations & notes");
        if (BtnAnnotationsText != null) BtnAnnotationsText.Text = isEs ? "Citas y notas" : "Citations & notes";
        if (BtnThemes != null) ToolTipService.SetToolTip(BtnThemes, isEs ? "Temas de lectura" : "Reading themes");
        if (ThemeLightItem != null) ThemeLightItem.Text = isEs ? "Tema Claro" : "Light Theme";
        if (ThemeDarkItem != null) ThemeDarkItem.Text = isEs ? "Tema Oscuro" : "Dark Theme";
        if (ThemeSepiaItem != null) ThemeSepiaItem.Text = isEs ? "Tema Sepia" : "Sepia Theme";

        if (BtnChapterSearch != null) ToolTipService.SetToolTip(BtnChapterSearch, isEs ? "Buscar en el capítulo" : "Search in chapter");
        if (SearchChapterHeader != null) SearchChapterHeader.Text = isEs ? "Buscar en capítulo" : "Search in chapter";
        if (ChapterSearchBox != null) ChapterSearchBox.PlaceholderText = isEs ? "Palabra o frase..." : "Word or phrase...";
        if (BtnFindNext != null) BtnFindNext.Content = isEs ? "Buscar siguiente" : "Find next";
        if (BtnFindPrev != null) BtnFindPrev.Content = isEs ? "Anterior" : "Previous";

        if (BtnTts != null) ToolTipService.SetToolTip(BtnTts, isEs ? "Lectura en voz alta (TTS local)" : "Read aloud (Local offline TTS)");
        if (TtsHeader != null) TtsHeader.Text = isEs ? "Lectura en voz alta (Local)" : "Read Aloud (Local TTS)";
        if (TtsDesc != null) TtsDesc.Text = isEs ? "Voz del sistema Windows 100% sin conexión." : "100% offline Windows system voice.";
        if (BtnTtsPlay != null) ToolTipService.SetToolTip(BtnTtsPlay, isEs ? "Reproducir" : "Play");
        if (BtnTtsPause != null) ToolTipService.SetToolTip(BtnTtsPause, isEs ? "Pausar" : "Pause");
        if (BtnTtsStop != null) ToolTipService.SetToolTip(BtnTtsStop, isEs ? "Detener" : "Stop");
        if (TtsVoiceCombo != null) TtsVoiceCombo.PlaceholderText = isEs ? "Voz: Automática (Natural)" : "Voice: Automatic (Natural)";

        if (NoteButton != null)
        {
            NoteButton.Content = isEs ? "Nota" : "Note";
            ToolTipService.SetToolTip(NoteButton, isEs ? "Añadir nota al texto" : "Add note to text");
        }
        if (NoteHeader != null) NoteHeader.Text = isEs ? "Nota sobre la selección" : "Note on selection";
        if (NoteTextBox != null) NoteTextBox.PlaceholderText = isEs ? "Escribe tu nota..." : "Write your note...";
        if (BtnSaveNote != null) BtnSaveNote.Content = isEs ? "Guardar" : "Save";
        if (BtnCancelNote != null) BtnCancelNote.Content = isEs ? "Cancelar" : "Cancel";

        if (BtnCite != null)
        {
            BtnCite.Content = isEs ? "Citar" : "Cite";
            ToolTipService.SetToolTip(BtnCite, isEs ? "Guardar como cita" : "Save as citation");
        }

        if (PanelAnnotationsTitle != null) PanelAnnotationsTitle.Text = isEs ? "Citas y notas" : "Citations & notes";
        if (EmptyAnnotationsText != null) EmptyAnnotationsText.Text = isEs ? "Aún no hay anotaciones. Selecciona texto en el libro para resaltar, anotar o citar." : "No annotations yet. Select text in the book to highlight, annotate, or cite.";

        if (BtnPrevChapterText != null) BtnPrevChapterText.Text = isEs ? "Capítulo anterior" : "Previous chapter";
        if (BtnNextChapterText != null) BtnNextChapterText.Text = isEs ? "Capítulo siguiente" : "Next chapter";

        if (BtnAmbient != null) ToolTipService.SetToolTip(BtnAmbient, isEs ? "Ambiente sonoro de lectura (100% offline)" : "Reading ambient soundscape (100% offline)");
        if (AmbientStatusText != null && (_ambientAudio == null || !_ambientAudio.IsPlaying))
            AmbientStatusText.Text = isEs ? "Ambiente" : "Ambient";
        if (AmbientHeader != null) AmbientHeader.Text = isEs ? "Ambiente sonoro (Offline)" : "Ambient Sound (Offline)";
        if (AmbientOffItem != null) AmbientOffItem.Content = isEs ? "Apagado" : "Off";
        if (AmbientRainItem != null) AmbientRainItem.Content = isEs ? "🌧️ Lluvia suave" : "🌧️ Soft Rain";
        if (AmbientFireItem != null) AmbientFireItem.Content = isEs ? "🔥 Chimenea" : "🔥 Fireplace";
        if (AmbientForestItem != null) AmbientForestItem.Content = isEs ? "🍃 Brisa / Bosque" : "🍃 Forest Breeze";
        if (AmbientFocusItem != null) AmbientFocusItem.Content = isEs ? "☕ Enfoque (Ruido cálido)" : "☕ Warm Focus";
        if (AmbientVolumeLabel != null && AmbientVolumeSlider != null)
            AmbientVolumeLabel.Text = isEs ? $"Volumen: {(int)AmbientVolumeSlider.Value}%" : $"Volume: {(int)AmbientVolumeSlider.Value}%";

        Bindings.Update();
    }

    private void WireViewModel()
    {
        ViewModel.OnHtmlReady += UpdateHtmlContent;
        ViewModel.AnnotationsChanged += OnAnnotationsChanged;
        ViewModel.RequestScrollToAnnotation += OnRequestScrollToAnnotation;

        // El flyout de nota mantiene viva la barra flotante mientras se escribe.
        NoteFlyout.Opening += (s, e) => ViewModel.IsNoteEditorOpen = true;
        NoteFlyout.Closed += (s, e) => ViewModel.OnNoteEditorClosed();
    }

    private async Task EnsureWebViewInitializedAsync()
    {
        if (_isWebViewReady && EpubWebView.CoreWebView2 != null) return;
        try
        {
            await EpubWebView.EnsureCoreWebView2Async();
            var core = EpubWebView.CoreWebView2;
            if (core != null)
            {
                core.WebMessageReceived -= OnWebMessageReceived;
                core.WebMessageReceived += OnWebMessageReceived;
                core.NavigationStarting -= OnWebViewNavigationStarting;
                core.NavigationStarting += OnWebViewNavigationStarting;
                core.NewWindowRequested -= OnWebViewNewWindowRequested;
                core.NewWindowRequested += OnWebViewNewWindowRequested;
                EpubWebView.NavigationCompleted -= OnNavigationCompleted;
                EpubWebView.NavigationCompleted += OnNavigationCompleted;
            }
            _isWebViewReady = true;

            if (!string.IsNullOrEmpty(_pendingHtml))
            {
                EpubWebView.NavigateToString(_pendingHtml);
                _pendingHtml = null;
            }
        }
        catch
        {
            // Fallback si WebView2 runtime aún no está disponible
        }
    }

    private async void UpdateHtmlContent(string html)
    {
        try
        {
            // Inyectar el chrome de anotaciones (CSS + JS) en el documento del motor.
            string withChrome = InjectReaderChrome(html);
            _pendingHtml = withChrome;

            if (_isWebViewReady && EpubWebView.CoreWebView2 != null)
            {
                EpubWebView.NavigateToString(_pendingHtml);
                _pendingHtml = null;
            }
            else
            {
                await EnsureWebViewInitializedAsync();
            }
        }
        catch
        {
            // WebView initialization or navigation failure
        }
    }

    private static string InjectReaderChrome(string html)
    {
        if (string.IsNullOrEmpty(html)) return html;
        string result = html;
        if (result.Contains("</head>", StringComparison.OrdinalIgnoreCase))
            result = result.Replace("</head>", ReaderScripts.HighlightCss + "</head>", StringComparison.OrdinalIgnoreCase);
        else
            result = ReaderScripts.HighlightCss + result;

        if (result.Contains("</body>", StringComparison.OrdinalIgnoreCase))
            result = result.Replace("</body>", ReaderScripts.ReaderJs + "</body>", StringComparison.OrdinalIgnoreCase);
        else
            result = result + ReaderScripts.ReaderJs;

        return result;
    }

    // ------- Puente WebView2 -------

    private async void OnWebViewNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        string uri = args.Uri ?? string.Empty;
        if (string.IsNullOrWhiteSpace(uri) ||
            uri.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Bloquear toda navegación externa o de archivos locales dentro de la WebView del lector
        args.Cancel = true;

        // Si el usuario pulsó un enlace interno del libro (p. ej. desde el SUMARIO), navegar al capítulo correspondiente
        if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme.Equals("about", StringComparison.OrdinalIgnoreCase) ||
             parsed.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             parsed.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
             parsed.Scheme.Equals("ms-appx", StringComparison.OrdinalIgnoreCase) ||
             parsed.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase)))
        {
            string candidate = parsed.AbsolutePath.TrimStart('/');
            if (candidate.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase) ||
                candidate.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                candidate.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
            {
                try { await ViewModel.GoToChapterByHrefAsync(candidate); } catch { }
            }
        }
    }

    private static void OnWebViewNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        args.Handled = true;
    }

    private void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            using var doc = JsonDocument.Parse(args.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeEl)) return;
            string? type = typeEl.GetString();

            if (type == "selection")
            {
                bool empty = root.TryGetProperty("empty", out var e) && e.ValueKind == JsonValueKind.True;
                string? text = root.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                string? locator = root.TryGetProperty("locator", out var l) && l.ValueKind == JsonValueKind.Object ? l.GetRawText() : null;
                ViewModel.HandleSelectionMessage(empty, text, locator);
            }
            else if (type == "annotate-click")
            {
                string? id = root.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString() : null;
                if (!string.IsNullOrEmpty(id))
                    ViewModel.IsAnnotationsPanelOpen = true;
            }
            else if (type == "tts-state")
            {
                string? state = root.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                UpdateTtsUi(state);
            }
            else if (type == "tts-voices")
            {
                if (root.TryGetProperty("voices", out var vArr) && vArr.ValueKind == JsonValueKind.Array)
                {
                    PopulateTtsVoices(vArr);
                }
            }
            else if (type == "scroll-progress")
            {
                double ratio = root.TryGetProperty("ratio", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetDouble() : 0.0;
                ViewModel.UpdateScrollPosition(ratio);
            }
        }
        catch
        {
            // mensaje no reconocido
        }
    }

    private async void OnNavigationCompleted(WebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!args.IsSuccess) return;
        await ApplyAnnotationsAsync();

        if (ViewModel.SavedScrollRatio > 0.001)
        {
            double r = ViewModel.SavedScrollRatio;
            ViewModel.SavedScrollRatio = 0.0;
            await Task.Delay(100);
            await RunScript($"window.restoreScroll && window.restoreScroll({r.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
        }
    }

    private async void OnAnnotationsChanged()
    {
        try
        {
            await ApplyAnnotationsAsync();
            await RunScript("window.clearSelection && window.clearSelection();");
        }
        catch
        {
            // Error applying annotations
        }
    }

    private async void OnRequestScrollToAnnotation(string id)
    {
        // Esperar a que el (posible) cambio de capítulo re-renderice y re-aplique los resaltados.
        await Task.Delay(320);
        var a = ViewModel.Annotations.FirstOrDefault(x => x.Id == id);
        if (a == null) return;

        // Los resaltados y las notas tienen un <mark> en el texto; las citas puras no,
        // así que para ellas hacemos scroll al bloque ancla (pidx).
        bool hasMark = a.IsHighlight || !string.IsNullOrWhiteSpace(a.Note);
        if (hasMark)
        {
            await RunScript($"window.scrollToAnnotation && window.scrollToAnnotation('{EscapeJs(id)}');");
        }
        else
        {
            var loc = AnnotationLocator.Parse(a.Locator);
            if (loc != null && loc.Blocks.Count > 0)
                await RunScript($"window.scrollToPidx && window.scrollToPidx({loc.Blocks[0].Pidx});");
        }
    }

    private async Task ApplyAnnotationsAsync()
    {
        if (!_isWebViewReady || EpubWebView.CoreWebView2 == null) return;

        var payload = ViewModel.ChapterMarkers
            .Select(a => new { id = a.Id, colorKey = a.ColorKey, hasNote = !string.IsNullOrWhiteSpace(a.Note), locator = AnnotationLocator.Parse(a.Locator) })
            .ToList();
        string json = JsonSerializer.Serialize(payload);
        await RunScript($"window.applyAnnotations && window.applyAnnotations({json});");
    }

    private async Task RunScript(string script)
    {
        if (_isWebViewReady && EpubWebView.CoreWebView2 != null)
        {
            try { await EpubWebView.CoreWebView2.ExecuteScriptAsync(script); }
            catch { /* el script aún no está disponible */ }
        }
    }

    private static string EscapeJs(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    // ------- TTS Offline nativo -------

    private void UpdateTtsUi(string? state)
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;
        if (state == "speaking")
        {
            if (TtsStatusText != null) TtsStatusText.Text = isEs ? "Leyendo..." : "Reading...";
            if (TtsIcon != null) TtsIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 185, 129));
        }
        else if (state == "paused")
        {
            if (TtsStatusText != null) TtsStatusText.Text = isEs ? "En pausa" : "Paused";
            if (TtsIcon != null) TtsIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 245, 158, 11));
        }
        else
        {
            if (TtsStatusText != null) TtsStatusText.Text = isEs ? "Leer" : "Read";
            if (TtsIcon != null) TtsIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        }
    }

    private double GetSelectedTtsSpeed()
    {
        if (TtsSpeedCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tagStr && double.TryParse(tagStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var spd))
        {
            return spd;
        }
        return 1.0;
    }

    private async void OnTtsPlayClicked(object sender, RoutedEventArgs e)
    {
        if (_neuralPaused && _pcmPlayer != null)
        {
            _neuralPaused = false;
            _pcmPlayer.Resume();
            UpdateTtsUi("speaking");
            return;
        }

        double speed = GetSelectedTtsSpeed();
        if (TtsVoiceCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tag && tag.StartsWith("neural:", StringComparison.Ordinal))
        {
            string voiceId = tag.Substring("neural:".Length);
            await StartNeuralTtsAsync(voiceId, speed);
            return;
        }

        await RunScript($"window.startTTS && window.startTTS({speed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
    }

    private async void OnTtsPauseClicked(object sender, RoutedEventArgs e)
    {
        if (_pcmPlayer != null && _neuralTtsCts != null && !_neuralPaused)
        {
            _neuralPaused = true;
            _pcmPlayer.Pause();
            UpdateTtsUi("paused");
            return;
        }

        await RunScript("window.pauseTTS && window.pauseTTS();");
    }

    private async void OnTtsStopClicked(object sender, RoutedEventArgs e)
    {
        StopNeuralTts();
        await RunScript("window.stopTTS && window.stopTTS();");
        UpdateTtsUi("stopped");
    }

    private async void OnTtsSpeedChanged(object sender, SelectionChangedEventArgs e)
    {
        double speed = GetSelectedTtsSpeed();
        _activeTtsSpeed = (float)speed;
        await RunScript($"window.__ttsRate = {speed.ToString(System.Globalization.CultureInfo.InvariantCulture)};");
    }

    private async void OnTtsVoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TtsVoiceCombo?.SelectedItem is not ComboBoxItem item || item.Tag is not string voiceName)
            return;

        if (_isPopulatingVoices)
        {
            if (voiceName.StartsWith("neural:", StringComparison.Ordinal))
            {
                string initId = voiceName.Substring("neural:".Length);
                if (Services.AppServices.NeuralTts.IsVoiceDownloaded(initId))
                {
                    _ = Services.AppServices.NeuralTts.WarmUpAsync(initId);
                }
            }
            return;
        }

        bool wasNeuralActive = _neuralTtsCts != null;
        bool wasNeuralPaused = _neuralPaused;

        if (wasNeuralActive || wasNeuralPaused)
        {
            StopNeuralTts();
            UpdateTtsUi("stopped");
        }

        if (voiceName.StartsWith("neural:", StringComparison.Ordinal))
        {
            string voiceId = voiceName.Substring("neural:".Length);
            await RunScript("window.stopTTS && window.stopTTS();");
            if (wasNeuralActive && !wasNeuralPaused)
            {
                await StartNeuralTtsAsync(voiceId, GetSelectedTtsSpeed());
            }
            else if (Services.AppServices.NeuralTts.IsVoiceDownloaded(voiceId))
            {
                _ = Services.AppServices.NeuralTts.WarmUpAsync(voiceId);
            }
        }
        else
        {
            await RunScript($"window.setTTSVoice && window.setTTSVoice({JsonSerializer.Serialize(voiceName)});");
            if (wasNeuralActive && !wasNeuralPaused)
            {
                double speed = GetSelectedTtsSpeed();
                await RunScript($"window.startTTS && window.startTTS({speed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
            }
        }
    }

    private void StopNeuralTts()
    {
        _neuralPaused = false;
        _neuralTtsCts?.Cancel();
        _neuralTtsCts?.Dispose();
        _neuralTtsCts = null;
        _pcmPlayer?.Stop();

        _ = RunScript("window.clearTTSHighlight && window.clearTTSHighlight();");
    }

    private async void OnAmbientPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AmbientPresetCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tagStr && int.TryParse(tagStr, out int val))
        {
            var preset = (Domain.Common.AmbientPreset)val;
            _ambientAudio ??= new Services.AmbientAudioService();
            await _ambientAudio.SetPresetAsync(preset);

            bool isEs = Services.AppServices.Loc.IsSpanish;
            bool active = preset != Domain.Common.AmbientPreset.Off;
            if (AmbientIcon != null)
            {
                AmbientIcon.Foreground = active
                    ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 185, 129))
                    : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 180, 180, 180));
            }
            if (AmbientStatusText != null)
            {
                AmbientStatusText.Text = active
                    ? (isEs ? "Ambiente ON" : "Ambient ON")
                    : (isEs ? "Ambiente" : "Ambient");
            }
        }
    }

    private void OnAmbientVolumeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _ambientAudio?.SetVolume(e.NewValue / 100.0);
        if (AmbientVolumeLabel != null)
        {
            bool isEs = Services.AppServices.Loc.IsSpanish;
            AmbientVolumeLabel.Text = isEs ? $"Volumen: {(int)e.NewValue}%" : $"Volume: {(int)e.NewValue}%";
        }
    }

    private void StopAmbientAudio()
    {
        _ambientAudio?.Stop();
        if (AmbientPresetCombo != null && AmbientPresetCombo.SelectedIndex != 0)
        {
            AmbientPresetCombo.SelectedIndex = 0;
        }
    }

    private async Task StartNeuralTtsAsync(string voiceId, double speed)
    {
        StopNeuralTts();
        await RunScript("window.stopTTS && window.stopTTS();");

        _activeTtsSpeed = (float)speed;
        var cts = new CancellationTokenSource();
        _neuralTtsCts = cts;
        var token = cts.Token;
        bool isEs = Services.AppServices.Loc.IsSpanish;

        try
        {
            if (!Services.AppServices.NeuralTts.IsVoiceDownloaded(voiceId))
            {
                if (TtsStatusText != null)
                    TtsStatusText.Text = isEs ? "Descargando voz..." : "Downloading voice...";

                var prog = new Progress<double>(pct =>
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (TtsStatusText != null && !token.IsCancellationRequested)
                            TtsStatusText.Text = isEs ? $"Descargando {(int)(pct * 100)}%" : $"Downloading {(int)(pct * 100)}%";
                    });
                });

                bool ok = await Services.AppServices.NeuralTts.EnsureVoiceDownloadedAsync(voiceId, prog, token);
                if (!ok)
                {
                    // Sin conexión o descarga fallida: caer suavemente al TTS clásico de Windows
                    if (!token.IsCancellationRequested)
                    {
                        await RunScript($"window.startTTS && window.startTTS({speed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
                    }
                    return;
                }

                // Actualizar etiqueta "(Descargada)" en el combo sin perder la selección
                if (TtsVoiceCombo?.SelectedItem is ComboBoxItem selItem)
                {
                    var profile = Services.LocalNeuralTtsService.FindProfile(voiceId);
                    if (profile != null) selItem.Content = profile.DisplayName;
                }
            }

            if (EpubWebView.CoreWebView2 == null) return;
            string rawJson = await EpubWebView.ExecuteScriptAsync("JSON.stringify(window.getTTSBlocks ? window.getTTSBlocks() : [])");
            string unescaped = JsonSerializer.Deserialize<string>(rawJson) ?? "[]";
            using var doc = JsonDocument.Parse(unescaped);
            var sentences = new List<(int BlockIndex, string Text, bool IsHeading)>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                int idx = el.TryGetProperty("index", out var idxProp) ? idxProp.GetInt32() : 0;
                string txt = el.TryGetProperty("text", out var txtProp) ? txtProp.GetString() ?? "" : "";
                bool isHeading = el.TryGetProperty("isHeading", out var hProp) && hProp.ValueKind == JsonValueKind.True;
                string normalized = isHeading
                    ? Domain.Common.TtsTextPreprocessor.PrepareHeadingForSpeech(txt)
                    : Domain.Common.TtsTextPreprocessor.NormalizeForSpeech(txt);
                foreach (string sentence in Domain.Common.TtsTextPreprocessor.SplitIntoSentences(normalized))
                {
                    sentences.Add((idx, sentence, isHeading));
                }
            }

            if (sentences.Count == 0 || token.IsCancellationRequested) return;

            _pcmPlayer ??= new Services.PcmAudioPlayer();
            if (TtsStatusText != null)
                TtsStatusText.Text = isEs ? "Preparando..." : "Preparing...";

            // Productor en segundo plano con buffer acotado (hasta 10 oraciones por adelantado)
            var channel = System.Threading.Channels.Channel.CreateBounded<(int BlockIndex, byte[] Pcm, int SampleRate)>(
                new System.Threading.Channels.BoundedChannelOptions(10)
                {
                    SingleWriter = true,
                    SingleReader = true,
                    FullMode = System.Threading.Channels.BoundedChannelFullMode.Wait
                });

            _ = Task.Run(async () =>
            {
                try
                {
                    for (int idx = 0; idx < sentences.Count; idx++)
                    {
                        if (token.IsCancellationRequested) break;
                        bool isParagraphBreak = idx + 1 < sentences.Count && sentences[idx + 1].BlockIndex != sentences[idx].BlockIndex;
                        int trailingMs = sentences[idx].IsHeading ? 680 : (isParagraphBreak ? 460 : 250);
                        float curSpeed = _activeTtsSpeed;

                        var res = await Services.AppServices.NeuralTts.SynthesizePcm16Async(
                            voiceId, sentences[idx].Text, curSpeed, trailingMs, token);

                        if (res.HasValue && res.Value.PcmBytes.Length > 0)
                        {
                            await channel.Writer.WriteAsync((sentences[idx].BlockIndex, res.Value.PcmBytes, res.Value.SampleRate), token);
                        }
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }, token);

            // Esperar únicamente al primer fragmento para iniciar casi al instante (<1s)
            if (!await channel.Reader.WaitToReadAsync(token) || !channel.Reader.TryRead(out var first))
            {
                UpdateTtsUi("stopped");
                return;
            }

            UpdateTtsUi("speaking");
            int lastHighlightedBlock = -1;
            var inFlight = new Queue<(int BlockIndex, Task PlayTask)>();

            void HighlightIfChanged(int blockIdx)
            {
                if (blockIdx != lastHighlightedBlock)
                {
                    lastHighlightedBlock = blockIdx;
                    _ = RunScript($"window.highlightTTSBlock && window.highlightTTSBlock({blockIdx});");
                }
            }

            HighlightIfChanged(first.BlockIndex);
            inFlight.Enqueue((first.BlockIndex, _pcmPlayer.EnqueueAsync(first.Pcm, first.SampleRate, token)));

            // Doble buffer en driver winmm: siempre mantener el siguiente bloque encolado en hardware
            while (await channel.Reader.WaitToReadAsync(token))
            {
                while (channel.Reader.TryRead(out var next))
                {
                    if (token.IsCancellationRequested) break;
                    var playTask = _pcmPlayer.EnqueueAsync(next.Pcm, next.SampleRate, token);
                    inFlight.Enqueue((next.BlockIndex, playTask));

                    if (inFlight.Count >= 2)
                    {
                        var finished = inFlight.Dequeue();
                        await finished.PlayTask;
                        if (inFlight.Count > 0)
                        {
                            HighlightIfChanged(inFlight.Peek().BlockIndex);
                        }
                    }
                }
            }

            while (inFlight.Count > 0 && !token.IsCancellationRequested)
            {
                var remaining = inFlight.Dequeue();
                HighlightIfChanged(remaining.BlockIndex);
                await remaining.PlayTask;
            }

            if (!token.IsCancellationRequested)
            {
                await RunScript("window.clearTTSHighlight && window.clearTTSHighlight();");
                UpdateTtsUi("stopped");
            }
        }
        catch (OperationCanceledException)
        {
            // Detenido por el usuario o cambio de capítulo
        }
        catch
        {
            if (!token.IsCancellationRequested)
            {
                await RunScript($"window.startTTS && window.startTTS({speed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
            }
        }
    }

    private void PopulateTtsVoices(JsonElement vArr)
    {
        if (TtsVoiceCombo == null) return;
        _isPopulatingVoices = true;
        try
        {
            TtsVoiceCombo.Items.Clear();

        int selectedIdx = 0;
        int i = 0;

        // 1. Voces Neuronales Offline (Piper / Sherpa-ONNX) al inicio
        foreach (var profile in Services.LocalNeuralTtsService.Catalog)
        {
            bool downloaded = Services.AppServices.NeuralTts.IsVoiceDownloaded(profile.Id);
            string label = downloaded ? profile.DisplayName : $"{profile.DisplayName} ({profile.SizeLabel})";
            TtsVoiceCombo.Items.Add(new ComboBoxItem
            {
                Content = label,
                Tag = $"neural:{profile.Id}"
            });
            if (downloaded && selectedIdx == 0 && i > 0) selectedIdx = i;
            i++;
        }

        // 2. Respaldo: Voces clásicas locales de Windows
        TtsVoiceCombo.Items.Add(new ComboBoxItem { Content = "Auto (Windows local)", Tag = "" });
        i++;

        foreach (var v in vArr.EnumerateArray())
        {
            string name = v.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            bool isNatural = v.TryGetProperty("isNatural", out var nat) && nat.GetBoolean();

            if (string.IsNullOrWhiteSpace(name)) continue;

            string display = name;
            if (display.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase))
                display = display.Substring(10);

            TtsVoiceCombo.Items.Add(new ComboBoxItem
            {
                Content = isNatural ? $"✨ {display}" : display,
                Tag = name
            });
            i++;
        }

            TtsVoiceCombo.SelectedIndex = selectedIdx;
        }
        finally
        {
            _isPopulatingVoices = false;
        }

        if (TtsVoiceCombo.SelectedItem is ComboBoxItem active && active.Tag is string activeTag && activeTag.StartsWith("neural:", StringComparison.Ordinal))
        {
            string activeId = activeTag.Substring("neural:".Length);
            if (Services.AppServices.NeuralTts.IsVoiceDownloaded(activeId))
            {
                _ = Services.AppServices.NeuralTts.WarmUpAsync(activeId);
            }
        }
    }

    // ------- Controles existentes -------

    private void OnChapterItemClicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is EpubSpineItem item)
        {
            StopNeuralTts();
            _ = RunScript("window.stopTTS && window.stopTTS();");
            _ = ViewModel.GoToChapterAsync(item);
        }
    }

    private void OnThemeClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && int.TryParse(item.Tag?.ToString(), out var idx))
        {
            _ = ViewModel.SetThemeAsync(idx);
        }
    }

    private void OnDecreaseFontSizeClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.ChangeFontSizeAsync(-2.0);
    }

    private void OnIncreaseFontSizeClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.ChangeFontSizeAsync(2.0);
    }

    private void OnPreviousChapterClicked(object sender, RoutedEventArgs e)
    {
        StopNeuralTts();
        _ = RunScript("window.stopTTS && window.stopTTS();");
        _ = ViewModel.PreviousChapterAsync();
    }

    private void OnNextChapterClicked(object sender, RoutedEventArgs e)
    {
        StopNeuralTts();
        _ = RunScript("window.stopTTS && window.stopTTS();");
        _ = ViewModel.NextChapterAsync();
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        StopNeuralTts();
        StopAmbientAudio();
        _ = RunScript("window.stopTTS && window.stopTTS();");
        if (MainWindow.Instance?.IsFullScreen == true)
        {
            MainWindow.Instance.ToggleFullScreen();
        }
        _ = ViewModel.CloseAsync();
    }

    private void OnFullScreenClicked(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance?.ToggleFullScreen();
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape &&
            e.Key != Windows.System.VirtualKey.F11 &&
            (e.OriginalSource is TextBox || Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(this.XamlRoot) is TextBox))
        {
            return;
        }

        switch (e.Key)
        {
            case Windows.System.VirtualKey.F11:
                MainWindow.Instance?.ToggleFullScreen();
                e.Handled = true;
                break;

            case Windows.System.VirtualKey.Right:
            case Windows.System.VirtualKey.PageDown:
            case Windows.System.VirtualKey.Space:
            case Windows.System.VirtualKey.GamepadDPadRight:
            case Windows.System.VirtualKey.GamepadRightShoulder:
                StopNeuralTts();
                _ = RunScript("window.stopTTS && window.stopTTS();");
                _ = ViewModel.NextChapterAsync();
                e.Handled = true;
                break;

            case Windows.System.VirtualKey.Left:
            case Windows.System.VirtualKey.PageUp:
            case Windows.System.VirtualKey.GamepadDPadLeft:
            case Windows.System.VirtualKey.GamepadLeftShoulder:
                StopNeuralTts();
                _ = RunScript("window.stopTTS && window.stopTTS();");
                _ = ViewModel.PreviousChapterAsync();
                e.Handled = true;
                break;

            case Windows.System.VirtualKey.Escape:
            case Windows.System.VirtualKey.GamepadB:
                if (MainWindow.Instance?.IsFullScreen == true)
                {
                    MainWindow.Instance.ToggleFullScreen();
                }
                else
                {
                    StopNeuralTts();
                    StopAmbientAudio();
                    _ = RunScript("window.stopTTS && window.stopTTS();");
                    _ = ViewModel.CloseAsync();
                }
                e.Handled = true;
                break;
        }
    }

    private void OnSearchQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        FindText(sender.Text, backwards: false);
    }

    private void OnFindNextClicked(object sender, RoutedEventArgs e)
    {
        FindText(ChapterSearchBox.Text, backwards: false);
    }

    private void OnFindPrevClicked(object sender, RoutedEventArgs e)
    {
        FindText(ChapterSearchBox.Text, backwards: true);
    }

    private async void FindText(string? query, bool backwards)
    {
        if (string.IsNullOrWhiteSpace(query) || !_isWebViewReady || EpubWebView.CoreWebView2 == null) return;

        string escaped = query.Replace("\\", "\\\\").Replace("'", "\\'");
        string script = $"window.find('{escaped}', false, {(backwards ? "true" : "false")}, true, false, false, false);";
        await EpubWebView.CoreWebView2.ExecuteScriptAsync(script);
    }

    // ------- Barra de selección (resaltar / nota / citar) -------

    private async void OnColorClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string color)
            await ViewModel.AddHighlightAsync(color);
    }

    private async void OnCiteClicked(object sender, RoutedEventArgs e)
    {
        await ViewModel.SaveCitationAsync();
    }

    private async void OnDismissSelectionClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.DismissSelection();
        await RunScript("window.clearSelection && window.clearSelection();");
    }

    private async void OnNoteSaveClicked(object sender, RoutedEventArgs e)
    {
        string note = NoteTextBox.Text?.Trim() ?? string.Empty;
        if (note.Length > 0)
            await ViewModel.AddNoteAsync(note);
        NoteTextBox.Text = string.Empty;
        if (NoteFlyout != null) NoteFlyout.Hide();
    }

    private void OnNoteCancelClicked(object sender, RoutedEventArgs e)
    {
        NoteTextBox.Text = string.Empty;
        if (NoteFlyout != null) NoteFlyout.Hide();
    }

    // ------- Panel de citas y notas -------

    private void OnToggleAnnotationsClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.ToggleAnnotationsPanel();
    }

    private void OnJumpClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string id)
            _ = ViewModel.JumpToAnnotationAsync(id);
    }

    private void OnDeleteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string id)
            _ = ViewModel.DeleteAnnotationAsync(id);
    }

    private void OnCopyClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string id)
        {
            var a = ViewModel.Annotations.FirstOrDefault(x => x.Id == id);
            if (a != null) CopyToClipboard(ViewModel.FormatCitation(a));
        }
    }

    private void OnCopyAllClicked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Annotations.Count == 0) return;
        CopyToClipboard(ViewModel.BuildMarkdownExport());
    }

    private async void OnExportClicked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Annotations.Count == 0) return;

        var picker = new FileSavePicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeChoices.Add("Markdown", new List<string> { ".md" });
        picker.SuggestedFileName = $"{ViewModel.Title} - anotaciones";

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            await FileIO.WriteTextAsync(file, ViewModel.BuildMarkdownExport());
        }
    }

    private static void CopyToClipboard(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush();
    }

    private void OnTopBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 1100 ? Visibility.Collapsed : Visibility.Visible;
        if (BtnTocText != null) BtnTocText.Visibility = compact;
        if (BtnAnnotationsText != null) BtnAnnotationsText.Visibility = compact;
        if (TtsStatusText != null) TtsStatusText.Visibility = compact;
        if (AmbientStatusText != null) AmbientStatusText.Visibility = compact;

        if (BtnLibraryText != null)
            BtnLibraryText.Visibility = e.NewSize.Width < 760 ? Visibility.Collapsed : Visibility.Visible;
    }
}
