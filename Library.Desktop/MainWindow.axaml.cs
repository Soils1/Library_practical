using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace Library.Desktop;

public partial class MainWindow : Window
{
    private const string ApiUnavailableMessage =
        "Нет связи с API. Запустите Library.Api на http://localhost:5000 и нажмите «Обновить».";

    private static readonly string[] OrderStatusCodes = ["New", "Processing", "Ready", "Completed", "Cancelled"];
    private static readonly string[] OrderStatusLabels = ["Новый", "В обработке", "Готов", "Завершён", "Отменён"];

    private readonly ApiClient _client;

    private ReferenceData _reference = new([], [], [], []);
    private List<BookItem> _books = [];
    private List<BookItem> _catalogBooks = [];
    private List<ReaderItem> _readers = [];
    private List<LoanItem> _loans = [];
    private List<LoanItem> _visibleLoans = [];
    private CartDto _cart = new([], 0);
    private List<OrderDto> _orders = [];

    public MainWindow() : this(new ApiClient())
    {
    }

    public MainWindow(ApiClient client)
    {
        _client = client;
        InitializeComponent();

        LoanFilter.ItemsSource = new[] { "Все", "На руках", "Просрочена", "Возвращена" };
        LoanFilter.SelectedIndex = 0;

        CatalogGenreBox.ItemsSource = new[] { "Все жанры" };
        CatalogGenreBox.SelectedIndex = 0;
        CatalogSortBox.ItemsSource = new[] { "По названию", "По автору", "По году", "По доступности", "По издательству" };
        CatalogSortBox.SelectedIndex = 0;
        CatalogDirectionBox.ItemsSource = new[] { "По возрастанию", "По убыванию" };
        CatalogDirectionBox.SelectedIndex = 0;
        OrderStatusBox.ItemsSource = OrderStatusLabels;

        BooksTab.IsVisible = _client.IsAdmin;
        ReadersTab.IsVisible = _client.IsStaff;
        LoansTab.IsVisible = _client.IsStaff;
        OrderStaffPanel.IsVisible = _client.IsStaff;

        var user = _client.User;
        UserText.Text = user is null
            ? string.Empty
            : $"{user.FullName} · {RoleLabel(user.Role)}";

        Loaded += async (_, _) => await LoadDataAsync();
    }

    private static string RoleLabel(string role) => role switch
    {
        "Admin" => "администратор",
        "Manager" => "менеджер",
        "Reader" => "читатель",
        _ => role
    };

    private async Task LoadDataAsync()
    {
        try
        {
            _reference = await _client.GetAsync<ReferenceData>("api/reference")
                ?? new ReferenceData([], [], [], []);
            _books = await _client.GetAsync<List<BookItem>>("api/books") ?? [];

            if (_client.IsStaff)
            {
                _readers = await _client.GetAsync<List<ReaderItem>>("api/readers") ?? [];
                _loans = await _client.GetAsync<List<LoanItem>>("api/loans") ?? [];
            }
            else
            {
                _readers = [];
                _loans = [];
            }

            _cart = await _client.GetAsync<CartDto>("api/cart") ?? new CartDto([], 0);
            _orders = await _client.GetAsync<List<OrderDto>>("api/orders") ?? [];

            FillReferenceSelectors();
            RenderBooks();
            RenderReaders();
            RenderLoans();
            RenderCart();
            RenderOrders();
            ResetBookForm();
            ResetReaderForm();
            await LoadCatalogAsync();

            StatusText.Text = string.Empty;
        }
        catch (ApiException exception)
        {
            StatusText.Text = exception.Message;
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

    private void FillReferenceSelectors()
    {
        var selectedGenre = CatalogGenreBox.SelectedIndex;

        CatalogGenreBox.ItemsSource = new[] { "Все жанры" }
            .Concat(_reference.Genres.Select(genre => genre.Name))
            .ToList();
        CatalogGenreBox.SelectedIndex = Math.Clamp(selectedGenre, 0, _reference.Genres.Count);

        BookGenreBox.ItemsSource = _reference.Genres.Select(item => item.Name).ToList();
        BookPublisherBox.ItemsSource = _reference.Publishers.Select(item => item.Name).ToList();
        BookAuthorsList.ItemsSource = _reference.Authors.Select(item => item.Name).ToList();

        LoanBookBox.ItemsSource = _books
            .Select(book => $"{book.Title} ({book.AvailableCopies}/{book.TotalCopies})")
            .ToList();
        LoanReaderBox.ItemsSource = _readers.Select(reader => reader.FullName).ToList();
        LoanEmployeeBox.ItemsSource = _reference.Employees.Select(employee => employee.Name).ToList();
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(LoadDataAsync);
    }

    private async void Logout_Click(object? sender, RoutedEventArgs e)
    {
        _client.ClearSession();

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var loginWindow = new LoginWindow(_client);
            desktop.MainWindow = loginWindow;
            loginWindow.Show();
            Close();
        }
    }

    private async void CatalogFind_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(LoadCatalogAsync);
    }

