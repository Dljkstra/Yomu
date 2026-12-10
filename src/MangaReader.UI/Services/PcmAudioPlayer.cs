using System.Runtime.InteropServices;

namespace MangaReader.UI.Services;

/// <summary>
/// Reproductor de audio PCM 16-bit mono de latencia ultra baja sobre winmm.dll.
/// Mantiene el dispositivo abierto durante toda la sesión de lectura para evitar
/// pausas y bloqueos de MediaFoundation entre frases.
/// </summary>
public sealed class PcmAudioPlayer : IDisposable
{
    private delegate void WaveOutProc(IntPtr hwo, int uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    private const int CALLBACK_FUNCTION = 0x00030000;
    private const int WOM_DONE = 0x3BD;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WAVEFORMATEX lpFormat, WaveOutProc dwCallback, IntPtr dwInstance, int dwFlags);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutPause(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutRestart(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

    private readonly object _lock = new();
    private IntPtr _hWaveOut;
    private int _openSampleRate;
    private readonly WaveOutProc _callbackDelegate;
    private readonly Dictionary<IntPtr, (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done)> _inFlight = new();
    private bool _disposed;

    public PcmAudioPlayer()
    {
        _callbackDelegate = OnWaveOutCallback;
    }

    private void EnsureOpen(int sampleRate)
    {
        IntPtr oldDevice = IntPtr.Zero;
        List<KeyValuePair<IntPtr, (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done)>>? oldPending = null;

        lock (_lock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PcmAudioPlayer));
            if (_hWaveOut != IntPtr.Zero && _openSampleRate == sampleRate) return;

            if (_hWaveOut != IntPtr.Zero)
            {
                oldDevice = _hWaveOut;
                _hWaveOut = IntPtr.Zero;
                _openSampleRate = 0;
                oldPending = _inFlight.ToList();
                _inFlight.Clear();
            }
        }

        if (oldDevice != IntPtr.Zero)
        {
            ResetAndCloseDevice(oldDevice, oldPending);
        }

        lock (_lock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PcmAudioPlayer));
            if (_hWaveOut != IntPtr.Zero && _openSampleRate == sampleRate) return;

            var fmt = new WAVEFORMATEX
            {
                wFormatTag = 1, // PCM
                nChannels = 1,
                nSamplesPerSec = (uint)sampleRate,
                wBitsPerSample = 16,
                nBlockAlign = 2,
                nAvgBytesPerSec = (uint)(sampleRate * 2),
                cbSize = 0
            };

            int res = waveOutOpen(out _hWaveOut, 0xFFFFFFFF, ref fmt, _callbackDelegate, IntPtr.Zero, CALLBACK_FUNCTION);
            if (res != 0 || _hWaveOut == IntPtr.Zero)
                throw new InvalidOperationException($"waveOutOpen failed with code {res}");

