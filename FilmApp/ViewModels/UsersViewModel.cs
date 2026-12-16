using System.Collections.ObjectModel;
using System.Windows;
using FilmApp.Models;
using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Строка списка пользователей.</summary>
public class UserRowViewModel
{
    public UserRowViewModel(User user, bool isCurrent)
    {
        UserID = user.UserID;
        Username = user.Username;
        Role = user.Role;
        IsCurrent = isCurrent;
    }

    public int UserID { get; }
    public string Username { get; }
    public UserRole Role { get; }

    /// <summary>Это текущий пользователь: его роль и удаление недоступны.</summary>
    public bool IsCurrent { get; }

    public string NameText => IsCurrent ? $"{Username} (вы)" : Username;
    public string RoleText => Role == UserRole.Admin ? "Администратор" : "Пользователь";
    public string ToggleRoleText => Role == UserRole.Admin ? "Сделать пользователем" : "Сделать администратором";
}

/// <summary>Управление пользователями: список, смена роли, удаление. Доступно администратору.</summary>
public class UsersViewModel : ViewModelBase, IRefreshable
{
    private readonly UserAdminService _admin;
    private readonly UserSession _session;
    private List<User> _allUsers = new();
    private string _searchText = string.Empty;
    private string _message = string.Empty;
    private bool _isError;

    public UsersViewModel(UserAdminService admin, UserSession session)
    {
        _admin = admin;
        _session = session;

        ToggleRoleCommand = new AsyncRelayCommand(ToggleRoleAsync, p => p is UserRowViewModel { IsCurrent: false });
        DeleteCommand = new AsyncRelayCommand(DeleteAsync, p => p is UserRowViewModel { IsCurrent: false });
    }

    public ObservableCollection<UserRowViewModel> Users { get; } = new();

    public AsyncRelayCommand ToggleRoleCommand { get; }
    public AsyncRelayCommand DeleteCommand { get; }

    private int CurrentId => _session.CurrentUser?.UserID ?? 0;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
                ApplyFilter();
        }
    }

    public bool IsEmpty => Users.Count == 0;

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

    public async Task LoadAsync()
    {
        try
        {
            _allUsers = await _admin.GetUsersAsync();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось загрузить пользователей");
            SetMessage("Не удалось загрузить список пользователей. Подробности в журнале.", true);
        }
    }

    /// <summary>Показывает только тех, чьё имя содержит введённый текст (без учёта регистра).</summary>
    private void ApplyFilter()
    {
        string query = SearchText.Trim();

        Users.Clear();
        foreach (var user in _allUsers.Where(u =>
                     query.Length == 0 || u.Username.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            Users.Add(new UserRowViewModel(user, user.UserID == CurrentId));

        OnPropertyChanged(nameof(IsEmpty));
    }

    private async Task ToggleRoleAsync(object? parameter)
    {
        if (parameter is not UserRowViewModel row)
            return;

        var newRole = row.Role == UserRole.Admin ? UserRole.User : UserRole.Admin;
        var result = await _admin.ChangeRoleAsync(CurrentId, row.UserID, newRole);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось изменить роль.", true);
            return;
        }

        await LoadAsync();
        SetMessage($"Роль пользователя {row.Username} изменена.", false);
    }

    private async Task DeleteAsync(object? parameter)
    {
        if (parameter is not UserRowViewModel row)
            return;

        var answer = MessageBox.Show(
            $"Удалить пользователя {row.Username} вместе с его просмотрами, отзывами и подборками?",
            "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
            return;

        var result = await _admin.DeleteUserAsync(CurrentId, row.UserID);
        if (!result.Success)
        {
            SetMessage(result.Error ?? "Не удалось удалить пользователя.", true);
            return;
        }

        await LoadAsync();
        SetMessage($"Пользователь {row.Username} удалён.", false);
    }

    private void SetMessage(string message, bool isError)
    {
        IsError = isError;
        Message = message;
    }
}