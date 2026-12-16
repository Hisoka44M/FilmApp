using Serilog;

namespace FilmApp.Services;

/// <summary>Безопасный запуск фоновых задач. Ошибка попадает в журнал и не роняет приложение</summary>
public static class SafeTask
{
    public static async void SafeFireAndForget(this Task task)
    {
        try
        {
            await task;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Ошибка в фоновой задаче");
        }
    }
}