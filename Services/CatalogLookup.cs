using Library.Models;
using Library.Storage;

namespace Library.Services;

// Словникові індекси для швидкого доступу до записів і кешування пошуку
public class CatalogLookup
{
    public Dictionary<string, Book> ByIsbn { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Book>> ByAuthor { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Book>> ByGenre { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<int, Reader> ByCard { get; } = new();
    public Dictionary<int, Loan> ByLoanId { get; } = new();

    // Індекси тільки для тих видач, які ще не закриті
    public Dictionary<string, List<Loan>> OpenBookLoans { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, List<Loan>> OpenReaderLoans { get; } = new();

    private readonly Dictionary<string, IReadOnlyList<Book>> _queryCache = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<(Book Item, int TotalLoans)>? _popularCache;

    public void RegisterReader(Reader reader)
    {
        ByCard[reader.CardNumber] = reader;
    }

    public void UnregisterReader(int cardNumber)
    {
        ByCard.Remove(cardNumber);
    }

    public void RegisterBook(Book book)
    {
        ByIsbn[book.Isbn] = book;
        PutInGroup(ByAuthor, book.Author, book);
        PutInGroup(ByGenre, book.Genre, book);
        ResetCaches();
    }

    public void UnregisterBook(Book book)
    {
        ByIsbn.Remove(book.Isbn);
        DropFromGroup(ByAuthor, book.Author, book);
        DropFromGroup(ByGenre, book.Genre, book);
        ResetCaches();
    }

    public void RegisterLoan(Loan loan)
    {
        ByLoanId[loan.Id] = loan;
        if (loan.ReturnedAt is null)
        {
            PutInGroup(OpenBookLoans, loan.Isbn, loan);
            PutInGroup(OpenReaderLoans, loan.CardNumber, loan);
        }
        _popularCache = null;
    }

    public void CloseLoan(Loan loan)
    {
        DropFromGroup(OpenBookLoans, loan.Isbn, loan);
        DropFromGroup(OpenReaderLoans, loan.CardNumber, loan);
        _popularCache = null;
    }

    public void RebuildAll(LibraryData storage)
    {
        ByIsbn.Clear();
        ByAuthor.Clear();
        ByGenre.Clear();
        ByCard.Clear();
        ByLoanId.Clear();
        OpenBookLoans.Clear();
        OpenReaderLoans.Clear();
        ResetCaches();

        foreach (Reader r in storage.Readers)
        {
            RegisterReader(r);
        }

        foreach (Book b in storage.Books)
        {
            RegisterBook(b);
        }

        foreach (Loan l in storage.Loans)
        {
            RegisterLoan(l);
        }
    }

    public int CountOpenForBook(string isbn)
    {
        if (OpenBookLoans.TryGetValue(isbn, out var list))
        {
            return list.Count;
        }
        return 0;
    }

    public int CountOpenForReader(int cardNumber)
    {
        if (OpenReaderLoans.TryGetValue(cardNumber, out var list))
        {
            return list.Count;
        }
        return 0;
    }

    public bool TryGetQueryResult(string cacheKey, out IReadOnlyList<Book> books)
    {
        return _queryCache.TryGetValue(cacheKey, out books!);
    }

    public void StoreQueryResult(string cacheKey, IReadOnlyList<Book> books)
    {
        // Очищаємо кеш при переповненні, щоб не тримати зайвого в пам'яті
        if (_queryCache.Count >= 50)
        {
            _queryCache.Clear();
        }
        _queryCache[cacheKey] = books;
    }

    public IReadOnlyList<(Book Item, int TotalLoans)>? GetPopularCache()
    {
        return _popularCache;
    }

    public void SetPopularCache(IReadOnlyList<(Book Item, int TotalLoans)> data)
    {
        _popularCache = data;
    }

    private void ResetCaches()
    {
        _queryCache.Clear();
        _popularCache = null;
    }

    private static void PutInGroup<TKey, TVal>(Dictionary<TKey, List<TVal>> map, TKey key, TVal value)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var items))
        {
            items = new List<TVal>();
            map[key] = items;
        }
        items.Add(value);
    }

    private static void DropFromGroup<TKey, TVal>(Dictionary<TKey, List<TVal>> map, TKey key, TVal value)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var items))
        {
            return;
        }

        items.Remove(value);
        if (items.Count == 0)
        {
            map.Remove(key);
        }
    }
}
