using Library.Api.Data;
using Library.Api.Entities;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Data Source=library.db";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    DbInitializer.Seed(db);
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/books", async (AppDbContext db) =>
{
    return await db.Books
        .OrderBy(book => book.Title)
        .Select(book => new
        {
            book.Id,
            book.Title,
            Authors = book.BookAuthors
                .OrderBy(link => link.Author.FullName)
                .Select(link => new { Id = link.AuthorId, Name = link.Author.FullName })
                .ToList(),
            book.GenreId,
            GenreName = book.Genre.Name,
            book.PublisherId,
            PublisherName = book.Publisher.Name,
            book.PublishYear,
            book.TotalCopies,
            book.AvailableCopies
        })
        .ToListAsync();
});

app.MapGet("/api/readers", async (AppDbContext db) =>
{
    return await db.Readers
        .OrderBy(reader => reader.FullName)
        .Select(reader => new { reader.Id, reader.FullName, reader.Phone })
        .ToListAsync();
});

app.MapGet("/api/reference", async (AppDbContext db) =>
{
    var authors = await db.Authors
        .OrderBy(author => author.FullName)
        .Select(author => new { author.Id, Name = author.FullName })
        .ToListAsync();

    var genres = await db.Genres
        .OrderBy(genre => genre.Name)
        .Select(genre => new { genre.Id, genre.Name })
        .ToListAsync();

    var publishers = await db.Publishers
        .OrderBy(publisher => publisher.Name)
        .Select(publisher => new { publisher.Id, publisher.Name })
        .ToListAsync();

    var employees = await db.Employees
        .OrderBy(employee => employee.FullName)
        .Select(employee => new { employee.Id, Name = employee.FullName })
        .ToListAsync();

    return new
    {
        Authors = authors,
        Genres = genres,
        Publishers = publishers,
        Employees = employees
    };
});

app.MapGet("/api/loans", async (AppDbContext db) =>
{
    var loans = await db.Loans
        .Include(loan => loan.Book)
        .Include(loan => loan.Reader)
        .Include(loan => loan.Employee)
        .OrderByDescending(loan => loan.IssuedAt)
        .ToListAsync();

    return loans.Select(loan => new
    {
        loan.Id,
        BookTitle = loan.Book.Title,
        ReaderName = loan.Reader.FullName,
        EmployeeName = loan.Employee.FullName,
        loan.IssuedAt,
        loan.DueAt,
        loan.ReturnedAt,
        Status = loan.ReturnedAt is not null
            ? "Returned"
            : loan.DueAt < DateTime.Now ? "Overdue" : "Active"
    });
});

app.MapPost("/api/books", async Task<IResult> (AppDbContext db, BookRequest request) =>
{
    var error = await ValidateBookAsync(db, request);
    if (error is not null)
    {
        return Bad(error);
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

    return Results.Ok();
});

app.MapPut("/api/books/{id:int}", async Task<IResult> (AppDbContext db, int id, BookRequest request) =>
{
    var book = await db.Books
        .Include(item => item.BookAuthors)
        .FirstOrDefaultAsync(item => item.Id == id);

    if (book is null)
    {
        return Bad("Книга не найдена.");
    }

    var error = await ValidateBookAsync(db, request);
    if (error is not null)
    {
        return Bad(error);
    }

    var activeLoans = await db.Loans.CountAsync(loan => loan.BookId == id && loan.ReturnedAt == null);
    if (request.TotalCopies < activeLoans)
    {
        return Bad("Нельзя уменьшить количество экземпляров ниже числа активных выдач.");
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
    book.AvailableCopies = request.TotalCopies - activeLoans;

    await db.SaveChangesAsync();

    return Results.Ok();
});

app.MapDelete("/api/books/{id:int}", async Task<IResult> (AppDbContext db, int id) =>
{
    var book = await db.Books.FindAsync(id);
    if (book is null)
    {
        return Bad("Книга не найдена.");
    }

    if (await db.Loans.AnyAsync(loan => loan.BookId == id))
    {
        return Bad("Нельзя удалить книгу с историей выдач.");
    }

    db.Books.Remove(book);
    await db.SaveChangesAsync();

    return Results.Ok();
});

app.MapPost("/api/readers", async Task<IResult> (AppDbContext db, ReaderRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.FullName))
    {
        return Bad("Укажите ФИО читателя.");
    }

    db.Readers.Add(new Reader
    {
        FullName = request.FullName.Trim(),
        Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim()
    });

    await db.SaveChangesAsync();

    return Results.Ok();
});

