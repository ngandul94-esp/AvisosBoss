using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ColeccionSync;

/// <summary>Mensaje de error listo para enseñar al jugador.</summary>
public sealed class WebException(string message) : Exception(message);

/// <summary>Habla con la web de coleccionables (la dirección y la clave las pone el jugador).</summary>
public sealed class Web : IDisposable
{
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>Separa un enlace de conexión (https://mi-web.workers.dev/#k=CLAVE) en dirección y clave.</summary>
    public static bool TryParseLink(string text, out string url, out string key)
    {
        url = key = string.Empty;
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps && !(u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)) return false;
        if (!u.Fragment.StartsWith("#k=", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var ch in u.Fragment[3..].ToUpperInvariant())
            if (char.IsAsciiLetterOrDigit(ch)) key += ch;
        url = u.GetLeftPart(UriPartial.Authority);
        return key.Length >= 8;
    }

    /// <summary>Comprueba la clave.</summary>
    public Task CheckAsync(string url, string key, CancellationToken ct)
        => SendAsync(HttpMethod.Get, url, key, "/api/marcas?desde=999999999", null, ct);

    /// <summary>Lista de lo que hay en la web: tipo → id → nombre.</summary>
    public async Task<Dictionary<string, Dictionary<uint, string>>> NamesAsync(string url, CancellationToken ct)
        => JsonSerializer.Deserialize<Dictionary<string, Dictionary<uint, string>>>(
            await SendAsync(HttpMethod.Get, url, null, "/nombres.json", null, ct).ConfigureAwait(false)) ?? new();

    /// <summary>Envía lo nuevo. La web solo añade: nunca quita marcas.</summary>
    public Task AddAsync(string url, string key, Dictionary<string, List<uint>> found, CancellationToken ct)
        => SendAsync(HttpMethod.Post, url, key, "/api/plugin", JsonSerializer.Serialize(new { m = found }), ct);

    private async Task<string> SendAsync(HttpMethod method, string url, string? key, string path, string? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, url + path);
        if (key != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct).ConfigureAwait(false); }
        catch (HttpRequestException) { throw new WebException("No se puede conectar con la web. ¿Hay internet y es correcta la dirección?"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new WebException("La web tarda demasiado en responder."); }
        using (res)
        {
            if (res.IsSuccessStatusCode) return await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new WebException(res.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "La clave no es correcta. Copia otra vez el enlace desde «Conexión» en la web.",
                HttpStatusCode.ServiceUnavailable => "A la web le falta la base de datos (enlace D1 con el nombre DB).",
                HttpStatusCode.NotFound => "Esa dirección no es la de tu web de coleccionables.",
                _ => $"La web ha respondido con un error ({(int)res.StatusCode}).",
            });
        }
    }

    public void Dispose() => http.Dispose();
}
