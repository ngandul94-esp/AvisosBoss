using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.Types;

namespace AvisosBoss;

/// <summary>
/// Líneas de tiempo aprendidas, para los combates en los que BossMod no trae una.
///
/// Cada combate se graba entero (también lo que lanzan los actores invisibles que acompañan al boss) y, al acabar,
/// se guarda a nombre del boss principal de ese combate: el que reconoce BossMod o, si no, un enemigo con mucha más
/// vida que tú. Los combates contra enemigos normales se descartan.
///
/// Se guardan varios intentos por boss. "Siguiente" solo se avisa cuando al menos 2 intentos coinciden; si en ese
/// punto el boss ha hecho cosas distintas, se avisa de las opciones («A o B»).
/// Se guarda en lineas_aprendidas_v2.json, en la carpeta de configuración del plugin.
/// </summary>
public sealed class LearnedTimelines
{
    public const string FileName = "lineas_aprendidas_v2.json";

    public sealed class Step
    {
        public float T { get; set; }
        public uint Aid { get; set; }
    }

    public sealed class BossLine
    {
        public string Name { get; set; } = "";
        public uint Territory { get; set; }
        public List<List<Step>> Attempts { get; set; } = new();
        public DateTime Updated { get; set; }
    }

    public readonly record struct Prediction(List<uint> Aids, float In, int Agree, int Seen);

    private const int MinSteps = 4;       // intento con menos casteos: no se guarda
    private const int MaxAttempts = 6;    // intentos guardados por boss
    private const float BossHpFactor = 12f; // "boss" sin datos de BossMod: al menos 12 veces tu vida máxima

    private readonly string path;
    private readonly Dictionary<string, BossLine> lines = new(); // clave: "zona:nombre del boss"
    private static HashSet<uint>? knownBosses;

    // Intento actual
    private List<Step>? recording;
    private DateTime recordStart;
    private DateTime lastCombat;
    private string zone = "";
    private uint bossNameId;
    private uint bossMaxHp;
    private string bossName = "";
    private readonly Dictionary<int, int> pointers = new(); // posición dentro de cada intento guardado

    public int Count => lines.Count;
    public IReadOnlyDictionary<string, BossLine> Lines => lines;

    /// <summary>Boss del combate actual, si ya se ha reconocido (para la interfaz).</summary>
    public string? CurrentKey => recording != null && bossNameId != 0 ? Key(zone, bossNameId) : null;

    public LearnedTimelines(string directory)
    {
        path = Path.Combine(directory, FileName);
        // El formato antiguo (por zona) se descarta: mezclaba bosses con enemigos normales
        try
        {
            var old = Path.Combine(directory, "lineas_aprendidas.json");
            if (File.Exists(old)) File.Delete(old);
        }
        catch
        {
            // da igual
        }
        Reload();
    }

    private static string Key(string zone, uint nameId) => $"{zone}:{nameId}";

    /// <summary>Vuelve a leer el archivo (por ejemplo, después de importar opciones).</summary>
    public void Reload()
    {
        lines.Clear();
        pointers.Clear();
        try
        {
            if (!File.Exists(path)) return;
            var data = JsonSerializer.Deserialize<Dictionary<string, BossLine>>(File.ReadAllText(path));
            if (data != null) foreach (var (k, v) in data) lines[k] = v;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron leer las líneas de tiempo aprendidas");
        }
    }

    public void Forget(string key)
    {
        if (lines.Remove(key)) Save();
    }

    public void ForgetAll()
    {
        lines.Clear();
        Save();
    }

    private static bool IsKnownBoss(uint nameId)
    {
        if (knownBosses == null)
        {
            knownBosses = new HashSet<uint>();
            foreach (var m in Extras.Modules.Values) if (m.NameId != 0) knownBosses.Add(m.NameId);
        }
        return knownBosses.Contains(nameId);
    }

