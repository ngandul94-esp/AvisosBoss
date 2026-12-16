using System;
using System.Collections.Generic;
using Lumina.Excel.Sheets;
using LuminaStatus = Lumina.Excel.Sheets.Status;

namespace AvisosBoss;

/// <summary>Resumen de un combate para la pestaña "Combates".</summary>
public sealed class EncounterInfo
{
    public string Key = "";            // "Dawntrail · Alliance · A23Kamlanaut"
    public string Expansion = "";
    public string Category = "";
    public string? Group;              // mazmorras con varios bosses: el nombre de la mazmorra
    public string Duty = "";           // nombre del contenido en el juego
    public string Boss = "";           // nombre del boss en el juego
    public int Abilities;              // habilidades descritas
    public int Sequences;              // habilidades que encadenan golpes (→, ×N)
    public int TimelineSteps;          // 0 = sin línea de tiempo de BossMod
    public readonly List<string> Choices = new();     // "► Half Full: DERECHA / IZQUIERDA"
    public readonly List<string> SequenceExamples = new();
    public List<string> Markers = new();
    public List<string> Tethers = new();
    public List<uint> Debuffs = new();
    public string Search = "";

    public string Title => Boss.Length > 0 && Duty.Length > 0 && !Duty.Contains(Boss, StringComparison.OrdinalIgnoreCase)
        ? $"{Duty} — {Boss}"
        : Boss.Length > 0 ? Boss : Duty.Length > 0 ? Duty : Pretty(Key);

    public static string Pretty(string key)
    {
        var parts = key.Split(" · ");
        var last = parts[^1];
        // "A23Kamlanaut" -> "Kamlanaut"; "Ex2ZoraalJa" -> "Zoraal Ja"
        last = System.Text.RegularExpressions.Regex.Replace(last, @"^[A-Z]{1,4}\d+[A-Z]?(?=[A-Z])", "");
        return System.Text.RegularExpressions.Regex.Replace(last, "(?<=[a-z])(?=[A-Z])", " ");
    }
}

/// <summary>Agrupa todos los combates por expansión y tipo de contenido, como hace BossMod.</summary>
public static class EncounterCatalog
{
    public static readonly (string Id, string Name)[] Expansions =
    {
        ("Dawntrail", "Dawntrail"), ("Endwalker", "Endwalker"), ("Shadowbringers", "Shadowbringers"),
        ("Stormblood", "Stormblood"), ("Heavensward", "Heavensward"), ("RealmReborn", "A Realm Reborn"), ("Global", "Otros"),
    };

    private static readonly Dictionary<string, string> CategoryNames = new()
    {
        ["Dungeon"] = "Mazmorras", ["Trial"] = "Trials", ["Extreme"] = "Extremes", ["Raid"] = "Raids",
        ["Savage"] = "Savage", ["Ultimate"] = "Ultimates", ["Alliance"] = "Alianzas", ["Unreal"] = "Unreal",
        ["Criterion"] = "Criterion", ["VariantCriterion"] = "Variant y Criterion", ["Chaotic"] = "Chaotic",
        ["Foray"] = "Exploración (Eureka, Bozja, Occult...)", ["Hunt"] = "Cacerías", ["DeepDungeon"] = "Mazmorras profundas",
        ["TreasureHunt"] = "Mapas del tesoro", ["Quest"] = "Misiones", ["FATE"] = "FATEs", ["Quantum"] = "Quantum",
        ["MaskedCarnivale"] = "Masked Carnivale", ["PVP"] = "PvP", ["Event"] = "Eventos",
    };

    private static List<EncounterInfo>? all;

    public static string CategoryName(string id) => CategoryNames.TryGetValue(id, out var n) ? n : id;