    private async Task LoadCatalogAsync()
    {
        var parameters = new List<string>();

        if (!string.IsNullOrWhiteSpace(CatalogSearchBox.Text))
        {
            parameters.Add($"search={Uri.EscapeDataString(CatalogSearchBox.Text.Trim())}");
        }

        if (CatalogGenreBox.SelectedIndex > 0)
        {
            var genre = _reference.Genres[CatalogGenreBox.SelectedIndex - 1];
            parameters.Add($"genreId={genre.Id}");
        }

        if (CatalogAvailableOnly.IsChecked == true)
        {
            parameters.Add("availableOnly=true");
        }

        var sortBy = CatalogSortBox.SelectedIndex switch
        {
            1 => "author",
            2 => "year",
            3 => "available",
            4 => "publisher",
            _ => "title"
        };

        parameters.Add($"sortBy={sortBy}");
        parameters.Add($"sortDir={(CatalogDirectionBox.SelectedIndex == 1 ? "desc" : "asc")}");

        var path = $"api/books?{string.Join("&", parameters)}";
        _catalogBooks = await _client.GetAsync<List<BookItem>>(path) ?? [];

        CatalogList.ItemsSource = _catalogBooks.Select(book =>
            $"{book.Title} — {string.Join(", ", book.Authors.Select(author => author.Name))} | " +
            $"{book.GenreName} | {book.PublisherName} | {book.PublishYear?.ToString() ?? "—"} | " +
            $"доступно {book.AvailableCopies}/{book.TotalCopies}").ToList();

        CatalogHint.Text = _catalogBooks.Count == 0
            ? "Книги не найдены. Измените условия поиска."
            : $"Найдено книг: {_catalogBooks.Count}";
    }

    private async void AddToCart_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (CatalogList.SelectedIndex < 0 || CatalogList.SelectedIndex >= _catalogBooks.Count)
            {
                StatusText.Text = "Выберите книгу в каталоге.";
                return;
            }

            if (!int.TryParse(CatalogQuantityBox.Text, out var quantity) || quantity <= 0)
            {
                StatusText.Text = "Укажите целое количество больше нуля.";
                return;
            }

