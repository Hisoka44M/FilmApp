using FilmApp.Data;
using FilmApp.Models;
using FilmApp.Services.Composite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FilmApp.Services;

/// <summary>Карточка фильма для показа на странице подборки.</summary>
public record MovieCardInfo(int MovieID, string Title, string? PosterUrl, string InfoText);

/// <summary>Блок вложенной подборки: название, сколько в ней разных фильмов и несколько фильмов для превью.</summary>
public record CollectionSectionInfo(int CollectionID, string Name, int MovieCount, List<MovieCardInfo> Preview);

/// <summary>Всё, что показывает страница подборки: блоки вложенных подборок и собственные фильмы.</summary>
public record CollectionPageInfo(int CollectionID, string Name, string? Description, int TotalMovies,
    List<CollectionSectionInfo> Sections, List<MovieCardInfo> Movies);

/// <summary>Краткие сведения о подборке для списка: сколько в ней разных фильмов (с вложенными) и вложенных подборок.</summary>
public record CollectionSummary(int CollectionID, string Name, string? Description, int MovieCount, int ChildCount);

/// <summary>Элемент подборки для показа в списке: фильм или вложенная подборка.</summary>
public record CollectionItemInfo(int ItemID, int? MovieID, int? ChildCollectionID, string Title, string Subtitle);

/// <summary>Результат создания подборки: сама подборка либо сообщение об ошибке.</summary>
public record CollectionResult(bool Success, Collection? Collection, string? Error)
{
    public static CollectionResult Ok(Collection collection) => new(true, collection, null);
    public static CollectionResult Fail(string error) => new(false, null, error);
}

/// <summary>Подборки пользователя: создание, состав, вложенность без циклов, дерево (Компоновщик).</summary>
public class CollectionService
{
    private const int MaxNameLength = 200;
    private const int MaxDescriptionLength = 1000;
    private const string NotFound = "Подборка не найдена.";

    private readonly AppDbContext _db;
    private readonly ILogger<CollectionService> _log;

    public CollectionService(AppDbContext db, ILogger<CollectionService> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<CollectionResult> CreateAsync(int userId, string name, string? description)
    {
        string? error = Validate(name, description, out string cleanName, out string? cleanDesc);
        if (error is not null)
            return CollectionResult.Fail(error);

        try
        {
            if (!await _db.Users.AnyAsync(u => u.UserID == userId))
                return CollectionResult.Fail("Пользователь не найден.");

            var collection = new Collection { UserID = userId, Name = cleanName, Description = cleanDesc };
            _db.Collections.Add(collection);
            await _db.SaveChangesAsync();
            return CollectionResult.Ok(collection);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при создании подборки");
            return CollectionResult.Fail("Не удалось создать подборку. Подробности в журнале.");
        }
    }

    public async Task<OperationResult> UpdateAsync(int userId, int collectionId, string name, string? description)
    {
        string? error = Validate(name, description, out string cleanName, out string? cleanDesc);
        if (error is not null)
            return OperationResult.Fail(error);

        try
        {
            var collection = await FindOwnedAsync(userId, collectionId);
            if (collection is null)
                return OperationResult.Fail(NotFound);

            collection.Name = cleanName;
            collection.Description = cleanDesc;
            await _db.SaveChangesAsync();
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при изменении подборки {Id}", collectionId);
            return OperationResult.Fail("Не удалось сохранить изменения. Подробности в журнале.");
        }
    }

    /// <summary>Удаляет подборку вместе с её элементами и ссылками на неё из других подборок. Фильмы остаются.</summary>
    public async Task<OperationResult> DeleteAsync(int userId, int collectionId)
    {
        try
        {
            var collection = await FindOwnedAsync(userId, collectionId);
            if (collection is null)
                return OperationResult.Fail(NotFound);

            var links = await _db.CollectionItems.AsNoTracking()
                .Where(i => i.ChildCollectionID != null && i.Collection.UserID == userId)
                .Select(i => new { i.CollectionID, i.ChildCollectionID })
                .ToListAsync();

            var toDelete = new HashSet<int> { collectionId };
            bool changed;
            do
            {
                changed = false;
                var candidates = links
                    .Where(l => toDelete.Contains(l.CollectionID))
                    .Select(l => l.ChildCollectionID!.Value)
                    .Distinct()
                    .ToList();

                foreach (int childId in candidates)
                {
                    if (toDelete.Contains(childId))
                        continue;

                    // Вложенную подборку удаляем, только если на неё не ссылается подборка вне удаляемой ветки
                    bool usedElsewhere = links.Any(l => l.ChildCollectionID == childId
                                                        && !toDelete.Contains(l.CollectionID));
                    if (!usedElsewhere)
                    {
                        toDelete.Add(childId);
                        changed = true;
                    }
                }
            }
            while (changed);

            var doomed = await _db.Collections
                .Where(c => c.UserID == userId && toDelete.Contains(c.CollectionID))
                .ToListAsync();
            _db.Collections.RemoveRange(doomed);
            await _db.SaveChangesAsync();
            return OperationResult.Ok();
        }

        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при удалении подборки {Id}", collectionId);
            return OperationResult.Fail("Не удалось удалить подборку. Подробности в журнале.");
        }
    }

