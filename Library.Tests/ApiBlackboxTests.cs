using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Library.Tests;

public sealed class ApiBlackboxTests
{
    [Fact]
    public async Task Books_SupportSearchFilterAndSorting()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var searchResponse = await client.GetAsync(
            $"/api/books?search={Uri.EscapeDataString("война")}");
        searchResponse.EnsureSuccessStatusCode();

        using var searchDocument = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
        var searchResults = searchDocument.RootElement.EnumerateArray().ToList();

        Assert.Single(searchResults);
        Assert.Equal("Война и мир", searchResults[0].GetProperty("title").GetString());

        var authorResponse = await client.GetAsync(
            $"/api/books?search={Uri.EscapeDataString("стругацкий")}");
        authorResponse.EnsureSuccessStatusCode();

        using var authorDocument = JsonDocument.Parse(await authorResponse.Content.ReadAsStringAsync());
        var authorResults = authorDocument.RootElement.EnumerateArray().ToList();

        Assert.Single(authorResults);
        Assert.Contains("Пикник", authorResults[0].GetProperty("title").GetString());

        var sortedResponse = await client.GetAsync("/api/books?sortBy=year&sortDir=desc&availableOnly=true");
        sortedResponse.EnsureSuccessStatusCode();

        using var sortedDocument = JsonDocument.Parse(await sortedResponse.Content.ReadAsStringAsync());
        var sortedResults = sortedDocument.RootElement.EnumerateArray().ToList();

        Assert.NotEmpty(sortedResults);
        Assert.All(sortedResults, book => Assert.True(book.GetProperty("availableCopies").GetInt32() > 0));

        var years = sortedResults
            .Select(book => book.GetProperty("publishYear").GetInt32())
            .ToList();

