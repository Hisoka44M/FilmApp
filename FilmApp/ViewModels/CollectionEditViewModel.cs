using System.Collections.ObjectModel;
using System.Windows;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Элемент состава подборки на странице редактирования.</summary>
public class CollectionItemViewModel
{
    public CollectionItemViewModel(CollectionItemInfo info) => Info = info;

    public CollectionItemInfo Info { get; }

    public int ItemID => Info.ItemID;
    public string Title => Info.Title;
    public string Subtitle => Info.Subtitle;
    public bool IsCollection => Info.ChildCollectionID is not null;
}

/// <summary>Результат поиска фильма для добавления в подборку.</summary>
public record MovieSearchHit(int MovieID, string Title, string YearText);

/// <summary>Редактирование подборки: название, описание, фильмы, вложенные подборки (создаются на месте).</summary>
public class CollectionEditViewModel : ViewModelBase, IRefreshable
{
    private readonly int _collectionId;
    private readonly CollectionService _collections;
    private readonly CatalogService _catalog;
    private readonly UserSession _session;

    private bool _hasCollection;
    private string _editName = string.Empty;
    private string _editDescription = string.Empty;
    private string _searchText = string.Empty;
    private string _newChildName = string.Empty;
    private string _message = string.Empty;
    private bool _isError;

    public CollectionEditViewModel(int collectionId, CollectionService collections,
        CatalogService catalog, UserSession session)
    {
        _collectionId = collectionId;
        _collections = collections;
        _catalog = catalog;
        _session = session;

        DoneCommand = new RelayCommand(() => DoneRequested?.Invoke());
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync);
        SearchCommand = new AsyncRelayCommand(SearchAsync, () => !string.IsNullOrWhiteSpace(SearchText));
        AddMovieCommand = new AsyncRelayCommand(AddMovieAsync, p => p is MovieSearchHit);
        CreateChildCommand = new AsyncRelayCommand(CreateChildAsync);
        RemoveItemCommand = new AsyncRelayCommand(RemoveItemAsync, p => p is CollectionItemViewModel);
    }

    /// <summary>Кнопка «Готово»: вернуться на страницу подборки.</summary>
    public event Action? DoneRequested;

    /// <summary>Подборка удалена: страницы подборки больше нет.</summary>
    public event Action? DeletedRequested;

    public RelayCommand DoneCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public AsyncRelayCommand DeleteCommand { get; }
    public AsyncRelayCommand SearchCommand { get; }
    public AsyncRelayCommand AddMovieCommand { get; }
    public AsyncRelayCommand CreateChildCommand { get; }
    public AsyncRelayCommand RemoveItemCommand { get; }

    public ObservableCollection<CollectionItemViewModel> Items { get; } = new();
    public ObservableCollection<MovieSearchHit> SearchResults { get; } = new();

    private int UserId => _session.CurrentUser?.UserID ?? 0;

    public bool HasCollection
    {
        get => _hasCollection;
        private set => SetProperty(ref _hasCollection, value);
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value ?? string.Empty);
    }

    public string EditDescription
    {
        get => _editDescription;
        set => SetProperty(ref _editDescription, value ?? string.Empty);
    }

    public string SearchText
    {
        get => _searchText;
        set => SetProperty(ref _searchText, value ?? string.Empty);
    }

    public string NewChildName
    {
        get => _newChildName;
        set => SetProperty(ref _newChildName, value ?? string.Empty);
    }

    public bool IsItemsEmpty => Items.Count == 0;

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

    public Task LoadAsync() => ReloadAsync(resetFields: true);

    /// <summary>Перечитывает состав. Поля названия и описания сбрасываем только при первой загрузке и после сохранения.</summary>
    private async Task ReloadAsync(bool resetFields)
    {
        try
        {
            var tree = await _collections.BuildTreeAsync(UserId, _collectionId);
            if (tree is null)
            {
                HasCollection = false;
                SetMessage("Подборка не найдена.", true);
                return;
            }

            var items = await _collections.GetItemsAsync(UserId, _collectionId) ?? new List<CollectionItemInfo>();

            if (resetFields)
            {
                EditName = tree.Name;
                EditDescription = tree.Description ?? string.Empty;
            }

            Items.Clear();
            foreach (var item in items)
                Items.Add(new CollectionItemViewModel(item));

            HasCollection = true;
            OnPropertyChanged(nameof(IsItemsEmpty));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить подборку {Id} для редактирования", _collectionId);
            SetMessage("Не удалось загрузить подборку. Подробности в журнале.", true);
        }
    }

    private async Task SaveAsync()
    {
        var result = await _collections.UpdateAsync(UserId, _collectionId, EditName, EditDescription);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось сохранить.", true);
            return;
        }

        await ReloadAsync(resetFields: true);
        SetMessage("Изменения сохранены.", false);
    }

    private async Task DeleteAsync()
    {
        var answer = MessageBox.Show(
            "Удалить подборку вместе со всеми вложенными в неё подборками? Фильмы из каталога останутся.",
            "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        var result = await _collections.DeleteAsync(UserId, _collectionId);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось удалить подборку.", true);
            return;
        }

        DeletedRequested?.Invoke();
    }

    private async Task SearchAsync()
    {
        var movies = await _catalog.SearchAsync(SearchText, 8);

        SearchResults.Clear();
        foreach (var movie in movies)
            SearchResults.Add(new MovieSearchHit(movie.MovieID, movie.Title,
                movie.ReleaseYear is int year ? year.ToString() : "Год неизвестен"));

        SetMessage(SearchResults.Count == 0 ? "Фильмы не найдены. Сначала добавьте их в каталог." : string.Empty, false);
    }

    private async Task AddMovieAsync(object? parameter)
    {
        if (parameter is not MovieSearchHit hit)
            return;

        var result = await _collections.AddMovieAsync(UserId, _collectionId, hit.MovieID);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось добавить фильм.", true);
            return;
        }

        await ReloadAsync(resetFields: false);
        SetMessage($"Фильм «{hit.Title}» добавлен в подборку.", false);
    }

    private async Task CreateChildAsync()
    {
        string name = NewChildName.Trim();
        var result = await _collections.CreateChildAsync(UserId, _collectionId, NewChildName);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось создать вложенную подборку.", true);
            return;
        }

        NewChildName = string.Empty;
        await ReloadAsync(resetFields: false);
        SetMessage($"Вложенная подборка «{name}» создана.", false);
    }

    private async Task RemoveItemAsync(object? parameter)
    {
        if (parameter is not CollectionItemViewModel item)
            return;

        OperationResult result;
        if (item.IsCollection)
        {
            // Вложенная подборка принадлежит этой, поэтому «убрать» значит удалить её (вместе с её вложенными)
            var answer = MessageBox.Show(
                $"Удалить вложенную подборку «{item.Title}» вместе со всем, что в неё вложено? Фильмы из каталога останутся.",
                "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;

            result = await _collections.DeleteAsync(UserId, item.Info.ChildCollectionID!.Value);
        }
        else
        {
            result = await _collections.RemoveItemAsync(UserId, item.ItemID);
        }

        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось убрать элемент.", true);
            return;
        }

        await ReloadAsync(resetFields: false);
        SetMessage($"«{item.Title}» убрано из подборки.", false);
    }

    private void SetMessage(string message, bool isError)
    {
        IsError = isError;
        Message = message;
    }
}