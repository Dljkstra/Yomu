using SherpaOnnx;

namespace MangaReader.Tests;

public class BundledVoiceSynthesisTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MangaReader.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate MangaReader.slnx");
    }

    [Fact]
    public void BundledDanielaVoice_WithSharedPrunedEspeakData_SynthesizesValidSpanishSpeech()
    {
        string root = FindRepoRoot();
        string voicesDir = Path.Combine(root, "src", "MangaReader.UI", "TtsVoices");
        string sharedEspeak = Path.Combine(voicesDir, "espeak-ng-data");
        string danielaDir = Path.Combine(voicesDir, "es-AR-daniela");

        Assert.True(Directory.Exists(sharedEspeak), $"Missing shared espeak-ng-data at {sharedEspeak}");
        Assert.True(Directory.Exists(danielaDir), $"Missing bundled Daniela voice at {danielaDir}");

        string? onnx = Directory.EnumerateFiles(danielaDir, "*.onnx", SearchOption.AllDirectories).FirstOrDefault();
        string? tokens = Directory.EnumerateFiles(danielaDir, "tokens.txt", SearchOption.AllDirectories).FirstOrDefault();
        Assert.NotNull(onnx);
        Assert.NotNull(tokens);

        var cfg = new OfflineTtsConfig();
        cfg.Model.Vits.Model = onnx!;
        cfg.Model.Vits.Tokens = tokens!;
        cfg.Model.Vits.DataDir = sharedEspeak;
        cfg.Model.NumThreads = 2;
        cfg.Model.Provider = "cpu";

        using var tts = new OfflineTts(cfg);
        var audio = tts.Generate("Hola, bienvenida a la lectura sin conexión en Yomu.", 1.0f, 0);

        Assert.NotNull(audio);
        Assert.True(audio.SampleRate >= 16000, $"Unexpected sample rate: {audio.SampleRate}");
        Assert.True(audio.Samples != null && audio.Samples.Length > 10000, "Synthesized audio is unexpectedly empty or short.");
    }
}