    public async Task<OperationResult> AddMovieAsync(int userId, int collectionId, int movieId)
    {
        try
        {
            if (await FindOwnedAsync(userId, collectionId) is null)
                return OperationResult.Fail(NotFound);
            if (!await _db.Movies.AnyAsync(m => m.MovieID == movieId))
                return OperationResult.Fail("Фильм не найден.");
            if (await _db.CollectionItems.AnyAsync(i => i.CollectionID == collectionId && i.MovieID == movieId))
                return OperationResult.Fail("Фильм уже есть в этой подборке.");

            _db.CollectionItems.Add(new CollectionItem { CollectionID = collectionId, MovieID = movieId });
            await _db.SaveChangesAsync();
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при добавлении фильма {MovieId} в подборку {Id}", movieId, collectionId);
            return OperationResult.Fail("Не удалось добавить фильм. Подробности в журнале.");
        }
    }

    /// <summary>Вкладывает одну подборку в другую. Запрещены вложение в себя и любые циклы.</summary>
    public async Task<OperationResult> AddChildCollectionAsync(int userId, int parentId, int childId)
    {
        try
        {
            // Обе подборки должны принадлежать одному пользователю
            if (await FindOwnedAsync(userId, parentId) is null || await FindOwnedAsync(userId, childId) is null)
                return OperationResult.Fail(NotFound);
            if (parentId == childId)
                return OperationResult.Fail("Подборка не может содержать саму себя.");
            if (await _db.CollectionItems.AnyAsync(i => i.CollectionID == parentId && i.ChildCollectionID == childId))
                return OperationResult.Fail("Эта подборка уже вложена.");
            if (await WouldCreateCycleAsync(userId, parentId, childId))
                return OperationResult.Fail("Нельзя вложить подборку: образуется цикл.");

            _db.CollectionItems.Add(new CollectionItem { CollectionID = parentId, ChildCollectionID = childId });
            await _db.SaveChangesAsync();
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при вложении подборки {Child} в {Parent}", childId, parentId);
            return OperationResult.Fail("Не удалось вложить подборку. Подробности в журнале.");
        }
    }

    /// <summary>Убирает элемент (фильм или вложенную подборку) из подборки.</summary>
    public async Task<OperationResult> RemoveItemAsync(int userId, int itemId)
    {
        try
        {
            var item = await _db.CollectionItems
                .FirstOrDefaultAsync(i => i.ItemID == itemId && i.Collection.UserID == userId);
            if (item is null)
                return OperationResult.Fail("Элемент не найден.");

            _db.CollectionItems.Remove(item);
            await _db.SaveChangesAsync();
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при удалении элемента {ItemId}", itemId);
            return OperationResult.Fail("Не удалось удалить элемент. Подробности в журнале.");
        }
    }

