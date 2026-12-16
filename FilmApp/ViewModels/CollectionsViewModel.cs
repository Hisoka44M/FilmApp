using System.Collections.ObjectModel;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Карточка подборки в списке.</summary>
public class CollectionCardViewModel
{
    private readonly CollectionSummary _summary;

    public CollectionCardViewModel(CollectionSummary summary) => _summary = summary;

    public int CollectionID => _summary.CollectionID;
    public string Name => _summary.Name;
    public string DescriptionText => _summary.Description ?? string.Empty;
    public string CountText => $"Фильмов: {_summary.MovieCount} · Вложенных подборок: {_summary.ChildCount}";
}

/// <summary>Список подборок пользователя и создание новой подборки.</summary>
public class CollectionsViewModel : ViewModelBase, IRefreshable
{
    private readonly CollectionService _collections;
    private readonly UserSession _session;

    private bool _isCreating;
    private string _newName = string.Empty;
    private string _newDescription = string.Empty;
    private string _errorMessage = string.Empty;

    public CollectionsViewModel(CollectionService collections, UserSession session)
    {
        _collections = collections;
        _session = session;

        ShowCreateCommand = new RelayCommand(() =>
        {
            ErrorMessage = string.Empty;
            IsCreating = true;
        });
        CancelCreateCommand = new RelayCommand(() =>
        {
            ErrorMessage = string.Empty;
            IsCreating = false;
        });
        CreateCommand = new AsyncRelayCommand(CreateAsync);
        OpenCommand = new RelayCommand(p =>
        {
            if (p is CollectionCardViewModel card)
                CollectionOpened?.Invoke(card.CollectionID);
        });
    }

    public ObservableCollection<CollectionCardViewModel> Items { get; } = new();

    public RelayCommand ShowCreateCommand { get; }
    public RelayCommand CancelCreateCommand { get; }
    public AsyncRelayCommand CreateCommand { get; }
    public RelayCommand OpenCommand { get; }

    /// <summary>Срабатывает, когда пользователь открыл подборку.</summary>
    public event Action<int>? CollectionOpened;

    private int UserId => _session.CurrentUser?.UserID ?? 0;

    public bool IsCreating
    {
        get => _isCreating;
        private set => SetProperty(ref _isCreating, value);
    }

    public string NewName
    {
        get => _newName;
        set => SetProperty(ref _newName, value ?? string.Empty);
    }

    public string NewDescription
    {
        get => _newDescription;
        set => SetProperty(ref _newDescription, value ?? string.Empty);
    }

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
            var summaries = await _collections.GetSummariesAsync(UserId);

            Items.Clear();
            foreach (var summary in summaries)
                Items.Add(new CollectionCardViewModel(summary));

            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить подборки");
            ErrorMessage = "Не удалось загрузить подборки. Подробности в журнале.";
        }
    }

    private async Task CreateAsync()
    {
        var result = await _collections.CreateAsync(UserId, NewName, NewDescription);
        if (!result.Success)
        {
            ErrorMessage = result.Error ?? "Не удалось создать подборку.";
            return;
        }

        NewName = string.Empty;
        NewDescription = string.Empty;
        ErrorMessage = string.Empty;
        IsCreating = false;
        await LoadAsync();
    }
}