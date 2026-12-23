using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Library.Desktop;

public partial class MainWindow : Window
{
    private const string ApiUnavailableMessage =
        "Нет связи с API. Запустите Library.Api на http://localhost:5000 и нажмите «Обновить».";

    private readonly HttpClient _http = new()
    {
        BaseAddress = new Uri("http://localhost:5000")
    };

    private ReferenceData _reference = new([], [], [], []);
    private List<BookItem> _books = [];
    private List<ReaderItem> _readers = [];
    private List<LoanItem> _loans = [];
    private List<LoanItem> _visibleLoans = [];

    public MainWindow()
    {
        InitializeComponent();
        LoanFilter.ItemsSource = new[] { "Все", "На руках", "Просрочена", "Возвращена" };
        LoanFilter.SelectedIndex = 0;
        Loaded += async (_, _) => await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        try
        {
            _reference = await _http.GetFromJsonAsync<ReferenceData>("api/reference")
                ?? new ReferenceData([], [], [], []);
            _books = await _http.GetFromJsonAsync<List<BookItem>>("api/books") ?? [];
            _readers = await _http.GetFromJsonAsync<List<ReaderItem>>("api/readers") ?? [];
            _loans = await _http.GetFromJsonAsync<List<LoanItem>>("api/loans") ?? [];

            BookGenreBox.ItemsSource = _reference.Genres.Select(item => item.Name).ToList();
            BookPublisherBox.ItemsSource = _reference.Publishers.Select(item => item.Name).ToList();
            BookAuthorsList.ItemsSource = _reference.Authors.Select(item => item.Name).ToList();
            LoanBookBox.ItemsSource = _books
                .Select(book => $"{book.Title} ({book.AvailableCopies}/{book.TotalCopies})")
                .ToList();
            LoanReaderBox.ItemsSource = _readers.Select(reader => reader.FullName).ToList();
            LoanEmployeeBox.ItemsSource = _reference.Employees.Select(employee => employee.Name).ToList();

            BooksList.ItemsSource = _books.Select(book =>
                $"{book.Title} — {string.Join(", ", book.Authors.Select(author => author.Name))} | " +
                $"{book.GenreName} | {book.PublisherName} | {book.PublishYear?.ToString() ?? "—"} | " +
                $"{book.AvailableCopies}/{book.TotalCopies}").ToList();

            ReadersList.ItemsSource = _readers.Select(reader =>
                $"{reader.FullName} | {reader.Phone ?? "—"}").ToList();

            RenderLoans();
            ResetBookForm();
            ResetReaderForm();
            StatusText.Text = string.Empty;
        }
        catch (HttpRequestException)
        {
            StatusText.Text = ApiUnavailableMessage;
        }
        catch (TaskCanceledException)
        {
            StatusText.Text = ApiUnavailableMessage;
        }
        catch (Exception exception)
        {
            StatusText.Text = exception.Message;
        }
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        await LoadDataAsync();
    }

    private void RenderLoans()
    {
        var wantedStatus = LoanFilter.SelectedIndex switch
        {
            1 => "Active",
            2 => "Overdue",
            3 => "Returned",
            _ => null
        };

        _visibleLoans = wantedStatus is null
            ? _loans
            : _loans.Where(loan => loan.Status == wantedStatus).ToList();

        LoansList.ItemsSource = _visibleLoans.Select(loan =>
            $"{loan.BookTitle} → {loan.ReaderName} (выдал: {loan.EmployeeName}) | " +
            $"{StatusLabel(loan.Status)} | выдана {loan.IssuedAt:dd.MM.yyyy} | срок {loan.DueAt:dd.MM.yyyy}").ToList();
    }

    private static string StatusLabel(string status)
    {
        return status switch
        {
            "Active" => "На руках",
            "Overdue" => "Просрочена",
            "Returned" => "Возвращена",
            _ => status
        };
    }

    private void BooksList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (BooksList.SelectedIndex < 0 || BooksList.SelectedIndex >= _books.Count)
        {
            return;
        }

        var book = _books[BooksList.SelectedIndex];

