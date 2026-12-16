using System.Windows;
using FilmApp.ViewModels;

namespace FilmApp;

/// <summary>Главное окно. Логика находится в MainViewModel.</summary>
public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var window = new Views.AboutWindow { Owner = this };
        window.ShowDialog();
    } 
}
