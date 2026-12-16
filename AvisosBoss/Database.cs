using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AvisosBoss;

/// <summary>Descripción de una habilidad (forma o tipo de mecánica).</summary>
public sealed class ShapeEntry
{
    public uint ActionId { get; set; }
    public string ActionName { get; set; } = "";
    public string Text { get; set; } = "";
    public string Note { get; set; } = "";
    public float CastTime { get; set; }
    public string Cat { get; set; } = "aoe";
}

/// <summary>Una versión de una habilidad con varias alternativas (p. ej. HalfFullR / HalfFullL).</summary>
public sealed class VariantEntry
{
    public uint Id { get; set; }
    public string Group { get; set; } = "";
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>Fila para el buscador de la pestaña "Avisos".</summary>
public sealed class BrowseRow
{
    public uint Id;
    public string Encounter = "";
    public string Ability = "";
    public string DefaultText = "";
    public string Cat = "";
    public string Search = "";
}

/// <summary>
/// Bases de datos que vienen dentro del plugin (generadas con tools/*.py a partir de BossMod Reborn).
/// </summary>
public static class Database
{
    public static Dictionary<uint, ShapeEntry> Shapes { get; private set; } = new();
    public static Dictionary<uint, VariantEntry> Variants { get; private set; } = new();
    public static List<BrowseRow> Rows { get; private set; } = new();
    public static string? LoadError { get; private set; }

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static void Load()
    {
        try
        {
            var shapes = Read<List<ShapeEntry>>("AvisosBoss.boss_db.json") ?? new();
            var variants = Read<List<VariantEntry>>("AvisosBoss.variants.json") ?? new();

            Shapes = new(shapes.Count);
            foreach (var s in shapes) Shapes[s.ActionId] = s;
            Variants = new(variants.Count);
            foreach (var v in variants) Variants[v.Id] = v;

            var rows = new List<BrowseRow>(Shapes.Count + Variants.Count);
            foreach (var v in variants)
            {
                var enc = EncounterFromGroup(v.Group);
                rows.Add(MakeRow(v.Id, enc, v.Label, VariantText(v.Label, v.Value), "variant"));
            }
            foreach (var s in shapes)
            {
                if (Variants.ContainsKey(s.ActionId)) continue; // la elección tiene prioridad
                rows.Add(MakeRow(s.ActionId, s.Note, s.ActionName, s.Text, s.Cat));
            }
            rows.Sort((a, b) =>
            {
                var c = string.CompareOrdinal(a.Encounter, b.Encounter);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            Rows = rows;
            Plugin.Log.Information($"[Avisos] {Shapes.Count} habilidades y {Variants.Count} variantes cargadas");
        }
        catch (Exception e)
        {
            LoadError = e.Message;
            Plugin.Log.Error(e, "[Avisos] Error cargando la base de datos");
        }
    }

    public static string VariantText(string label, string value) => $"► {label}: {value.ToUpperInvariant()}";

    private static BrowseRow MakeRow(uint id, string enc, string ability, string text, string cat) => new()
    {
        Id = id,
        Encounter = enc,
        Ability = ability,
        DefaultText = text,
        Cat = cat,
        Search = $"{enc} {ability} {text} {id}".ToLowerInvariant(),
    };

    // "BossMod.Dawntrail.Alliance.A23Kamlanaut.SublimeElements" -> "Dawntrail · Alliance · A23Kamlanaut"
    private static string EncounterFromGroup(string group)
    {
        var parts = group.Split('.');
        var start = parts.Length > 0 && parts[0] == "BossMod" ? 1 : 0;
        var end = parts.Length - 1;
        return end > start ? string.Join(" · ", parts[start..end]) : group;
    }

    private static T? Read<T>(string resource)
    {
        using var stream = typeof(Database).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Falta el recurso {resource}");
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<T>(reader.ReadToEnd(), Options);
    }
}
