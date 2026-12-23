using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class CartEndpoints
{
    public static void MapCartEndpoints(this WebApplication app)
    {
        app.MapGet("/api/cart", GetCartAsync);
        app.MapPost("/api/cart", AddToCartAsync);
        app.MapPut("/api/cart/{bookId:int}", UpdateCartItemAsync);
        app.MapDelete("/api/cart/{bookId:int}", RemoveCartItemAsync);
    }

    private static async Task<IResult> GetCartAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        return Results.Ok(await LoadCartAsync(db, EndpointAuth.UserId(context)));
    }

    private static async Task<IResult> AddToCartAsync(
        AppDbContext db,
        HttpContext context,
        CartAddRequest request)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        if (request.Quantity <= 0)
        {
            return Results.BadRequest(new { message = "Количество должно быть больше нуля." });
        }

        var book = await db.Books.FindAsync(request.BookId);
        if (book is null)
        {
            return Results.BadRequest(new { message = "Книга не найдена." });
        }

        if (book.AvailableCopies <= 0)
        {
            return Results.BadRequest(new { message = "Нет доступных экземпляров." });
        }

        var userId = EndpointAuth.UserId(context);
        var item = await db.CartItems
            .FirstOrDefaultAsync(cartItem => cartItem.UserId == userId && cartItem.BookId == request.BookId);

        var newQuantity = (item?.Quantity ?? 0) + request.Quantity;

        if (newQuantity > book.AvailableCopies)
        {
            return Results.BadRequest(new
            {
                message = $"Недостаточно экземпляров: доступно {book.AvailableCopies}, в корзине уже {item?.Quantity ?? 0}."
            });
        }

        if (item is null)
        {
            db.CartItems.Add(new CartItem
            {
                UserId = userId,
                BookId = request.BookId,
                Quantity = newQuantity
            });
        }
        else
        {
            item.Quantity = newQuantity;
        }

        await db.SaveChangesAsync();
        return Results.Ok(await LoadCartAsync(db, userId));
    }

    private static async Task<IResult> UpdateCartItemAsync(
        AppDbContext db,
        HttpContext context,
        int bookId,
        CartUpdateRequest request)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var userId = EndpointAuth.UserId(context);
        var item = await db.CartItems
            .Include(cartItem => cartItem.Book)
            .FirstOrDefaultAsync(cartItem => cartItem.UserId == userId && cartItem.BookId == bookId);

        if (item is null)
        {
            return Results.BadRequest(new { message = "Книга отсутствует в корзине." });
        }

        if (request.Quantity <= 0)
        {
            db.CartItems.Remove(item);
        }
        else
        {
            if (request.Quantity > item.Book.AvailableCopies)
            {
                return Results.BadRequest(new
                {
                    message = $"Недостаточно экземпляров: доступно {item.Book.AvailableCopies}."
                });
            }

            item.Quantity = request.Quantity;
        }

        await db.SaveChangesAsync();
        return Results.Ok(await LoadCartAsync(db, userId));
    }

    private static async Task<IResult> RemoveCartItemAsync(
        AppDbContext db,
        HttpContext context,
        int bookId)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var userId = EndpointAuth.UserId(context);
        var item = await db.CartItems
            .FirstOrDefaultAsync(cartItem => cartItem.UserId == userId && cartItem.BookId == bookId);

        if (item is not null)
        {
            db.CartItems.Remove(item);
            await db.SaveChangesAsync();
        }

        return Results.Ok(await LoadCartAsync(db, userId));
    }

    private static async Task<CartDto> LoadCartAsync(AppDbContext db, int userId)
    {
        var items = await db.CartItems
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderBy(item => item.Book.Title)
            .Select(item => new CartItemDto(
                item.Id,
                item.BookId,
                item.Book.Title,
                item.Book.BookAuthors
                    .OrderBy(link => link.Author.FullName)
                    .Select(link => new NamedItem(link.AuthorId, link.Author.FullName))
                    .ToList(),
                item.Book.Genre.Name,
                item.Book.AvailableCopies,
                item.Quantity))
            .ToListAsync();

        return new CartDto(items, items.Sum(item => item.Quantity));
    }
}
