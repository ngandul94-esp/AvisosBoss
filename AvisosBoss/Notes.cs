using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>Tus notas por combate («voy al oeste en las torres»...). Salen en la chuleta. Se guardan en notas.json.</summary>
public static class Notes
{
    public const string FileName = "notas.json";
    private static string path = "";
    private static Dictionary<string, string> byFight = new();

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
                byFight = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path, Encoding.UTF8)) ?? new();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron leer las notas");
        }
    }

    public static string Get(string? fight) => fight != null && byFight.TryGetValue(fight, out var n) ? n : "";

    public static bool Has(string? fight) => Get(fight).Trim().Length > 0;

    public static int Count => byFight.Count;

    public static void Set(string fight, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) byFight.Remove(fight);
        else byFight[fight] = text;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(byFight, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron guardar las notas");
        }
    }
}
