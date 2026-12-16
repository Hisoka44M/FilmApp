using System.Windows;
using FilmApp.ViewModels;

namespace FilmApp.Views;

/// <summary>Окно входа. Логика находится в LoginViewModel, здесь только передача паролей из PasswordBox.</summary>
public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
    }

    private void PasswordInput_PasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.Password = PasswordInput.Password;

    private void ConfirmInput_PasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmPassword = ConfirmInput.Password;
}