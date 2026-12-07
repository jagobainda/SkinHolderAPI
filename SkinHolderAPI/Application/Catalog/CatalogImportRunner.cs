namespace SkinHolderAPI.Application.Catalog;

public static class CatalogImportRunner
{
    public static async Task<int> RunAsync(ICatalogImportLogic logic, string? primarySource, string? complementaryUrl,
        TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await logic.ImportAsync(primarySource, complementaryUrl, cancellationToken);
            await WriteReportAsync(output, result);
            return 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            await error.WriteLineAsync($"Error al importar el catálogo: {ex.Message}");
            return 1;
        }
    }

    private static async Task WriteReportAsync(TextWriter output, CatalogImportResult result)
    {
        if (result.ComplementaryWarning is not null)
            await output.WriteLineAsync(result.ComplementaryWarning);

        await output.WriteLineAsync("Importación de catálogo completada.");
        await output.WriteLineAsync($"  Leídos (fuente principal): {result.PrimaryEntriesRead}");
        await output.WriteLineAsync($"  Leídos (CSFloat): {result.ComplementaryEntriesRead} (nuevos aportados: {result.ComplementaryAdded})");
        await output.WriteLineAsync($"  Nombres válidos únicos: {result.UniqueValidNames}");
        await output.WriteLineAsync($"  Descartados: {result.TotalDiscarded}");
        foreach (var entry in result.DiscardedByReason.OrderBy(item => item.Key))
            await output.WriteLineAsync($"    - {FormatReason(entry.Key)}: {entry.Value}");

        await output.WriteLineAsync($"  Insertados: {result.Inserted}");
        await output.WriteLineAsync($"  Ya existentes: {result.AlreadyExisting}");
    }

    private static string FormatReason(CatalogDiscardReason reason) => reason switch
    {
        CatalogDiscardReason.Empty => "Vacíos",
        CatalogDiscardReason.TooLong => "Más de 300 caracteres",
        CatalogDiscardReason.ControlCharacter => "Caracteres de control",
        CatalogDiscardReason.NonText => "Valores no texto",
        _ => reason.ToString()
    };
}