        BookTitleBox.Text = book.Title;
        BookGenreBox.SelectedIndex = _reference.Genres.FindIndex(item => item.Id == book.GenreId);
        BookPublisherBox.SelectedIndex = _reference.Publishers.FindIndex(item => item.Id == book.PublisherId);
        BookYearBox.Text = book.PublishYear?.ToString() ?? string.Empty;
        BookCopiesBox.Text = book.TotalCopies.ToString();
        BookAuthorsList.SelectedItems = book.Authors.Select(author => (object)author.Name).ToList();
    }

    private void ReadersList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ReadersList.SelectedIndex < 0 || ReadersList.SelectedIndex >= _readers.Count)
        {
            return;
        }

        var reader = _readers[ReadersList.SelectedIndex];

        ReaderNameBox.Text = reader.FullName;
        ReaderPhoneBox.Text = reader.Phone ?? string.Empty;
    }

    private void ResetBookForm()
    {
        BooksList.SelectedIndex = -1;
        BookTitleBox.Text = string.Empty;
        BookGenreBox.SelectedIndex = -1;
        BookPublisherBox.SelectedIndex = -1;
        BookYearBox.Text = string.Empty;
        BookCopiesBox.Text = "1";
        BookAuthorsList.SelectedItems = new List<object>();
    }

    private void ResetReaderForm()
    {
        ReadersList.SelectedIndex = -1;
        ReaderNameBox.Text = string.Empty;
        ReaderPhoneBox.Text = string.Empty;
    }

    private void ClearBook_Click(object? sender, RoutedEventArgs e)
    {
        ResetBookForm();
    }

    private void ClearReader_Click(object? sender, RoutedEventArgs e)
    {
        ResetReaderForm();
    }

    private async void SaveBook_Click(object? sender, RoutedEventArgs e)
    {
        var selectedAuthors = BookAuthorsList.SelectedItems?.OfType<string>().ToList() ?? [];

        var authorIds = selectedAuthors
            .Select(name => _reference.Authors.FirstOrDefault(author => author.Name == name)?.Id)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        int? year = null;
        if (!string.IsNullOrWhiteSpace(BookYearBox.Text))
        {
            if (!int.TryParse(BookYearBox.Text, out var parsedYear))
            {
                StatusText.Text = "Год указан неверно.";
                return;
            }

            year = parsedYear;
        }

        var copies = int.TryParse(BookCopiesBox.Text, out var parsedCopies) ? parsedCopies : -1;

        var request = new BookSaveRequest(
            BookTitleBox.Text?.Trim() ?? string.Empty,
            authorIds,
            BookGenreBox.SelectedIndex >= 0 ? _reference.Genres[BookGenreBox.SelectedIndex].Id : 0,
            BookPublisherBox.SelectedIndex >= 0 ? _reference.Publishers[BookPublisherBox.SelectedIndex].Id : 0,
            year,
            copies);

        if (BooksList.SelectedIndex >= 0)
        {
            await SendAsync("PUT", $"api/books/{_books[BooksList.SelectedIndex].Id}", request);
        }
        else
        {
            await SendAsync("POST", "api/books", request);
        }
    }

    private async void DeleteBook_Click(object? sender, RoutedEventArgs e)
    {
        if (BooksList.SelectedIndex < 0)
        {
            StatusText.Text = "Выберите книгу.";
            return;
        }

        await SendAsync("DELETE", $"api/books/{_books[BooksList.SelectedIndex].Id}");
    }

    private async void SaveReader_Click(object? sender, RoutedEventArgs e)
    {
        var request = new ReaderSaveRequest(
            ReaderNameBox.Text?.Trim() ?? string.Empty,
            string.IsNullOrWhiteSpace(ReaderPhoneBox.Text) ? null : ReaderPhoneBox.Text.Trim());

        if (ReadersList.SelectedIndex >= 0)
        {
            await SendAsync("PUT", $"api/readers/{_readers[ReadersList.SelectedIndex].Id}", request);
        }
        else
        {
            await SendAsync("POST", "api/readers", request);
        }
    }

    private async void DeleteReader_Click(object? sender, RoutedEventArgs e)
    {
        if (ReadersList.SelectedIndex < 0)
        {
            StatusText.Text = "Выберите читателя.";
            return;
        }

        await SendAsync("DELETE", $"api/readers/{_readers[ReadersList.SelectedIndex].Id}");
    }

    private async void IssueLoan_Click(object? sender, RoutedEventArgs e)
    {
        if (LoanBookBox.SelectedIndex < 0 || LoanReaderBox.SelectedIndex < 0 || LoanEmployeeBox.SelectedIndex < 0)
        {
            StatusText.Text = "Выберите книгу, читателя и сотрудника.";
            return;
        }

        var request = new IssueRequest(
            _books[LoanBookBox.SelectedIndex].Id,
            _readers[LoanReaderBox.SelectedIndex].Id,
            _reference.Employees[LoanEmployeeBox.SelectedIndex].Id);

        await SendAsync("POST", "api/loans", request);
    }

    private async void ReturnLoan_Click(object? sender, RoutedEventArgs e)
    {
        if (LoansList.SelectedIndex < 0 || LoansList.SelectedIndex >= _visibleLoans.Count)
        {
            StatusText.Text = "Выберите выдачу.";
            return;
        }

        var loan = _visibleLoans[LoansList.SelectedIndex];

        if (loan.ReturnedAt is not null)
        {
            StatusText.Text = "Книга уже возвращена.";
            return;
        }

        await SendAsync("POST", $"api/loans/{loan.Id}/return");
    }

    private void LoanFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RenderLoans();
    }

    private async Task SendAsync(string method, string path, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);

            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType());
            }

            using var response = await _http.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var message = "Ошибка запроса.";

                try
                {
                    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

                    if (document.RootElement.TryGetProperty("message", out var value))
                    {
                        message = value.GetString() ?? message;
                    }
                }
                catch (JsonException)
                {
                    // Ответ не JSON — оставляем общий текст.
                }

                StatusText.Text = message;
                return;
            }

            await LoadDataAsync();
        }
        catch (HttpRequestException)
        {
            StatusText.Text = ApiUnavailableMessage;
        }
        catch (TaskCanceledException)
        {
            StatusText.Text = ApiUnavailableMessage;
        }
        catch (Exception exception)
        {
            StatusText.Text = exception.Message;
        }
    }
}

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