        Assert.Equal(years.OrderByDescending(year => year), years);
    }

    [Fact]
    public async Task BookMutation_IsForbiddenForAnonymousAndManager()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();

        var payload = new
        {
            title = "Проверочная книга",
            authorIds = new[] { 1 },
            genreId = 1,
            publisherId = 1,
            publishYear = 2024,
            totalCopies = 1
        };

        var anonymousResponse = await anonymous.PostAsJsonAsync("/api/books", payload);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var manager = await LoginAsync(factory, "manager", "manager123");
        var managerResponse = await manager.PostAsJsonAsync("/api/books", payload);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, managerResponse.StatusCode);

        var ordersResponse = await manager.GetAsync("/api/orders");
        ordersResponse.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ReaderCartCheckout_ReservesStock_AndCancellationRestoresIt()
    {
        using var factory = new ApiFactory();
        using var reader = await LoginAsync(factory, "reader", "reader123");

        var before = await GetAvailableCopiesAsync(reader, 3);

        var addResponse = await reader.PostAsJsonAsync("/api/cart", new { bookId = 3, quantity = 1 });
        addResponse.EnsureSuccessStatusCode();

        using var cartDocument = JsonDocument.Parse(await addResponse.Content.ReadAsStringAsync());
        Assert.Equal(1, cartDocument.RootElement.GetProperty("totalQuantity").GetInt32());

        var tooManyResponse = await reader.PostAsJsonAsync("/api/cart", new { bookId = 3, quantity = 2 });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, tooManyResponse.StatusCode);

        var checkoutResponse = await reader.PostAsJsonAsync("/api/orders", new { comment = "Тестовый заказ" });
        checkoutResponse.EnsureSuccessStatusCode();

        using var orderDocument = JsonDocument.Parse(await checkoutResponse.Content.ReadAsStringAsync());
        var orderId = orderDocument.RootElement.GetProperty("id").GetInt32();
        Assert.Equal("New", orderDocument.RootElement.GetProperty("status").GetString());

        Assert.Equal(before - 1, await GetAvailableCopiesAsync(reader, 3));

        using var admin = await LoginAsync(factory, "admin", "admin123");
        var adminOrdersResponse = await admin.GetAsync("/api/orders");
        adminOrdersResponse.EnsureSuccessStatusCode();
        using var adminOrdersDocument = JsonDocument.Parse(await adminOrdersResponse.Content.ReadAsStringAsync());
        Assert.Contains(
            adminOrdersDocument.RootElement.EnumerateArray(),
            order => order.GetProperty("id").GetInt32() == orderId);

        var cancelResponse = await reader.PostAsync($"/api/orders/{orderId}/cancel", null);
        cancelResponse.EnsureSuccessStatusCode();

        using var cancelledDocument = JsonDocument.Parse(await cancelResponse.Content.ReadAsStringAsync());
        Assert.Equal("Cancelled", cancelledDocument.RootElement.GetProperty("status").GetString());
        Assert.Equal(before, await GetAvailableCopiesAsync(reader, 3));
    }

    [Fact]
    public async Task AdminBookUpdate_RespectsReservedCopies()
    {
        using var factory = new ApiFactory();
        using var reader = await LoginAsync(factory, "reader", "reader123");

        var addResponse = await reader.PostAsJsonAsync("/api/cart", new { bookId = 3, quantity = 1 });
        addResponse.EnsureSuccessStatusCode();

        var checkoutResponse = await reader.PostAsJsonAsync("/api/orders", new { });
        checkoutResponse.EnsureSuccessStatusCode();

        using var admin = await LoginAsync(factory, "admin", "admin123");
        var invalidUpdate = await admin.PutAsJsonAsync("/api/books/3", new
        {
            title = "Мастер и Маргарита",
            authorIds = new[] { 3 },
            genreId = 1,
            publisherId = 2,
            publishYear = 2010,
            totalCopies = 0
        });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, invalidUpdate.StatusCode);

        var validUpdate = await admin.PutAsJsonAsync("/api/books/3", new
        {
            title = "Мастер и Маргарита",
            authorIds = new[] { 3 },
            genreId = 1,
            publisherId = 2,
            publishYear = 2010,
            totalCopies = 1
        });
        validUpdate.EnsureSuccessStatusCode();

        var booksResponse = await admin.GetAsync("/api/books");
        booksResponse.EnsureSuccessStatusCode();

        using var booksDocument = JsonDocument.Parse(await booksResponse.Content.ReadAsStringAsync());
        var book = booksDocument.RootElement
            .EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == 3);

        Assert.Equal(1, book.GetProperty("totalCopies").GetInt32());
        Assert.Equal(0, book.GetProperty("availableCopies").GetInt32());
    }

    [Fact]
    public async Task Manager_MovesOrderThroughWorkflow()
    {
        using var factory = new ApiFactory();
        using var reader = await LoginAsync(factory, "reader", "reader123");

        var addResponse = await reader.PostAsJsonAsync("/api/cart", new { bookId = 1, quantity = 1 });
        addResponse.EnsureSuccessStatusCode();

        var checkoutResponse = await reader.PostAsJsonAsync("/api/orders", new { });
        checkoutResponse.EnsureSuccessStatusCode();

        using var orderDocument = JsonDocument.Parse(await checkoutResponse.Content.ReadAsStringAsync());
        var orderId = orderDocument.RootElement.GetProperty("id").GetInt32();

        using var manager = await LoginAsync(factory, "manager", "manager123");

        foreach (var status in new[] { "Processing", "Ready", "Completed" })
        {
            var updateResponse = await manager.PutAsJsonAsync(
                $"/api/orders/{orderId}",
                new { status, comment = $"Переход в {status}" });
            updateResponse.EnsureSuccessStatusCode();

            using var updatedDocument = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync());
            Assert.Equal(status, updatedDocument.RootElement.GetProperty("status").GetString());
        }

        var invalidTransition = await manager.PutAsJsonAsync(
            $"/api/orders/{orderId}",
            new { status = "Cancelled" });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, invalidTransition.StatusCode);
    }

    [Fact]
    public async Task Registration_CreatesReaderAccount()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var login = $"test_{Guid.NewGuid():N}";
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            login,
            password = "secret123",
            fullName = "Тестовый Читатель",
            phone = "+7 900 000-00-99"
        });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("token").GetString()));
        Assert.Equal("Reader", document.RootElement.GetProperty("user").GetProperty("role").GetString());

        var token = document.RootElement.GetProperty("token").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var meResponse = await client.GetAsync("/api/auth/me");
        meResponse.EnsureSuccessStatusCode();

        using var meDocument = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync());
        Assert.Equal(login, meDocument.RootElement.GetProperty("login").GetString());
    }

    private static async Task<HttpClient> LoginAsync(ApiFactory factory, string login, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { login, password });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("token").GetString();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<int> GetAvailableCopiesAsync(HttpClient client, int bookId)
    {
        var response = await client.GetAsync("/api/books");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document.RootElement
            .EnumerateArray()
            .Single(book => book.GetProperty("id").GetInt32() == bookId)
            .GetProperty("availableCopies")
            .GetInt32();
    }
}
