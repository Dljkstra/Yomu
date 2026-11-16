using System.Text.Json;
using System.Text.Json.Serialization;

namespace MangaReader.Domain.Models;

/// <summary>
/// Localizador de una anotacion dentro de un capitulo, anclado por texto
/// (indice de bloque + offsets) y no por posicion de layout, para poder
/// re-aplicar el resaltado al volver a renderizar el capitulo.
/// </summary>
public sealed class AnnotationLocator
{
    [JsonPropertyName("blocks")]
    public List<LocatorBlock> Blocks { get; set; } = new();

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("prefix")]
    public string? Prefix { get; set; }

    [JsonPropertyName("suffix")]
    public string? Suffix { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static AnnotationLocator? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<AnnotationLocator>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}

public sealed class LocatorBlock
{
    [JsonPropertyName("pidx")]
    public int Pidx { get; set; }

    [JsonPropertyName("start")]
    public int Start { get; set; }

    [JsonPropertyName("end")]
    public int End { get; set; }

    /// <summary>Segmento de texto esperado en ese bloque (para verificar los offsets).</summary>
    [JsonPropertyName("t")]
    public string? T { get; set; }
}
