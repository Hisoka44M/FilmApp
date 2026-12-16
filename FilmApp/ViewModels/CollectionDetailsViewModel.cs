using System.Collections.ObjectModel;
using System.Windows;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Карточка фильма на странице подборки.</summary>
public class MovieTileViewModel
{
    public MovieTileViewModel(MovieCardInfo info) => Info = info;

    public MovieCardInfo Info { get; }

    public int MovieID => Info.MovieID;
    public string Title => Info.Title;
    public string? PosterUrl => Info.PosterUrl;
    public bool NoPoster => string.IsNullOrWhiteSpace(Info.PosterUrl);
    public string InfoText => Info.InfoText;
}

/// <summary>Блок вложенной подборки на странице: заголовок и ряд фильмов.</summary>
public class CollectionSectionViewModel
{
    public CollectionSectionViewModel(CollectionSectionInfo info)
    {
        CollectionID = info.CollectionID;
        Name = info.Name;
        CountText = $"Фильмов: {info.MovieCount}";
        Movies = info.Preview.Select(m => new MovieTileViewModel(m)).ToList();
        ShowMore = info.MovieCount > info.Preview.Count;
        MoreText = $"Показано {info.Preview.Count} из {info.MovieCount}. Остальные внутри подборки.";
    }

    public int CollectionID { get; }
    public string Name { get; }
    public string CountText { get; }
    public List<MovieTileViewModel> Movies { get; }
    public bool HasMovies => Movies.Count > 0;
    public bool IsEmpty => Movies.Count == 0;
    public bool ShowMore { get; }
    public string MoreText { get; }
}

/// <summary>Страница подборки: что в ней лежит. Редактирование вынесено на отдельную страницу.</summary>
public class CollectionDetailsViewModel : ViewModelBase, IRefreshable
{
    private readonly int _collectionId;
    private readonly CollectionService _collections;
    private readonly UserSession _session;

    private bool _hasCollection;
    private string _title = string.Empty;
    private string _descriptionText = string.Empty;
    private string _totalText = string.Empty;
    private string _message = string.Empty;

    public CollectionDetailsViewModel(int collectionId, CollectionService collections, UserSession session)
    {
        _collectionId = collectionId;
        _collections = collections;
        _session = session;

        BackCommand = new RelayCommand(() => BackRequested?.Invoke());
        EditCommand = new RelayCommand(() => EditRequested?.Invoke());
        OpenMovieCommand = new RelayCommand(p =>
        {
            if (p is MovieTileViewModel tile)
                MovieOpened?.Invoke(tile.MovieID);
        });
        OpenCollectionCommand = new RelayCommand(p =>
        {
            if (p is CollectionSectionViewModel section)
                CollectionOpened?.Invoke(section.CollectionID);
        });
    }

    public event Action? BackRequested;
    public event Action? EditRequested;
    public event Action<int>? MovieOpened;
    public event Action<int>? CollectionOpened;

    public RelayCommand BackCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand OpenMovieCommand { get; }
    public RelayCommand OpenCollectionCommand { get; }

    public ObservableCollection<CollectionSectionViewModel> Sections { get; } = new();
    public ObservableCollection<MovieTileViewModel> Movies { get; } = new();

    private int UserId => _session.CurrentUser?.UserID ?? 0;

    public bool HasCollection
    {
        get => _hasCollection;
        private set => SetProperty(ref _hasCollection, value);
    }

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string DescriptionText
    {
        get => _descriptionText;
        private set
        {
            if (SetProperty(ref _descriptionText, value))
                OnPropertyChanged(nameof(HasDescription));
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(DescriptionText);

    public string TotalText
    {
        get => _totalText;
        private set => SetProperty(ref _totalText, value);
    }

    public bool HasSections => Sections.Count > 0;
    public bool HasMovies => Movies.Count > 0;
    public bool ShowMoviesHeader => HasSections && HasMovies;
    public bool IsEmpty => !HasSections && !HasMovies;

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

    public async Task LoadAsync()
    {
        try
        {
            var page = await _collections.GetPageAsync(UserId, _collectionId);
            if (page is null)
            {
                HasCollection = false;
                Message = "Подборка не найдена.";
                return;
            }

            Title = page.Name;
            DescriptionText = page.Description ?? string.Empty;
            // Число разных фильмов считает дерево паттерна «Компоновщик»
            var tree = await _collections.BuildTreeAsync(UserId, _collectionId);
            int total = tree?.CountMovies() ?? page.TotalMovies;
            TotalText = $"Всего разных фильмов с учётом вложенных подборок: {total}";

            Sections.Clear();
            foreach (var section in page.Sections)
                Sections.Add(new CollectionSectionViewModel(section));

            Movies.Clear();
            foreach (var movie in page.Movies)
                Movies.Add(new MovieTileViewModel(movie));

            Message = string.Empty;
            HasCollection = true;
            OnPropertyChanged(nameof(HasSections));
            OnPropertyChanged(nameof(HasMovies));
            OnPropertyChanged(nameof(ShowMoviesHeader));
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить подборку {Id}", _collectionId);
            Message = "Не удалось загрузить подборку. Подробности в журнале.";
        }
    }
}