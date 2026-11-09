namespace Library.Models;

public class Loan
{
    public int Id { get; set; }
    public string Isbn { get; set; } = "";
    public int CardNumber { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
}
