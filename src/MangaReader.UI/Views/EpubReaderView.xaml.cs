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
    private Windows.Media.Playback.MediaPlayer? _neuralPlayer;
    private Windows.Media.Playback.MediaPlayer? _standbyPlayer;
    private CancellationTokenSource? _neuralTtsCts;
    private TaskCompletionSource<bool>? _neuralPlaybackTcs;
    private TaskCompletionSource<bool>? _standbyPlaybackTcs;
    private bool _neuralPaused;

    public EpubReaderView()
    {
        InitializeComponent();
        ViewModel = new EpubReaderViewModel();
        WireViewModel();
        Loaded += (s, e) => ApplyLocalization();
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    public EpubReaderView(EpubReaderViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        WireViewModel();
        Loaded += (s, e) => ApplyLocalization();
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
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
        if (_neuralPaused && _neuralPlayer != null)
        {
            _neuralPaused = false;
            _neuralPlayer.Play();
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
        if (_neuralPlayer != null && _neuralTtsCts != null && !_neuralPaused)
        {
            _neuralPaused = true;
            _neuralPlayer.Pause();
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
        if (_neuralPlayer != null)
        {
            try { _neuralPlayer.PlaybackSession.PlaybackRate = speed; } catch { }
        }
        if (_standbyPlayer != null)
        {
            try { _standbyPlayer.PlaybackSession.PlaybackRate = speed; } catch { }
        }
        await RunScript($"window.__ttsRate = {speed.ToString(System.Globalization.CultureInfo.InvariantCulture)};");
    }

    private async void OnTtsVoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TtsVoiceCombo?.SelectedItem is ComboBoxItem item && item.Tag is string voiceName)
        {
            if (voiceName.StartsWith("neural:", StringComparison.Ordinal))
            {
                string voiceId = voiceName.Substring("neural:".Length);
                if (Services.AppServices.NeuralTts.IsVoiceDownloaded(voiceId))
                {
                    _ = Services.AppServices.NeuralTts.WarmUpAsync(voiceId);
                }
            }
            else
            {
                await RunScript($"window.setTTSVoice && window.setTTSVoice({JsonSerializer.Serialize(voiceName)});");
            }
        }
    }

    private void StopNeuralTts()
    {
        _neuralPaused = false;
        _neuralTtsCts?.Cancel();
        _neuralTtsCts?.Dispose();
        _neuralTtsCts = null;
        _neuralPlaybackTcs?.TrySetResult(false);
        _neuralPlaybackTcs = null;
        _standbyPlaybackTcs?.TrySetResult(false);
        _standbyPlaybackTcs = null;

        foreach (var p in new[] { _neuralPlayer, _standbyPlayer })
        {
            if (p == null) continue;
            try
            {
                p.Pause();
                p.Source = null;
            }
            catch { }
        }

        _ = RunScript("window.clearTTSHighlight && window.clearTTSHighlight();");
    }

    private async Task StartNeuralTtsAsync(string voiceId, double speed)
    {
        StopNeuralTts();
        await RunScript("window.stopTTS && window.stopTTS();");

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
            var sentences = new List<(int BlockIndex, string Text)>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                int idx = el.TryGetProperty("index", out var idxProp) ? idxProp.GetInt32() : 0;
                string txt = el.TryGetProperty("text", out var txtProp) ? txtProp.GetString() ?? "" : "";
                string normalized = Domain.Common.TtsTextPreprocessor.NormalizeForSpeech(txt);
                foreach (string sentence in Domain.Common.TtsTextPreprocessor.SplitIntoSentences(normalized))
                {
                    sentences.Add((idx, sentence));
                }
            }

            if (sentences.Count == 0 || token.IsCancellationRequested) return;

            EnsureNeuralPlayer();
            if (TtsStatusText != null)
                TtsStatusText.Text = isEs ? "Preparando..." : "Preparing...";

            // Productor en segundo plano con buffer acotado (hasta 8 oraciones por adelantado)
            var channel = System.Threading.Channels.Channel.CreateBounded<(int BlockIndex, byte[] Wav)>(
                new System.Threading.Channels.BoundedChannelOptions(8)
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
                        int trailingMs = isParagraphBreak ? 480 : 260;

                        byte[]? wav = await Services.AppServices.NeuralTts.SynthesizeWavAsync(
                            voiceId, sentences[idx].Text, 1.0f, trailingMs, token);

                        if (wav != null && wav.Length > 0)
                        {
                            await channel.Writer.WriteAsync((sentences[idx].BlockIndex, wav), token);
                        }
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }, token);

            // Pre-llenar hasta 2 elementos iniciales (o lo que haya si son muy cortos como título + subtítulo)
            // para que nunca se agote el buffer tras encabezados cortos ("4", "Blake")
            var initialItems = new List<(int BlockIndex, byte[] Wav)>();
            int initialChars = 0;
            while (initialItems.Count < 3 && initialChars < 80 && await channel.Reader.WaitToReadAsync(token))
            {
                if (channel.Reader.TryRead(out var item))
                {
                    initialItems.Add(item);
                    initialChars += Math.Max(15, item.Wav.Length / 1500);
                }
            }

            if (initialItems.Count == 0 || token.IsCancellationRequested)
            {
                UpdateTtsUi("stopped");
                return;
            }

            UpdateTtsUi("speaking");

            int lastHighlightedBlock = -1;
            int initialPos = 0;

            async Task<(int BlockIndex, Windows.Storage.Streams.InMemoryRandomAccessStream Stream, Windows.Media.Core.MediaSource Source)?> ReadAndPrepareNextAsync()
            {
                (int BlockIndex, byte[] Wav) nextItem;
                if (initialPos < initialItems.Count)
                {
                    nextItem = initialItems[initialPos++];
                }
                else
                {
                    if (!await channel.Reader.WaitToReadAsync(token)) return null;
                    if (!channel.Reader.TryRead(out nextItem)) return null;
                }

                var (s, src) = await CreateMediaSourceAsync(nextItem.Wav);
                return (nextItem.BlockIndex, s, src);
            }

            var currentPrepared = await ReadAndPrepareNextAsync();
            while (currentPrepared.HasValue && !token.IsCancellationRequested)
            {
                var (blockIdx, curStream, curSource) = currentPrepared.Value;

                if (blockIdx != lastHighlightedBlock)
                {
                    lastHighlightedBlock = blockIdx;
                    _ = RunScript($"window.highlightTTSBlock && window.highlightTTSBlock({blockIdx});");
                }

                var playTask = PlaySourceAsync(_neuralPlayer!, curSource, GetSelectedTtsSpeed(), isPrimary: true, token);

                // Mientras suena el bloque actual, esperar y pre-abrir el siguiente en _standbyPlayer
                var nextTask = ReadAndPrepareNextAsync();
                (int BlockIndex, Windows.Storage.Streams.InMemoryRandomAccessStream Stream, Windows.Media.Core.MediaSource Source)? nextPrepared = null;

                try
                {
                    nextPrepared = await nextTask;
                    if (nextPrepared.HasValue && !token.IsCancellationRequested)
                    {
                        _standbyPlayer!.Source = nextPrepared.Value.Source;
                    }
                }
                catch (OperationCanceledException) { }

                try
                {
                    await playTask;
                }
                finally
                {
                    _neuralPlayer!.Source = null;
                    curSource.Dispose();
                    curStream.Dispose();
                }

                if (nextPrepared.HasValue)
                {
                    (_neuralPlayer, _standbyPlayer) = (_standbyPlayer, _neuralPlayer);
                }
                currentPrepared = nextPrepared;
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

    private void EnsureNeuralPlayer()
    {
        if (_neuralPlayer == null)
        {
            _neuralPlayer = new Windows.Media.Playback.MediaPlayer();
            _neuralPlayer.MediaEnded += (s, _) =>
            {
                var tcs = ReferenceEquals(s, _neuralPlayer) ? _neuralPlaybackTcs : _standbyPlaybackTcs;
                DispatcherQueue.TryEnqueue(() => tcs?.TrySetResult(true));
            };
            _neuralPlayer.MediaFailed += (s, _) =>
            {
                var tcs = ReferenceEquals(s, _neuralPlayer) ? _neuralPlaybackTcs : _standbyPlaybackTcs;
                DispatcherQueue.TryEnqueue(() => tcs?.TrySetResult(false));
            };
        }

        if (_standbyPlayer == null)
        {
            _standbyPlayer = new Windows.Media.Playback.MediaPlayer();
            _standbyPlayer.MediaEnded += (s, _) =>
            {
                var tcs = ReferenceEquals(s, _neuralPlayer) ? _neuralPlaybackTcs : _standbyPlaybackTcs;
                DispatcherQueue.TryEnqueue(() => tcs?.TrySetResult(true));
            };
            _standbyPlayer.MediaFailed += (s, _) =>
            {
                var tcs = ReferenceEquals(s, _neuralPlayer) ? _neuralPlaybackTcs : _standbyPlaybackTcs;
                DispatcherQueue.TryEnqueue(() => tcs?.TrySetResult(false));
            };
        }
    }

    private static async Task<(Windows.Storage.Streams.InMemoryRandomAccessStream Stream, Windows.Media.Core.MediaSource Source)> CreateMediaSourceAsync(byte[] wavBytes)
    {
        var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        using (var writer = new Windows.Storage.Streams.DataWriter(stream))
        {
            writer.WriteBytes(wavBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var source = Windows.Media.Core.MediaSource.CreateFromStream(stream, "audio/wav");
        return (stream, source);
    }

    private async Task PlaySourceAsync(Windows.Media.Playback.MediaPlayer player, Windows.Media.Core.MediaSource source, double speed, bool isPrimary, CancellationToken token)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (isPrimary) _neuralPlaybackTcs = tcs;
        else _standbyPlaybackTcs = tcs;

        using var reg = token.Register(() => tcs.TrySetCanceled(token));
        if (!ReferenceEquals(player.Source, source))
        {
            player.Source = source;
        }
        player.PlaybackSession.PlaybackRate = Math.Clamp(speed, 0.5, 2.5);
        player.Play();

        await tcs.Task;
    }

    private void PopulateTtsVoices(JsonElement vArr)
    {
        if (TtsVoiceCombo == null) return;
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
}
