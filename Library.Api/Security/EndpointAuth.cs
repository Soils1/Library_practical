using System.Security.Claims;
using Library.Api.Entities;

namespace Library.Api.Security;

public static class EndpointAuth
{
    public static IResult? Authorize(HttpContext context, params string[] roles)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return Results.Json(new { message = "Требуется вход в систему." }, statusCode: 401);
        }

        if (roles.Length > 0 && !roles.Any(context.User.IsInRole))
        {
            return Results.Json(new { message = "Недостаточно прав для этой операции." }, statusCode: 403);
        }

        return null;
    }

    public static int UserId(HttpContext context)
    {
        var value = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id)
            ? id
            : throw new InvalidOperationException("Пользователь не авторизован.");
    }

    public static string? Role(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.Role);

    public static bool IsStaff(HttpContext context)
    {
        var role = Role(context);
        return role is Roles.Admin or Roles.Manager;
    }

    public static string? Token(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }
}
