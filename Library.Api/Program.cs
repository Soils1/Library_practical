using System.Security.Claims;
using Library.Api.Data;
using Library.Api.Endpoints;
using Library.Api.Security;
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

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (BadHttpRequestException exception)
    {
        app.Logger.LogWarning(exception, "Некорректный запрос.");

        if (!context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = "Некорректный формат запроса." });
        }
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "Необработанная ошибка.");

        if (!context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                message = "Внутренняя ошибка сервера. Попробуйте повторить операцию позже."
            });
        }
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.Use(async (context, next) =>
{
    var token = EndpointAuth.Token(context);

    if (!string.IsNullOrEmpty(token))
    {
        var db = context.RequestServices.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;

        var session = await db.UserSessions
            .AsNoTracking()
            .Include(item => item.User)
            .FirstOrDefaultAsync(item =>
                item.Token == token &&
                item.ExpiresAt > now &&
                item.User.IsActive);

        if (session?.User is { } user)
        {
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, user.Login),
                    new Claim(ClaimTypes.Role, user.Role),
                    new Claim("fullName", user.FullName)
                ],
                "BearerToken");

            context.User = new ClaimsPrincipal(identity);
        }
    }

    await next();
});

app.MapAuthEndpoints();
app.MapReferenceEndpoints();
app.MapBookEndpoints();
app.MapReaderEndpoints();
app.MapLoanEndpoints();
app.MapCartEndpoints();
app.MapOrderEndpoints();

app.Run();

public partial class Program;
