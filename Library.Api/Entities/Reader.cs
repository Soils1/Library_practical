namespace Library.Api.Entities;

public class Reader
{
    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public List<Loan> Loans { get; set; } = [];

    public List<Order> Orders { get; set; } = [];
}
