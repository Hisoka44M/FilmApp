using FilmApp.Data;
using FilmApp.Models;
using FilmApp.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FilmApp.Tests;

public class CollectionNestingTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly CollectionService _service;
    private readonly int _user1, _user2, _movie1, _movie2;

    public CollectionNestingTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var u1 = new User { Username = "user1", PasswordHash = "x" };
        var u2 = new User { Username = "user2", PasswordHash = "x" };
        var m1 = new Movie { Title = "Фильм 1", ReleaseYear = 2010 };
        var m2 = new Movie { Title = "Фильм 2" };
        _db.Users.AddRange(u1, u2);
        _db.Movies.AddRange(m1, m2);
        _db.SaveChanges();
        (_user1, _user2, _movie1, _movie2) = (u1.UserID, u2.UserID, m1.MovieID, m2.MovieID);

        _service = new CollectionService(_db, NullLogger<CollectionService>.Instance);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private async Task<int> NewCollection(int userId, string name) =>
        (await _service.CreateAsync(userId, name, null)).Collection!.CollectionID;

    private async Task<int> NewChild(int userId, int parentId, string name) =>
        (await _service.CreateChildAsync(userId, parentId, name)).Collection!.CollectionID;

    [Fact]
    public async Task CreateChild_CreatesCollectionInsideParent()
    {
        int parent = await NewCollection(_user1, "Лучшее");
        int child = await NewChild(_user1, parent, "Боевик");

        var items = await _service.GetItemsAsync(_user1, parent);

        Assert.Single(items!);
        Assert.Equal("Боевик", items![0].Title);
        Assert.Equal(child, items[0].ChildCollectionID);
    }

    [Fact]
    public async Task CreateChild_EmptyName_Fails()
    {
        int parent = await NewCollection(_user1, "Лучшее");

        var result = await _service.CreateChildAsync(_user1, parent, "   ");

        Assert.False(result.Success);
    }

    [Fact]
    public async Task CreateChild_ForeignParent_Fails()
    {
        int foreign = await NewCollection(_user2, "Чужая");

        var result = await _service.CreateChildAsync(_user1, foreign, "Боевик");

        Assert.False(result.Success);
    }

    [Fact]
    public async Task RootSummaries_ExcludeNestedCollections()
    {
        int parent = await NewCollection(_user1, "Лучшее");
        await NewChild(_user1, parent, "Боевик");
        await NewCollection(_user1, "Другая");

        var roots = await _service.GetRootSummariesAsync(_user1);

        Assert.Equal(new[] { "Другая", "Лучшее" }, roots.Select(r => r.Name).OrderBy(n => n).ToArray());
    }

    [Fact]
    public async Task Delete_RemovesNestedCollectionsToo()
    {
        int a = await NewCollection(_user1, "A");
        int b = await NewChild(_user1, a, "B");
        await NewChild(_user1, b, "C");

        var result = await _service.DeleteAsync(_user1, a);

        Assert.True(result.Success);
        Assert.Empty(await _service.GetSummariesAsync(_user1));
    }

    [Fact]
    public async Task Delete_KeepsNestedCollectionUsedElsewhere()
    {
        int a = await NewCollection(_user1, "A");
        int b = await NewChild(_user1, a, "B");
        int x = await NewCollection(_user1, "X");
        await _service.AddChildCollectionAsync(_user1, x, b);   // B лежит ещё и в X

        await _service.DeleteAsync(_user1, a);

        var names = (await _service.GetSummariesAsync(_user1)).Select(s => s.Name).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "B", "X" }, names);
    }

    [Fact]
    public async Task GetPage_ReturnsSectionsWithPreviewAndOwnMovies()
    {
        int a = await NewCollection(_user1, "Лучшее");
        await _service.AddMovieAsync(_user1, a, _movie1);
        int b = await NewChild(_user1, a, "Боевик");
        await _service.AddMovieAsync(_user1, b, _movie1);
        await _service.AddMovieAsync(_user1, b, _movie2);

        var page = await _service.GetPageAsync(_user1, a, previewSize: 1);

        Assert.NotNull(page);
        Assert.Equal(2, page!.TotalMovies);              // Фильм 1 считается один раз
        Assert.Single(page.Movies);
        var section = Assert.Single(page.Sections);
        Assert.Equal("Боевик", section.Name);
        Assert.Equal(2, section.MovieCount);
        Assert.Single(section.Preview);                  // превью ограничено размером
    }

    [Fact]
    public async Task GetPage_OtherUsersCollection_ReturnsNull()
    {
        int foreign = await NewCollection(_user2, "Чужая");

        Assert.Null(await _service.GetPageAsync(_user1, foreign));
    }
}