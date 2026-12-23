using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace Library.Desktop;

public partial class LoginWindow : Window
{
    private readonly ApiClient _client;

    public LoginWindow() : this(new ApiClient())
    {
    }

    public LoginWindow(ApiClient client)
    {
        _client = client;
        InitializeComponent();
        Loaded += (_, _) => LoginBox.Focus();
    }

    private async void Login_Click(object? sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;

        if (string.IsNullOrWhiteSpace(LoginBox.Text) || string.IsNullOrEmpty(PasswordBox.Text))
        {
            ErrorText.Text = "Укажите логин и пароль.";
            return;
        }

        try
        {
            var response = await _client.SendAsync<AuthResponse>(
                HttpMethod.Post,
                "api/auth/login",
                new LoginRequest(LoginBox.Text.Trim(), PasswordBox.Text));

            if (response is null)
            {
                ErrorText.Text = "Не удалось получить ответ сервера.";
                return;
            }

            _client.SetSession(response.Token, response.User);
            OpenMainWindow();
        }
        catch (ApiException exception)
        {
            ErrorText.Text = exception.Message;
        }
        catch (HttpRequestException)
        {
            ErrorText.Text = "Нет связи с API. Запустите Library.Api на http://localhost:5000.";
        }
        catch (TaskCanceledException)
        {
            ErrorText.Text = "Сервер не ответил вовремя. Проверьте, что Library.Api запущен.";
        }
        catch (Exception exception)
        {
            ErrorText.Text = exception.Message;
        }
    }

    private void OpenMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        var mainWindow = new MainWindow(_client);
        desktop.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