    public static List<EncounterInfo> All(CastWatcher watcher)
    {
        if (all != null) return all;
        var byKey = new Dictionary<string, EncounterInfo>();
        EncounterInfo Get(string key)
        {
            if (!byKey.TryGetValue(key, out var e)) byKey[key] = e = Create(key);
            return e;
        }

        foreach (var r in Database.Rows)
        {
            if (r.Encounter.Length == 0) continue;
            var e = Get(r.Encounter);
            if (r.Cat == "variant") continue;
            e.Abilities++;
            if (r.DefaultText.Contains('→') || r.DefaultText.Contains('×'))
            {
                e.Sequences++;
                if (e.SequenceExamples.Count < 5) e.SequenceExamples.Add($"{r.Ability}: {r.DefaultText}");
            }
        }

        // Mecánicas con elección: una línea por grupo con todas sus opciones
        var groups = new Dictionary<string, (EncounterInfo E, string Label, List<string> Values)>();
        foreach (var v in Database.Variants.Values)
        {
            if (!groups.TryGetValue(v.Group, out var g))
            {
                g = (Get(Database.EncounterFromGroup(v.Group)), Database.GameLabel(v), new List<string>());
                groups[v.Group] = g;
            }
            var val = v.Value.ToUpperInvariant();
            if (!g.Values.Contains(val)) g.Values.Add(val);
        }
        foreach (var g in groups.Values) g.E.Choices.Add($"► {g.Label}: {string.Join(" / ", g.Values)}");

        foreach (var (key, steps) in watcher.Timelines.StepsByEncounter()) Get(key).TimelineSteps = steps;
        foreach (var (key, list) in Extras.IconsOf) Get(key).Markers = list;
        foreach (var (key, list) in Extras.TethersOf) Get(key).Tethers = list;
        foreach (var (key, list) in Extras.StatusesOf) Get(key).Debuffs = list;
        foreach (var key in Extras.Modules.Keys) Get(key);

        var result = new List<EncounterInfo>();
        foreach (var e in byKey.Values)
        {
            // Solo combates con algo que avisar
            if (e.Abilities == 0 && e.Choices.Count == 0 && e.Markers.Count == 0 && e.Tethers.Count == 0) continue;
            e.Search = $"{e.Key} {e.Duty} {e.Boss}".ToLowerInvariant();
            result.Add(e);
        }
        result.Sort((a, b) =>
        {
            var c = ExpansionOrder(a.Expansion).CompareTo(ExpansionOrder(b.Expansion));
            if (c != 0) return c;
            c = string.CompareOrdinal(CategoryName(a.Category), CategoryName(b.Category));
            if (c != 0) return c;
            c = string.Compare(a.Group ?? "", b.Group ?? "", StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        });
        all = result;
        return all;
    }

    public static int ExpansionOrder(string id)
    {
        for (var i = 0; i < Expansions.Length; ++i) if (Expansions[i].Id == id) return i;
        return Expansions.Length;
    }

    public static string ExpansionName(string id)
    {
        foreach (var (eid, name) in Expansions) if (eid == id) return name;
        return id;
    }

    private static EncounterInfo Create(string key)
    {
        var parts = key.Split(" · ");
        var e = new EncounterInfo
        {
            Key = key,
            Expansion = parts.Length > 0 ? parts[0] : "",
            Category = parts.Length > 1 ? parts[1] : "",
            Group = parts.Length >= 4 ? EncounterInfo.Pretty(string.Join(" · ", parts[..3])) : null,
        };
        if (Extras.Modules.TryGetValue(key, out var m))
        {
            try
            {
                if (m.Cfc != 0)
                {
                    var cfc = Plugin.DataManager.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(m.Cfc);
                    e.Duty = Capitalize(cfc?.Name.ExtractText() ?? "");
                }
                if (m.NameId != 0)
                {
                    var npc = Plugin.DataManager.GetExcelSheet<BNpcName>().GetRowOrDefault(m.NameId);
                    e.Boss = Capitalize(npc?.Singular.ExtractText() ?? "");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Debug(ex, $"[Avisos] Sin nombre para {key}");
            }
        }
        if (e.Group != null && e.Duty.Length > 0) e.Group = e.Duty;
        return e;
    }

    public static string StatusName(uint id)
    {
        var row = Plugin.DataManager.GetExcelSheet<LuminaStatus>().GetRowOrDefault(id);
        var n = row?.Name.ExtractText();
        return string.IsNullOrWhiteSpace(n) ? $"#{id}" : n;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
