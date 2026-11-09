using Library.Models;
using Library.Storage;

namespace Library.Services;

// Сервіс керування фондом бібліотеки, читачами, видачами та аналітикою
public class CatalogManager : ILibraryService
{
    public const int ReaderBorrowLimit = 3;
    public const int BorrowDays = 14;
    public const decimal OverduePenaltyPerDay = 5m;

    private readonly IRepository _storage;
    private readonly LibraryData _state;
    private readonly CatalogLookup _lookup;
    private int _loanSeq;

    public CatalogManager(IRepository storage)
    {
        _storage = storage;
        _state = _storage.Load();
        _lookup = new CatalogLookup();
        _lookup.RebuildAll(_state);

        int highestId = 0;
        foreach (Loan item in _state.Loans)
        {
            if (item.Id > highestId)
            {
                highestId = item.Id;
            }
        }
        _loanSeq = highestId + 1;
    }

    public void AddReader(Reader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.CardNumber <= 0)
        {
            throw new ArgumentException("Номер читацького квитка повинен бути більшим за нуль.");
        }
        if (string.IsNullOrWhiteSpace(reader.FullName))
        {
            throw new ArgumentException("Потрібно вказати ПІБ читача.");
        }
        if (_lookup.ByCard.ContainsKey(reader.CardNumber))
        {
            throw new InvalidOperationException($"Читацький квиток №{reader.CardNumber} уже зареєстровано.");
        }

        reader.FullName = reader.FullName.Trim();
        reader.Phone = reader.Phone.Trim();
        if (reader.RegisteredAt == default)
        {
            reader.RegisteredAt = DateTime.Now;
        }

