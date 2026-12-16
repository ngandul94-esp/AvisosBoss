using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>
/// Dónde mueres más: cuando caes, se apunta la habilidad del boss que acababa de caer (la última en la que estabas dentro,
/// o si no la última que terminó). Se guarda por combate en muertes.json.
/// </summary>
public static class Deaths
{
    public const string FileName = "muertes.json";
    private static string path = "";
    private static Dictionary<string, Dictionary<string, int>> byFight = new();

    public static void Init(string directory)
    {
        path = Path.Combine(directory, FileName);
        Reload();
    }

    public static void Reload()
    {
        byFight = new();
        try
        {
            if (File.Exists(path))
                byFight = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron leer las muertes");
        }
    }

    public static void Add(string fight, string cause)
    {
        if (!byFight.TryGetValue(fight, out var d)) byFight[fight] = d = new();
        d[cause] = d.GetValueOrDefault(cause) + 1;
        Save();
    }

    public static List<(string Cause, int Count)> Top(string? fight, int max)
    {
        if (fight == null || !byFight.TryGetValue(fight, out var d)) return new();
        return d.OrderByDescending(kv => kv.Value).Take(max).Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public static int Total(string? fight) => fight != null && byFight.TryGetValue(fight, out var d) ? d.Values.Sum() : 0;

    public static void Forget(string fight)
    {
        if (byFight.Remove(fight)) Save();
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(byFight));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron guardar las muertes");
        }
    }
}