    public async Task<List<Collection>> GetUserCollectionsAsync(int userId)
    {
        var list = await _db.Collections.AsNoTracking().Where(c => c.UserID == userId).ToListAsync();
        return list.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Подборки пользователя с количеством разных фильмов (с учётом вложенных) и вложенных подборок.</summary>
    public async Task<List<CollectionSummary>> GetSummariesAsync(int userId)
    {
        var collections = await _db.Collections.AsNoTracking().Where(c => c.UserID == userId).ToListAsync();
        var items = await _db.CollectionItems.AsNoTracking()
            .Where(i => i.Collection.UserID == userId).ToListAsync();
        var byParent = items.ToLookup(i => i.CollectionID);

        void Collect(int id, HashSet<int> visited, HashSet<int> movies)
        {
            if (!visited.Add(id))
                return;
            foreach (var item in byParent[id])
            {
                if (item.MovieID is int movieId)
                    movies.Add(movieId);
                else if (item.ChildCollectionID is int childId)
                    Collect(childId, visited, movies);
            }
        }

        return collections
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(c =>
            {
                var movies = new HashSet<int>();
                Collect(c.CollectionID, new HashSet<int>(), movies);
                int children = byParent[c.CollectionID].Count(i => i.ChildCollectionID != null);
                return new CollectionSummary(c.CollectionID, c.Name, c.Description, movies.Count, children);
            })
            .ToList();
    }

    /// <summary>Элементы подборки в порядке добавления. Null, если подборки нет или она чужая.</summary>
    public async Task<List<CollectionItemInfo>?> GetItemsAsync(int userId, int collectionId)
    {
        if (await FindOwnedAsync(userId, collectionId) is null)
            return null;

        var items = await _db.CollectionItems.AsNoTracking()
            .Include(i => i.Movie)
            .Include(i => i.ChildCollection)
            .Where(i => i.CollectionID == collectionId)
            .OrderBy(i => i.ItemID)
            .ToListAsync();

        return items.Select(i => i.Movie is not null
                ? new CollectionItemInfo(i.ItemID, i.MovieID, null, i.Movie.Title,
                    i.Movie.ReleaseYear is int year ? $"Фильм · {year}" : "Фильм")
                : new CollectionItemInfo(i.ItemID, null, i.ChildCollectionID, i.ChildCollection!.Name, "Подборка"))
            .ToList();
    }

    /// <summary>Создаёт новую подборку сразу внутри родительской</summary>
    public async Task<CollectionResult> CreateChildAsync(int userId, int parentId, string name)
    {
        string? error = Validate(name, null, out string cleanName, out string? cleanDesc);
        if (error is not null)
            return CollectionResult.Fail(error);

        try
        {
            if (await FindOwnedAsync(userId, parentId) is null)
                return CollectionResult.Fail(NotFound);

            var child = new Collection { UserID = userId, Name = cleanName, Description = cleanDesc };
            _db.CollectionItems.Add(new CollectionItem { CollectionID = parentId, ChildCollection = child });
            await _db.SaveChangesAsync();
            return CollectionResult.Ok(child);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка при создании вложенной подборки в {Id}", parentId);
            return CollectionResult.Fail("Не удалось создать вложенную подборку. Подробности в журнале.");
        }
    }

    /// <summary>Подборки верхнего уровня: те, что не вложены ни в одну другую.</summary>
    public async Task<List<CollectionSummary>> GetRootSummariesAsync(int userId)
    {
        var all = await GetSummariesAsync(userId);

        var nestedIds = (await _db.CollectionItems.AsNoTracking()
                .Where(i => i.ChildCollectionID != null && i.Collection.UserID == userId)
                .Select(i => i.ChildCollectionID)
                .ToListAsync())
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToHashSet();

        return all.Where(s => !nestedIds.Contains(s.CollectionID)).ToList();
    }

    /// <summary>
    /// Данные страницы подборки: блоки вложенных подборок с превью фильмов и собственные фильмы.
    /// Null, если подборки нет или она чужая
    /// </summary>
    public async Task<CollectionPageInfo?> GetPageAsync(int userId, int collectionId, int previewSize = 5)
    {
        var root = await _db.Collections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CollectionID == collectionId && c.UserID == userId);
        if (root is null)
            return null;

        var names = await _db.Collections.AsNoTracking()
            .Where(c => c.UserID == userId)
            .ToDictionaryAsync(c => c.CollectionID, c => c.Name);

        var items = await _db.CollectionItems.AsNoTracking()
            .Include(i => i.Movie).ThenInclude(m => m!.MovieGenres).ThenInclude(g => g.Genre)
            .Where(i => i.Collection.UserID == userId)
            .OrderBy(i => i.ItemID)
            .ToListAsync();
        var byParent = items.ToLookup(i => i.CollectionID);

        // Все разные фильмы подборки с учётом вложенных
        List<Movie> Collect(int id)
        {
            var result = new List<Movie>();
            var seenMovies = new HashSet<int>();
            var visited = new HashSet<int>();

            void Walk(int current)
            {
                if (!visited.Add(current))
                    return;
                foreach (var item in byParent[current])
                {
                    if (item.Movie is not null)
                    {
                        if (seenMovies.Add(item.Movie.MovieID))
                            result.Add(item.Movie);
                    }
                    else if (item.ChildCollectionID is int childId)
                    {
                        Walk(childId);
                    }
                }
            }

            Walk(id);
            return result;
        }

        var sections = byParent[collectionId]
            .Where(i => i.ChildCollectionID is not null)
            .Select(i =>
            {
                int childId = i.ChildCollectionID!.Value;
                var movies = Collect(childId);
                return new CollectionSectionInfo(childId, names.GetValueOrDefault(childId, "Без названия"),
                    movies.Count, movies.Take(previewSize).Select(ToCard).ToList());
            })
            .ToList();

        var own = byParent[collectionId]
            .Where(i => i.Movie is not null)
            .Select(i => ToCard(i.Movie!))
            .ToList();

        return new CollectionPageInfo(root.CollectionID, root.Name, root.Description,
            Collect(collectionId).Count, sections, own);
    }

