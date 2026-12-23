namespace Library.Api.Entities;

public class Order
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public int? ReaderId { get; set; }

    public Reader? Reader { get; set; }

    public string Status { get; set; } = OrderStatuses.New;

    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<OrderItem> Items { get; set; } = [];
}

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public Order Order { get; set; } = null!;

    public int BookId { get; set; }

    public Book Book { get; set; } = null!;

    public int Quantity { get; set; }
}

public static class OrderStatuses
{
    public const string New = "New";
    public const string Processing = "Processing";
    public const string Ready = "Ready";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";

    public static readonly string[] All = [New, Processing, Ready, Completed, Cancelled];

    /// <summary>Статусы, в которых заказ резервирует экземпляры книг.</summary>
    public static bool ReservesStock(string status) =>
        status is New or Processing or Ready;
}
