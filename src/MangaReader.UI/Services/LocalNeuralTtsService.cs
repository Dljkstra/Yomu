using System.Net.Http;
using MangaReader.Domain.Common;
using SharpCompress.Common;
using SharpCompress.Readers;
using SherpaOnnx;

namespace MangaReader.UI.Services;

public sealed record NeuralVoiceProfile(
    string Id,
    string DisplayName,
    string Language,
    string SizeLabel,
    string DownloadUrl);

/// <summary>
/// Motor de síntesis de voz neuronal 100% offline basado en Sherpa-ONNX + modelos Piper (VITS).
/// Descarga bajo demanda modelos ligeros (~20-33 MB) en %LocalAppData% y sintetiza WAV PCM en memoria.
/// </summary>
public sealed class LocalNeuralTtsService : IDisposable
{
    public static IReadOnlyList<NeuralVoiceProfile> Catalog { get; } = new[]
    {
        new NeuralVoiceProfile(
            "es-AR-daniela",
            "✨ Daniela (Español Argentina · Natural)",
            "es-AR",
            "~33 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-es_AR-daniela-high-int8.tar.bz2"),
        new NeuralVoiceProfile(
            "es-ES-davefx",
            "✨ Dave (Español España · Natural)",
            "es-ES",
            "~20 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-es_ES-davefx-medium-int8.tar.bz2"),
        new NeuralVoiceProfile(
            "es-MX-claude",
            "✨ Claude (Español México · Natural)",
            "es-MX",
            "~20 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-es_MX-claude-high-int8.tar.bz2"),
        new NeuralVoiceProfile(
            "en-US-lessac",
            "✨ Lessac (English US · Natural)",
            "en-US",
            "~19 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-en_US-lessac-medium-int8.tar.bz2")
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    private readonly string _voicesRoot;
    private readonly SemaphoreSlim _downloadGate = new(1, 1);
    private readonly SemaphoreSlim _synthGate = new(1, 1);
    private OfflineTts? _activeTts;
    private string? _loadedVoiceId;
    private bool _disposed;

    public LocalNeuralTtsService(string? voicesRoot = null)
    {
        _voicesRoot = string.IsNullOrWhiteSpace(voicesRoot) ? DataPaths.TtsVoicesPath : voicesRoot;
    }

    public static NeuralVoiceProfile? FindProfile(string? voiceId)
        => string.IsNullOrWhiteSpace(voiceId)
            ? null
            : Catalog.FirstOrDefault(v => string.Equals(v.Id, voiceId, StringComparison.OrdinalIgnoreCase));

    public string GetVoiceDirectory(string voiceId) => Path.Combine(_voicesRoot, voiceId);

    public bool IsVoiceDownloaded(string voiceId) => ResolveModelPaths(voiceId) != null;

    private (string ModelOnnx, string TokensTxt, string DataDir)? ResolveModelPaths(string voiceId)
    {
        string? sharedDataDir = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "TtsVoices", "espeak-ng-data"),
                Path.Combine(_voicesRoot, "espeak-ng-data")
            }
            .FirstOrDefault(Directory.Exists);

        foreach (string baseDir in new[] { GetVoiceDirectory(voiceId), Path.Combine(AppContext.BaseDirectory, "TtsVoices", voiceId) })
        {
            if (!Directory.Exists(baseDir)) continue;

            string? onnx = Directory.EnumerateFiles(baseDir, "*.onnx", SearchOption.AllDirectories)
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
            string? tokens = Directory.EnumerateFiles(baseDir, "tokens.txt", SearchOption.AllDirectories).FirstOrDefault();
            string? dataDir = Directory.EnumerateDirectories(baseDir, "espeak-ng-data", SearchOption.AllDirectories).FirstOrDefault()
                              ?? sharedDataDir;

            if (onnx != null && tokens != null && dataDir != null)
                return (onnx, tokens, dataDir);
        }