    private static MovieCardInfo ToCard(Movie movie)
    {
        var parts = new List<string>();
        if (movie.ReleaseYear is int year)
            parts.Add(year.ToString());
        parts.AddRange(movie.MovieGenres.Select(g => g.Genre.GenreName).Take(2));
        return new MovieCardInfo(movie.MovieID, movie.Title, movie.PosterUrl, string.Join(" · ", parts));
    }

    /// <summary>Строит дерево подборки (Компоновщик): листья-фильмы и вложенные подборки. Null, если подборки нет.</summary>
    public async Task<CollectionComposite?> BuildTreeAsync(int userId, int collectionId)
    {
        var root = await FindOwnedAsync(userId, collectionId);
        if (root is null)
            return null;

        var collections = await _db.Collections.AsNoTracking()
            .Where(c => c.UserID == userId)
            .ToDictionaryAsync(c => c.CollectionID);

        var items = await _db.CollectionItems.AsNoTracking()
            .Include(i => i.Movie)
            .Where(i => i.Collection.UserID == userId)
            .OrderBy(i => i.ItemID)
            .ToListAsync();
        var byParent = items.ToLookup(i => i.CollectionID);

        CollectionComposite Build(Collection c, HashSet<int> path)
        {
            var node = new CollectionComposite(c.CollectionID, c.Name, c.Description);
            path.Add(c.CollectionID);

            foreach (var item in byParent[c.CollectionID])
            {
                if (item.Movie is not null)
                    node.Add(new MovieLeaf(item.Movie));
                // path защищает от зависания, даже если в базе окажется цикл
                else if (item.ChildCollectionID is int childId && !path.Contains(childId)
                         && collections.TryGetValue(childId, out var child))
                    node.Add(Build(child, path));
            }

            path.Remove(c.CollectionID);
            return node;
        }

        return Build(collections[root.CollectionID], new HashSet<int>());
    }

    /// <summary>Образуется ли цикл, если вложить childId в parentId (обход вложенных подборок child в глубину).</summary>
    private async Task<bool> WouldCreateCycleAsync(int userId, int parentId, int childId)
    {
        var links = await _db.CollectionItems.AsNoTracking()
            .Where(i => i.ChildCollectionID != null && i.Collection.UserID == userId)
            .Select(i => new { i.CollectionID, i.ChildCollectionID })
            .ToListAsync();

        var children = links
            .GroupBy(l => l.CollectionID)
            .ToDictionary(g => g.Key, g => g.Select(l => l.ChildCollectionID!.Value).ToList());

        var visited = new HashSet<int>();
        var stack = new Stack<int>();
        stack.Push(childId);

        while (stack.Count > 0)
        {
            int current = stack.Pop();
            if (current == parentId)
                return true;
            if (!visited.Add(current))
                continue;
            if (children.TryGetValue(current, out var list))
                foreach (int next in list)
                    stack.Push(next);
        }
        return false;
    }

    private Task<Collection?> FindOwnedAsync(int userId, int collectionId) =>
        _db.Collections.FirstOrDefaultAsync(c => c.CollectionID == collectionId && c.UserID == userId);

    private static string? Validate(string name, string? description, out string cleanName, out string? cleanDesc)
    {
        cleanName = (name ?? string.Empty).Trim();
        cleanDesc = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        if (cleanName.Length == 0)
            return "Введите название подборки.";
        if (cleanName.Length > MaxNameLength)
            return $"Название не должно быть длиннее {MaxNameLength} символов.";
        if (cleanDesc is not null && cleanDesc.Length > MaxDescriptionLength)
            return $"Описание не должно быть длиннее {MaxDescriptionLength} символов.";
        return null;
    }
}