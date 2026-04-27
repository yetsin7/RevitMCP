using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Rastrea tokens diarios y semanales combinando dos fuentes:
/// 1) buddy-tokens.json de Claude Desktop — dato real del día o del día anterior.
/// 2) Acumulación propia por petición como respaldo.
///
/// LatestDayTokens: muestra el dato más reciente del buddy file aunque sea de ayer.
/// WeekTokens:      suma 7 días del historial local (capturado diariamente del buddy).
/// </summary>
public static class TokenUsageTracker
{
    public const int DailyLimit  = 1_000_000;
    public const int WeeklyLimit = 5_000_000;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RevitAI", "token_usage.json");

    private static readonly string BuddyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Claude", "buddy-tokens.json");

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static UsageData _cache = Load();

    /// <summary>
    /// Tokens del día más reciente con datos reales.
    /// Si buddy-tokens.json tiene datos de HOY → los usa.
    /// Si tiene datos de AYER (aún no actualizó) → los usa como proxy.
    /// Se combina con la acumulación propia de esta sesión de Revit.
    /// </summary>
    public static int LatestDayTokens
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            int own = GetOwnToday(today);

            int buddyExact = ReadBuddy(today);
            if (buddyExact > 0) return Math.Max(buddyExact, own);

            // Buddy aún no actualizó para hoy → usar el dato más reciente disponible
            int buddyRecent = ReadBuddyLatest();
            return Math.Max(buddyRecent, own);
        }
    }

    /// <summary>Tokens acumulados en los últimos 7 días del historial local.</summary>
    public static int WeekTokens
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            // Asegurar que el dato de ayer esté guardado antes de sumar
            CaptureBuddyForDay(today.AddDays(-1));
            int total = 0;
            for (int i = 0; i < 7; i++)
            {
                var day = today.AddDays(-i);
                total += _cache.DailyHistory.TryGetValue(day.ToString("yyyy-MM-dd"), out int h) ? h : 0;
            }
            return total;
        }
    }

    /// <summary>Añade tokens a la acumulación propia del día y persiste el mejor valor conocido.</summary>
    public static void AddTokens(int tokens)
    {
        if (tokens <= 0) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var data  = EnsureFreshDay(today);
        data = data with { OwnDailyTokens = data.OwnDailyTokens + tokens };

        // Guardar en historial: propio o buddy exacto (el mayor)
        int best = Math.Max(data.OwnDailyTokens, ReadBuddy(today));
        data = WithHistoryEntry(data, today, best);
        _cache = data;
        Save(data);
    }

    // ── Privado ─────────────────────────────────────────────────────────────

    private static void CaptureBuddyForDay(DateOnly day)
    {
        int v = ReadBuddy(day);
        if (v > 0) PersistDayIfBetter(day, v);
    }

    /// <summary>Lee buddy-tokens.json para la fecha exacta indicada.</summary>
    private static int ReadBuddy(DateOnly forDate)
    {
        try
        {
            if (!File.Exists(BuddyPath)) return 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(BuddyPath));
            var root = doc.RootElement;
            if (!root.TryGetProperty("tokens-today", out var t)) return 0;
            if (t.TryGetProperty("date", out var d) && d.GetString() != forDate.ToString("yyyy-MM-dd")) return 0;
            return t.TryGetProperty("tokens", out var tok) ? tok.GetInt32() : 0;
        }
        catch { return 0; }
    }

    /// <summary>
    /// Lee los tokens más recientes del buddy file sin exigir fecha exacta.
    /// Acepta datos de hasta 2 días atrás para cubrir el caso de "buddy no actualizó hoy".
    /// </summary>
    private static int ReadBuddyLatest()
    {
        try
        {
            if (!File.Exists(BuddyPath)) return 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(BuddyPath));
            var root = doc.RootElement;
            if (!root.TryGetProperty("tokens-today", out var t)) return 0;
            if (t.TryGetProperty("date", out var d) && DateOnly.TryParse(d.GetString(), out var date))
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                if ((today.DayNumber - date.DayNumber) > 2) return 0; // datos demasiado antiguos
            }
            return t.TryGetProperty("tokens", out var tok) ? tok.GetInt32() : 0;
        }
        catch { return 0; }
    }

    private static int GetOwnToday(DateOnly today) => EnsureFreshDay(today).OwnDailyTokens;

    private static void PersistDayIfBetter(DateOnly day, int tokens)
    {
        var key = day.ToString("yyyy-MM-dd");
        if (_cache.DailyHistory.TryGetValue(key, out int existing) && existing >= tokens) return;
        var data = WithHistoryEntry(_cache, day, tokens);
        _cache = data;
        Save(data);
    }

    private static UsageData EnsureFreshDay(DateOnly today)
    {
        var data = _cache;
        if (data.DayKey != today) data = data with { OwnDailyTokens = 0, DayKey = today };
        _cache = data;
        return data;
    }

    private static UsageData WithHistoryEntry(UsageData data, DateOnly day, int tokens)
    {
        var history = new Dictionary<string, int>(data.DailyHistory)
        {
            [day.ToString("yyyy-MM-dd")] = tokens
        };
        var cutoff = day.AddDays(-14).ToString("yyyy-MM-dd");
        foreach (var key in history.Keys.Where(k => string.Compare(k, cutoff) < 0).ToList())
            history.Remove(key);
        return data with { DailyHistory = history };
    }

    private static UsageData Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UsageData>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    private static void Save(UsageData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(data, JsonOpts));
        }
        catch { }
    }

    private sealed record UsageData
    {
        public int OwnDailyTokens { get; init; }
        [JsonConverter(typeof(DateOnlyJsonConverter))]
        public DateOnly DayKey { get; init; } = DateOnly.MinValue;
        public Dictionary<string, int> DailyHistory { get; init; } = new();
    }
}

/// <summary>Serializa DateOnly como string ISO (yyyy-MM-dd) para JSON.</summary>
internal sealed class DateOnlyJsonConverter : JsonConverter<DateOnly>
{
    public override DateOnly Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        => DateOnly.TryParse(r.GetString(), out var d) ? d : DateOnly.MinValue;
    public override void Write(Utf8JsonWriter w, DateOnly v, JsonSerializerOptions o)
        => w.WriteStringValue(v.ToString("yyyy-MM-dd"));
}
