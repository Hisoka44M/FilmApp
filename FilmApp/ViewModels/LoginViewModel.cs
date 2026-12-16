using FilmApp.Services;
using Serilog;

namespace FilmApp.ViewModels;

/// <summary>Окно входа: вход, регистрация и создание первого администратора.</summary>
public class LoginViewModel : ViewModelBase
{
    private readonly AuthService _auth;
    private readonly UserSession _session;

    private string _username = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isFirstRun;
    private bool _isRegisterMode;

    public LoginViewModel(AuthService auth, UserSession session)
    {
        _auth = auth;
        _session = session;
        SubmitCommand = new AsyncRelayCommand(SubmitAsync);
        ToggleModeCommand = new RelayCommand(ToggleMode);
    }

    /// <summary>Срабатывает после успешного входа.</summary>
    public event Action? LoggedIn;

    public AsyncRelayCommand SubmitCommand { get; }
    public RelayCommand ToggleModeCommand { get; }

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    // Пароли передаются из PasswordBox в обработчике окна: к PasswordBox нельзя привязаться напрямую
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;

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

    public bool IsFirstRun
    {
        get => _isFirstRun;
        private set
        {
            if (SetProperty(ref _isFirstRun, value))
                RefreshTexts();
        }
    }

    public bool IsRegisterMode
    {
        get => _isRegisterMode;
        private set
        {
            if (SetProperty(ref _isRegisterMode, value))
                RefreshTexts();
        }
    }

    public bool ShowConfirm => IsFirstRun || IsRegisterMode;
    public bool CanToggle => !IsFirstRun;

    public string Title => IsFirstRun ? "Первый запуск" : IsRegisterMode ? "Регистрация" : "Вход";

    public string Subtitle => IsFirstRun
        ? "В системе ещё нет пользователей. Создайте учётную запись администратора."
        : IsRegisterMode
            ? "Создайте учётную запись, чтобы вести список фильмов."
            : "Войдите, чтобы продолжить.";

    public string SubmitText => IsFirstRun ? "Создать администратора"
        : IsRegisterMode ? "Зарегистрироваться" : "Войти";

    public string ToggleText => IsRegisterMode ? "Уже есть аккаунт? Войти" : "Нет аккаунта? Зарегистрироваться";

    /// <summary>Проверяет, есть ли в системе пользователи (если нет, это первый запуск).</summary>
    public async Task InitializeAsync()
    {
        try
        {
            IsFirstRun = !await _auth.HasAnyUserAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Не удалось проверить наличие пользователей");
            ErrorMessage = "Не удалось прочитать базу данных. Подробности в журнале.";
        }
    }

    private void ToggleMode()
    {
        ErrorMessage = string.Empty;
        IsRegisterMode = !IsRegisterMode;
    }

    private async Task SubmitAsync()
    {
        ErrorMessage = string.Empty;

        if (ShowConfirm && Password != ConfirmPassword)
        {
            ErrorMessage = "Пароли не совпадают.";
            return;
        }

        if (IsFirstRun || IsRegisterMode)
        {
            var created = IsFirstRun
                ? await _auth.CreateAdminAsync(Username, Password)
                : await _auth.RegisterAsync(Username, Password);

            if (!created.Success)
            {
                ErrorMessage = created.Error ?? "Не удалось создать пользователя.";
                return;
            }
        }

        var user = await _auth.LoginAsync(Username, Password);
        if (user is null)
        {
            ErrorMessage = "Неверный логин или пароль.";
            return;
        }

        _session.SignIn(user);
        LoggedIn?.Invoke();
    }

    private void RefreshTexts()
    {
        OnPropertyChanged(nameof(ShowConfirm));
        OnPropertyChanged(nameof(CanToggle));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(SubmitText));
        OnPropertyChanged(nameof(ToggleText));
    }
}