            var book = _catalogBooks[CatalogList.SelectedIndex];
            _cart = await _client.SendAsync<CartDto>(
                HttpMethod.Post,
                "api/cart",
                new CartAddRequest(book.Id, quantity)) ?? new CartDto([], 0);
            RenderCart();
        }, "Книга добавлена в корзину.");
    }

    private void RenderCart()
    {
        CartList.ItemsSource = _cart.Items.Select(item =>
            $"{item.Title} — {string.Join(", ", item.Authors.Select(author => author.Name))} | " +
            $"{item.GenreName} | доступно {item.AvailableCopies} | в корзине {item.Quantity}").ToList();
    }

    private void CartList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (CartList.SelectedIndex < 0 || CartList.SelectedIndex >= _cart.Items.Count)
        {
            return;
        }

        CartQuantityBox.Text = _cart.Items[CartList.SelectedIndex].Quantity.ToString();
    }

    private async void UpdateCart_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (CartList.SelectedIndex < 0 || CartList.SelectedIndex >= _cart.Items.Count)
            {
                StatusText.Text = "Выберите позицию корзины.";
                return;
            }

            if (!int.TryParse(CartQuantityBox.Text, out var quantity) || quantity <= 0)
            {
                StatusText.Text = "Укажите целое количество больше нуля.";
                return;
            }

            var item = _cart.Items[CartList.SelectedIndex];
            _cart = await _client.SendAsync<CartDto>(
                HttpMethod.Put,
                $"api/cart/{item.BookId}",
                new CartUpdateRequest(quantity)) ?? new CartDto([], 0);
            RenderCart();
        });
    }

    private async void RemoveCart_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (CartList.SelectedIndex < 0 || CartList.SelectedIndex >= _cart.Items.Count)
            {
                StatusText.Text = "Выберите позицию корзины.";
                return;
            }

            var item = _cart.Items[CartList.SelectedIndex];
            _cart = await _client.SendAsync<CartDto>(
                HttpMethod.Delete,
                $"api/cart/{item.BookId}") ?? new CartDto([], 0);
            RenderCart();
        }, "Позиция удалена из корзины.");
    }

    private async void Checkout_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (_cart.Items.Count == 0)
            {
                StatusText.Text = "Корзина пуста.";
                return;
            }

            await _client.SendAsync<OrderDto>(
                HttpMethod.Post,
                "api/orders",
                new CheckoutRequest(CheckoutCommentBox.Text?.Trim()));

            CheckoutCommentBox.Text = string.Empty;
            await LoadDataAsync();
        }, "Заказ оформлен.");
    }

    private void RenderOrders()
    {
        OrdersList.ItemsSource = _orders.Select(order =>
            $"Заказ №{order.Id} | {StatusLabel(order.Status)} | клиент: {order.UserFullName} ({order.UserLogin})" +
            (order.ReaderName is null ? string.Empty : $" | читатель: {order.ReaderName}") +
            $" | {order.CreatedAt:dd.MM.yyyy HH:mm} | " +
            string.Join(", ", order.Items.Select(item => $"{item.BookTitle} × {item.Quantity}"))).ToList();
    }

    private void OrdersList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (OrdersList.SelectedIndex < 0 || OrdersList.SelectedIndex >= _orders.Count)
        {
            OrderCommentBox.Text = string.Empty;
            CancelOrderButton.IsEnabled = false;
            return;
        }

        var order = _orders[OrdersList.SelectedIndex];
        OrderCommentBox.Text = order.Comment ?? string.Empty;

        var statusIndex = Array.IndexOf(OrderStatusCodes, order.Status);
        OrderStatusBox.SelectedIndex = statusIndex >= 0 ? statusIndex : -1;
        CancelOrderButton.IsEnabled = order.Status is "New" or "Processing" or "Ready";
    }

    private async void SaveOrder_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (!_client.IsStaff)
            {
                StatusText.Text = "Изменять заказы могут администратор или менеджер.";
                return;
            }

            if (OrdersList.SelectedIndex < 0 || OrdersList.SelectedIndex >= _orders.Count)
            {
                StatusText.Text = "Выберите заказ.";
                return;
            }

            if (OrderStatusBox.SelectedIndex < 0)
            {
                StatusText.Text = "Выберите статус заказа.";
                return;
            }

            var order = _orders[OrdersList.SelectedIndex];
            var status = OrderStatusCodes[OrderStatusBox.SelectedIndex];

            await _client.SendAsync<OrderDto>(
                HttpMethod.Put,
                $"api/orders/{order.Id}",
                new UpdateOrderRequest(status, OrderCommentBox.Text?.Trim()));

            await LoadDataAsync();
        }, "Заказ обновлён.");
    }

    private async void CancelOrder_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (OrdersList.SelectedIndex < 0 || OrdersList.SelectedIndex >= _orders.Count)
            {
                StatusText.Text = "Выберите заказ.";
                return;
            }

            var order = _orders[OrdersList.SelectedIndex];
            await _client.SendAsync<OrderDto>(HttpMethod.Post, $"api/orders/{order.Id}/cancel");
            await LoadDataAsync();
        }, "Заказ отменён.");
    }

    private void RenderBooks()
    {
        BooksList.ItemsSource = _books.Select(book =>
            $"{book.Title} — {string.Join(", ", book.Authors.Select(author => author.Name))} | " +
            $"{book.GenreName} | {book.PublisherName} | {book.PublishYear?.ToString() ?? "—"} | " +
            $"{book.AvailableCopies}/{book.TotalCopies}").ToList();
    }

    private void RenderReaders()
    {
        ReadersList.ItemsSource = _readers.Select(reader =>
            $"{reader.FullName} | {reader.Phone ?? "—"}").ToList();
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
            "New" => "Новый",
            "Processing" => "В обработке",
            "Ready" => "Готов",
            "Completed" => "Завершён",
            "Cancelled" => "Отменён",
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
        await RunAsync(async () =>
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
                await _client.SendAsync<object>(
                    HttpMethod.Put,
                    $"api/books/{_books[BooksList.SelectedIndex].Id}",
                    request);
            }
            else
            {
                await _client.SendAsync<object>(HttpMethod.Post, "api/books", request);
            }

            await LoadDataAsync();
        }, "Книга сохранена.");
    }

    private async void DeleteBook_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (BooksList.SelectedIndex < 0)
            {
                StatusText.Text = "Выберите книгу.";
                return;
            }

            await _client.SendAsync<object>(
                HttpMethod.Delete,
                $"api/books/{_books[BooksList.SelectedIndex].Id}");
            await LoadDataAsync();
        }, "Книга удалена.");
    }

    private async void SaveReader_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            var request = new ReaderSaveRequest(
                ReaderNameBox.Text?.Trim() ?? string.Empty,
                string.IsNullOrWhiteSpace(ReaderPhoneBox.Text) ? null : ReaderPhoneBox.Text.Trim());

            if (ReadersList.SelectedIndex >= 0)
            {
                await _client.SendAsync<object>(
                    HttpMethod.Put,
                    $"api/readers/{_readers[ReadersList.SelectedIndex].Id}",
                    request);
            }
            else
            {
                await _client.SendAsync<object>(HttpMethod.Post, "api/readers", request);
            }

            await LoadDataAsync();
        }, "Читатель сохранён.");
    }

    private async void DeleteReader_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (ReadersList.SelectedIndex < 0)
            {
                StatusText.Text = "Выберите читателя.";
                return;
            }

            await _client.SendAsync<object>(
                HttpMethod.Delete,
                $"api/readers/{_readers[ReadersList.SelectedIndex].Id}");
            await LoadDataAsync();
        }, "Читатель удалён.");
    }

    private async void IssueLoan_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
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

            await _client.SendAsync<object>(HttpMethod.Post, "api/loans", request);
            await LoadDataAsync();
        }, "Книга выдана.");
    }

    private async void ReturnLoan_Click(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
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

            await _client.SendAsync<object>(HttpMethod.Post, $"api/loans/{loan.Id}/return");
            await LoadDataAsync();
        }, "Книга возвращена.");
    }

    private void LoanFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RenderLoans();
    }

    private async Task RunAsync(Func<Task> action, string? successMessage = null)
    {
        try
        {
            await action();

            if (successMessage is not null)
            {
                StatusText.Text = successMessage;
            }
        }
        catch (ApiException exception)
        {
            StatusText.Text = exception.Message;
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
