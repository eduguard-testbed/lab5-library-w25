using System.Text;
using Library.Models;

namespace Library.Services;

// Допоміжний клас для форматування таблиць і статистичного звіту в консоль
public static class ConsoleReports
{
    private static readonly string[] MonthsUa =
    [
        "Січень", "Лютий", "Березень", "Квітень", "Травень", "Червень",
        "Липень", "Серпень", "Вересень", "Жовтень", "Листопад", "Грудень"
    ];

    public static string BuildBooksTable(IReadOnlyList<Book> books, CatalogManager manager)
    {
        if (books.Count == 0)
        {
            return "Список книг порожній.";
        }

        var output = new StringBuilder();
        string head = string.Format("{0,-19} | {1,-25} | {2,-18} | {3,4} | {4,-13} | {5,7}",
            "ISBN", "Назва книги", "Автор", "Рік", "Жанр", "Доступно");
        output.AppendLine(head);
        output.AppendLine(new string('-', head.Length));

        foreach (Book book in books)
        {
            int free = manager.GetFreeCopiesCount(book.Isbn);
            output.AppendFormat("{0,-19} | {1,-25} | {2,-18} | {3,4} | {4,-13} | {5,7}",
                FitText(book.Isbn, 19),
                FitText(book.Title, 25),
                FitText(book.Author, 18),
                book.Year,
                FitText(book.Genre, 13),
                $"{free}/{book.Copies}");
            output.AppendLine();
        }

        return output.ToString();
    }

    public static string BuildReadersTable(IReadOnlyList<Reader> readers, CatalogManager manager)
    {
        if (readers.Count == 0)
        {
            return "Зареєстрованих читачів немає.";
        }

        var output = new StringBuilder();
        string head = string.Format("{0,6} | {1,-27} | {2,-15} | {3,-10} | {4,8}",
            "Квиток", "ПІБ читача", "Телефон", "Дата реє.", "Книги");
        output.AppendLine(head);
        output.AppendLine(new string('-', head.Length));

        foreach (Reader reader in readers)
        {
            int onHands = manager.CountReaderOpenLoans(reader.CardNumber);
            output.AppendFormat("{0,6} | {1,-27} | {2,-15} | {3,-10} | {4,8}",
                reader.CardNumber,
                FitText(reader.FullName, 27),
                FitText(reader.Phone, 15),
                reader.RegisteredAt.ToString("yyyy-MM-dd"),
                $"{onHands}/{CatalogManager.ReaderBorrowLimit}");
            output.AppendLine();
        }

        return output.ToString();
    }

    public static string BuildLoansTable(IReadOnlyList<Loan> loans, CatalogManager manager)
    {
        if (loans.Count == 0)
        {
            return "Записів про видачу немає.";
        }

        var output = new StringBuilder();
        string head = string.Format("{0,4} | {1,-24} | {2,6} | {3,-10} | {4,-10} | {5,-18}",
            "ID", "Книга", "Квиток", "Дата вид.", "Повернути", "Стан");
        output.AppendLine(head);
        output.AppendLine(new string('-', head.Length));

        foreach (Loan loan in loans)
        {
            Book? foundBook = manager.FindBookByIsbn(loan.Isbn);
            string title = foundBook is not null ? foundBook.Title : loan.Isbn;

            string stateText;
            if (loan.ReturnedAt.HasValue)
            {
                stateText = $"Здано {loan.ReturnedAt.Value:yyyy-MM-dd}";
            }
            else if (DateTime.Now.Date > loan.DueAt.Date)
            {
                stateText = "ПРОСТРОЧЕНО";
            }
            else
            {
                stateText = "У читача";
            }

            output.AppendFormat("{0,4} | {1,-24} | {2,6} | {3,-10} | {4,-10} | {5,-18}",
                loan.Id,
                FitText(title, 24),
                loan.CardNumber,
                loan.IssuedAt.ToString("yyyy-MM-dd"),
                loan.DueAt.ToString("yyyy-MM-dd"),
                stateText);
            output.AppendLine();
        }

        return output.ToString();
    }

    public static string BuildSummaryReport(CatalogManager manager, int year, DateTime now)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---------------- ЗВІТ І СТАТИСТИКА ----------------");
        sb.AppendLine();

        AppendPopularSection(sb, manager);
        sb.AppendLine();
        AppendDebtorsSection(sb, manager, now);
        sb.AppendLine();

        double avg = manager.CalculateMeanLoanDays();
        sb.AppendLine($"3) Середній термін користування книгою: {avg:F1} дн.");
        sb.AppendLine();

        AppendMonthlySection(sb, manager, year);
        sb.AppendLine("---------------------------------------------------");
        return sb.ToString();
    }

    private static void AppendPopularSection(StringBuilder sb, CatalogManager manager)
    {
        sb.AppendLine("1) П'ятірка найпопулярніших книг:");
        var top = manager.GetMostPopularBooks(5);
        if (top.Count == 0)
        {
            sb.AppendLine("   Дані про видачі відсутні.");
            return;
        }

        string header = string.Format("   {0,2} | {1,-26} | {2,-18} | {3,6}", "№", "Назва", "Автор", "Разів");
        sb.AppendLine(header);
        sb.AppendLine("   " + new string('-', header.Length - 3));

        for (int i = 0; i < top.Count; i++)
        {
            var (book, count) = top[i];
            sb.AppendFormat("   {0,2} | {1,-26} | {2,-18} | {3,6}",
                i + 1,
                FitText(book.Title, 26),
                FitText(book.Author, 18),
                count);
            sb.AppendLine();
        }
    }

    private static void AppendDebtorsSection(StringBuilder sb, CatalogManager manager, DateTime now)
    {
        sb.AppendLine("2) Читачі з простроченням та нарахованим штрафом:");
        var debtors = manager.GetDebtors(now);
        if (debtors.Count == 0)
        {
            sb.AppendLine("   Боржників наразі немає.");
            return;
        }

        string header = string.Format("   {0,6} | {1,-26} | {2,6} | {3,10}", "Квиток", "ПІБ", "Книг", "Штраф, грн");
        sb.AppendLine(header);
        sb.AppendLine("   " + new string('-', header.Length - 3));

        foreach (var (reader, lateCount, fine) in debtors)
        {
            sb.AppendFormat("   {0,6} | {1,-26} | {2,6} | {3,10:F2}",
                reader.CardNumber,
                FitText(reader.FullName, 26),
                lateCount,
                fine);
            sb.AppendLine();
        }
    }

    private static void AppendMonthlySection(StringBuilder sb, CatalogManager manager, int year)
    {
        sb.AppendLine($"4) Розподіл видач за місяцями ({year} р.):");
        var byMonth = manager.GetLoansPerMonth(year);
        string header = string.Format("   {0,-11} | {1,6}", "Місяць", "Видач");
        sb.AppendLine(header);
        sb.AppendLine("   " + new string('-', header.Length - 3));

        for (int m = 1; m <= 12; m++)
        {
            sb.AppendFormat("   {0,-11} | {1,6}", MonthsUa[m - 1], byMonth[m]);
            sb.AppendLine();
        }
    }

    private static string FitText(string text, int width)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= width)
        {
            return text;
        }
        if (width <= 3)
        {
            return text[..width];
        }
        return text[..(width - 3)] + "...";
    }
}
