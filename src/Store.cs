using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarmLog;

public sealed class Trip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset Time { get; set; }
    public long Amount { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    /// <summary>Ходка участвует в общем учёте. Записанные до его появления остаются только на компьютере.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsShared { get; set; }

    /// <summary>Ждёт отправки на сервер: новая или исправленная.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Pending { get; set; }
}

public sealed class Profile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public List<Trip> Trips { get; set; } = [];
}

public sealed class FarmData
{
    public const string DefaultResource = "Аномальная икра";

    public string ResourceName { get; set; } = DefaultResource;

    /// <summary>Час, в который начинается новый день. Ходка в 01:30 при значении 5 относится ко вчерашнему дню.</summary>
    public int DayStartHour { get; set; } = 5;

    public string? Language { get; set; }
    public bool AlwaysOnTop { get; set; }
    public bool Festive { get; set; } = true;
    public Guid ActiveProfileId { get; set; }
    public List<Profile> Profiles { get; set; } = [];

    /// <summary>Удалённые здесь ходки, которые ещё надо убрать на сервере.</summary>
    public List<Guid> DeletedRuns { get; set; } = [];

    /// <summary>Ходки из первой версии, где персонажей ещё не было. Только для чтения старых файлов.</summary>
    [JsonPropertyName("Trips")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Trip>? LegacyTrips { get; set; }

    [JsonIgnore]
    public Profile Active => Profiles.FirstOrDefault(p => p.Id == ActiveProfileId) ?? Profiles[0];

    /// <summary>Гарантирует хотя бы одного персонажа и отдаёт первому записи из старой версии.</summary>
    public void Normalize()
    {
        Loc.Instance.Language = Language ??= Loc.SystemDefault();
        // Стандартное название ресурса следует за языком, своё не трогаем.
        if (ResourceName is DefaultResource or "Anomalous Caviar")
            ResourceName = Loc.T(DefaultResource);
        if (Profiles.Count == 0)
            Profiles.Add(new Profile { Name = FreeName() });
        if (LegacyTrips is not null)
        {
            Profiles[0].Trips.AddRange(LegacyTrips);
            LegacyTrips = null;
        }
        ActiveProfileId = Active.Id;
    }

    /// <summary>Первое свободное имя вида «Игрок #1».</summary>
    public string FreeName()
    {
        for (var i = 1; ; i++)
        {
            var name = Loc.T("Игрок #{0}", i);
            if (!HasName(name))
                return name;
        }
    }

    public bool HasName(string name, Profile? except = null) =>
        Profiles.Any(p => p != except && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

    public DateOnly DayOf(DateTimeOffset time) =>
        DateOnly.FromDateTime(time.LocalDateTime.AddHours(-DayStartHour));
}

/// <summary>Хранит всё в одном JSON-файле, прошлая версия лежит рядом как .bak.</summary>
public sealed class Store(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private string BackupPath => path + ".bak";

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FarmLog", "farmlog.json");

    /// <summary>Читает данные. warning заполнен, если основной файл оказался повреждён.</summary>
    public FarmData Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(path) && !File.Exists(BackupPath))
            return Empty();

        if (File.Exists(path))
        {
            if (TryRead(path) is { } data)
                return data;

            // Повреждённый файл не затираем: откладываем копию.
            File.Copy(path, $"{path}.broken-{DateTime.Now:yyyyMMdd-HHmmss}", true);
        }

        if (TryRead(BackupPath) is { } backup)
        {
            warning = "Файл с записями был повреждён, загружена предыдущая копия. Проверь последнюю ходку.";
            return backup;
        }

        warning = "Файл с записями повреждён. Его копия сохранена рядом, журнал начат заново.";
        return Empty();
    }

    private static FarmData Empty()
    {
        var data = new FarmData();
        data.Normalize();
        return data;
    }

    public void Save(FarmData data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
        if (File.Exists(path))
            File.Replace(temp, path, BackupPath);
        else
            File.Move(temp, path);
    }

    private FarmData? TryRead(string file)
    {
        if (!File.Exists(file))
            return null;
        try
        {
            var data = JsonSerializer.Deserialize<FarmData>(File.ReadAllText(file));
            if (data is null || data.Profiles is null || data.DeletedRuns is null || data.Profiles.Any(p => p?.Trips is null)
                || (data.LegacyTrips is null && data.Profiles.Count == 0))
                return null;
            if (data.LegacyTrips is not null)
                File.Copy(file, path + ".v1", true); // исходный файл первой версии остаётся как есть
            data.Language ??= Loc.Russian; // до версии 1.1 приложение было только на русском
            // В первой версии название по умолчанию было безликим.
            if (string.IsNullOrWhiteSpace(data.ResourceName) || data.ResourceName == "Ресурс")
                data.ResourceName = FarmData.DefaultResource;
            data.DayStartHour = Math.Clamp(data.DayStartHour, 0, 23);
            data.Normalize();
            return data;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
