using System.Reflection;
using System.Windows;

namespace FilmApp.Views;

/// <summary>Окно со сведениями о программе: тема проекта, автор, версия.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"Версия {version?.Major}.{version?.Minor}.{version?.Build}";

        TopicText.Text = "Разработка системы подбора и рекомендаций фильмов " +
                         "(список просмотренных, отзывы, создание подборок)";
        AuthorText.Text = "Казакова Ирина, 3пк2, ГАПОУ ОКЭИ";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}