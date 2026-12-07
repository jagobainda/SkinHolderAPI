using System.Diagnostics.CodeAnalysis;

namespace SkinHolderAPI.DataService.Catalog;

public interface ICatalogSourceDataService
{
    public Task<Stream> OpenPrimarySourceAsync(string? source, long maxBytes, CancellationToken cancellationToken = default);
    public Task<Stream> OpenComplementarySourceAsync(string url, long maxBytes, CancellationToken cancellationToken = default);
}

public class CatalogSourceDataService(HttpClient httpClient) : ICatalogSourceDataService
{
    public const string DefaultPrimaryUrl = "https://raw.githubusercontent.com/ModestSerhat/cs2-marketplace-ids/main/cs2_marketplaceids.json";
    public const string DefaultCsFloatUrl = "https://csfloat.com/api/v1/listings/price-list";

    public Task<Stream> OpenPrimarySourceAsync(string? source, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        var target = string.IsNullOrWhiteSpace(source) ? DefaultPrimaryUrl : source.Trim();

        if (!TryGetHttpUri(target, out var uri))
            return target.Contains("://", StringComparison.Ordinal)
                ? throw new InvalidOperationException($"Solo se admiten rutas locales o URLs http/https como fuente del catálogo: {target}")
                : Task.FromResult(OpenLocalFile(target, maxBytes));

        EnsureAllowedHttpUri(uri);
        return OpenHttpAsync(uri, maxBytes, cancellationToken);
    }

    public Task<Stream> OpenComplementarySourceAsync(string url, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (!TryGetHttpUri(url, out var uri))
            throw new InvalidOperationException($"La URL de la fuente complementaria no es válida: {url}");

        EnsureAllowedHttpUri(uri);
        return OpenHttpAsync(uri, maxBytes, cancellationToken);
    }

    private async Task<Stream> OpenHttpAsync(Uri uri, long maxBytes, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        try
        {
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is { } contentLength && contentLength > maxBytes)
                throw new InvalidDataException($"El tamaño del documento ({contentLength} bytes) supera el límite permitido de {maxBytes} bytes.");

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new BoundedReadStream(stream, maxBytes, response);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static Stream OpenLocalFile(string path, long maxBytes)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"No se encontró el archivo de catálogo: {path}", path);

        var fileInfo = new FileInfo(path);
        if (fileInfo.Length > maxBytes)
            throw new InvalidDataException($"El tamaño del archivo ({fileInfo.Length} bytes) supera el límite permitido de {maxBytes} bytes.");

        var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return new BoundedReadStream(fileStream, maxBytes);
    }

    private static bool TryGetHttpUri(string source, [NotNullWhen(true)] out Uri? uri)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
             parsed.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            uri = parsed;
            return true;
        }

        uri = null;
        return false;
    }

    private static void EnsureAllowedHttpUri(Uri uri)
    {
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) && !uri.IsLoopback)
            throw new InvalidOperationException("Solo se permiten URLs HTTPS para fuentes remotas.");
    }
}
