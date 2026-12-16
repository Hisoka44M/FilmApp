using FilmApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FilmApp.ViewModels;

/// <summary>Пункт бокового меню: название, доступность только администратору и способ создать страницу.</summary>
public record NavItem(string Title, bool AdminOnly, Func<ViewModelBase> CreatePage);

/// <summary>Страница-заглушка для разделов, которые ещё не сделаны.</summary>
public class PlaceholderViewModel : ViewModelBase
{
    public string Title { get; }

    public PlaceholderViewModel(string title) => Title = title;
}

/// <summary>Главное окно: боковое меню и текущая страница.</summary>
public class MainViewModel : ViewModelBase
{
    private readonly UserSession _session;
    private NavItem? _selectedItem;
    private ViewModelBase? _currentPage;

    public MainViewModel(IServiceProvider services, UserSession session)
    {
        _session = session;


        var items = new List<NavItem>
        {
            new("Каталог", false, () =>
            {
                var page = services.GetRequiredService<CatalogViewModel>();
                page.MovieOpened += movieId => OpenMovie(services, movieId, page);
                page.LoadAsync().SafeFireAndForget();
                return page;
            }),
            new("Мои фильмы", false, () =>
            {
                var page = services.GetRequiredService<MyMoviesViewModel>();
                page.MovieOpened += movieId => OpenMovie(services, movieId, page);
                page.LoadAsync().SafeFireAndForget();
                return page;
            }),
            new("Подборки", false, () =>
            {
                var page = services.GetRequiredService<CollectionsViewModel>();
                page.CollectionOpened += collectionId => OpenCollection(services, collectionId, page);
                page.LoadAsync().SafeFireAndForget();
                return page;
            }),
            new("Рекомендации", false, () =>
            {
                var page = services.GetRequiredService<RecommendationsViewModel>();
                page.MovieOpened += movieId => OpenMovie(services, movieId, page);
                page.LoadAsync().SafeFireAndForget();
                return page;
            }),
            new("Импорт из TMDB", true, () => services.GetRequiredService<ImportViewModel>()),
            new("Пользователи", true, () =>
            {
                var page = services.GetRequiredService<UsersViewModel>();
                page.LoadAsync().SafeFireAndForget();
                return page;
            }),
        };

        // Разделы администратора видны только администратору
        NavItems = items.Where(i => !i.AdminOnly || session.IsAdmin).ToList();
        LogoutCommand = new RelayCommand(() => LogoutRequested?.Invoke());
        SelectedItem = NavItems[0];
    }

    public List<NavItem> NavItems { get; }

    public RelayCommand LogoutCommand { get; }

    /// <summary>Срабатывает, когда пользователь нажал «Выйти».</summary>
    public event Action? LogoutRequested;

    public string UserName => _session.CurrentUser?.Username ?? string.Empty;

    public string RoleText => _session.IsAdmin ? "Администратор" : "Пользователь";

    /// <summary>Открывает страницу фильма; кнопка «Назад» возвращает на страницу, с которой пришли.</summary>
    private void OpenMovie(IServiceProvider services, int movieId, ViewModelBase returnTo)
    {
        var details = ActivatorUtilities.CreateInstance<MovieDetailsViewModel>(services, movieId);
        details.BackRequested += () => GoBack(returnTo);

        CurrentPage = details;
        details.LoadAsync().SafeFireAndForget();
    }

    /// <summary>Открывает страницу подборки; из неё можно перейти к фильму, вложенной подборке или к редактированию</summary>
    private void OpenCollection(IServiceProvider services, int collectionId, ViewModelBase returnTo)
    {
        var details = ActivatorUtilities.CreateInstance<CollectionDetailsViewModel>(services, collectionId);
        details.BackRequested += () => GoBack(returnTo);
        details.MovieOpened += movieId => OpenMovie(services, movieId, details);
        details.CollectionOpened += childId => OpenCollection(services, childId, details);
        details.EditRequested += () => OpenCollectionEdit(services, collectionId, details, returnTo);

        CurrentPage = details;
        details.LoadAsync().SafeFireAndForget();
    }

    /// <summary>Открывает редактирование подборки: «Готово» возвращает на её страницу, после удаления выходим на уровень выше.</summary>
    private void OpenCollectionEdit(IServiceProvider services, int collectionId, ViewModelBase detailsPage,
        ViewModelBase pageAfterDelete)
    {
        var edit = ActivatorUtilities.CreateInstance<CollectionEditViewModel>(services, collectionId);
        edit.DoneRequested += () => GoBack(detailsPage);
        edit.DeletedRequested += () => GoBack(pageAfterDelete);

        CurrentPage = edit;
        edit.LoadAsync().SafeFireAndForget();
    }

    /// <summary>Возвращает предыдущую страницу и обновляет её данные.</summary>
    private void GoBack(ViewModelBase returnTo)
    {
        CurrentPage = returnTo;
        if (returnTo is IRefreshable refreshable)
            refreshable.LoadAsync().SafeFireAndForget();
    }
    public NavItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (SetProperty(ref _selectedItem, value) && value is not null)
                CurrentPage = value.CreatePage();
        }
    }

    public ViewModelBase? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }
}