            _openSampleRate = sampleRate;
        }
    }

    private void OnWaveOutCallback(IntPtr hwo, int uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (uMsg != WOM_DONE || dwParam1 == IntPtr.Zero) return;

        // Regla estricta de Win32 WaveOutProc: jamás tomar locks compartidos con waveOutReset
        // ni invocar waveOutUnprepareHeader dentro del hilo callback de winmm.dll (provoca deadlock).
        ThreadPool.QueueUserWorkItem(static state =>
        {
            var (player, hdrPtr) = ((PcmAudioPlayer, IntPtr))state!;
            player.CompleteBuffer(hdrPtr);
        }, (this, dwParam1));
    }

    private void CompleteBuffer(IntPtr hdrPtr)
    {
        (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done) entry;
        bool found;
        lock (_lock)
        {
            found = _inFlight.Remove(hdrPtr, out entry);
            if (found && entry.Device != IntPtr.Zero && entry.Device == _hWaveOut)
            {
                try { waveOutUnprepareHeader(entry.Device, hdrPtr, Marshal.SizeOf<WAVEHDR>()); } catch { }
            }
        }

        if (!found) return;

        if (entry.DataHandle.IsAllocated) entry.DataHandle.Free();
        if (entry.HdrHandle.IsAllocated) entry.HdrHandle.Free();
        entry.Done.TrySetResult(true);
    }

    /// <summary>
    /// Encola un bloque PCM16 (sin cabecera WAV) y devuelve la tarea que finaliza al terminar de sonar.
    /// </summary>
    public Task EnqueueAsync(byte[] pcm16Bytes, int sampleRate, CancellationToken cancellationToken = default)
    {
        if (pcm16Bytes == null || pcm16Bytes.Length == 0) return Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();

        EnsureOpen(sampleRate);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dataHandle = GCHandle.Alloc(pcm16Bytes, GCHandleType.Pinned);
        var hdr = new WAVEHDR
        {
            lpData = dataHandle.AddrOfPinnedObject(),
            dwBufferLength = (uint)pcm16Bytes.Length
        };
        var hdrHandle = GCHandle.Alloc(hdr, GCHandleType.Pinned);
        IntPtr hdrPtr = hdrHandle.AddrOfPinnedObject();

        lock (_lock)
        {
            if (_disposed || _hWaveOut == IntPtr.Zero)
            {
                dataHandle.Free();
                hdrHandle.Free();
                return Task.CompletedTask;
            }

            _inFlight[hdrPtr] = (_hWaveOut, dataHandle, hdrHandle, tcs);
            int prep = waveOutPrepareHeader(_hWaveOut, hdrPtr, Marshal.SizeOf<WAVEHDR>());
            if (prep != 0)
            {
                _inFlight.Remove(hdrPtr);
                dataHandle.Free();
                hdrHandle.Free();
                throw new InvalidOperationException($"waveOutPrepareHeader failed: {prep}");
            }

            int wr = waveOutWrite(_hWaveOut, hdrPtr, Marshal.SizeOf<WAVEHDR>());
            if (wr != 0)
            {
                _inFlight.Remove(hdrPtr);
                try { waveOutUnprepareHeader(_hWaveOut, hdrPtr, Marshal.SizeOf<WAVEHDR>()); } catch { }
                dataHandle.Free();
                hdrHandle.Free();
                throw new InvalidOperationException($"waveOutWrite failed: {wr}");
            }
        }

        if (cancellationToken.CanBeCanceled)
        {
            cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        }

        return tcs.Task;
    }

    public void Pause()
    {
        IntPtr h;
        lock (_lock) { h = _hWaveOut; }
        if (h != IntPtr.Zero)
        {
            try { waveOutPause(h); } catch { }
        }
    }

    public void Resume()
    {
        IntPtr h;
        lock (_lock) { h = _hWaveOut; }
        if (h != IntPtr.Zero)
        {
            try { waveOutRestart(h); } catch { }
        }
    }

    public void Stop()
    {
        IntPtr h;
        lock (_lock) { h = _hWaveOut; }
        if (h == IntPtr.Zero) return;

        // Llamar waveOutReset FUERA de _lock para no bloquear al hilo callback de winmm.dll.
        try { waveOutReset(h); } catch { }

        List<KeyValuePair<IntPtr, (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done)>> pending;
        lock (_lock)
        {
            pending = _inFlight.Where(kv => kv.Value.Device == h).ToList();
            foreach (var kv in pending)
            {
                _inFlight.Remove(kv.Key);
                if (_hWaveOut == h)
                {
                    try { waveOutUnprepareHeader(h, kv.Key, Marshal.SizeOf<WAVEHDR>()); } catch { }
                }
            }
        }

        foreach (var kv in pending)
        {
            if (kv.Value.DataHandle.IsAllocated) kv.Value.DataHandle.Free();
            if (kv.Value.HdrHandle.IsAllocated) kv.Value.HdrHandle.Free();
            kv.Value.Done.TrySetResult(false);
        }
    }

    private static void ResetAndCloseDevice(
        IntPtr device,
        List<KeyValuePair<IntPtr, (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done)>>? pending)
    {
        if (device == IntPtr.Zero) return;

        try { waveOutReset(device); } catch { }

        if (pending != null)
        {
            foreach (var kv in pending)
            {
                try { waveOutUnprepareHeader(device, kv.Key, Marshal.SizeOf<WAVEHDR>()); } catch { }
                if (kv.Value.DataHandle.IsAllocated) kv.Value.DataHandle.Free();
                if (kv.Value.HdrHandle.IsAllocated) kv.Value.HdrHandle.Free();
                kv.Value.Done.TrySetResult(false);
            }
        }

        try { waveOutClose(device); } catch { }
    }

    public void Dispose()
    {
        IntPtr device;
        List<KeyValuePair<IntPtr, (IntPtr Device, GCHandle DataHandle, GCHandle HdrHandle, TaskCompletionSource<bool> Done)>> pending;

        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            device = _hWaveOut;
            _hWaveOut = IntPtr.Zero;
            _openSampleRate = 0;
            pending = _inFlight.ToList();
            _inFlight.Clear();
        }

        ResetAndCloseDevice(device, pending);
    }
}
