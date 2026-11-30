using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Services;

namespace MangaReader.Tests;

public class GoogleDriveServiceTests
{
    [Fact]
    public void TryExtractFileId_ValidFileViewUrl_ExtractsIdAndRejectsFolder()
    {
        var svc = new GoogleDriveService();
        const string url = "https://drive.google.com/file/d/1Ak9qn5CCfoslshpJfYkvGeEZOmVmz7VL/view";

        Assert.True(svc.TryExtractFileId(url, out string fileId));
        Assert.Equal("1Ak9qn5CCfoslshpJfYkvGeEZOmVmz7VL", fileId);
        Assert.False(svc.TryExtractFolderId(url, out _));
    }

    [Fact]
    public void TryExtractFolderId_FolderUrl_ExtractsIdAndRejectsFile()
    {
        var svc = new GoogleDriveService();
        const string url = "https://drive.google.com/drive/folders/1AbCdEfGhIjKlMnOpQrStUvWxYz012345";

        Assert.True(svc.TryExtractFolderId(url, out string folderId));
        Assert.Equal("1AbCdEfGhIjKlMnOpQrStUvWxYz012345", folderId);
        Assert.False(svc.TryExtractFileId(url, out _));
    }

    [Fact]
    public void ParseSingleFileHtml_EpubTitle_ExtractsNameExtensionAndSupportedFlag()
    {
        const string html = "<html><head><title>La tienda - Stephen King.epub - Google Drive</title></head></html>";

        DriveNode node = GoogleDriveService.ParseSingleFileHtml("1Ak9qn5CCfoslshpJfYkvGeEZOmVmz7VL", html);

        Assert.Equal(DriveNodeKind.File, node.Kind);
        Assert.Equal("La tienda - Stephen King.epub", node.Name);
        Assert.Equal(".epub", node.Extension);
        Assert.True(node.IsSupportedDocument);
    }

    [Fact]
    public void ParseSingleFileHtml_ImageFile_MarksAsUnsupportedDocument()
    {
        const string html = "<html><head><title>portada.png - Google Drive</title></head></html>";

        DriveNode node = GoogleDriveService.ParseSingleFileHtml("1AbCdEfGhIjKlMnOpQrStUvWxYz012345", html);

        Assert.Equal(".png", node.Extension);
        Assert.False(node.IsSupportedDocument);
    }

    [Fact]
    public void ParseSingleFileHtml_FallbackWhenNoTitle_UsesFileIdAndAllowsDownload()
    {
        DriveNode node = GoogleDriveService.ParseSingleFileHtml("1AbCdEfGhIjKlMnOpQrStUvWxYz012345", "<html></html>");

        Assert.Equal("1AbCdEfGhIjKlMnOpQrStUvWxYz012345", node.Name);
        Assert.Equal(string.Empty, node.Extension);
        Assert.True(node.IsSupportedDocument);
    }
}
