using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>
/// Exportar e importar todas las opciones del plugin (para llevarlas a otro ordenador, p. ej. de PC a Steam Deck):
/// ajustes, perfiles y sus reglas, combates desactivados, avisos personalizados y, si se quiere, las líneas aprendidas.
/// Se puede guardar como archivo .json o como un código de texto para copiar y pegar.
/// </summary>
public static class Backup
{
    private const string CodePrefix = "AVISOS1:";
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };

    public sealed class Data
    {
        public int Format { get; set; } = 1;
        public string PluginVersion { get; set; } = "";
        public DateTime Exported { get; set; }
        public string Settings { get; set; } = "";
        public List<string> DisabledEncounters { get; set; } = new();
        public List<Profile> Profiles { get; set; } = new();
        public Dictionary<string, string> ProfileRules { get; set; } = new();
        public string ActiveProfile { get; set; } = "";
        public string? CustomCallouts { get; set; }   // contenido de mis_avisos.json
        public string? NotesText { get; set; }        // contenido de notas.json
        public string? PhasesText { get; set; }       // contenido de fases.json
        public string? DeathsLog { get; set; }        // contenido de muertes.json
        public string? Learned { get; set; }          // contenido de lineas_aprendidas_v2.json
    }

    public static Data Collect(Plugin plugin, bool includeLearned)
    {
        var cfg = plugin.Configuration;
        var dir = Plugin.PluginInterface.ConfigDirectory.FullName;
        string? Read(string name)
        {
            var p = Path.Combine(dir, name);
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }

        return new Data
        {
            PluginVersion = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "",
            Exported = DateTime.Now,
            Settings = Profiles.Snapshot(cfg),
            DisabledEncounters = new List<string>(cfg.DisabledEncounters),
            Profiles = cfg.Profiles.ConvertAll(p => new Profile { Name = p.Name, Json = p.Json }),
            ProfileRules = new Dictionary<string, string>(cfg.ProfileRules),
            ActiveProfile = cfg.ActiveProfile,
            CustomCallouts = Read("mis_avisos.json"),
            NotesText = Read(Notes.FileName),
            PhasesText = Read(Phases.FileName),
            DeathsLog = Read(Deaths.FileName),
            Learned = includeLearned ? Read(LearnedTimelines.FileName) : null,
        };
    }

    public static string ToJson(Data d) => JsonSerializer.Serialize(d, Json);

    /// <summary>Código de texto corto (comprimido) para copiar y pegar.</summary>
    public static string ToCode(Data d)
    {
        var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(d, new JsonSerializerOptions { IncludeFields = true }));
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize)) gz.Write(raw);
        return CodePrefix + Convert.ToBase64String(ms.ToArray());
    }

    /// <summary>Lee un archivo exportado o un código pegado. Devuelve null y un mensaje si no es válido.</summary>
    public static Data? Parse(string text, out string? error)
    {
        error = null;
        try
        {
            text = text.Trim();
            string json;
            if (text.StartsWith(CodePrefix, StringComparison.Ordinal))
            {
                var bytes = Convert.FromBase64String(text[CodePrefix.Length..].Trim());
                using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
                using var sr = new StreamReader(gz, Encoding.UTF8);
                json = sr.ReadToEnd();
            }
            else json = text;

            var d = JsonSerializer.Deserialize<Data>(json, Json);
            if (d == null || string.IsNullOrWhiteSpace(d.Settings))
            {
                error = "No parece una copia de Avisos de Boss.";
                return null;
            }
            return d;
        }
        catch (Exception e)
        {
            error = "No se pudo leer: el código está incompleto o no es de Avisos de Boss.";
            Plugin.Log.Warning(e, "[Avisos] Importación no válida");
            return null;
        }
    }

    /// <summary>Aplica una copia sobre la configuración actual (sustituye lo que había).</summary>
    public static bool Apply(Plugin plugin, Data d, out string message)
    {
        var cfg = plugin.Configuration;
        var dir = Plugin.PluginInterface.ConfigDirectory.FullName;
        try
        {
            var src = JsonSerializer.Deserialize<Configuration>(d.Settings, Json);
            if (src == null)
            {
                message = "La copia no tiene ajustes válidos.";
                return false;
            }
            foreach (var prop in typeof(Configuration).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite || prop.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() != null) continue;
                if (prop.Name is "Version") continue;
                prop.SetValue(cfg, prop.GetValue(src));
            }
            cfg.DisabledEncounters = new HashSet<string>(d.DisabledEncounters ?? new());
            cfg.Profiles = d.Profiles ?? new();
            cfg.ProfileRules = d.ProfileRules ?? new();
            cfg.ActiveProfile = d.ActiveProfile ?? "";
            cfg.Save();

            if (d.CustomCallouts != null)
            {
                File.WriteAllText(Path.Combine(dir, "mis_avisos.json"), d.CustomCallouts, Encoding.UTF8);
                plugin.Overrides.Load();
            }
            if (d.PhasesText != null)
            {
                File.WriteAllText(Path.Combine(dir, Phases.FileName), d.PhasesText, Encoding.UTF8);
                Phases.Reload();
            }
            if (d.NotesText != null)
            {
                File.WriteAllText(Path.Combine(dir, Notes.FileName), d.NotesText, Encoding.UTF8);
                Notes.Reload();
            }
            if (d.DeathsLog != null)
            {
                File.WriteAllText(Path.Combine(dir, Deaths.FileName), d.DeathsLog, Encoding.UTF8);
                Deaths.Reload();
            }
            if (d.Learned != null)
            {
                File.WriteAllText(Path.Combine(dir, LearnedTimelines.FileName), d.Learned, Encoding.UTF8);
                plugin.Watcher.Learned.Reload();
            }

            plugin.UpdateServerBar();
            message = $"Opciones importadas (copia del {d.Exported:dd/MM/yyyy HH:mm}, versión {d.PluginVersion}).";
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "[Avisos] Error al importar");
            message = $"No se pudo importar: {e.Message}";
            return false;
        }
    }
}
