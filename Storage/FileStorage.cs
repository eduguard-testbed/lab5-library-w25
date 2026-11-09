using System.Text.Encodings.Web;
using System.Text.Json;

namespace Library.Storage;

// Клас для читання та запису бази бібліотеки в JSON-файл
public class FileStorage : IRepository
{
    private readonly string _path;
    private readonly JsonSerializerOptions _jsonSettings;

    public FileStorage(string path = "library_data.json")
    {
        _path = path;
        _jsonSettings = new JsonSerializerOptions
        {
            WriteIndented = true,
            // Залишаємо українські літери читабельними у файлі
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
    }

    public void Save(LibraryData data)
    {
        string? folder = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        // Пишемо спочатку у тимчасовий файл, щоб не зіпсувати основний при помилці
        string tempFile = _path + ".part";
        string serialized = JsonSerializer.Serialize(data, _jsonSettings);
        File.WriteAllText(tempFile, serialized);
        File.Move(tempFile, _path, overwrite: true);
    }

    public LibraryData Load()
    {
        if (!File.Exists(_path))
        {
            return new LibraryData();
        }

        try
        {
            string raw = File.ReadAllText(_path);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new LibraryData();
            }

            LibraryData? parsed = JsonSerializer.Deserialize<LibraryData>(raw, _jsonSettings);
            if (parsed is null)
            {
                return new LibraryData();
            }
            return parsed;
        }
        catch (Exception err) when (err is JsonException or IOException)
        {
            Console.WriteLine($"Увага: файл '{_path}' не вдалося завантажити ({err.Message}). Запущено з порожніми даними.");
            return new LibraryData();
        }
    }
}
