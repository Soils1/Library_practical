namespace Library.Api.Entities;

public class User
{
    public int Id { get; set; }

    public string Login { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public string PasswordSalt { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Role { get; set; } = Roles.Reader;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? ReaderId { get; set; }

    public Reader? Reader { get; set; }

    public List<UserSession> Sessions { get; set; } = [];

    public List<CartItem> CartItems { get; set; } = [];

    public List<Order> Orders { get; set; } = [];
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Reader = "Reader";

    public static readonly string[] Staff = [Admin, Manager];
}
