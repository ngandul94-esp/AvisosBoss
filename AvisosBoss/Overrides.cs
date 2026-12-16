using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvisosBoss;

/// <summary>Tus cambios para una habilidad concreta. Lo que dejes vacío usa el valor por defecto.</summary>
public sealed class Override
{
    public uint ActionId { get; set; }
    public string? Text { get; set; }
    public Vector4? Color { get; set; }
    public float? Scale { get; set; }
    public bool Hide { get; set; }
    public string? Note { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Text == null && Color == null && Scale == null && !Hide && string.IsNullOrEmpty(Note);
}

/// <summary>
/// Guarda tus cambios en mis_avisos.json (carpeta de configuración del plugin),
/// para poder hacer copia, editarlo a mano o compartirlo.
/// </summary>
public sealed class Overrides
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IncludeFields = true,
    };

    private readonly Dictionary<uint, Override> items = new();
    private bool dirty;
    private DateTime saveAt;

    public string FilePath { get; }
    public string? LastError { get; private set; }
    public int Count => items.Count;
    public IEnumerable<Override> All => items.Values;

    public Overrides(string directory)
    {
        Directory.CreateDirectory(directory);
        FilePath = Path.Combine(directory, "mis_avisos.json");
        Load();
    }

    public Override? Get(uint id) => items.TryGetValue(id, out var o) ? o : null;

    public Override GetOrCreate(uint id)
    {
        if (!items.TryGetValue(id, out var o))
        {
            o = new Override { ActionId = id };
            items[id] = o;
        }
        return o;
    }

    /// <summary>Llamar tras modificar un Override. Guarda medio segundo después del último cambio.</summary>
    public void Changed(uint id)
    {
        if (items.TryGetValue(id, out var o) && o.IsEmpty) items.Remove(id);
        dirty = true;
        saveAt = DateTime.UtcNow.AddSeconds(0.5);
    }

    public void Update()
    {
        if (dirty && DateTime.UtcNow >= saveAt) Save();
    }

    public void Load()
    {
        LastError = null;
        try
        {
            items.Clear();
            if (!File.Exists(FilePath)) return;
            var list = JsonSerializer.Deserialize<List<Override>>(File.ReadAllText(FilePath, Encoding.UTF8), Options) ?? new();
            foreach (var o in list) items[o.ActionId] = o;
        }
        catch (Exception e)
        {
            LastError = $"No se pudo leer mis_avisos.json: {e.Message}";
            Plugin.Log.Error(e, LastError);
        }
    }

    public void Save()
    {
        dirty = false;
        try
        {
            var list = items.Values.Where(o => !o.IsEmpty).OrderBy(o => o.ActionId).ToList();
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list, Options), Encoding.UTF8);
        }
        catch (Exception e)
        {
            LastError = $"No se pudo guardar mis_avisos.json: {e.Message}";
            Plugin.Log.Error(e, LastError);
        }
    }
}
