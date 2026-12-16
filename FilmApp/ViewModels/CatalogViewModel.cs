using System.Collections.ObjectModel;
using FilmApp.Models;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Карточка фильма в каталоге: обложка, название, год, жанры и средний рейтинг.</summary>
public class MovieCardViewModel
{
    public MovieCardViewModel(Movie movie, double? averageRating)
    {
        Movie = movie;
        AverageRating = averageRating;
    }

    public Movie Movie { get; }
    public double? AverageRating { get; }

    public int MovieID => Movie.MovieID;
    public string Title => Movie.Title;
    public string? PosterUrl => Movie.PosterUrl;
    public bool NoPoster => string.IsNullOrWhiteSpace(Movie.PosterUrl);

    public string InfoText
    {
        get
        {
            var parts = new List<string>();
            if (Movie.ReleaseYear is int year)
                parts.Add(year.ToString());
            parts.AddRange(Movie.MovieGenres.Select(g => g.Genre.GenreName).Take(2));
            return string.Join(" · ", parts);
        }
    }

    public string RatingText => AverageRating is double r ? $"★ {r:0.0}" : "Нет оценок";
}

/// <summary>Каталог: поиск по названию и сетка карточек фильмов.</summary>
public class CatalogViewModel : ViewModelBase, IRefreshable
{
    private readonly CatalogService _catalog;
    private readonly ViewingService _viewings;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _version;
    private string _searchText = string.Empty;
    private string _errorMessage = string.Empty;

    public CatalogViewModel(CatalogService catalog, ViewingService viewings)
    {
        _catalog = catalog;
        _viewings = viewings;

        OpenMovieCommand = new RelayCommand(p =>
        {
            if (p is MovieCardViewModel card)
                MovieOpened?.Invoke(card.MovieID);
        });
    }

    public ObservableCollection<MovieCardViewModel> Movies { get; } = new();

    public RelayCommand OpenMovieCommand { get; }

    /// <summary>Срабатывает, когда пользователь нажал на карточку фильма.</summary>
    public event Action<int>? MovieOpened;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                OnPropertyChanged(nameof(EmptyText));
                _ = LoadAsync();
            }
        }
    }

    public bool IsEmpty => Movies.Count == 0;

    public string EmptyText => string.IsNullOrWhiteSpace(SearchText)
        ? "Каталог пока пуст. Администратор может добавить фильмы через импорт из TMDB."
        : "По вашему запросу ничего не найдено.";

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Загружает фильмы по текущему запросу. Быстрые повторные вызовы (набор текста) отбрасываются.</summary>
    public async Task LoadAsync()
    {
        int version = ++_version;
        await Task.Delay(250);
        if (version != _version)
            return;

        await _gate.WaitAsync();
        try
        {
            if (version != _version)
                return;

            var movies = await _catalog.SearchAsync(SearchText);
            var ratings = await _viewings.GetAverageRatingsAsync(movies.Select(m => m.MovieID).ToList());

            if (version != _version)
                return;

            Movies.Clear();
            foreach (var movie in movies)
                Movies.Add(new MovieCardViewModel(movie, ratings.TryGetValue(movie.MovieID, out double r) ? r : null));

            ErrorMessage = string.Empty;
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить каталог");
            ErrorMessage = "Не удалось загрузить каталог. Подробности в журнале.";
        }
        finally
        {
            _gate.Release();
        }
    }
}