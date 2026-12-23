using Library.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class ReferenceEndpoints
{
    public static void MapReferenceEndpoints(this WebApplication app)
    {
        app.MapGet("/api/reference", async (AppDbContext db) =>
        {
            var authors = await db.Authors
                .OrderBy(author => author.FullName)
                .Select(author => new NamedItem(author.Id, author.FullName))
                .ToListAsync();

            var genres = await db.Genres
                .OrderBy(genre => genre.Name)
                .Select(genre => new NamedItem(genre.Id, genre.Name))
                .ToListAsync();

            var publishers = await db.Publishers
                .OrderBy(publisher => publisher.Name)
                .Select(publisher => new NamedItem(publisher.Id, publisher.Name))
                .ToListAsync();

            var employees = await db.Employees
                .OrderBy(employee => employee.FullName)
                .Select(employee => new NamedItem(employee.Id, employee.FullName))
                .ToListAsync();

            return Results.Ok(new
            {
                authors,
                genres,
                publishers,
                employees
            });
        });
    }
}
