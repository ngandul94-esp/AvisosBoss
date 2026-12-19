using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>Un paso de la línea de tiempo de un combate.</summary>
public sealed class TimelineEvent
{
    public float T { get; set; }              // segundos desde el inicio del combate
    public List<uint> Aids { get; set; } = new(); // habilidades posibles en este paso (varias = el boss elige)
    public string Name { get; set; } = "";    // nombre de la mecánica (ya en español cuando se puede)
    public float Cast { get; set; }
}

public sealed class Timeline
{
    public string Encounter { get; set; } = "";
    public List<TimelineEvent> Events { get; set; } = new();

    // Solo en las de cactbot: zona (TerritoryType) en la que vale, nombre de la zona y del boss
    public uint Zone { get; set; }
    public string Title { get; set; } = "";
    public string Boss { get; set; } = "";

    public bool FromCactbot => Zone != 0;
}

/// <summary>Lo que va a venir después, para mostrarlo en pantalla.</summary>
public sealed record NextInfo(string Text, DateTime At, string Encounter);

/// <summary>
/// Líneas de tiempo de los combates (sacadas de BossMod con tools/build_timelines.py).
/// Cuando el boss lanza una habilidad, busca en qué punto de la línea de tiempo estamos y qué viene después.
/// </summary>
public sealed class Timelines
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private readonly List<Timeline> timelines = new();
    // habilidad -> (línea de tiempo, paso)
    private readonly Dictionary<uint, List<(int Tl, int Ev)>> index = new();

    private int currentTl = -1;
    private int currentEv = -1;

    // Último punto conocido de la línea de tiempo: en qué paso estamos y cuándo ocurrió
    private int anchorEv = -1;
    private DateTime anchorAt;

    public int Count => timelines.Count;

    /// <summary>Combate (namespace de BossMod o «cactbot:...») de la línea de tiempo que se está siguiendo.</summary>
    public string? CurrentEncounterKey => currentTl >= 0 ? timelines[currentTl].Encounter : null;

    /// <summary>Línea de tiempo de BossMod de un combate de la lista («Dawntrail · Alliance · ...»).</summary>
    public Timeline? FindByKey(string encounterKey)
    {
        foreach (var t in timelines)
            if (!t.FromCactbot && Database.EncounterFromNamespace(t.Encounter) == encounterKey) return t;
        return null;
    }

    /// <summary>Número de tramos (bosses) de cactbot y de zonas distintas.</summary>
    public int CactbotBosses { get; private set; }
    public int CactbotZones { get; private set; }

    /// <summary>¿El combate actual sigue una línea de tiempo de cactbot?</summary>
    public bool CurrentFromCactbot => currentTl >= 0 && timelines[currentTl].FromCactbot;

    // Zonas con línea de tiempo de BossMod: ahí no se usan las de cactbot
    private HashSet<uint>? bossModZones;

    public bool ZoneHasBossMod(uint zone) => BossModZones().Contains(zone);

    private HashSet<uint> BossModZones()
    {
        if (bossModZones != null) return bossModZones;
        bossModZones = new HashSet<uint>();
        try
        {
            var cfcSheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>();
            foreach (var t in timelines)
            {
                if (t.FromCactbot) continue;
                if (!Extras.Modules.TryGetValue(Database.EncounterFromNamespace(t.Encounter), out var m) || m.Cfc == 0) continue;
                var cfc = cfcSheet.GetRowOrDefault(m.Cfc);
                if (cfc != null && cfc.Value.TerritoryType.RowId != 0) bossModZones.Add(cfc.Value.TerritoryType.RowId);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron calcular las zonas de BossMod");
        }
        return bossModZones;
    }

    /// <summary>Zonas de cactbot que se usan de verdad (las que BossMod no tiene).</summary>
    public int UsableCactbotZones()
    {
        var zones = new HashSet<uint>();
        foreach (var t in timelines) if (t.FromCactbot && !BossModZones().Contains(t.Zone)) zones.Add(t.Zone);
        return zones.Count;
    }

    /// <summary>¿Hay línea de tiempo de cactbot para esta zona (y BossMod no tiene)?</summary>
    public bool ZoneHasCactbot(uint zone)
    {
        if (ZoneHasBossMod(zone)) return false;
        foreach (var t in timelines) if (t.Zone == zone) return true;
        return false;
    }

    /// <summary>¿Se puede usar esta línea de tiempo aquí? Las de cactbot, solo en su zona y si BossMod no tiene una.</summary>
    private bool Allowed(int tl, uint zone, bool useCactbot)
    {
        var t = timelines[tl];
        if (!t.FromCactbot) return true;
        return useCactbot && t.Zone == zone && !BossModZones().Contains(zone);
    }

    /// <summary>Combates con línea de tiempo (clave "Expansión · Tipo · Combate") y su número de pasos con habilidad.</summary>
    public Dictionary<string, int> StepsByEncounter()
    {
        var d = new Dictionary<string, int>();
        foreach (var t in timelines)
        {
            if (t.FromCactbot) continue;
            var n = 0;
            foreach (var e in t.Events) if (e.Aids.Count > 0) ++n;
            d[Database.EncounterFromNamespace(t.Encounter)] = n;
        }
        return d;
    }
    public string? LoadError { get; private set; }

    public Timelines()
    {
        try
        {
            using var stream = typeof(Timelines).Assembly.GetManifestResourceStream("AvisosBoss.timelines.json")
                ?? throw new InvalidOperationException("Falta el recurso timelines.json");
            using var reader = new StreamReader(stream);
            timelines.AddRange(JsonSerializer.Deserialize<List<Timeline>>(reader.ReadToEnd(), Options) ?? new());

            // Líneas de tiempo de cactbot (licencia Apache 2.0), convertidas con tools/build_cactbot.py
            using (var cb = typeof(Timelines).Assembly.GetManifestResourceStream("AvisosBoss.cactbot.json"))
            {
                if (cb != null)
                {
                    using var cr = new StreamReader(cb);
                    var list = JsonSerializer.Deserialize<List<Timeline>>(cr.ReadToEnd(), Options) ?? new();
                    timelines.AddRange(list);
                    CactbotBosses = list.Count;
                    var zones = new HashSet<uint>();
                    foreach (var t in list) zones.Add(t.Zone);
                    CactbotZones = zones.Count;
                }
            }
            for (var t = 0; t < timelines.Count; ++t)
            {
                var evs = timelines[t].Events;
                for (var e = 0; e < evs.Count; ++e)
                {
                    foreach (var aid in evs[e].Aids)
                    {
                        if (!index.TryGetValue(aid, out var list)) index[aid] = list = new();
                        list.Add((t, e));
                    }
                }
            }
        }
        catch (Exception e)
        {
            LoadError = e.Message;
            Plugin.Log.Error(e, "[Avisos] Error cargando las líneas de tiempo");
        }
    }

    public void Reset()
    {
        currentTl = -1;
        currentEv = -1;
        anchorEv = -1;
    }

    /// <summary>
    /// Pasos que vienen a continuación, con los segundos que faltan para cada uno (calculados desde el último
    /// casteo reconocido). Sirve para avisar con antelación, por ejemplo de la mitigación.
    /// </summary>
    public IEnumerable<(TimelineEvent Event, int Index, float In)> Upcoming(float maxAhead)
    {
        if (currentTl < 0 || anchorEv < 0) yield break;
        var tl = timelines[currentTl];
        var here = tl.Events[anchorEv];
        var elapsed = (float)(DateTime.Now - anchorAt).TotalSeconds;
        for (var i = anchorEv + 1; i < tl.Events.Count; ++i)
        {
            var e = tl.Events[i];
            var inSecs = e.T - here.T - elapsed;
            if (inSecs > maxAhead) yield break;
            if (inSecs < -1f) continue;
            yield return (e, i, inSecs);
        }
    }

    /// <summary>Identificador del paso (combate + índice), para no avisar dos veces de lo mismo.</summary>
    public string StepKey(int index) => currentTl >= 0 ? $"{currentTl}:{index}" : "";

    /// <summary>
    /// Se llama cuando un enemigo empieza a lanzar una habilidad. Devuelve el siguiente paso con habilidad
    /// y cuántos segundos faltan para él (contados desde el inicio de este casteo), o null.
    /// </summary>
    /// <param name="castRemaining">Segundos que le quedan al casteo actual: los tiempos de la línea son de cuando cae cada habilidad.</param>
    public (TimelineEvent Next, float In, string Encounter)? OnCast(uint actionId, uint zone, bool useCactbot, float castRemaining)
    {
        if (!index.TryGetValue(actionId, out var all)) return null;
        var hits = new List<(int Tl, int Ev)>();
        foreach (var h in all) if (Allowed(h.Tl, zone, useCactbot)) hits.Add(h);
        if (hits.Count == 0) return null;

        // Preferimos el combate en el que ya estábamos y el primer paso a partir de donde íbamos
        (int Tl, int Ev)? best = null;
        foreach (var h in hits)
        {
            if (h.Tl != currentTl) continue;
            if (h.Ev >= currentEv && (best == null || h.Ev < best.Value.Ev)) best = h;
        }
        if (best == null)
        {
            foreach (var h in hits)
                if (h.Tl == currentTl && (best == null || h.Ev < best.Value.Ev)) best = h; // la línea de tiempo vuelve a empezar
        }
        best ??= hits[0];

        currentTl = best.Value.Tl;
        currentEv = best.Value.Ev + 1;
        anchorEv = best.Value.Ev;
        anchorAt = DateTime.Now.AddSeconds(Math.Max(0f, castRemaining));

        var tl = timelines[currentTl];
        var here = tl.Events[best.Value.Ev];
        for (var i = best.Value.Ev + 1; i < tl.Events.Count; ++i)
        {
            var e = tl.Events[i];
            if (e.Aids.Count == 0) continue;            // pasos sin habilidad (resoluciones): no hay casteo que esperar
            if (e.T <= here.T + 0.05f) continue;         // misma mecánica lanzada a la vez
            if (e.Aids.Contains(actionId) && e.T - here.T < 1f) continue;
            return (e, e.T - here.T + Math.Max(0f, castRemaining), tl.Encounter);
        }
        return null;
    }
}
