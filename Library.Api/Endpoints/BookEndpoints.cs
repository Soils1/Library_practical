using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class BookEndpoints
{
    public static void MapBookEndpoints(this WebApplication app)
    {
        app.MapGet("/api/books", GetBooksAsync);
        app.MapPost("/api/books", CreateBookAsync);
        app.MapPut("/api/books/{id:int}", UpdateBookAsync);
        app.MapDelete("/api/books/{id:int}", DeleteBookAsync);
    }

    private static async Task<IResult> GetBooksAsync(
        AppDbContext db,
        string? search,
        int? genreId,
        int? publisherId,
        bool? availableOnly,
        string? sortBy,
        string? sortDir)
    {
        var books = await db.Books
            .AsNoTracking()
            .Select(book => new BookListItem(
                book.Id,
                book.Title,
                book.BookAuthors
                    .OrderBy(link => link.Author.FullName)
                    .Select(link => new NamedItem(link.AuthorId, link.Author.FullName))
                    .ToList(),
                book.GenreId,
                book.Genre.Name,
                book.PublisherId,
                book.Publisher.Name,
                book.PublishYear,
                book.TotalCopies,
                book.AvailableCopies))
            .ToListAsync();

        IEnumerable<BookListItem> query = books;

        if (genreId is not null)
        {
            query = query.Where(book => book.GenreId == genreId);
        }

        if (publisherId is not null)
        {
            query = query.Where(book => book.PublisherId == publisherId);
        }

        if (availableOnly == true)
        {
            query = query.Where(book => book.AvailableCopies > 0);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(book =>
                book.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                book.GenreName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                book.PublisherName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                book.Authors.Any(author =>
                    author.Name.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var descending = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
        IOrderedEnumerable<BookListItem> sorted = (sortBy?.ToLowerInvariant() ?? "title") switch
        {
            "year" => SortNumbers(query, book => book.PublishYear ?? 0, descending),
            "available" => SortNumbers(query, book => book.AvailableCopies, descending),
            "publisher" => SortText(query, book => book.PublisherName, descending),
            "author" => SortText(query, book => book.Authors.FirstOrDefault()?.Name ?? string.Empty, descending),
            _ => SortText(query, book => book.Title, descending)
        };

        return Results.Ok(sorted.ToList());
    }

    private static IOrderedEnumerable<BookListItem> SortText(
        IEnumerable<BookListItem> source,
        Func<BookListItem, string> keySelector,
        bool descending)
    {
        return descending
            ? source.OrderByDescending(keySelector, StringComparer.CurrentCultureIgnoreCase)
            : source.OrderBy(keySelector, StringComparer.CurrentCultureIgnoreCase);
    }

    private static IOrderedEnumerable<BookListItem> SortNumbers(
        IEnumerable<BookListItem> source,
        Func<BookListItem, int> keySelector,
        bool descending)
    {
        return descending
            ? source.OrderByDescending(keySelector)
            : source.OrderBy(keySelector);
    }

    private static async Task<IResult> CreateBookAsync(AppDbContext db, HttpContext context, BookRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Admin);
        if (authError is not null)
        {
            return authError;
        }

        var error = await ValidateBookAsync(db, request);
        if (error is not null)
        {
            return Results.BadRequest(new { message = error });
        }

        var book = new Book
        {
            Title = request.Title.Trim(),
            GenreId = request.GenreId,
            PublisherId = request.PublisherId,
            PublishYear = request.PublishYear,
            TotalCopies = request.TotalCopies,
            AvailableCopies = request.TotalCopies
        };

        book.BookAuthors = (request.AuthorIds ?? [])
            .Distinct()
            .Select(authorId => new BookAuthor { AuthorId = authorId })
            .ToList();

        db.Books.Add(book);
        await db.SaveChangesAsync();

        return Results.Ok(new { id = book.Id });
    }

    private static async Task<IResult> UpdateBookAsync(
        AppDbContext db,
        HttpContext context,
        int id,
        BookRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Admin);
        if (authError is not null)
        {
            return authError;
        }

        var book = await db.Books
            .Include(item => item.BookAuthors)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (book is null)
        {
            return Results.BadRequest(new { message = "Книга не найдена." });
        }

        var error = await ValidateBookAsync(db, request);
        if (error is not null)
        {
            return Results.BadRequest(new { message = error });
        }

        var activeLoans = await db.Loans.CountAsync(loan => loan.BookId == id && loan.ReturnedAt == null);
        var reserved = await ReservedCopiesAsync(db, id);

        if (request.TotalCopies < activeLoans + reserved)
        {
            return Results.BadRequest(new
            {
                message =
                    $"Нельзя уменьшить количество экземпляров ниже занятых: активные выдачи — {activeLoans}, " +
                    $"активные заказы — {reserved}."
            });
        }

        var authorIds = (request.AuthorIds ?? []).Distinct().ToList();

        foreach (var link in book.BookAuthors.Where(link => !authorIds.Contains(link.AuthorId)).ToList())
        {
            db.BookAuthors.Remove(link);
        }

        foreach (var authorId in authorIds.Where(authorId => book.BookAuthors.All(link => link.AuthorId != authorId)))
        {
            book.BookAuthors.Add(new BookAuthor { AuthorId = authorId });
        }

        book.Title = request.Title.Trim();
        book.GenreId = request.GenreId;
        book.PublisherId = request.PublisherId;
        book.PublishYear = request.PublishYear;
        book.TotalCopies = request.TotalCopies;
        book.AvailableCopies = request.TotalCopies - activeLoans - reserved;

        await db.SaveChangesAsync();

        return Results.Ok();
    }

    private static async Task<IResult> DeleteBookAsync(AppDbContext db, HttpContext context, int id)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Admin);
        if (authError is not null)
        {
            return authError;
        }

        var book = await db.Books.FindAsync(id);
        if (book is null)
        {
            return Results.BadRequest(new { message = "Книга не найдена." });
        }

        if (await db.Loans.AnyAsync(loan => loan.BookId == id))
        {
            return Results.BadRequest(new { message = "Нельзя удалить книгу с историей выдач." });
        }

        if (await db.OrderItems.AnyAsync(item => item.BookId == id))
        {
            return Results.BadRequest(new { message = "Нельзя удалить книгу с историей заказов." });
        }

        db.Books.Remove(book);
        await db.SaveChangesAsync();

        return Results.Ok();
    }

    private static async Task<int> ReservedCopiesAsync(AppDbContext db, int bookId)
    {
        var reserving = new[] { OrderStatuses.New, OrderStatuses.Processing, OrderStatuses.Ready };

        return await db.OrderItems
            .Where(item => item.BookId == bookId && reserving.Contains(item.Order.Status))
            .SumAsync(item => (int?)item.Quantity) ?? 0;
    }

    private static async Task<string?> ValidateBookAsync(AppDbContext db, BookRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return "Укажите название книги.";
        }

        var authorIds = (request.AuthorIds ?? []).Distinct().ToList();
        if (authorIds.Count == 0)
        {
            return "Выберите хотя бы одного автора.";
        }

        if (await db.Authors.CountAsync(author => authorIds.Contains(author.Id)) != authorIds.Count)
        {
            return "Автор не найден.";
        }

        if (!await db.Genres.AnyAsync(genre => genre.Id == request.GenreId))
        {
            return "Жанр не найден.";
        }

        if (!await db.Publishers.AnyAsync(publisher => publisher.Id == request.PublisherId))
        {
            return "Издательство не найдено.";
        }

        if (request.TotalCopies < 0)
        {
            return "Количество экземпляров не может быть отрицательным.";
        }

        return null;
    }
}
