using MangaReader.Domain.Common;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

/// <summary>
/// Reproductor de ambiente sonoro 100% offline para el lector de libros EPUB.
/// Mantiene un bucle continuo sin saltos y control independiente de volumen.
/// </summary>
public sealed class AmbientAudioService : IDisposable
{
    private MediaPlayer? _player;
    private InMemoryRandomAccessStream? _stream;
    private MediaSource? _source;
    private AmbientPreset _currentPreset = AmbientPreset.Off;
    private double _volume = 0.35;
    private bool _disposed;

    public AmbientPreset CurrentPreset => _currentPreset;
    public double Volume => _volume;
    public bool IsPlaying => _currentPreset != AmbientPreset.Off;

    public void SetVolume(double volume)
    {
        _volume = Math.Clamp(volume, 0.0, 1.0);
        if (_player != null)
        {
            try { _player.Volume = _volume; } catch { }
        }
    }

    public async Task SetPresetAsync(AmbientPreset preset)
    {
        if (_disposed) return;
        if (preset == _currentPreset && _player != null) return;

        Stop();
        _currentPreset = preset;

        if (preset == AmbientPreset.Off) return;

        try
        {
            byte[] wavBytes = await Task.Run(() => AmbientSoundGenerator.GenerateLoopWav(preset, durationSeconds: 8));
            if (wavBytes.Length == 0 || _disposed || _currentPreset != preset) return;

            var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(wavBytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);

            var source = MediaSource.CreateFromStream(stream, "audio/wav");

            if (_disposed || _currentPreset != preset)
            {
                source.Dispose();
                stream.Dispose();
                return;
            }

            _player ??= new MediaPlayer { IsLoopingEnabled = true };
            _stream = stream;
            _source = source;
            _player.Volume = _volume;
            _player.Source = source;
            _player.Play();
        }
        catch
        {
            Stop();
        }
    }

    public void Stop()
    {
        _currentPreset = AmbientPreset.Off;
        if (_player != null)
        {
            try
            {
                _player.Pause();
                _player.Source = null;
            }
            catch { }
        }
        _source?.Dispose();
        _source = null;
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _player?.Dispose();
        _player = null;
    }
}
