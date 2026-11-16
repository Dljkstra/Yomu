using System.Xml.Serialization;

namespace MangaReader.Domain.Models;

[XmlRoot("ComicInfo")]
public class ComicInfo
{
    [XmlElement("Title")]
    public string? Title { get; set; }

    [XmlElement("Series")]
    public string? Series { get; set; }

    [XmlElement("Number")]
    public string? Number { get; set; }

    [XmlElement("Volume")]
    public int? Volume { get; set; }

    [XmlElement("Summary")]
    public string? Summary { get; set; }

    [XmlElement("Writer")]
    public string? Writer { get; set; }

    [XmlElement("Penciller")]
    public string? Penciller { get; set; }

    [XmlElement("Publisher")]
    public string? Publisher { get; set; }

    [XmlElement("Genre")]
    public string? Genre { get; set; }

    [XmlElement("LanguageISO")]
    public string? LanguageISO { get; set; }

    [XmlElement("PageCount")]
    public int PageCount { get; set; }

    [XmlElement("Manga")]
    public string? Manga { get; set; } // "Yes", "YesAndRightToLeft", "No"
}
