using FilmApp.Data;
using FilmApp.Services;
using FilmApp.Services.Tmdb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using System.IO;
using System.Net.Http;
using System.Windows;
using FilmApp.Services.Recommendations;
using FilmApp.ViewModels;
using FilmApp.Views;

namespace FilmApp;

/// <summary>Точка входа: настройка журнала, конфигурации, DI и базы данных.</summary>
public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        Log.Fatal(args.ExceptionObject as Exception, "Необработанное исключение в приложении");

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Необработанное исключение в задаче");
            args.SetObserved();
        };

        base.OnStartup(e);


        // Любая необработанная ошибка интерфейса: в журнал и сообщение, приложение не закрывается
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Необработанное исключение интерфейса");
            MessageBox.Show("Произошла непредвиденная ошибка. Подробности в журнале.",
                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            // Каталог данных: %LocalAppData%\FilmApp
            string dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FilmApp");
            Directory.CreateDirectory(dataDir);

            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings.local.json", optional: true)
                .Build();

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(Path.Combine(dataDir, "logs", "log-.txt"),
                    rollingInterval: RollingInterval.Day)
                .CreateLogger();

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddLogging(b => b.AddSerilog(dispose: true));

            string dbPath = Path.Combine(dataDir, "films.db");
            services.AddDbContext<AppDbContext>(
                o => o.UseSqlite($"Data Source={dbPath};Foreign Keys=True"),
                ServiceLifetime.Transient);

            services.AddTransient<AuthService>();
            // Дальше сюда добавляются остальные сервисы, ViewModel и окна

            services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(10) });
            services.AddSingleton<TmdbClient>();
            services.AddSingleton<IMovieAdapter, TmdbMovieAdapter>();
            services.AddTransient<MovieImportService>();
            services.AddTransient<ViewingService>();
            services.AddTransient<CatalogService>();
            services.AddTransient<CollectionService>();
            services.AddTransient<RecommendationService>();
            services.AddTransient<UserAdminService>();
            services.AddTransient<MainViewModel>();
            services.AddTransient<CatalogViewModel>();
            services.AddSingleton<UserSession>();
            services.AddTransient<LoginViewModel>();
            services.AddTransient<ImportViewModel>();
            services.AddTransient<MyMoviesViewModel>();
            services.AddTransient<CollectionsViewModel>();
            services.AddTransient<RecommendationsViewModel>();
            services.AddTransient<UsersViewModel>();

            Services = services.BuildServiceProvider();

            // Применяем миграции при запуске: при первом запуске база создаётся сама
            using (var db = Services.GetRequiredService<AppDbContext>())
            {
                db.Database.Migrate();
            }

            Log.Information("Приложение запущено, база: {Db}", dbPath);

        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Не удалось подготовить базу данных");
            MessageBox.Show("Не удалось открыть базу данных. Подробности в журнале.\n" +
                "%LocalAppData%\\FilmApp\\logs",
                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        ShowLogin();
    }

    /// <summary>Показывает окно входа; после входа открывает главное окно, после выхода снова окно входа.</summary>
    private void ShowLogin()
    {
        var loginViewModel = Services.GetRequiredService<LoginViewModel>();
        var loginWindow = new LoginWindow(loginViewModel);

        loginViewModel.LoggedIn += () =>
        {
            var mainViewModel = Services.GetRequiredService<MainViewModel>();
            var mainWindow = new MainWindow(mainViewModel);

            mainViewModel.LogoutRequested += () =>
            {
                Services.GetRequiredService<UserSession>().SignOut();
                ShowLogin();          // сначала новое окно входа, чтобы приложение не закрылось
                mainWindow.Close();
            };

            mainWindow.Show();
            loginWindow.Close();
        };

        loginWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}