namespace Library.Api.Endpoints;

public sealed record NamedItem(int Id, string Name);

public sealed record BookListItem(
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

public sealed record BookRequest(
    string Title,
    List<int>? AuthorIds,
    int GenreId,
    int PublisherId,
    int? PublishYear,
    int TotalCopies);

public sealed record ReaderRequest(string FullName, string? Phone);

public sealed record IssueRequest(int BookId, int ReaderId, int EmployeeId);

public sealed record LoginRequest(string Login, string Password);

public sealed record RegisterRequest(string Login, string Password, string FullName, string? Phone);

public sealed record UserDto(int Id, string Login, string FullName, string Role, int? ReaderId);

public sealed record AuthResponse(string Token, UserDto User);

public sealed record CartAddRequest(int BookId, int Quantity = 1);

public sealed record CartUpdateRequest(int Quantity);

public sealed record CartItemDto(
    int Id,
    int BookId,
    string Title,
    List<NamedItem> Authors,
    string GenreName,
    int AvailableCopies,
    int Quantity);

public sealed record CartDto(List<CartItemDto> Items, int TotalQuantity);

public sealed record CheckoutRequest(string? Comment);

public sealed record UpdateOrderRequest(string? Status, string? Comment);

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
