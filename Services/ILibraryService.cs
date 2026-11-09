using Library.Models;

namespace Library.Services;

public interface ILibraryService
{
    void AddBook(Book book);
    void UpdateBook(Book book);
    void RemoveBook(string isbn);

    void AddReader(Reader reader);
    void UpdateReader(Reader reader);
    void RemoveReader(int cardNumber);

    Loan IssueBook(string isbn, int cardNumber, DateTime now);
    decimal ReturnBook(int loanId, DateTime now);

    IReadOnlyList<Book> SearchBooks(string? text, int? year, string? genre, string sortBy);
}
