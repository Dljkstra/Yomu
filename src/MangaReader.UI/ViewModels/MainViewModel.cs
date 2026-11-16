using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Models;

namespace MangaReader.UI.ViewModels;

public enum MainViewType
{
    MangaLibrary = 0,
    BookLibrary = 1,
    Settings = 2,
    MangaReader = 3,
    EpubReader = 4
}

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private MainViewType _currentView = MainViewType.MangaLibrary;

    [ObservableProperty]
    private bool _isReaderActive = false;

    public MangaLibraryViewModel MangaLibraryVm { get; } = new();
    public BookLibraryViewModel BookLibraryVm { get; } = new();
    public MangaReaderViewModel MangaReaderVm { get; } = new();
    public EpubReaderViewModel EpubReaderVm { get; } = new();
    public SettingsViewModel SettingsVm { get; } = new();

    public MainViewModel()
    {
        MangaLibraryVm.OnOpenBookRequested += OpenManga;
        BookLibraryVm.OnOpenBookRequested += OpenEpub;

        MangaReaderVm.OnCloseRequested += CloseReader;
        EpubReaderVm.OnCloseRequested += CloseReader;
    }

    [RelayCommand]
    public void NavigateTo(int viewIndex)
    {
        if (IsReaderActive)
        {
            CloseReader();
        }
        CurrentView = (MainViewType)viewIndex;
    }

    private void OpenManga(Book book)
    {
        CurrentView = MainViewType.MangaReader;
        IsReaderActive = true;
        _ = MangaReaderVm.OpenBookAsync(book);
    }

    private void OpenEpub(Book book)
    {
        CurrentView = MainViewType.EpubReader;
        IsReaderActive = true;
        _ = EpubReaderVm.OpenBookAsync(book);
    }

    private void CloseReader()
    {
        IsReaderActive = false;
        CurrentView = CurrentView == MainViewType.EpubReader
            ? MainViewType.BookLibrary
            : MainViewType.MangaLibrary;

        _ = MangaLibraryVm.LoadBooksAsync();
        _ = BookLibraryVm.LoadBooksAsync();
    }
}
