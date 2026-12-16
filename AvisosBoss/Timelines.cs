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

    public int Count => timelines.Count;

    /// <summary>Combates con línea de tiempo (clave "Expansión · Tipo · Combate") y su número de pasos con habilidad.</summary>
    public Dictionary<string, int> StepsByEncounter()
    {
        var d = new Dictionary<string, int>();
        foreach (var t in timelines)
        {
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
    }

    /// <summary>
    /// Se llama cuando un enemigo empieza a lanzar una habilidad. Devuelve el siguiente paso con habilidad
    /// y cuántos segundos faltan para él (contados desde el inicio de este casteo), o null.
    /// </summary>
    public (TimelineEvent Next, float In, string Encounter)? OnCast(uint actionId)
    {
        if (!index.TryGetValue(actionId, out var hits)) return null;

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

        var tl = timelines[currentTl];
        var here = tl.Events[best.Value.Ev];
        for (var i = best.Value.Ev + 1; i < tl.Events.Count; ++i)
        {
            var e = tl.Events[i];
            if (e.Aids.Count == 0) continue;            // pasos sin habilidad (resoluciones): no hay casteo que esperar
            if (e.T <= here.T + 0.05f) continue;         // misma mecánica lanzada a la vez
            if (e.Aids.Contains(actionId) && e.T - here.T < 1f) continue;
            return (e, e.T - here.T, tl.Encounter);
        }
        return null;
    }
}