        return null;
    }

    /// <summary>
    /// Precarga el modelo ONNX en segundo plano para eliminar la latencia al pulsar Reproducir.
    /// </summary>
    public async Task WarmUpAsync(string voiceId, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(voiceId)) return;
        var paths = ResolveModelPaths(voiceId);
        if (paths == null) return;

        await _synthGate.WaitAsync(cancellationToken);
        try
        {
            if (_activeTts != null && string.Equals(_loadedVoiceId, voiceId, StringComparison.OrdinalIgnoreCase))
                return;

            await Task.Run(() => EnsureEngineLoaded(voiceId, paths.Value), cancellationToken);
        }
        catch { }
        finally
        {
            _synthGate.Release();
        }
    }

    private void EnsureEngineLoaded(string voiceId, (string ModelOnnx, string TokensTxt, string DataDir) paths)
    {
        if (_activeTts != null && string.Equals(_loadedVoiceId, voiceId, StringComparison.OrdinalIgnoreCase))
            return;

        _activeTts?.Dispose();
        _activeTts = null;

        var config = new OfflineTtsConfig();
        config.Model.Vits.Model = paths.ModelOnnx;
        config.Model.Vits.Tokens = paths.TokensTxt;
        config.Model.Vits.DataDir = paths.DataDir;
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        config.Model.Provider = "cpu";
        config.SilenceScale = 0.28f;
        config.MaxNumSentences = 2;

        _activeTts = new OfflineTts(config);
        _loadedVoiceId = voiceId;
    }

    public async Task<bool> EnsureVoiceDownloadedAsync(
        string voiceId,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (IsVoiceDownloaded(voiceId)) return true;

        var profile = FindProfile(voiceId);
        if (profile == null) return false;

        await _downloadGate.WaitAsync(cancellationToken);
        try
        {
            if (IsVoiceDownloaded(voiceId)) return true;

            Directory.CreateDirectory(_voicesRoot);
            string targetDir = GetVoiceDirectory(voiceId);
            string tempArchive = Path.Combine(_voicesRoot, $"{voiceId}.tar.bz2.part");

            try
            {
                using (var response = await Http.GetAsync(profile.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();
                    long totalBytes = response.Content.Headers.ContentLength ?? -1L;

                    await using var netStream = await response.Content.ReadAsStreamAsync(cancellationToken);
                    await using var fileStream = new FileStream(tempArchive, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                    byte[] buffer = new byte[81920];
                    long readTotal = 0;
                    int read;
                    while ((read = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        readTotal += read;
                        if (totalBytes > 0)
                        {
                            progress?.Report((double)readTotal / totalBytes);
                        }
                    }
                }

                await Task.Run(() =>
                {
                    if (Directory.Exists(targetDir))
                    {
                        Directory.Delete(targetDir, recursive: true);
                    }
                    Directory.CreateDirectory(targetDir);

                    using var fs = File.OpenRead(tempArchive);
                    using var reader = ReaderFactory.OpenReader(fs);
                    var options = new ExtractionOptions { ExtractFullPath = true, Overwrite = true };
                    while (reader.MoveToNextEntry())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!reader.Entry.IsDirectory)
                        {
                            reader.WriteEntryToDirectory(targetDir, options);
                        }
                    }
                }, cancellationToken);

                return IsVoiceDownloaded(voiceId);
            }
            catch
            {
                return false;
            }
            finally
            {
                try { if (File.Exists(tempArchive)) File.Delete(tempArchive); } catch { }
            }
        }
        finally
        {
            _downloadGate.Release();
        }
    }

    public async Task<(byte[] PcmBytes, int SampleRate)?> SynthesizePcm16Async(
        string voiceId,
        string text,
        float speed = 1.0f,
        int trailingSilenceMs = 0,
        CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text)) return null;

        string normalized = TtsTextPreprocessor.NormalizeForSpeech(text);
        if (string.IsNullOrWhiteSpace(normalized)) return null;

        var paths = ResolveModelPaths(voiceId);
        if (paths == null) return null;

        await _synthGate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            return await Task.Run<(byte[] PcmBytes, int SampleRate)?>(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureEngineLoaded(voiceId, paths.Value);

                float clampedSpeed = Math.Clamp(speed, 0.5f, 2.5f);
                var audio = _activeTts!.Generate(normalized, clampedSpeed, 0);
                if (audio == null || audio.Samples == null || audio.Samples.Length == 0)
                    return null;

                byte[] pcm = WavEncoder.EncodePcm16Bytes(audio.Samples, audio.SampleRate, trimSilence: true, trailingSilenceMs: trailingSilenceMs);
                return (pcm, audio.SampleRate);
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _synthGate.Release();
        }
    }

    public async Task<byte[]?> SynthesizeWavAsync(
        string voiceId,
        string text,
        float speed = 1.0f,
        int trailingSilenceMs = 0,
        CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text)) return null;

        string normalized = TtsTextPreprocessor.NormalizeForSpeech(text);
        if (string.IsNullOrWhiteSpace(normalized)) return null;

        var paths = ResolveModelPaths(voiceId);
        if (paths == null) return null;

        await _synthGate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureEngineLoaded(voiceId, paths.Value);

                float clampedSpeed = Math.Clamp(speed, 0.5f, 2.5f);
                var audio = _activeTts!.Generate(normalized, clampedSpeed, 0);
                if (audio == null || audio.Samples == null || audio.Samples.Length == 0)
                    return null;

                return WavEncoder.EncodePcm16Mono(audio.Samples, audio.SampleRate, trimSilence: true, trailingSilenceMs: trailingSilenceMs);
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _synthGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _activeTts?.Dispose();
        _activeTts = null;
        _downloadGate.Dispose();
        _synthGate.Dispose();
    }
}
