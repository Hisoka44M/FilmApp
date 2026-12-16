using System.Windows;
using FilmApp.Models;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Страница фильма: данные о фильме и просмотр текущего пользователя (статус, оценка, отзыв).</summary>
public class MovieDetailsViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<string> RatingList =
        new[] { "Без оценки" }.Concat(Enumerable.Range(1, 10).Select(i => i.ToString())).ToArray();

    private readonly int _movieId;
    private readonly CatalogService _catalog;
    private readonly ViewingService _viewings;
    private readonly UserSession _session;

    private Movie? _movie;
    private Viewing? _viewing;
    private double? _average;
    private int _ratingIndex;
    private string _reviewText = string.Empty;
    private DateTime? _viewDate = DateTime.Today;
    private string _message = string.Empty;
    private bool _isError;

    public MovieDetailsViewModel(int movieId, CatalogService catalog, ViewingService viewings, UserSession session)
    {
        _movieId = movieId;
        _catalog = catalog;
        _viewings = viewings;
        _session = session;

        BackCommand = new RelayCommand(() => BackRequested?.Invoke());
        MarkWatchedCommand = new AsyncRelayCommand(MarkWatchedAsync, () => HasMovie);
        PlanCommand = new AsyncRelayCommand(PlanAsync, () => HasMovie && _viewing?.Status != ViewingStatus.Planned);
        RemoveCommand = new AsyncRelayCommand(RemoveAsync, () => _viewing is not null);
    }

    /// <summary>Срабатывает по кнопке «Назад».</summary>
    public event Action? BackRequested;

    public RelayCommand BackCommand { get; }
    public AsyncRelayCommand MarkWatchedCommand { get; }
    public AsyncRelayCommand PlanCommand { get; }
    public AsyncRelayCommand RemoveCommand { get; }

    private int UserId => _session.CurrentUser?.UserID ?? 0;

    // Данные о фильме
    public bool HasMovie => _movie is not null;
    public string Title => _movie?.Title ?? string.Empty;
    public string? PosterUrl => _movie?.PosterUrl;
    public bool NoPoster => string.IsNullOrWhiteSpace(_movie?.PosterUrl);

    public string MetaText
    {
        get
        {
            var parts = new List<string>();
            if (_movie?.ReleaseYear is int year)
                parts.Add(year.ToString());
            if (_movie?.Duration is int minutes)
                parts.Add($"{minutes} мин");
            return string.Join(" · ", parts);
        }
    }

    public string GenresText => Join(_movie?.MovieGenres.Select(g => g.Genre.GenreName));

    public string DirectorsText => Join(_movie?.MoviePersons
        .Where(p => p.Role == PersonRole.Director).Select(p => p.Person.FullName));

    public string ActorsText => Join(_movie?.MoviePersons
        .Where(p => p.Role == PersonRole.Actor).Select(p => p.Person.FullName));

    public string Description => string.IsNullOrWhiteSpace(_movie?.Description)
        ? "Описание отсутствует."
        : _movie!.Description!;

    public string AverageText => _average is double a ? $"★ {a:0.0}" : "Нет оценок";

    // Мой просмотр 
    public IReadOnlyList<string> RatingOptions => RatingList;

    public string StatusText => _viewing is null
        ? "Фильма нет в вашем списке"
        : _viewing.Status == ViewingStatus.Watched ? "Просмотрен" : "В планах";

    public string MarkWatchedText => _viewing?.Status == ViewingStatus.Watched
        ? "Сохранить оценку и отзыв"
        : "Отметить просмотренным";

    /// <summary>Индекс в списке оценок: 0 означает «Без оценки», остальные совпадают с оценкой.</summary>
    public int RatingIndex
    {
        get => _ratingIndex;
        set => SetProperty(ref _ratingIndex, value < 0 ? 0 : value);
    }

    public string ReviewText
    {
        get => _reviewText;
        set => SetProperty(ref _reviewText, value ?? string.Empty);
    }

    public DateTime? ViewDate
    {
        get => _viewDate;
        set => SetProperty(ref _viewDate, value);
    }

    public string Message
    {
        get => _message;
        private set
        {
            if (SetProperty(ref _message, value))
                OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public bool IsError
    {
        get => _isError;
        private set => SetProperty(ref _isError, value);
    }

    /// <summary>Загружает фильм и просмотр пользователя.</summary>
    public async Task LoadAsync()
    {
        try
        {
            _movie = await _catalog.GetMovieAsync(_movieId);
            if (_movie is null)
            {
                SetMessage("Фильм не найден.", true);
            }
            else
            {
                await RefreshUserStateAsync();
            }
            OnPropertyChanged(string.Empty);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить фильм {MovieId}", _movieId);
            SetMessage("Не удалось загрузить фильм. Подробности в журнале.", true);
        }
    }

    private async Task MarkWatchedAsync()
    {
        int? rating = RatingIndex == 0 ? null : RatingIndex;
        var result = await _viewings.MarkWatchedAsync(UserId, _movieId, rating, ReviewText, ViewDate);

        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось сохранить.", true);
            return;
        }

        await RefreshUserStateAsync();
        SetMessage("Сохранено.", false);
        OnPropertyChanged(string.Empty);
    }

    private async Task PlanAsync()
    {
        if (_viewing?.Status == ViewingStatus.Watched && (_viewing.Rating is not null || _viewing.ReviewText is not null))
        {
            var answer = MessageBox.Show(
                "При переносе в планы оценка и отзыв будут удалены. Продолжить?",
                "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;
        }

        var result = await _viewings.MarkPlannedAsync(UserId, _movieId);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось сохранить.", true);
            return;
        }

        await RefreshUserStateAsync();
        SetMessage("Фильм добавлен в планы.", false);
        OnPropertyChanged(string.Empty);
    }

    private async Task RemoveAsync()
    {
        var answer = MessageBox.Show(
            "Убрать фильм из вашего списка? Оценка и отзыв будут удалены.",
            "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        var result = await _viewings.RemoveAsync(UserId, _movieId);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось удалить.", true);
            return;
        }

        await RefreshUserStateAsync();
        SetMessage("Фильм убран из вашего списка.", false);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Перечитывает просмотр пользователя и средний рейтинг, заполняет поля формы.</summary>
    private async Task RefreshUserStateAsync()
    {
        _viewing = await _viewings.GetViewingAsync(UserId, _movieId);
        _average = await _viewings.GetAverageRatingAsync(_movieId);

        if (_viewing?.Status == ViewingStatus.Watched)
        {
            RatingIndex = _viewing.Rating ?? 0;
            ReviewText = _viewing.ReviewText ?? string.Empty;
            ViewDate = _viewing.ViewDate;
        }
        else
        {
            RatingIndex = 0;
            ReviewText = string.Empty;
            ViewDate = DateTime.Today;
        }
    }

    private void SetMessage(string message, bool isError)
    {
        IsError = isError;
        Message = message;
    }

    private static string Join(IEnumerable<string>? names)
    {
        var list = names?.ToList() ?? new List<string>();
        return list.Count == 0 ? "—" : string.Join(", ", list);
    }
}