        _state.Readers.Add(reader);
        _lookup.RegisterReader(reader);
        _storage.Save(_state);
    }

    public void UpdateReader(Reader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (!_lookup.ByCard.TryGetValue(reader.CardNumber, out Reader? current))
        {
            throw new KeyNotFoundException($"Не знайдено читача з квитком №{reader.CardNumber}.");
        }
        if (string.IsNullOrWhiteSpace(reader.FullName))
        {
            throw new ArgumentException("ПІБ не може бути порожнім.");
        }

        current.FullName = reader.FullName.Trim();
        current.Phone = reader.Phone.Trim();
        _storage.Save(_state);
    }

    public void RemoveReader(int cardNumber)
    {
        if (!_lookup.ByCard.TryGetValue(cardNumber, out Reader? current))
        {
            throw new KeyNotFoundException($"Не знайдено читача з квитком №{cardNumber}.");
        }
        if (_lookup.CountOpenForReader(cardNumber) > 0)
        {
            throw new InvalidOperationException("Видалення неможливе: у читача ще є неповернуті книги.");
        }

        _state.Readers.Remove(current);
        _lookup.UnregisterReader(cardNumber);
        _storage.Save(_state);
    }

    public void AddBook(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        string cleanIsbn = book.Isbn.Trim();
        if (string.IsNullOrWhiteSpace(cleanIsbn) || string.IsNullOrWhiteSpace(book.Title) || string.IsNullOrWhiteSpace(book.Author))
        {
            throw new ArgumentException("Поля ISBN, назва та автор мають бути заповнені.");
        }
        if (book.Copies < 0)
        {
            throw new ArgumentException("Число примірників не може бути меншим за 0.");
        }
        if (_lookup.ByIsbn.ContainsKey(cleanIsbn))
        {
            throw new InvalidOperationException($"Видання з ISBN '{cleanIsbn}' уже є в каталозі.");
        }

        book.Isbn = cleanIsbn;
        book.Title = book.Title.Trim();
        book.Author = book.Author.Trim();
        book.Genre = book.Genre.Trim();

        _state.Books.Add(book);
        _lookup.RegisterBook(book);
        _storage.Save(_state);
    }

    public void UpdateBook(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        string cleanIsbn = book.Isbn.Trim();
        if (!_lookup.ByIsbn.TryGetValue(cleanIsbn, out Book? current))
        {
            throw new KeyNotFoundException($"Книги з ISBN '{cleanIsbn}' немає в базі.");
        }
        if (string.IsNullOrWhiteSpace(book.Title) || string.IsNullOrWhiteSpace(book.Author))
        {
            throw new ArgumentException("Назва та автор обов'язкові для заповнення.");
        }

        int issuedNow = _lookup.CountOpenForBook(cleanIsbn);
        if (book.Copies < issuedNow)
        {
            throw new InvalidOperationException($"Зараз на руках {issuedNow} прим., тому не можна вказати кількість {book.Copies}.");
        }

        // Знімаємо старі індекси та додаємо знову, бо автор чи жанр могли змінитися
        _lookup.UnregisterBook(current);
        current.Title = book.Title.Trim();
        current.Author = book.Author.Trim();
        current.Year = book.Year;
        current.Genre = book.Genre.Trim();
        current.Copies = book.Copies;
        _lookup.RegisterBook(current);
        _storage.Save(_state);
    }

    public void RemoveBook(string isbn)
    {
        string cleanIsbn = isbn.Trim();
        if (!_lookup.ByIsbn.TryGetValue(cleanIsbn, out Book? current))
        {
            throw new KeyNotFoundException($"Книги з ISBN '{cleanIsbn}' немає в базі.");
        }
        if (_lookup.CountOpenForBook(current.Isbn) > 0)
        {
            throw new InvalidOperationException("Книга видана читачам, спочатку потрібно її повернути.");
        }

        _state.Books.Remove(current);
        _lookup.UnregisterBook(current);
        _storage.Save(_state);
    }

    public Loan IssueBook(string isbn, int cardNumber, DateTime now)
    {
        string cleanIsbn = isbn.Trim();
        if (!_lookup.ByIsbn.TryGetValue(cleanIsbn, out Book? targetBook))
        {
            throw new KeyNotFoundException($"Книги з ISBN '{cleanIsbn}' не знайдено.");
        }
        if (!_lookup.ByCard.ContainsKey(cardNumber))
        {
            throw new KeyNotFoundException($"Читача з квитком №{cardNumber} не знайдено.");
        }
        if (_lookup.CountOpenForReader(cardNumber) >= ReaderBorrowLimit)
        {
            throw new InvalidOperationException($"Досягнуто ліміту ({ReaderBorrowLimit} книги) для читача №{cardNumber}.");
        }
        if (_lookup.CountOpenForBook(targetBook.Isbn) >= targetBook.Copies)
        {
            throw new InvalidOperationException($"Усі примірники книги '{targetBook.Title}' зараз розібрані.");
        }

        var record = new Loan
        {
            Id = _loanSeq++,
            Isbn = targetBook.Isbn,
            CardNumber = cardNumber,
            IssuedAt = now,
            DueAt = now.AddDays(BorrowDays)
        };

        _state.Loans.Add(record);
        _lookup.RegisterLoan(record);
        _storage.Save(_state);
        return record;
    }

    public decimal ReturnBook(int loanId, DateTime now)
    {
        if (!_lookup.ByLoanId.TryGetValue(loanId, out Loan? record))
        {
            throw new KeyNotFoundException($"Запис про видачу #{loanId} відсутній.");
        }
        if (record.ReturnedAt is not null)
        {
            throw new InvalidOperationException($"Книгу за видачею #{loanId} уже повернули {record.ReturnedAt:yyyy-MM-dd}.");
        }

        record.ReturnedAt = now;
        _lookup.CloseLoan(record);
        _storage.Save(_state);

        return ComputeLateFine(record, now);
    }

    public IReadOnlyList<Book> SearchBooks(string? text, int? year, string? genre, string sortBy)
    {
        string textFilter = text?.Trim() ?? string.Empty;
        string genreFilter = genre?.Trim() ?? string.Empty;
        string orderMode = (sortBy ?? "title").Trim().ToLowerInvariant();
        string cacheKey = $"{textFilter}::{year}::{genreFilter}::{orderMode}";

        if (_lookup.TryGetQueryResult(cacheKey, out var cachedList))
        {
            return cachedList;
        }

        IEnumerable<Book> source;
        if (!string.IsNullOrEmpty(genreFilter))
        {
            if (_lookup.ByGenre.TryGetValue(genreFilter, out var genreGroup))
            {
                source = genreGroup;
            }
            else
            {
                source = Array.Empty<Book>();
            }
        }
        else
        {
            source = _state.Books;
        }

        var matches = new List<Book>();
        foreach (Book item in source)
        {
            if (year.HasValue && item.Year != year.Value)
            {
                continue;
            }
            if (!string.IsNullOrEmpty(textFilter))
            {
                bool inTitle = item.Title.Contains(textFilter, StringComparison.OrdinalIgnoreCase);
                bool inAuthor = item.Author.Contains(textFilter, StringComparison.OrdinalIgnoreCase);
                if (!inTitle && !inAuthor)
                {
                    continue;
                }
            }
            matches.Add(item);
        }

        SortBooksInPlace(matches, orderMode);
        _lookup.StoreQueryResult(cacheKey, matches);
        return matches;
    }

    public Book? FindBookByIsbn(string isbn)
    {
        return _lookup.ByIsbn.GetValueOrDefault(isbn.Trim());
    }

    public Reader? FindReaderByCard(int cardNumber)
    {
        return _lookup.ByCard.GetValueOrDefault(cardNumber);
    }

    public int GetFreeCopiesCount(string isbn)
    {
        if (!_lookup.ByIsbn.TryGetValue(isbn.Trim(), out Book? book))
        {
            return 0;
        }
        int free = book.Copies - _lookup.CountOpenForBook(book.Isbn);
        if (free < 0)
        {
            return 0;
        }
        return free;
    }

    public IReadOnlyList<Book> ListAllBooks()
    {
        var copy = new List<Book>(_state.Books);
        copy.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return copy;
    }

    public IReadOnlyList<Reader> ListAllReaders()
    {
        var copy = new List<Reader>(_state.Readers);
        copy.Sort((a, b) => a.CardNumber.CompareTo(b.CardNumber));
        return copy;
    }

    public IReadOnlyList<Loan> ListLoans(bool onlyOpen)
    {
        var list = new List<Loan>();
        foreach (Loan l in _state.Loans)
        {
            if (!onlyOpen || l.ReturnedAt is null)
            {
                list.Add(l);
            }
        }

        if (onlyOpen)
        {
            list.Sort((a, b) => a.DueAt.CompareTo(b.DueAt));
        }
        else
        {
            list.Sort((a, b) => b.IssuedAt.CompareTo(a.IssuedAt));
        }
        return list;
    }

    public int CountReaderOpenLoans(int cardNumber)
    {
        return _lookup.CountOpenForReader(cardNumber);
    }

    public IReadOnlyList<(Book Item, int TotalLoans)> GetMostPopularBooks(int limit = 5)
    {
        var cached = _lookup.GetPopularCache();
        if (cached is null)
        {
            cached = _state.Loans
                .GroupBy(l => l.Isbn, StringComparer.OrdinalIgnoreCase)
                .Where(g => _lookup.ByIsbn.ContainsKey(g.Key))
                .Select(g => (Item: _lookup.ByIsbn[g.Key], TotalLoans: g.Count()))
                .OrderByDescending(x => x.TotalLoans)
                .ThenBy(x => x.Item.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _lookup.SetPopularCache(cached);
        }

        var top = new List<(Book, int)>();
        for (int i = 0; i < cached.Count && i < limit; i++)
        {
            top.Add(cached[i]);
        }
        return top;
    }

    public IReadOnlyList<(Reader Debtor, int LateCount, decimal FineAmount)> GetDebtors(DateTime onDate)
    {
        var debtors = new List<(Reader Debtor, int LateCount, decimal FineAmount)>();
        foreach (var entry in _lookup.OpenReaderLoans)
        {
            if (!_lookup.ByCard.TryGetValue(entry.Key, out Reader? reader))
            {
                continue;
            }

            int lateBooks = 0;
            decimal totalFine = 0m;
            foreach (Loan loan in entry.Value)
            {
                decimal fine = ComputeLateFine(loan, onDate);
                if (fine > 0m)
                {
                    lateBooks++;
                    totalFine += fine;
                }
            }

            if (lateBooks > 0)
            {
                debtors.Add((reader, lateBooks, totalFine));
            }
        }

        debtors.Sort((a, b) => b.FineAmount.CompareTo(a.FineAmount));
        return debtors;
    }

    public double CalculateMeanLoanDays()
    {
        double sumDays = 0;
        int closedCount = 0;

        foreach (Loan loan in _state.Loans)
        {
            if (loan.ReturnedAt.HasValue)
            {
                sumDays += (loan.ReturnedAt.Value.Date - loan.IssuedAt.Date).TotalDays;
                closedCount++;
            }
        }

        if (closedCount == 0)
        {
            return 0.0;
        }
        return sumDays / closedCount;
    }

    public Dictionary<int, int> GetLoansPerMonth(int year)
    {
        var stats = new Dictionary<int, int>();
        for (int m = 1; m <= 12; m++)
        {
            stats[m] = 0;
        }

        foreach (Loan loan in _state.Loans)
        {
            if (loan.IssuedAt.Year == year)
            {
                stats[loan.IssuedAt.Month]++;
            }
        }
        return stats;
    }

    public void Flush()
    {
        _storage.Save(_state);
    }

    // Якщо база ще порожня — заповнюємо тестовими даними для перевірки роботи
    public void PopulateDemoDataIfEmpty()
    {
        if (_state.Books.Count > 0 || _state.Readers.Count > 0 || _state.Loans.Count > 0)
        {
            return;
        }

        Book[] sampleBooks =
        [
            new() { Isbn = "978-966-01-0111-1", Title = "Тіні карпатських лісів", Author = "Кравчук М. І.", Year = 2020, Genre = "Пригоди", Copies = 2 },
            new() { Isbn = "978-966-01-0112-8", Title = "Мережі та протоколи", Author = "Демченко В. О.", Year = 2022, Genre = "Навчальна", Copies = 4 },
            new() { Isbn = "978-966-01-0113-5", Title = "Ніч на старому вокзалі", Author = "Сидоренко Н. П.", Year = 2017, Genre = "Детектив", Copies = 2 },
            new() { Isbn = "978-966-01-0114-2", Title = "Архітектура програмних систем", Author = "Демченко В. О.", Year = 2024, Genre = "Навчальна", Copies = 3 },
            new() { Isbn = "978-966-01-0115-9", Title = "Космічний маяк", Author = "Романюк Т. С.", Year = 2021, Genre = "Фантастика", Copies = 1 },
            new() { Isbn = "978-966-01-0116-6", Title = "Шляхами Поділля", Author = "Гаврилюк О. В.", Year = 2016, Genre = "Історія", Copies = 2 }
        ];

        Reader[] sampleReaders =
        [
            new() { CardNumber = 201, FullName = "Коваленко Тарас Васильович", Phone = "050-111-22-01", RegisteredAt = DateTime.Now.AddMonths(-5) },
            new() { CardNumber = 202, FullName = "Мороз Ірина Петрівна", Phone = "050-111-22-02", RegisteredAt = DateTime.Now.AddMonths(-3) },
            new() { CardNumber = 203, FullName = "Шевчук Максим Юрійович", Phone = "050-111-22-03", RegisteredAt = DateTime.Now.AddMonths(-1) }
        ];

        foreach (Book b in sampleBooks)
        {
            _state.Books.Add(b);
            _lookup.RegisterBook(b);
        }
        foreach (Reader r in sampleReaders)
        {
            _state.Readers.Add(r);
            _lookup.RegisterReader(r);
        }

        DateTime today = DateTime.Now;
        Loan[] sampleLoans =
        [
            new() { Id = _loanSeq++, Isbn = "978-966-01-0112-8", CardNumber = 201, IssuedAt = today.AddDays(-19), DueAt = today.AddDays(-5) },
            new() { Id = _loanSeq++, Isbn = "978-966-01-0111-1", CardNumber = 202, IssuedAt = today.AddDays(-12), DueAt = today.AddDays(2), ReturnedAt = today.AddDays(-4) },
            new() { Id = _loanSeq++, Isbn = "978-966-01-0112-8", CardNumber = 203, IssuedAt = today.AddDays(-3), DueAt = today.AddDays(11) }
        ];

        foreach (Loan l in sampleLoans)
        {
            _state.Loans.Add(l);
            _lookup.RegisterLoan(l);
        }
        _storage.Save(_state);
    }

    private static decimal ComputeLateFine(Loan loan, DateTime onDate)
    {
        int lateDays = (int)(onDate.Date - loan.DueAt.Date).TotalDays;
        if (lateDays <= 0)
        {
            return 0m;
        }
        return lateDays * OverduePenaltyPerDay;
    }

    private static void SortBooksInPlace(List<Book> books, string mode)
    {
        if (mode == "author")
        {
            books.Sort((a, b) =>
            {
                int cmp = string.Compare(a.Author, b.Author, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
            });
        }
        else if (mode == "year")
        {
            books.Sort((a, b) =>
            {
                int cmp = a.Year.CompareTo(b.Year);
                return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
            });
        }
        else
        {
            books.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        }
    }
}
