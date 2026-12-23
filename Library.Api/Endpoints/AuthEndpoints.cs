using System.Security.Cryptography;
using Library.Api.Data;
using Library.Api.Entities;
using Library.Api.Security;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Library.Api.Endpoints;

public static class AuthEndpoints
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);

    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/login", LoginAsync);
        app.MapPost("/api/auth/register", RegisterAsync);
        app.MapGet("/api/auth/me", MeAsync);
        app.MapDelete("/api/auth/session", LogoutAsync);
    }

    private static async Task<IResult> LoginAsync(AppDbContext db, LoginRequest request)
    {
        var login = NormalizeLogin(request.Login);

        if (login.Length == 0 || string.IsNullOrEmpty(request.Password))
        {
            return BadRequest("Укажите логин и пароль.");
        }

        var user = await db.Users.FirstOrDefaultAsync(item => item.Login == login);

        if (user is null ||
            !user.IsActive ||
            !PasswordHasher.Verify(request.Password, user.PasswordHash, user.PasswordSalt))
        {
            return BadRequest("Неверный логин или пароль.");
        }

        var response = await CreateSessionAsync(db, user);
        return Results.Ok(response);
    }

    private static async Task<IResult> RegisterAsync(AppDbContext db, RegisterRequest request)
    {
        var login = NormalizeLogin(request.Login);
        var fullName = request.FullName?.Trim() ?? string.Empty;

        if (login.Length < 3 || login.Length > 50 ||
            !login.All(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-'))
        {
            return BadRequest("Логин должен содержать от 3 до 50 букв, цифр, точек, дефисов или подчёркиваний.");
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
        {
            return BadRequest("Пароль должен содержать не менее 6 символов.");
        }

        if (fullName.Length == 0)
        {
            return BadRequest("Укажите ФИО.");
        }

        if (await db.Users.AnyAsync(item => item.Login == login))
        {
            return BadRequest("Пользователь с таким логином уже существует.");
        }

        var reader = new Reader
        {
            FullName = fullName,
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim()
        };

        var password = PasswordHasher.Hash(request.Password);
        var user = new User
        {
            Login = login,
            PasswordHash = password.Hash,
            PasswordSalt = password.Salt,
            FullName = fullName,
            Role = Roles.Reader,
            Reader = reader
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var response = await CreateSessionAsync(db, user);
        return Results.Ok(response);
    }

    private static async Task<IResult> MeAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var userId = EndpointAuth.UserId(context);
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == userId);

        return user is null
            ? Results.Json(new { message = "Пользователь не найден." }, statusCode: 401)
            : Results.Ok(ToDto(user));
    }

    private static async Task<IResult> LogoutAsync(AppDbContext db, HttpContext context)
    {
        var authError = EndpointAuth.Authorize(context);
        if (authError is not null)
        {
            return authError;
        }

        var token = EndpointAuth.Token(context);
        if (!string.IsNullOrEmpty(token))
        {
            var session = await db.UserSessions.FirstOrDefaultAsync(item => item.Token == token);
            if (session is not null)
            {
                db.UserSessions.Remove(session);
                await db.SaveChangesAsync();
            }
        }

        return Results.Ok();
    }

    private static async Task<AuthResponse> CreateSessionAsync(AppDbContext db, User user)
    {
        var now = DateTime.UtcNow;

        var expired = await db.UserSessions
            .Where(session => session.ExpiresAt <= now)
            .ToListAsync();

        if (expired.Count > 0)
        {
            db.UserSessions.RemoveRange(expired);
        }

        var session = new UserSession
        {
            UserId = user.Id,
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            CreatedAt = now,
            ExpiresAt = now.Add(SessionLifetime)
        };

        db.UserSessions.Add(session);
        await db.SaveChangesAsync();

        return new AuthResponse(session.Token, ToDto(user));
    }

    private static UserDto ToDto(User user) =>
        new(user.Id, user.Login, user.FullName, user.Role, user.ReaderId);

    private static string NormalizeLogin(string? login) =>
        login?.Trim().ToLowerInvariant() ?? string.Empty;

    private static IResult BadRequest(string message) =>
        Results.BadRequest(new { message });
}
