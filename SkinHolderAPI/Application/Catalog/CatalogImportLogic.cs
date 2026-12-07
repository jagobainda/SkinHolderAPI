using SkinHolderAPI.DataService.Catalog;
using SkinHolderAPI.DataService.Items;
using System.Text.Json;

namespace SkinHolderAPI.Application.Catalog;

public enum CatalogDiscardReason
{
    Empty,
    TooLong,
    ControlCharacter,
    NonText
}

public sealed record CatalogImportResult(
    int PrimaryEntriesRead,
    int ComplementaryEntriesRead,
    int ComplementaryAdded,
    int UniqueValidNames,
    int Inserted,
    int AlreadyExisting,
    IReadOnlyDictionary<CatalogDiscardReason, int> DiscardedByReason,
    string? ComplementaryWarning)
{
    public int TotalRead => PrimaryEntriesRead + ComplementaryEntriesRead;

    public int TotalDiscarded => DiscardedByReason.Values.Sum();
}

public interface ICatalogImportLogic
{
    public Task<CatalogImportResult> ImportAsync(string? primarySource = null, string? complementaryUrl = null, CancellationToken cancellationToken = default);
}

public class CatalogImportLogic(ICatalogSourceDataService sourceDataService, IItemsDataService itemsDataService) : ICatalogImportLogic
{
    public const int MaxMarketHashNameLength = 300;
    public const long PrimarySourceMaxBytes = 32 * 1024 * 1024;
    public const long ComplementarySourceMaxBytes = 16 * 1024 * 1024;

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        MaxDepth = 32
    };

    public async Task<CatalogImportResult> ImportAsync(string? primarySource = null, string? complementaryUrl = null, CancellationToken cancellationToken = default)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var discarded = new Dictionary<CatalogDiscardReason, int>();

        var primaryEntriesRead = await ReadPrimaryAsync(primarySource, names, discarded, cancellationToken);

        var complementaryEntriesRead = 0;
        var complementaryAdded = 0;
        string? complementaryWarning = null;
        try
        {
            (complementaryEntriesRead, complementaryAdded) = await ReadComplementaryAsync(
                complementaryUrl ?? CatalogSourceDataService.DefaultCsFloatUrl,
                names,
                discarded,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            complementaryWarning = $"Aviso: no se pudo cargar la fuente complementaria de CSFloat ({ex.Message}). Se continúa con la fuente principal.";
        }

        var sync = await itemsDataService.InsertMissingItemsAsync(names, cancellationToken);
        return new CatalogImportResult(
            primaryEntriesRead,
            complementaryEntriesRead,
            complementaryAdded,
            names.Count,
            sync.Inserted,
            sync.AlreadyExisting,
            discarded,
            complementaryWarning);
    }

    private async Task<int> ReadPrimaryAsync(string? primarySource, HashSet<string> names,
        Dictionary<CatalogDiscardReason, int> discarded, CancellationToken cancellationToken)
    {
        await using var stream = await sourceDataService.OpenPrimarySourceAsync(primarySource, PrimarySourceMaxBytes, cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, JsonOptions, cancellationToken);
        return ExtractPrimaryNames(document.RootElement, names, discarded);
    }

    private async Task<(int Read, int Added)> ReadComplementaryAsync(string url, HashSet<string> names,
        Dictionary<CatalogDiscardReason, int> discarded, CancellationToken cancellationToken)
    {
        await using var stream = await sourceDataService.OpenComplementarySourceAsync(url, ComplementarySourceMaxBytes, cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, JsonOptions, cancellationToken);
        return ExtractComplementaryNames(document.RootElement, names, discarded);
    }

    private static int ExtractPrimaryNames(JsonElement root, HashSet<string> names, Dictionary<CatalogDiscardReason, int> discarded)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("items", out var itemsElement) ||
            itemsElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("El archivo de catálogo debe ser un objeto JSON con una propiedad objeto 'items'.");

        var read = 0;
        foreach (var entry in itemsElement.EnumerateObject())
        {
            read++;
            if (!TryExtractPrimaryName(entry, out var rawName))
            {
                RecordDiscard(discarded, CatalogDiscardReason.NonText);
                continue;
            }

            if (TryNormalizeName(rawName, out var normalized, out var reason))
                names.Add(normalized);
            else
                RecordDiscard(discarded, reason);
        }

        return read;
    }

    private static bool TryExtractPrimaryName(JsonProperty entry, out string rawName)
    {
        rawName = string.Empty;
        if (entry.Value.ValueKind != JsonValueKind.Object)
            return false;

        if (!entry.Value.TryGetProperty("doublespace_name", out var doubleSpace))
        {
            rawName = entry.Name;
            return true;
        }

        if (doubleSpace.ValueKind != JsonValueKind.String || doubleSpace.GetString() is not { } doubleSpaceName)
            return false;

        rawName = doubleSpaceName;
        return true;
    }

    private static (int Read, int Added) ExtractComplementaryNames(JsonElement root, HashSet<string> names,
        Dictionary<CatalogDiscardReason, int> discarded)
    {
        if (root.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("La fuente complementaria de CSFloat debe ser un array JSON.");

        var read = 0;
        var added = 0;
        foreach (var element in root.EnumerateArray())
        {
            read++;
            if (element.ValueKind != JsonValueKind.Object ||
                !element.TryGetProperty("market_hash_name", out var nameElement) ||
                nameElement.ValueKind != JsonValueKind.String ||
                nameElement.GetString() is not { } rawName)
            {
                RecordDiscard(discarded, CatalogDiscardReason.NonText);
                continue;
            }

            if (!TryNormalizeName(rawName, out var normalized, out var reason))
            {
                RecordDiscard(discarded, reason);
                continue;
            }

            if (names.Add(normalized))
                added++;
        }

        return (read, added);
    }

    private static bool TryNormalizeName(string rawName, out string normalized, out CatalogDiscardReason reason)
    {
        normalized = string.Empty;
        if (HasControlCharacter(rawName))
        {
            reason = CatalogDiscardReason.ControlCharacter;
            return false;
        }

        var trimmed = rawName.Trim();
        if (trimmed.Length == 0)
        {
            reason = CatalogDiscardReason.Empty;
            return false;
        }

        if (trimmed.Length > MaxMarketHashNameLength)
        {
            reason = CatalogDiscardReason.TooLong;
            return false;
        }

        normalized = trimmed;
        reason = default;
        return true;
    }

    private static bool HasControlCharacter(string value)
    {
        foreach (var ch in value)
            if (char.IsControl(ch))
                return true;

        return false;
    }

    private static void RecordDiscard(Dictionary<CatalogDiscardReason, int> discarded, CatalogDiscardReason reason) =>
        discarded[reason] = discarded.GetValueOrDefault(reason) + 1;
}
