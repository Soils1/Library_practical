using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class LoanEndpoints
{
    public static void MapLoanEndpoints(this WebApplication app)
    {
        app.MapGet("/api/loans", GetLoansAsync);
        app.MapPost("/api/loans", IssueLoanAsync);
        app.MapPost("/api/loans/{id:int}/return", ReturnLoanAsync);
    }

    private static async Task<IResult> GetLoansAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var loans = await db.Loans
            .AsNoTracking()
            .Include(loan => loan.Book)
            .Include(loan => loan.Reader)
            .Include(loan => loan.Employee)
            .OrderByDescending(loan => loan.IssuedAt)
            .ToListAsync();

        return Results.Ok(loans.Select(loan => new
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
        }));
    }

    private static async Task<IResult> IssueLoanAsync(AppDbContext db, HttpContext context, IssueRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var book = await db.Books.FindAsync(request.BookId);
        if (book is null)
        {
            return Results.BadRequest(new { message = "Книга не найдена." });
        }

        var reader = await db.Readers.FindAsync(request.ReaderId);
        if (reader is null)
        {
            return Results.BadRequest(new { message = "Читатель не найден." });
        }

        var employee = await db.Employees.FindAsync(request.EmployeeId);
        if (employee is null)
        {
            return Results.BadRequest(new { message = "Сотрудник не найден." });
        }

        if (book.AvailableCopies <= 0)
        {
            return Results.BadRequest(new { message = "Нет доступных экземпляров." });
        }

        var alreadyIssued = await db.Loans.AnyAsync(loan =>
            loan.BookId == request.BookId &&
            loan.ReaderId == request.ReaderId &&
            loan.ReturnedAt == null);

        if (alreadyIssued)
        {
            return Results.BadRequest(new { message = "Эта книга уже выдана этому читателю." });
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
    }

    private static async Task<IResult> ReturnLoanAsync(AppDbContext db, HttpContext context, int id)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var loan = await db.Loans
            .Include(item => item.Book)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (loan is null)
        {
            return Results.BadRequest(new { message = "Выдача не найдена." });
        }

        if (loan.ReturnedAt is not null)
        {
            return Results.BadRequest(new { message = "Книга уже возвращена." });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        loan.ReturnedAt = DateTime.Now;
        loan.Book.AvailableCopies++;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Results.Ok();
    }
}