    /// <summary>¿Este enemigo puede ser el boss del combate?</summary>
    private static bool LooksLikeBoss(IBattleNpc npc)
    {
        if (npc.NameId == 0 || !npc.IsTargetable) return false;
        if (IsKnownBoss(npc.NameId)) return true;
        var me = Plugin.ObjectTable.LocalPlayer;
        return me != null && me.MaxHp > 0 && npc.MaxHp >= me.MaxHp * BossHpFactor;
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
            Finish();
            recording = null;
        }
    }

    private void Finish()
    {
        if (recording == null || bossNameId == 0 || recording.Count < MinSteps) return;
        var key = Key(zone, bossNameId);
        if (!lines.TryGetValue(key, out var line))
            lines[key] = line = new BossLine { Territory = uint.TryParse(zone, out var z) ? z : 0 };
        line.Name = bossName;
        line.Attempts.Add(recording);
        // Se quedan los intentos más largos (los wipes rápidos aportan poco)
        if (line.Attempts.Count > MaxAttempts)
            line.Attempts = line.Attempts.OrderByDescending(a => a.Count == 0 ? 0 : a[^1].T).Take(MaxAttempts).ToList();
        line.Updated = DateTime.Now;
        Save();
        Plugin.Log.Information($"[Avisos] Línea aprendida para {bossName}: {line.Attempts.Count} intentos");
        Diagnostics.Add($"APRENDIDA: intento de {recording.Count} casteos guardado para {bossName} ({line.Attempts.Count} intentos)");
    }

    /// <summary>
    /// Un enemigo empieza a castear. Graba el paso y, si ya hay intentos guardados de este boss,
    /// devuelve qué viene después y cuántos segundos faltan.
    /// </summary>
    public Prediction? OnCast(string currentZone, IBattleNpc caster, uint aid, bool inCombat)
    {
        if (!inCombat) return null;
        var now = DateTime.Now;

        if (recording == null || currentZone != zone)
        {
            zone = currentZone;
            recording = new List<Step>();
            recordStart = now;
            bossNameId = 0;
            bossMaxHp = 0;
            bossName = "";
            pointers.Clear();
        }

        // Boss del combate: el candidato con más vida
        if (LooksLikeBoss(caster) && caster.MaxHp > bossMaxHp)
        {
            if (bossNameId != caster.NameId) pointers.Clear();
            bossNameId = caster.NameId;
            bossMaxHp = caster.MaxHp;
            bossName = caster.Name.TextValue;
        }

        var t = (float)(now - recordStart).TotalSeconds;
        // Varios enemigos lanzando lo mismo a la vez cuentan como un solo paso
        if (recording.Count == 0 || recording[^1].Aid != aid || t - recording[^1].T > 1.5f)
            recording.Add(new Step { T = t, Aid = aid });
        else
            return null;

        if (bossNameId == 0 || !lines.TryGetValue(Key(zone, bossNameId), out var line)) return null;

        // En cada intento guardado: dónde está este casteo y qué vino después
        var next = new List<(uint Aid, float In)>();
        var seen = 0;
        for (var a = 0; a < line.Attempts.Count; ++a)
        {
            var steps = line.Attempts[a];
            pointers.TryGetValue(a, out var from);
            var idx = -1;
            for (var i = from; i < steps.Count; ++i) if (steps[i].Aid == aid) { idx = i; break; }
            if (idx < 0) continue;
            pointers[a] = idx + 1;
            seen++;
            for (var j = idx + 1; j < steps.Count; ++j)
            {
                if (steps[j].Aid == aid && steps[j].T - steps[idx].T < 1.5f) continue;
                next.Add((steps[j].Aid, steps[j].T - steps[idx].T));
                break;
            }
        }
        if (seen < 2 || next.Count < 2) return null;

        var groups = next.GroupBy(n => n.Aid).OrderByDescending(g => g.Count()).ToList();
        var top = groups[0];
        if (groups.Count == 1)
            return new Prediction(new List<uint> { top.Key }, Median(top.Select(g => g.In)), top.Count(), seen);

        // Ha variado: las dos opciones más habituales
        var aids = groups.Take(2).Select(g => g.Key).ToList();
        var times = groups.Take(2).SelectMany(g => g.Select(x => x.In));
        return new Prediction(aids, Median(times), top.Count(), seen);
    }

    private static float Median(IEnumerable<float> values)
    {
        var v = values.OrderBy(x => x).ToList();
        return v.Count == 0 ? 0 : v[v.Count / 2];
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(lines));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron guardar las líneas de tiempo aprendidas");
        }
    }
}
