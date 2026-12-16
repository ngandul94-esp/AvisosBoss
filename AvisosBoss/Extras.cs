using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>
/// Marcadores sobre la cabeza, tethers y estados de los bosses, sacados de BossMod (tools/build_extras.py).
/// </summary>
public static class Extras
{
    private sealed class Entry
    {
        public uint Id { get; set; }
        public string Enc { get; set; } = "";
        public string Text { get; set; } = "";
    }

    private sealed class ExtrasFile
    {
        public List<Entry> Icons { get; set; } = new();
        public List<Entry> Tethers { get; set; } = new();
        public List<Entry> Statuses { get; set; } = new();
        public Dictionary<string, string> GlobalIcons { get; set; } = new();
        public Dictionary<string, string> GlobalTethers { get; set; } = new();
    }

    private static readonly Dictionary<(string, uint), string> IconByEnc = new();
    private static readonly Dictionary<(string, uint), string> TetherByEnc = new();
    private static readonly Dictionary<uint, string> IconGlobal = new();
    private static readonly Dictionary<uint, string> TetherGlobal = new();
    private static readonly Dictionary<uint, string> StatusEncounter = new(); // estado -> primer combate en que aparece

    // Estados demasiado comunes o inofensivos para avisar
    private static readonly HashSet<uint> IgnoredStatuses = new() { 43, 44, 418, 1495, 2911 }; // Debilidad, Al borde de la muerte, Resurrección...

    public static string? LoadError { get; private set; }

    public static void Load()
    {
        try
        {
            using var stream = typeof(Extras).Assembly.GetManifestResourceStream("AvisosBoss.extras.json")
                ?? throw new InvalidOperationException("Falta el recurso extras.json");
            using var reader = new StreamReader(stream);
            var f = JsonSerializer.Deserialize<ExtrasFile>(reader.ReadToEnd(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
            foreach (var e in f.Icons) IconByEnc[(e.Enc, e.Id)] = e.Text;
            foreach (var e in f.Tethers) TetherByEnc[(e.Enc, e.Id)] = e.Text;
            foreach (var (k, v) in f.GlobalIcons) if (uint.TryParse(k, out var id)) IconGlobal[id] = v;
            foreach (var (k, v) in f.GlobalTethers) if (uint.TryParse(k, out var id)) TetherGlobal[id] = v;
            foreach (var e in f.Statuses) StatusEncounter.TryAdd(e.Id, e.Enc);
        }
        catch (Exception e)
        {
            LoadError = e.Message;
            Plugin.Log.Error(e, "[Avisos] Error cargando marcadores y tethers");
        }
    }

    /// <summary>Texto de un marcador: el del combate actual si se sabe; si no, el más habitual.</summary>
    public static string? IconText(uint id, string? encounter)
    {
        if (encounter != null && IconByEnc.TryGetValue((encounter, id), out var t)) return t;
        return IconGlobal.TryGetValue(id, out var g) ? g : null;
    }

    public static string? TetherText(uint id, string? encounter)
    {
        if (encounter != null && TetherByEnc.TryGetValue((encounter, id), out var t)) return t;
        return TetherGlobal.TryGetValue(id, out var g) ? g : null;
    }

    /// <summary>¿Es un estado que ponen los bosses? Devuelve el combate al que pertenece.</summary>
    public static bool IsBossStatus(uint id, out string encounter)
    {
        encounter = "";
        if (IgnoredStatuses.Contains(id)) return false;
        return StatusEncounter.TryGetValue(id, out encounter!);
    }
}
