using System.Text;
using Library.Models;
using Library.Services;
using Library.Storage;

namespace Library;

public static class Program
{
    public static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        var manager = new CatalogManager(new FileStorage("library_data.json"));
        manager.PopulateDemoDataIfEmpty();

        bool running = true;
        while (running)
        {
            Console.WriteLine();
            Console.WriteLine("1. Книги");
            Console.WriteLine("2. Читачі");
            Console.WriteLine("3. Видача й повернення");
            Console.WriteLine("4. Пошук");
            Console.WriteLine("5. Статистика");
            Console.WriteLine("0. Вихід");
            Console.Write("> ");
            string? choice = Console.ReadLine()?.Trim();

            try
            {
                if (choice == "0")
                {
                    manager.Flush();
                    Console.WriteLine("Усі зміни збережено. Роботу завершено.");
                    running = false;
                }
                else if (choice == "1")
                {
                    RunBooksSection(manager);
                }
                else if (choice == "2")
                {
                    RunReadersSection(manager);
                }
                else if (choice == "3")
                {
                    RunCirculationSection(manager);
                }
                else if (choice == "4")
                {
                    RunSearchSection(manager);
                }
                else if (choice == "5")
                {
                    RunStatsSection(manager);
                }
                else
                {
                    Console.WriteLine("Невірний пункт. Оберіть число від 0 до 5.");
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
            {
                Console.WriteLine($"Помилка операції: {ex.Message}");
            }
        }
    }

    private static void RunStatsSection(CatalogManager manager)
    {
        int defaultYear = DateTime.Now.Year;
        int? chosenYear = AskOptionalNumber($"Вкажіть рік для помісячного звіту [{defaultYear}]: ", 1900, defaultYear + 1);
        int targetYear = chosenYear ?? defaultYear;

        Console.WriteLine();
        Console.WriteLine(ConsoleReports.BuildSummaryReport(manager, targetYear, DateTime.Now));
    }

    private static void RunSearchSection(CatalogManager manager)
    {
        Console.WriteLine("\n--- Пошук у каталозі (порожній рядок — без фільтра) ---");
        string? query = AskOptionalText("Назва або автор (частина): ");
        int? year = AskOptionalNumber("Рік випуску: ", 1400, DateTime.Now.Year + 1);
        string? genre = AskOptionalText("Жанр: ");
        string sortField = AskOptionalText("Сортування (title / author / year) [title]: ") ?? "title";

        IReadOnlyList<Book> found = manager.SearchBooks(query, year, genre, sortField);
        Console.WriteLine();
        Console.WriteLine(ConsoleReports.BuildBooksTable(found, manager));
    }

    private static void RunCirculationSection(CatalogManager manager)
    {
        Console.WriteLine("\n--- Облік видач ---");
        Console.WriteLine("1. Оформити видачу");
        Console.WriteLine("2. Прийняти повернення");
        Console.WriteLine("3. Поточні видачі");
        Console.WriteLine("4. Повний журнал видач");
        Console.WriteLine("0. Повернутися");
        Console.Write("> ");

        switch (Console.ReadLine()?.Trim())
        {
            case "1":
                string isbn = AskText("ISBN видання: ");
                int card = AskNumber("Номер квитка читача: ", 1, 1_000_000);
                Loan created = manager.IssueBook(isbn, card, DateTime.Now);
                Console.WriteLine($"Книгу видано (код #{created.Id}). Термін повернення: {created.DueAt:yyyy-MM-dd}.");
                break;
            case "2":
                int loanId = AskNumber("Код видачі (ID): ", 1, 10_000_000);
                decimal penalty = manager.ReturnBook(loanId, DateTime.Now);
                if (penalty > 0)
                {
                    Console.WriteLine($"Повернення зафіксовано. Сума штрафу: {penalty:F2} грн.");
                }
                else
                {
                    Console.WriteLine("Книгу повернено в строк, штраф відсутній.");
                }
                break;
            case "3":
                Console.WriteLine(ConsoleReports.BuildLoansTable(manager.ListLoans(onlyOpen: true), manager));
                break;
            case "4":
                Console.WriteLine(ConsoleReports.BuildLoansTable(manager.ListLoans(onlyOpen: false), manager));
                break;
            case "0":
                break;
            default:
                Console.WriteLine("Невідома команда.");
                break;
        }
    }

    private static void RunReadersSection(CatalogManager manager)
    {
        Console.WriteLine("\n--- Робота з читачами ---");
        Console.WriteLine("1. Переглянути всіх");
        Console.WriteLine("2. Зареєструвати нового");
        Console.WriteLine("3. Змінити дані");
        Console.WriteLine("4. Видалити запис");
        Console.WriteLine("0. Повернутися");
        Console.Write("> ");

        switch (Console.ReadLine()?.Trim())
        {
            case "1":
                Console.WriteLine(ConsoleReports.BuildReadersTable(manager.ListAllReaders(), manager));
                break;
            case "2":
                var freshReader = new Reader
                {
                    CardNumber = AskNumber("Номер квитка: ", 1, 1_000_000),
                    FullName = AskText("ПІБ: "),
                    Phone = AskText("Контактний телефон: "),
                    RegisteredAt = DateTime.Now
                };
                manager.AddReader(freshReader);
                Console.WriteLine("Нового читача збережено.");
                break;
            case "3":
                int cardNum = AskNumber("Номер квитка для редагування: ", 1, 1_000_000);
                Reader existing = manager.FindReaderByCard(cardNum)
                    ?? throw new KeyNotFoundException($"Читача з квитком №{cardNum} не знайдено.");
                Console.WriteLine("Натисніть Enter, щоб не змінювати поле.");
                manager.UpdateReader(new Reader
                {
                    CardNumber = existing.CardNumber,
                    FullName = AskOptionalText($"ПІБ [{existing.FullName}]: ") ?? existing.FullName,
                    Phone = AskOptionalText($"Телефон [{existing.Phone}]: ") ?? existing.Phone,
                    RegisteredAt = existing.RegisteredAt
                });
                Console.WriteLine("Профіль читача оновлено.");
                break;
            case "4":
                manager.RemoveReader(AskNumber("Номер квитка для видалення: ", 1, 1_000_000));
                Console.WriteLine("Читача вилучено з бази.");
                break;
            case "0":
                break;
            default:
                Console.WriteLine("Невідома команда.");
                break;
        }
    }

    private static void RunBooksSection(CatalogManager manager)
    {
        Console.WriteLine("\n--- Керування книгами ---");
        Console.WriteLine("1. Показати каталог");
        Console.WriteLine("2. Додати книгу");
        Console.WriteLine("3. Редагувати книгу");
        Console.WriteLine("4. Видалити книгу");
        Console.WriteLine("0. Повернутися");
        Console.Write("> ");

        switch (Console.ReadLine()?.Trim())
        {
            case "1":
                Console.WriteLine(ConsoleReports.BuildBooksTable(manager.ListAllBooks(), manager));
                break;
            case "2":
                var freshBook = new Book
                {
                    Isbn = AskText("ISBN: "),
                    Title = AskText("Назва: "),
                    Author = AskText("Автор: "),
                    Year = AskNumber("Рік видання: ", 1400, DateTime.Now.Year + 1),
                    Genre = AskText("Жанр: "),
                    Copies = AskNumber("Кількість примірників: ", 0, 10000)
                };
                manager.AddBook(freshBook);
                Console.WriteLine("Книгу успішно додано до каталогу.");
                break;
            case "3":
                string isbn = AskText("ISBN книги для зміни: ");
                Book existing = manager.FindBookByIsbn(isbn)
                    ?? throw new KeyNotFoundException($"Книги з ISBN '{isbn}' не знайдено.");
                Console.WriteLine("Натисніть Enter, щоб залишити старе значення.");
                manager.UpdateBook(new Book
                {
                    Isbn = existing.Isbn,
                    Title = AskOptionalText($"Назва [{existing.Title}]: ") ?? existing.Title,
                    Author = AskOptionalText($"Автор [{existing.Author}]: ") ?? existing.Author,
                    Year = AskOptionalNumber($"Рік [{existing.Year}]: ", 1400, DateTime.Now.Year + 1) ?? existing.Year,
                    Genre = AskOptionalText($"Жанр [{existing.Genre}]: ") ?? existing.Genre,
                    Copies = AskOptionalNumber($"Примірників [{existing.Copies}]: ", 0, 10000) ?? existing.Copies
                });
                Console.WriteLine("Дані книги оновлено.");
                break;
            case "4":
                manager.RemoveBook(AskText("ISBN книги для видалення: "));
                Console.WriteLine("Книгу видалено з каталогу.");
                break;
            case "0":
                break;
            default:
                Console.WriteLine("Невідома команда.");
                break;
        }
    }

    private static string AskText(string label)
    {
        while (true)
        {
            Console.Write(label);
            string? raw = Console.ReadLine()?.Trim();
            if (!string.IsNullOrEmpty(raw))
            {
                return raw;
            }
            Console.WriteLine("Значення не може бути порожнім, спробуйте ще раз.");
        }
    }

    private static string? AskOptionalText(string label)
    {
        Console.Write(label);
        string? raw = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }
        return raw;
    }

    private static int AskNumber(string label, int minVal, int maxVal)
    {
        while (true)
        {
            Console.Write(label);
            string? raw = Console.ReadLine()?.Trim();
            if (int.TryParse(raw, out int num) && num >= minVal && num <= maxVal)
            {
                return num;
            }
            Console.WriteLine($"Потрібне ціле число в межах від {minVal} до {maxVal}.");
        }
    }

    private static int? AskOptionalNumber(string label, int minVal, int maxVal)
    {
        while (true)
        {
            Console.Write(label);
            string? raw = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(raw))
            {
                return null;
            }
            if (int.TryParse(raw, out int num) && num >= minVal && num <= maxVal)
            {
                return num;
            }
            Console.WriteLine($"Введіть ціле число від {minVal} до {maxVal} або натисніть Enter.");
        }
    }
}
