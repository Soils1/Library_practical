using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class ReaderEndpoints
{
    public static void MapReaderEndpoints(this WebApplication app)
    {
        app.MapGet("/api/readers", GetReadersAsync);
        app.MapPost("/api/readers", CreateReaderAsync);
        app.MapPut("/api/readers/{id:int}", UpdateReaderAsync);
        app.MapDelete("/api/readers/{id:int}", DeleteReaderAsync);
    }

    private static async Task<IResult> GetReadersAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        return Results.Ok(await db.Readers
            .AsNoTracking()
            .OrderBy(reader => reader.FullName)
            .Select(reader => new { reader.Id, reader.FullName, reader.Phone })
            .ToListAsync());
    }

    private static async Task<IResult> CreateReaderAsync(AppDbContext db, HttpContext context, ReaderRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            return Results.BadRequest(new { message = "Укажите ФИО читателя." });
        }

        db.Readers.Add(new Reader
        {
            FullName = request.FullName.Trim(),
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim()
        });

        await db.SaveChangesAsync();
        return Results.Ok();
    }

    private static async Task<IResult> UpdateReaderAsync(
        AppDbContext db,
        HttpContext context,
        int id,
        ReaderRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var reader = await db.Readers.FindAsync(id);
        if (reader is null)
        {
            return Results.BadRequest(new { message = "Читатель не найден." });
        }

        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            return Results.BadRequest(new { message = "Укажите ФИО читателя." });
        }

        reader.FullName = request.FullName.Trim();
        reader.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();

        await db.SaveChangesAsync();
        return Results.Ok();
    }

    private static async Task<IResult> DeleteReaderAsync(AppDbContext db, HttpContext context, int id)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var reader = await db.Readers.FindAsync(id);
        if (reader is null)
        {
            return Results.BadRequest(new { message = "Читатель не найден." });
        }

        if (await db.Loans.AnyAsync(loan => loan.ReaderId == id))
        {
            return Results.BadRequest(new { message = "Нельзя удалить читателя с историей выдач." });
        }

        if (await db.Orders.AnyAsync(order => order.ReaderId == id))
        {
            return Results.BadRequest(new { message = "Нельзя удалить читателя с историей заказов." });
        }

        if (await db.Users.AnyAsync(user => user.ReaderId == id))
        {
            return Results.BadRequest(new { message = "Нельзя удалить читателя, к которому привязана учётная запись." });
        }

        db.Readers.Remove(reader);
        await db.SaveChangesAsync();
        return Results.Ok();
    }
}
