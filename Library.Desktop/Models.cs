namespace Library.Desktop;

public sealed record NamedItem(int Id, string Name);

public sealed record ReferenceData(
    List<NamedItem> Authors,
    List<NamedItem> Genres,
    List<NamedItem> Publishers,
    List<NamedItem> Employees);

public sealed record BookItem(
    int Id,
    string Title,
    List<NamedItem> Authors,
    int GenreId,
    string GenreName,
    int PublisherId,
    string PublisherName,
    int? PublishYear,
    int TotalCopies,
    int AvailableCopies);

public sealed record ReaderItem(int Id, string FullName, string? Phone);

public sealed record LoanItem(
    int Id,
    string BookTitle,
    string ReaderName,
    string EmployeeName,
    DateTime IssuedAt,
    DateTime DueAt,
    DateTime? ReturnedAt,
    string Status);

public sealed record BookSaveRequest(
    string Title,
    List<int> AuthorIds,
    int GenreId,
    int PublisherId,
    int? PublishYear,
    int TotalCopies);

public sealed record ReaderSaveRequest(string FullName, string? Phone);

public sealed record IssueRequest(int BookId, int ReaderId, int EmployeeId);

public sealed record LoginRequest(string Login, string Password);

public sealed record UserDto(int Id, string Login, string FullName, string Role, int? ReaderId);

public sealed record AuthResponse(string Token, UserDto User);

public sealed record CartItemDto(
    int Id,
    int BookId,
    string Title,
    List<NamedItem> Authors,
    string GenreName,
    int AvailableCopies,
    int Quantity);

public sealed record CartDto(List<CartItemDto> Items, int TotalQuantity);

public sealed record CartAddRequest(int BookId, int Quantity = 1);

public sealed record CartUpdateRequest(int Quantity);

public sealed record UpdateOrderRequest(string? Status, string? Comment);

public sealed record CheckoutRequest(string? Comment);

public sealed record OrderItemDto(int BookId, string BookTitle, int Quantity);

public sealed record OrderDto(
    int Id,
    int UserId,
    string UserLogin,
    string UserFullName,
    string? ReaderName,
    string Status,
    string? Comment,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<OrderItemDto> Items);
