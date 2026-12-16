using System.Collections.ObjectModel;
using FilmApp.Models;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Карточка фильма в списке пользователя: обложка, название, статус и оценка.</summary>
public class MyMovieCardViewModel
{
    public MyMovieCardViewModel(Viewing viewing) => Viewing = viewing;

    public Viewing Viewing { get; }

    public int MovieID => Viewing.MovieID;
    public string Title => Viewing.Movie.Title;
    public string? PosterUrl => Viewing.Movie.PosterUrl;
    public bool NoPoster => string.IsNullOrWhiteSpace(Viewing.Movie.PosterUrl);

    public string InfoText
    {
        get
        {
            var parts = new List<string>();
            if (Viewing.Movie.ReleaseYear is int year)
                parts.Add(year.ToString());
            parts.AddRange(Viewing.Movie.MovieGenres.Select(g => g.Genre.GenreName).Take(2));
            return string.Join(" · ", parts);
        }
    }

    public string StatusText => Viewing.Status == ViewingStatus.Watched
        ? (Viewing.Rating is int rating ? $"Просмотрен · ★ {rating}" : "Просмотрен")
        : "В планах";

    public string DateText => Viewing.ViewDate is DateTime date ? date.ToString("dd.MM.yyyy") : string.Empty;
}

/// <summary>Мои фильмы: просмотренные и запланированные с фильтром по статусу.</summary>
public class MyMoviesViewModel : ViewModelBase, IRefreshable
{
    private readonly ViewingService _viewings;
    private readonly UserSession _session;

    private List<Viewing> _all = new();
    private string _filter = "All";
    private string _errorMessage = string.Empty;

    public MyMoviesViewModel(ViewingService viewings, UserSession session)
    {
        _viewings = viewings;
        _session = session;

        SetFilterCommand = new RelayCommand(p =>
        {
            _filter = p as string ?? "All";
            ApplyFilter();
        });

        OpenMovieCommand = new RelayCommand(p =>
        {
            if (p is MyMovieCardViewModel card)
                MovieOpened?.Invoke(card.MovieID);
        });
    }

    public ObservableCollection<MyMovieCardViewModel> Items { get; } = new();

    public RelayCommand SetFilterCommand { get; }
    public RelayCommand OpenMovieCommand { get; }

    /// <summary>Срабатывает, когда пользователь нажал на карточку фильма.</summary>
    public event Action<int>? MovieOpened;

    private int UserId => _session.CurrentUser?.UserID ?? 0;

    public string SummaryText =>
        $"Просмотрено: {_all.Count(v => v.Status == ViewingStatus.Watched)} · " +
        $"В планах: {_all.Count(v => v.Status == ViewingStatus.Planned)}";

    public bool IsEmpty => Items.Count == 0;

    public string EmptyText => _filter switch
    {
        "Watched" => "Просмотренных фильмов пока нет.",
        "Planned" => "Запланированных фильмов пока нет.",
        _ => "В вашем списке пока нет фильмов. Откройте каталог и отметьте фильм просмотренным или добавьте в планы."
    };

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

    /// <summary>Загружает все просмотры пользователя и применяет выбранный фильтр.</summary>
    public async Task LoadAsync()
    {
        try
        {
            _all = await _viewings.GetUserViewingsAsync(UserId);
            ErrorMessage = string.Empty;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить список фильмов пользователя");
            ErrorMessage = "Не удалось загрузить список. Подробности в журнале.";
        }
    }

    private void ApplyFilter()
    {
        IEnumerable<Viewing> source = _filter switch
        {
            "Watched" => _all.Where(v => v.Status == ViewingStatus.Watched),
            "Planned" => _all.Where(v => v.Status == ViewingStatus.Planned),
            _ => _all
        };

        Items.Clear();
        foreach (var viewing in source)
            Items.Add(new MyMovieCardViewModel(viewing));

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(SummaryText));
    }
}