app.MapPut("/api/readers/{id:int}", async Task<IResult> (AppDbContext db, int id, ReaderRequest request) =>
{
    var reader = await db.Readers.FindAsync(id);
    if (reader is null)
    {
        return Bad("Читатель не найден.");
    }

    if (string.IsNullOrWhiteSpace(request.FullName))
    {
        return Bad("Укажите ФИО читателя.");
    }

    reader.FullName = request.FullName.Trim();
    reader.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();

    await db.SaveChangesAsync();

    return Results.Ok();
});

app.MapDelete("/api/readers/{id:int}", async Task<IResult> (AppDbContext db, int id) =>
{
    var reader = await db.Readers.FindAsync(id);
    if (reader is null)
    {
        return Bad("Читатель не найден.");
    }

    if (await db.Loans.AnyAsync(loan => loan.ReaderId == id))
    {
        return Bad("Нельзя удалить читателя с историей выдач.");
    }

    db.Readers.Remove(reader);
    await db.SaveChangesAsync();

    return Results.Ok();
});

app.MapPost("/api/loans", async Task<IResult> (AppDbContext db, IssueRequest request) =>
{
    var book = await db.Books.FindAsync(request.BookId);
    if (book is null)
    {
        return Bad("Книга не найдена.");
    }

    var reader = await db.Readers.FindAsync(request.ReaderId);
    if (reader is null)
    {
        return Bad("Читатель не найден.");
    }

    var employee = await db.Employees.FindAsync(request.EmployeeId);
    if (employee is null)
    {
        return Bad("Сотрудник не найден.");
    }

    if (book.AvailableCopies <= 0)
    {
        return Bad("Нет доступных экземпляров.");
    }

    var alreadyIssued = await db.Loans.AnyAsync(loan =>
        loan.BookId == request.BookId &&
        loan.ReaderId == request.ReaderId &&
        loan.ReturnedAt == null);

    if (alreadyIssued)
    {
        return Bad("Эта книга уже выдана этому читателю.");
    }

    var issuedAt = DateTime.Now;

    await using var transaction = await db.Database.BeginTransactionAsync();

    book.AvailableCopies--;

    db.Loans.Add(new Loan
    {
        BookId = book.Id,
        ReaderId = reader.Id,
        EmployeeId = employee.Id,
        IssuedAt = issuedAt,
        DueAt = issuedAt.AddDays(14)
    });

    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    return Results.Ok();
});

app.MapPost("/api/loans/{id:int}/return", async Task<IResult> (AppDbContext db, int id) =>
{
    var loan = await db.Loans
        .Include(item => item.Book)
        .FirstOrDefaultAsync(item => item.Id == id);

    if (loan is null)
    {
        return Bad("Выдача не найдена.");
    }

    if (loan.ReturnedAt is not null)
    {
        return Bad("Книга уже возвращена.");
    }

    await using var transaction = await db.Database.BeginTransactionAsync();

    loan.ReturnedAt = DateTime.Now;
    loan.Book.AvailableCopies++;

    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    return Results.Ok();
});

app.Run();

static IResult Bad(string message) => Results.BadRequest(new { message });

static async Task<string?> ValidateBookAsync(AppDbContext db, BookRequest request)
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

public sealed record BookRequest(
    string Title,
    List<int>? AuthorIds,
    int GenreId,
    int PublisherId,
    int? PublishYear,
    int TotalCopies);

public sealed record ReaderRequest(string FullName, string? Phone);

public sealed record IssueRequest(int BookId, int ReaderId, int EmployeeId);
