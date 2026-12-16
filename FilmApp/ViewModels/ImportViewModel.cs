using System.Collections.ObjectModel;
using FilmApp.Services;
using FilmApp.Services.Tmdb;
using Microsoft.Extensions.Configuration;

namespace FilmApp.ViewModels;

/// <summary>Строка результата поиска TMDB.</summary>
public class ImportItemViewModel
{
    public ImportItemViewModel(TmdbSearchItem item, string imageBaseUrl)
    {
        TmdbId = item.Id;
        Title = string.IsNullOrWhiteSpace(item.Title) ? "Без названия" : item.Title.Trim();
        YearText = item.ReleaseDate is { Length: >= 4 } date ? date[..4] : "Год неизвестен";
        PosterUrl = string.IsNullOrWhiteSpace(item.PosterPath) ? null : imageBaseUrl + item.PosterPath;
    }

    public int TmdbId { get; }
    public string Title { get; }
    public string YearText { get; }
    public string? PosterUrl { get; }
}

/// <summary>Импорт фильмов из TMDB: поиск и добавление в каталог (раздел администратора).</summary>
public class ImportViewModel : ViewModelBase
{
    private readonly TmdbClient _tmdb;
    private readonly MovieImportService _importer;
    private readonly string _imageBaseUrl;

    private string _searchText = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;

    public ImportViewModel(TmdbClient tmdb, MovieImportService importer, IConfiguration config)
    {
        _tmdb = tmdb;
        _importer = importer;
        _imageBaseUrl = (config["Tmdb:ImageBaseUrl"] ?? "https://image.tmdb.org/t/p/w342").TrimEnd('/');

        SearchCommand = new AsyncRelayCommand(SearchAsync, () => !string.IsNullOrWhiteSpace(SearchText));
        ImportCommand = new AsyncRelayCommand(ImportAsync, p => p is ImportItemViewModel);
    }

    public ObservableCollection<ImportItemViewModel> Results { get; } = new();

    public AsyncRelayCommand SearchCommand { get; }
    public AsyncRelayCommand ImportCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set => SetProperty(ref _searchText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
                OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);

    public bool IsStatusError
    {
        get => _isStatusError;
        private set => SetProperty(ref _isStatusError, value);
    }

    private async Task SearchAsync()
    {
        SetStatus(string.Empty, false);

        try
        {
            var items = await _tmdb.SearchMoviesAsync(SearchText);

            Results.Clear();
            foreach (var item in items.Where(i => i.Id > 0))
                Results.Add(new ImportItemViewModel(item, _imageBaseUrl));

            if (Results.Count == 0)
                SetStatus("Ничего не найдено. Попробуйте изменить запрос.", false);
        }
        catch (TmdbException ex)
        {
            SetStatus(ex.Message, true);
        }
    }

    private async Task ImportAsync(object? parameter)
    {
        if (parameter is not ImportItemViewModel item)
            return;

        var result = await _importer.ImportByTmdbIdAsync(item.TmdbId);

        if (!result.Success)
            SetStatus(result.Error ?? "Не удалось добавить фильм.", true);
        else if (result.AlreadyExisted)
            SetStatus($"Фильм «{result.Movie!.Title}» уже есть в каталоге.", false);
        else
            SetStatus($"Фильм «{result.Movie!.Title}» добавлен в каталог.", false);
    }

    private void SetStatus(string message, bool isError)
    {
        IsStatusError = isError;
        StatusMessage = message;
    }
}