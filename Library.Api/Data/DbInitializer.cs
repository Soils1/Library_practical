using Library.Api.Entities;
using Library.Api.Security;

namespace Library.Api.Data;

public static class DbInitializer
{
    public static void Seed(AppDbContext db)
    {
        if (!db.Employees.Any())
        {
            SeedCatalog(db);
        }

        if (!db.Users.Any())
        {
            SeedUsers(db);
        }
    }

    private static void SeedCatalog(AppDbContext db)
    {
        // Данные соответствуют строкам журнала из раздела 5 ТЗ.
        var employees = new[]
        {
            new Employee { FullName = "Иванова Анна Сергеевна" },
            new Employee { FullName = "Петров Иван Дмитриевич" }
        };

        var genres = new[]
        {
            new Genre { Name = "Роман" },
            new Genre { Name = "Фантастика" },
            new Genre { Name = "Классика" }
        };

        var publishers = new[]
        {
            new Publisher { Name = "Эксмо" },
            new Publisher { Name = "АСТ" }
        };

        var authors = new[]
        {
            new Author { FullName = "Толстой Лев Николаевич" },
            new Author { FullName = "Лукьяненко Сергей Васильевич" },
            new Author { FullName = "Булгаков Михаил Афанасьевич" },
            new Author { FullName = "Стругацкий Аркадий Натанович" },
            new Author { FullName = "Стругацкий Борис Натанович" },
            new Author { FullName = "Пушкин Александр Сергеевич" }
        };

        db.Employees.AddRange(employees);
        db.Genres.AddRange(genres);
        db.Publishers.AddRange(publishers);
        db.Authors.AddRange(authors);
        db.SaveChanges();

        var books = new[]
        {
            new Book
            {
                Title = "Война и мир",
                GenreId = genres[0].Id,
                PublisherId = publishers[0].Id,
                PublishYear = 2005,
                TotalCopies = 4,
                AvailableCopies = 3
            },
            new Book
            {
                Title = "Ночной дозор",
                GenreId = genres[1].Id,
                PublisherId = publishers[1].Id,
                PublishYear = 2004,
                TotalCopies = 3,
                AvailableCopies = 2
            },
            new Book
            {
                Title = "Мастер и Маргарита",
                GenreId = genres[0].Id,
                PublisherId = publishers[1].Id,
                PublishYear = 2010,
                TotalCopies = 2,
                AvailableCopies = 2
            },
            new Book
            {
                Title = "Пикник на обочине",
                GenreId = genres[1].Id,
                PublisherId = publishers[1].Id,
                PublishYear = 2016,
                TotalCopies = 3,
                AvailableCopies = 2
            },
            new Book
            {
                Title = "Евгений Онегин",
                GenreId = genres[2].Id,
                PublisherId = publishers[0].Id,
                PublishYear = 2012,
                TotalCopies = 2,
                AvailableCopies = 2
            }
        };

        var readers = new[]
        {
            new Reader { FullName = "Сидоров Алексей Петрович", Phone = "+7 (900) 000-00-01" },
            new Reader { FullName = "Кузнецова Мария Ивановна", Phone = "+7 (900) 000-00-02" },
            new Reader { FullName = "Смирнов Павел Андреевич", Phone = "+7 (900) 000-00-03" },
            new Reader { FullName = "Никитин Денис Сергеевич", Phone = "+7 (900) 000-00-05" }
        };

        db.Books.AddRange(books);
        db.Readers.AddRange(readers);
        db.SaveChanges();

        db.BookAuthors.AddRange(
            new BookAuthor { BookId = books[0].Id, AuthorId = authors[0].Id },
            new BookAuthor { BookId = books[1].Id, AuthorId = authors[1].Id },
            new BookAuthor { BookId = books[2].Id, AuthorId = authors[2].Id },
            new BookAuthor { BookId = books[3].Id, AuthorId = authors[3].Id },
            new BookAuthor { BookId = books[3].Id, AuthorId = authors[4].Id },
            new BookAuthor { BookId = books[4].Id, AuthorId = authors[5].Id });

        db.Loans.AddRange(
            new Loan
            {
                BookId = books[0].Id,
                ReaderId = readers[0].Id,
                EmployeeId = employees[0].Id,
                IssuedAt = new DateTime(2026, 12, 2),
                DueAt = new DateTime(2026, 12, 16)
            },
            new Loan
            {
                BookId = books[1].Id,
                ReaderId = readers[1].Id,
                EmployeeId = employees[1].Id,
                IssuedAt = new DateTime(2026, 12, 19),
                DueAt = new DateTime(2027, 1, 2)
            },
            new Loan
            {
                BookId = books[2].Id,
                ReaderId = readers[2].Id,
                EmployeeId = employees[0].Id,
                IssuedAt = new DateTime(2026, 11, 22),
                DueAt = new DateTime(2026, 12, 6),
                ReturnedAt = new DateTime(2026, 12, 4)
            },
            new Loan
            {
                BookId = books[3].Id,
                ReaderId = readers[3].Id,
                EmployeeId = employees[1].Id,
                IssuedAt = new DateTime(2026, 12, 10),
                DueAt = new DateTime(2026, 12, 24)
            },
            new Loan
            {
                BookId = books[4].Id,
                ReaderId = readers[0].Id,
                EmployeeId = employees[0].Id,
                IssuedAt = new DateTime(2026, 11, 1),
                DueAt = new DateTime(2026, 11, 15),
                ReturnedAt = new DateTime(2026, 11, 12)
            },
            new Loan
            {
                BookId = books[0].Id,
                ReaderId = readers[1].Id,
                EmployeeId = employees[1].Id,
                IssuedAt = new DateTime(2026, 11, 10),
                DueAt = new DateTime(2026, 11, 24),
                ReturnedAt = new DateTime(2026, 11, 20)
            });

        db.SaveChanges();
    }

    private static void SeedUsers(AppDbContext db)
    {
        var reader = db.Readers.OrderBy(item => item.Id).FirstOrDefault();

        db.Users.AddRange(
            CreateUser("admin", "admin123", "Администратор библиотеки", Roles.Admin, null),
            CreateUser("manager", "manager123", "Менеджер библиотеки", Roles.Manager, null),
            CreateUser(
                "reader",
                "reader123",
                reader?.FullName ?? "Читатель",
                Roles.Reader,
                reader?.Id));

        db.SaveChanges();
    }

    private static User CreateUser(string login, string password, string fullName, string role, int? readerId)
    {
        var hash = PasswordHasher.Hash(password);

        return new User
        {
            Login = login,
            PasswordHash = hash.Hash,
            PasswordSalt = hash.Salt,
            FullName = fullName,
            Role = role,
            ReaderId = readerId
        };
    }
}
