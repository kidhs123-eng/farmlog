using System.Net.Http;
using System.Net.Http.Json;

namespace FarmLog;

public sealed record SharedTotal(string Nick, long Amount, int Runs);

/// <summary>
/// Общий учёт с друзьями. Отправляет ходки на сервер (папка server), который складывает их по нику и пишет в Discord.
/// Всё выполняется в потоке окна, поэтому данные журнала не нужно блокировать.
/// </summary>
public sealed class Shared(FarmData data, string server, Action save)
{
    /// <summary>Адрес сервера. Пока он пуст, приложение работает само по себе.</summary>
    public const string Server = "https://farmlog.farmlog-ikra.workers.dev";

    private readonly HttpClient _http = new() { BaseAddress = new Uri(server.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(15) };
    private readonly Dictionary<DateOnly, List<SharedTotal>> _days = [];
    private bool _sending;
    private DateTime _retryAt;

    public event Action? Changed;

    /// <summary>null, пока ни один запрос не завершился.</summary>
    public bool? Online { get; private set; }

    /// <summary>Идёт отправка, после неё суммы обновятся сами.</summary>
    public bool Busy => _sending;

    public int Waiting => data.DeletedRuns.Count + data.Profiles.Sum(p => p.Trips.Count(t => t.Pending));

    public long? TotalOf(DateOnly day, string nick) =>
        _days.GetValueOrDefault(day)?.FirstOrDefault(t => string.Equals(t.Nick, nick, StringComparison.OrdinalIgnoreCase))?.Amount;

    /// <summary>Отправляет всё, что ждёт отправки. Неотправленное остаётся в файле до следующего раза.</summary>
    public async Task Send(bool now = true)
    {
        if (_sending || Waiting == 0 || (!now && DateTime.UtcNow < _retryAt))
            return;
        _sending = true;
        var days = new HashSet<DateOnly>();
        try
        {
            while (Waiting > 0)
            {
                if (data.DeletedRuns.Count > 0)
                {
                    var id = data.DeletedRuns[0];
                    using var response = await _http.DeleteAsync($"runs/{id}");
                    response.EnsureSuccessStatusCode();
                    data.DeletedRuns.Remove(id);
                    days.UnionWith(_days.Keys); // чей это был день, уже не узнать
                }
                else
                {
                    var (profile, trip) = data.Profiles.SelectMany(p => p.Trips.Select(t => (p, t))).First(x => x.t.Pending);
                    var (nick, amount, day) = (profile.Name, trip.Amount, data.DayOf(trip.Time));
                    using var response = await _http.PutAsJsonAsync($"runs/{trip.Id}", new
                    {
                        nick, amount, day = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                        time = trip.Time, resource = data.ResourceName
                    });
                    // Запрос, который сервер не принимает, не должен держать очередь.
                    if (response.StatusCode != System.Net.HttpStatusCode.BadRequest)
                        response.EnsureSuccessStatusCode();
                    trip.Pending = nick != profile.Name || amount != trip.Amount; // успели исправить во время отправки
                    days.Add(day);
                }
                save();
            }
            Online = true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Online = false;
            _retryAt = DateTime.UtcNow.AddSeconds(15);
        }
        finally
        {
            _sending = false;
        }
        Changed?.Invoke();
        foreach (var day in days)
            await Load(day);
    }

    /// <summary>Узнаёт у сервера общие суммы за день.</summary>
    public async Task Load(DateOnly day)
    {
        try
        {
            _days[day] = await _http.GetFromJsonAsync<List<SharedTotal>>(
                $"days/{day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}") ?? [];
            Online = true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Online = false;
        }
        Changed?.Invoke();
    }
}
