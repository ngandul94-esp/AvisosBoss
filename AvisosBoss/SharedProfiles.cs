using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace AvisosBoss;

/// <summary>
/// Perfiles compartidos: una lista que vive en el repositorio de GitHub (carpeta perfiles/). Desde el juego se descarga
/// la lista y se importa el que quieras con sus avisos personalizados. Solo se descarga: el plugin no sube nada.
/// Para añadir un perfil a la lista, se copia como código y el dueño del repositorio lo sube.
/// </summary>
public static class SharedProfiles
{
    public const string BaseUrl = "https://raw.githubusercontent.com/ngandul94-esp/AvisosBoss/main/perfiles/";
    private const string CodePrefix = "AVISOSPERFIL1:";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Entrada de la lista (perfiles/indice.json).</summary>
    public sealed class Entry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Author { get; set; } = "";
        public string Updated { get; set; } = "";
        public int Callouts { get; set; }
        public int Solutions { get; set; }
    }

    /// <summary>Un perfil compartido completo (perfiles/&lt;id&gt;.json).</summary>
    public sealed class Shared
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Author { get; set; } = "";
        public string PluginVersion { get; set; } = "";
        public string Settings { get; set; } = "";
        public List<Override> Callouts { get; set; } = new();
        public List<Solution> Solutions { get; set; } = new();
    }

    // Estado para la interfaz
    public static List<Entry>? List { get; private set; }
    public static bool Loading { get; private set; }
    public static string? Error { get; private set; }

    public static void Refresh()
    {
        if (Loading) return;
        Loading = true;
        Error = null;
        Task.Run(async () =>
        {
            try
            {
                var text = await Http.GetStringAsync(BaseUrl + "indice.json?t=" + DateTime.UtcNow.Ticks);
                List = JsonSerializer.Deserialize<List<Entry>>(text, Json) ?? new();
            }
            catch (Exception e)
            {
                Error = "No se pudo descargar la lista de perfiles compartidos. ¿Hay conexión?";
                Plugin.Log.Warning(e, "[Avisos] Perfiles compartidos");
            }
            finally
            {
                Loading = false;
            }
        });
    }

    public static Task<Shared?> Download(string id) => Task.Run(async () =>
    {
        var text = await Http.GetStringAsync(BaseUrl + Uri.EscapeDataString(id) + ".json?t=" + DateTime.UtcNow.Ticks);
        return JsonSerializer.Deserialize<Shared>(text, Json);
    });

    /// <summary>
    /// Añade el perfil a «Mis perfiles» (con el nombre que se indique) y mezcla sus avisos personalizados con los tuyos:
    /// en las habilidades que traiga, sustituyen a los tuyos; el resto de tus avisos se queda igual.
    /// </summary>
    public static string Import(Plugin plugin, Shared s, string profileName, bool includeCallouts, bool applyNow, bool includeSolutions = true)
    {
        var cfg = plugin.Configuration;
        var existing = cfg.Profiles.Find(p => p.Name == profileName);
        if (existing != null) existing.Json = s.Settings;
        else cfg.Profiles.Add(new Profile { Name = profileName, Json = s.Settings });

        var n = 0;
        if (includeCallouts)
        {
            foreach (var o in s.Callouts)
            {
                if (o.ActionId == 0 || o.IsEmpty) continue;
                var mine = plugin.Overrides.GetOrCreate(o.ActionId);
                mine.Text = o.Text;
                mine.Color = o.Color;
                mine.Scale = o.Scale;
                mine.Hide = o.Hide;
                mine.Note = o.Note;
                plugin.Overrides.Changed(o.ActionId);
                n++;
            }
            plugin.Overrides.Save();
        }

        var sols = 0;
        if (includeSolutions)
        {
            foreach (var sol in s.Solutions)
            {
                if (!AvisosBoss.Solutions.HasCondition(sol) || sol.Text.Length == 0) continue;
                var i = cfg.MySolutions.FindIndex(x => x.Id == sol.Id);
                if (i >= 0) cfg.MySolutions[i] = sol;
                else cfg.MySolutions.Add(sol);
                sols++;
            }
        }

        var applied = applyNow && Profiles.Apply(cfg, cfg.Profiles.Find(p => p.Name == profileName)!);
        cfg.Save();
        var msg = $"Perfil «{profileName}» añadido a Mis perfiles";
        if (includeCallouts) msg += $", con {n} avisos personalizados";
        if (sols > 0) msg += $" y {sols} soluciones";
        if (applied) msg += ", y ya está en uso";
        return msg + ".";
    }

    /// <summary>Código para pedir que se añada un perfil tuyo a la lista (con tus avisos personalizados).</summary>
    public static string ShareCode(Plugin plugin, Profile p, string description, string author)
    {
        var s = new Shared
        {
            Name = p.Name,
            Description = description.Trim(),
            Author = author.Trim(),
            PluginVersion = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "",
            Settings = p.Json,
            Callouts = new List<Override>(plugin.Overrides.All),
            Solutions = new List<Solution>(plugin.Configuration.MySolutions),
        };
        var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(s, Json));
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize)) gz.Write(raw);
        return CodePrefix + Convert.ToBase64String(ms.ToArray());
    }
}
