using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Endpoints;

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this WebApplication app)
    {
        app.MapGet("/api/orders", GetOrdersAsync);
        app.MapGet("/api/orders/{id:int}", GetOrderAsync);
        app.MapPost("/api/orders", CreateOrderAsync);
        app.MapPut("/api/orders/{id:int}", UpdateOrderAsync);
        app.MapPost("/api/orders/{id:int}/cancel", CancelOrderAsync);
    }

    private static async Task<IResult> GetOrdersAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var query = db.Orders
            .AsNoTracking()
            .Include(order => order.User)
            .Include(order => order.Reader)
            .Include(order => order.Items)
            .ThenInclude(item => item.Book)
            .OrderByDescending(order => order.CreatedAt)
            .AsQueryable();

        if (!EndpointAuth.IsStaff(context))
        {
            var userId = EndpointAuth.UserId(context);
            query = query.Where(order => order.UserId == userId);
        }


        var orders = await query.ToListAsync();

        return Results.Ok(orders.Select(ToDto));
    }

    private static async Task<IResult> GetOrderAsync(AppDbContext db, HttpContext context, int id)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var order = await LoadOrderAsync(db, id);
        if (order is null)
        {
            return Results.BadRequest(new { message = "Заказ не найден." });
        }

        if (!EndpointAuth.IsStaff(context) && order.UserId != EndpointAuth.UserId(context))
        {
            return Results.Json(new { message = "Недостаточно прав для просмотра этого заказа." }, statusCode: 403);
        }

        return Results.Ok(ToDto(order));
    }

    private static async Task<IResult> CreateOrderAsync(
        AppDbContext db,
        HttpContext context,
        CheckoutRequest request)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var userId = EndpointAuth.UserId(context);
        var user = await db.Users.FindAsync(userId);
        if (user is null)
        {
            return Results.Json(new { message = "Пользователь не найден." }, statusCode: 401);
        }

        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (comment?.Length > 500)
        {
            return Results.BadRequest(new { message = "Комментарий не должен быть длиннее 500 символов." });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        var cartItems = await db.CartItems
            .Include(item => item.Book)
            .Where(item => item.UserId == userId)
            .ToListAsync();

        if (cartItems.Count == 0)
        {
            return Results.BadRequest(new { message = "Корзина пуста." });
        }

        foreach (var item in cartItems)
        {
            if (item.Quantity <= 0)
            {
                return Results.BadRequest(new { message = "Некорректное количество в корзине." });
            }

            if (item.Quantity > item.Book.AvailableCopies)
            {
                return Results.BadRequest(new
                {
                    message =
                        $"Книги «{item.Book.Title}» недостаточно: доступно {item.Book.AvailableCopies}, " +
                        $"в корзине {item.Quantity}."
                });
            }
        }

        var now = DateTime.UtcNow;
        var order = new Order
        {
            UserId = userId,
            ReaderId = user.ReaderId,
            Status = OrderStatuses.New,
            Comment = comment,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var item in cartItems)
        {
            item.Book.AvailableCopies -= item.Quantity;
            order.Items.Add(new OrderItem
            {
                BookId = item.BookId,
                Quantity = item.Quantity
            });
        }

        db.Orders.Add(order);
        db.CartItems.RemoveRange(cartItems);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var created = await LoadOrderAsync(db, order.Id);
        return Results.Ok(ToDto(created!));
    }

    private static async Task<IResult> UpdateOrderAsync(
        AppDbContext db,
        HttpContext context,
        int id,
        UpdateOrderRequest request)
    {
        var authError = EndpointAuth.Authorize(context, Roles.Staff);
        if (authError is not null)
        {
            return authError;
        }

        var order = await db.Orders
            .Include(item => item.Items)
            .ThenInclude(item => item.Book)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (order is null)
        {
            return Results.BadRequest(new { message = "Заказ не найден." });
        }

        if (request.Comment is not null)
        {
            var comment = request.Comment.Trim();
            if (comment.Length > 500)
            {
                return Results.BadRequest(new { message = "Комментарий не должен быть длиннее 500 символов." });
            }

            order.Comment = comment.Length == 0 ? null : comment;
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var next = NormalizeStatus(request.Status);
            if (next is null)
            {
                return Results.BadRequest(new { message = "Неизвестный статус заказа." });
            }

            if (next != order.Status)
            {
                if (!OrderRules.CanTransition(order.Status, next))
                {
                    return Results.BadRequest(new
                    {
                        message = $"Нельзя перевести заказ из статуса «{order.Status}» в «{next}»."
                    });
                }

                if (next == OrderStatuses.Cancelled)
                {
                    RestoreStock(order);
                }

                order.Status = next;
            }
        }

        order.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var updated = await LoadOrderAsync(db, order.Id);
        return Results.Ok(ToDto(updated!));
    }

    private static async Task<IResult> CancelOrderAsync(AppDbContext db, HttpContext context, int id)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var order = await db.Orders
            .Include(item => item.Items)
            .ThenInclude(item => item.Book)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (order is null)
        {
            return Results.BadRequest(new { message = "Заказ не найден." });
        }

        var isStaff = EndpointAuth.IsStaff(context);
        var isOwner = order.UserId == EndpointAuth.UserId(context);

        if (!isStaff && !isOwner)
        {
            return Results.Json(new { message = "Недостаточно прав для отмены этого заказа." }, statusCode: 403);
        }

        if (!OrderRules.CanCancel(order.Status))
        {
            return Results.BadRequest(new { message = "Этот заказ уже нельзя отменить." });
        }

        RestoreStock(order);
        order.Status = OrderStatuses.Cancelled;
        order.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var updated = await LoadOrderAsync(db, order.Id);
        return Results.Ok(ToDto(updated!));
    }

    private static async Task<Order?> LoadOrderAsync(AppDbContext db, int id) =>
        await db.Orders
            .AsNoTracking()
            .Include(order => order.User)
            .Include(order => order.Reader)
            .Include(order => order.Items)
            .ThenInclude(item => item.Book)
            .FirstOrDefaultAsync(order => order.Id == id);

    private static void RestoreStock(Order order)
    {
        foreach (var item in order.Items)
        {
            item.Book.AvailableCopies += item.Quantity;
        }
    }

    private static string? NormalizeStatus(string status)
    {
        var trimmed = status.Trim();
        return OrderStatuses.All.FirstOrDefault(item =>
            string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static OrderDto ToDto(Order order) =>
        new(
            order.Id,
            order.UserId,
            order.User?.Login ?? string.Empty,
            order.User?.FullName ?? string.Empty,
            order.Reader?.FullName,
            order.Status,
            order.Comment,
            order.CreatedAt,
            order.UpdatedAt,
            order.Items
                .Select(item => new OrderItemDto(item.BookId, item.Book?.Title ?? string.Empty, item.Quantity))
                .ToList());
}
