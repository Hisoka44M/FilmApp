using System.Collections.ObjectModel;
using FilmApp.Services;
using FilmApp.Services.Recommendations;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Строка списка рекомендаций</summary>
public class RecommendationItemViewModel
{
    public RecommendationItemViewModel(RecommendedMovie recommended, double topScore)
    {
        MovieID = recommended.Movie.MovieID;
        Title = recommended.Movie.Title;
        PosterUrl = recommended.Movie.PosterUrl;
        YearText = recommended.Movie.ReleaseYear?.ToString() ?? "Год неизвестен";

        // Совпадение показываем в процентах от лучшего варианта в списке
        int percent = topScore > 0 ? (int)Math.Round(recommended.Score / topScore * 100) : 0;
        MatchText = $"Совпадение с вашими вкусами: {percent}%";
    }

    public int MovieID { get; }
    public string Title { get; }
    public string? PosterUrl { get; }
    public string YearText { get; }
    public string MatchText { get; }
}

/// <summary>Страница рекомендаций: непросмотренные фильмы, подобранные по оценкам пользователя</summary>
public class RecommendationsViewModel : ViewModelBase, IRefreshable
{
    private readonly RecommendationService _recommendations;
    private readonly UserSession _session;
    private string _errorMessage = string.Empty;

    public RecommendationsViewModel(RecommendationService recommendations, UserSession session)
    {
        _recommendations = recommendations;
        _session = session;

        OpenCommand = new RelayCommand(p =>
        {
            if (p is RecommendationItemViewModel item)
                MovieOpened?.Invoke(item.MovieID);
        });
    }

    public ObservableCollection<RecommendationItemViewModel> Items { get; } = new();

    public RelayCommand OpenCommand { get; }

    /// <summary>Срабатывает, когда пользователь открыл фильм</summary>
    public event Action<int>? MovieOpened;

    public bool IsEmpty => Items.Count == 0;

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

    public async Task LoadAsync()
    {
        try
        {
            var list = await _recommendations.GetRecommendationsAsync(_session.CurrentUser?.UserID ?? 0);
            double top = list.Count > 0 ? list.Max(r => r.Score) : 0;

            Items.Clear();
            foreach (var recommended in list)
                Items.Add(new RecommendationItemViewModel(recommended, top));

            ErrorMessage = string.Empty;
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить рекомендации");
            ErrorMessage = "Не удалось загрузить рекомендации. Подробности в журнале.";
        }
    }
}