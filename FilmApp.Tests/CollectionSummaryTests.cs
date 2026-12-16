using FilmApp.Data;
using FilmApp.Models;
using FilmApp.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FilmApp.Tests;

public class CollectionSummaryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly CollectionService _service;
    private readonly int _user1, _user2, _movie1, _movie2;

    public CollectionSummaryTests()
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

    [Fact]
    public async Task Summaries_CountDistinctMoviesIncludingNested()
    {
        int a = await NewCollection(_user1, "A");
        int b = await NewCollection(_user1, "B");
        await _service.AddMovieAsync(_user1, a, _movie1);
        await _service.AddChildCollectionAsync(_user1, a, b);
        await _service.AddMovieAsync(_user1, b, _movie1);
        await _service.AddMovieAsync(_user1, b, _movie2);

        var summaries = await _service.GetSummariesAsync(_user1);

        var summaryA = summaries.Single(s => s.Name == "A");
        var summaryB = summaries.Single(s => s.Name == "B");
        Assert.Equal(2, summaryA.MovieCount);   // Фильм 1 в двух местах считается один раз
        Assert.Equal(1, summaryA.ChildCount);
        Assert.Equal(2, summaryB.MovieCount);
        Assert.Equal(0, summaryB.ChildCount);
    }

    [Fact]
    public async Task GetItems_ReturnsMoviesAndCollectionsInOrder()
    {
        int a = await NewCollection(_user1, "A");
        int b = await NewCollection(_user1, "B");
        await _service.AddMovieAsync(_user1, a, _movie1);
        await _service.AddChildCollectionAsync(_user1, a, b);

        var items = await _service.GetItemsAsync(_user1, a);

        Assert.NotNull(items);
        Assert.Equal(2, items!.Count);
        Assert.Equal("Фильм 1", items[0].Title);
        Assert.Equal("Фильм · 2010", items[0].Subtitle);
        Assert.Equal("B", items[1].Title);
        Assert.Equal("Подборка", items[1].Subtitle);
        Assert.Equal(b, items[1].ChildCollectionID);
    }

    [Fact]
    public async Task GetItems_OtherUsersCollection_ReturnsNull()
    {
        int foreign = await NewCollection(_user2, "Чужая");

        var items = await _service.GetItemsAsync(_user1, foreign);

        Assert.Null(items);
    }
}