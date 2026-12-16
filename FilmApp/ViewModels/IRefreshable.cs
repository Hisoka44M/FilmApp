namespace FilmApp.ViewModels;

/// <summary>Страница, которую можно перезагрузить (например, при возврате с другой страницы).</summary>
public interface IRefreshable
{
    Task LoadAsync();
}