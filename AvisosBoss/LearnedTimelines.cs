using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>
/// Línea de tiempo aprendida: en los combates sin línea de tiempo de BossMod, el plugin apunta qué lanza el boss
/// y cuándo. A partir del segundo intento en esa zona, puede avisar de lo "Siguiente".
/// Se guarda en lineas_aprendidas.json, en la carpeta de configuración del plugin.
/// </summary>
public sealed class LearnedTimelines
{
    private sealed class Step
    {
        public float T { get; set; }
        public uint Aid { get; set; }
    }

    private const int MinSteps = 4;

    private readonly string path;
    private readonly Dictionary<string, List<Step>> byZone = new(); // clave: id de zona

    // Grabación del intento actual
    private List<Step>? recording;
    private DateTime recordStart;
    private DateTime lastCombat;
    private string zone = "";

    // Posición dentro de la línea aprendida
    private int pointer;

    public int Count => byZone.Count;

    public LearnedTimelines(string directory)
    {
        path = Path.Combine(directory, "lineas_aprendidas.json");
        Reload();
    }

    /// <summary>Vuelve a leer el archivo (por ejemplo, después de importar opciones).</summary>
    public void Reload()
    {
        byZone.Clear();
        pointer = 0;
        try
        {
            if (File.Exists(path))
            {
                var data = JsonSerializer.Deserialize<Dictionary<string, List<Step>>>(File.ReadAllText(path));
                if (data != null) foreach (var (k, v) in data) byZone[k] = v;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron leer las líneas de tiempo aprendidas");
        }
    }

    public bool HasZone(string z) => byZone.ContainsKey(z);

    public void Forget(string z)
    {
        if (byZone.Remove(z)) Save();
    }

    /// <summary>Llamar cada frame: cierra la grabación cuando se acaba el combate.</summary>
    public void Update(bool inCombat)
    {
        var now = DateTime.Now;
        if (inCombat)
        {
            lastCombat = now;
            return;
        }
        // 5 s fuera de combate: el intento ha terminado
        if (recording != null && (now - lastCombat).TotalSeconds > 5)
        {
            if (recording.Count >= MinSteps)
            {
                byZone[zone] = recording;
                Save();
                Plugin.Log.Information($"[Avisos] Línea de tiempo aprendida para la zona {zone}: {recording.Count} pasos");
            }
            recording = null;
            pointer = 0;
        }
    }

    /// <summary>
    /// Un enemigo empieza a castear. Graba el paso y, si ya hay una línea aprendida para la zona,
    /// devuelve el siguiente paso y cuántos segundos faltan.
    /// </summary>
    public (uint Aid, float In)? OnCast(string currentZone, uint aid, bool inCombat)
    {
        if (!inCombat) return null;
        var now = DateTime.Now;

        if (recording == null || currentZone != zone)
        {
            zone = currentZone;
            recording = new List<Step>();
            recordStart = now;
            pointer = 0;
        }
        var t = (float)(now - recordStart).TotalSeconds;
        // Varios enemigos lanzando lo mismo a la vez cuentan como un solo paso
        if (recording.Count == 0 || recording[^1].Aid != aid || t - recording[^1].T > 1.5f)
            recording.Add(new Step { T = t, Aid = aid });

        if (!byZone.TryGetValue(zone, out var learned)) return null;

        // Buscar este casteo a partir de donde íbamos
        var idx = -1;
        for (var i = pointer; i < learned.Count; ++i) if (learned[i].Aid == aid) { idx = i; break; }
        if (idx < 0) for (var i = 0; i < learned.Count; ++i) if (learned[i].Aid == aid) { idx = i; break; }
        if (idx < 0) return null;
        pointer = idx + 1;

        for (var j = idx + 1; j < learned.Count; ++j)
        {
            if (learned[j].Aid == aid && learned[j].T - learned[idx].T < 1.5f) continue;
            return (learned[j].Aid, learned[j].T - learned[idx].T);
        }
        return null;
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(byZone));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron guardar las líneas de tiempo aprendidas");
        }
    }
}
