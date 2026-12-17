using System;
using System.IO;
using System.Text.Json;

namespace KizCopy;

public sealed record Settings(string Printer = "", Label? Paper = null, int Timeout = 250,
    int Seconds = 3, bool Sound = true, bool Auto = true)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Label Label => Paper ?? new Label();
    static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KizCopy", "settings.json");

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Printer)) throw new ArgumentException("Выберите принтер.");
        if (Timeout is < 50 or > 3000 || Seconds is < 0 or > 60)
            throw new ArgumentException("Пауза ввода 50–3000 мс, защита от повтора 0–60 с.");
        Label.Fit(20, 203);
        Label.Fit(36, 203);
    }

    public static Settings Load()
    {
        if (!File.Exists(FileName)) return new();
        var result = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? new();
        result.Validate();
        return result;
    }

    public void Save()
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FileName + ".tmp", FileName, true);
    }
}
