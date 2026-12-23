namespace Library.Api.Entities;

public class Book
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public int GenreId { get; set; }

    public Genre Genre { get; set; } = null!;

    public int PublisherId { get; set; }

    public Publisher Publisher { get; set; } = null!;

    public int? PublishYear { get; set; }

    public int TotalCopies { get; set; }

    public int AvailableCopies { get; set; }

    public List<BookAuthor> BookAuthors { get; set; } = [];

    public List<Loan> Loans { get; set; } = [];

    public List<CartItem> CartItems { get; set; } = [];

    public List<OrderItem> OrderItems { get; set; } = [];
}
