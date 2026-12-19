using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Lumina.Excel.Sheets;

namespace AvisosBoss;

/// <summary>
/// Una solución: «si tienes el estado X (y, si se indica, mientras se castea Y) → muestra este texto».
/// Las del plugin vienen de BossMod (traducidas) o están hechas a mano; las tuyas se guardan en la configuración.
/// </summary>
public sealed class Solution
{
    public string Id { get; set; } = "";
    public string Encounter { get; set; } = "";   // combate de BossMod (namespace) en el que vale; vacío = cualquiera
    public uint Zone { get; set; }                  // en las tuyas: zona en la que vale (0 = en cualquier sitio)
    public uint Status { get; set; }                // estado (0 = no hace falta); sobre quién, según Subject
    public int Subject { get; set; }                // 0 = sobre ti, 1 = sobre un enemigo (el boss...), 2 = sobre tu objetivo
    public string Roles { get; set; } = "";          // solo para estos roles: tank, healer, melee, ranged, caster (vacío = todos)
    public int MinStacks { get; set; }
    public uint Cast { get; set; }                  // habilidad que tiene que estar casteándose (0 = no hace falta)
    public uint Marker { get; set; }                // marcador sobre tu cabeza (0 = no hace falta)
    public uint Tether { get; set; }                // tether (unión) contigo (0 = no hace falta)
    public string Text { get; set; } = "";
    public string Source { get; set; } = "";        // BossMod, Manual o Mío
    public bool Enabled { get; set; } = true;       // solo en las tuyas
}

/// <summary>
/// Círculo que cae sobre un jugador marcado y que solo es seguro si dentro hay un número de jugadores que NO sea
/// múltiplo de <see cref="Multiple"/> (Angra Mainyu: Level 100 Flare necesita impares; Level 150 Death, no múltiplo de 3).
/// </summary>
public sealed record CountRule(string Id, string Encounter, uint Marker, float Radius, int Multiple, float Seconds, string Name);

public static class Solutions
{
    public static readonly List<Solution> BuiltIn = new();

    /// <summary>Contadores de gente dentro del círculo (portados de BossMod).</summary>
    public static readonly List<CountRule> CountRules = new()
    {
        new("count:AngraMainyu:flare", "RealmReborn.Alliance.A31AngraMainyu", 44, 12f, 2, 5f, "Level 100 Flare"),
        new("count:AngraMainyu:death", "RealmReborn.Alliance.A31AngraMainyu", 45, 12f, 3, 5f, "Level 150 Death"),
    };
    private static readonly Dictionary<string, uint> zoneOfEncounter = new();

    static Solutions()
    {
        try
        {
            using var s = typeof(Solutions).Assembly.GetManifestResourceStream("AvisosBoss.solutions.json");
            if (s == null) return;
            using var r = new StreamReader(s);
            BuiltIn.AddRange(JsonSerializer.Deserialize<List<Solution>>(r.ReadToEnd()) ?? new());
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "[Avisos] No se pudieron cargar las soluciones");
        }
    }

    /// <summary>Zona (TerritoryType) del combate de BossMod, según su ContentFinderCondition.</summary>
    public static uint ZoneOf(string encounter)
    {
        if (encounter.Length == 0) return 0;
        if (zoneOfEncounter.TryGetValue(encounter, out var z)) return z;
        z = 0;
        if (Extras.Modules.TryGetValue(Database.EncounterFromNamespace(encounter), out var m) && m.Cfc != 0)
        {
            var cfc = Plugin.DataManager.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(m.Cfc);
            if (cfc != null) z = cfc.Value.TerritoryType.RowId;
        }
        zoneOfEncounter[encounter] = z;
        return z;
    }

    /// <summary>Nombre legible del combate («Crystal Tower · Angra Mainyu»...).</summary>
    public static string EncounterLabel(string encounter) =>
        encounter.Length == 0 ? "" : EncounterInfo.Pretty(Database.EncounterFromNamespace(encounter));

    public static string StatusName(uint id) =>
        id == 0 ? "" : Plugin.DataManager.GetExcelSheet<Status>().GetRowOrDefault(id)?.Name.ExtractText() ?? $"#{id}";

    public static string ActionName(uint id) =>
        id == 0 ? "" : Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(id)?.Name.ExtractText() ?? $"#{id}";

    public static bool HasCondition(Solution s) => s.Status != 0 || s.Cast != 0 || s.Marker != 0 || s.Tether != 0;

    /// <summary>Lo que está pasando ahora, para comprobar las soluciones.</summary>
    public sealed class Now
    {
        public uint Zone;
        public string Role = "";
        public readonly Dictionary<uint, int> MyStatuses = new();
        public readonly Dictionary<uint, int> EnemyStatuses = new();
        public readonly Dictionary<uint, int> TargetStatuses = new();
        public readonly HashSet<uint> Casts = new();
        public readonly HashSet<uint> Markers = new();
        public readonly HashSet<uint> Tethers = new();
    }

    public static readonly string[] RoleIds = { "tank", "healer", "melee", "ranged", "caster" };
    public static readonly string[] RoleNames = { "Tanque", "Sanador", "Melé", "Distancia físico", "Mágico" };

    /// <summary>Tu rol: tank, healer, melee, ranged (físico a distancia) o caster.</summary>
    public static string CurrentRole()
    {
        var cj = Plugin.ObjectTable.LocalPlayer?.ClassJob.ValueNullable;
        if (cj == null) return "";
        return cj.Value.Role switch
        {
            1 => "tank",
            2 => "melee",
            4 => "healer",
            3 => cj.Value.Abbreviation.ExtractText() is "BRD" or "MCH" or "DNC" or "ARC" ? "ranged" : "caster",
            _ => "",
        };
    }

    /// <summary>¿Vale esta solución aquí y ahora?</summary>
    public static bool Applies(Solution s, Now now)
    {
        var zone = now.Zone;
        if (s.Roles.Length > 0 && (now.Role.Length == 0 || Array.IndexOf(s.Roles.Split(','), now.Role) < 0)) return false;
        if (s.Text.Length == 0 || !HasCondition(s)) return false;
        var where = s.Zone != 0 ? s.Zone : ZoneOf(s.Encounter);
        if (s.Encounter.Length > 0 || s.Zone != 0)
            if (where == 0 || where != zone) return false;
        if (s.Status != 0)
        {
            var statuses = s.Subject switch { 1 => now.EnemyStatuses, 2 => now.TargetStatuses, _ => now.MyStatuses };
            if (!statuses.TryGetValue(s.Status, out var stacks)) return false;
            if (s.MinStacks > 0 && stacks < s.MinStacks) return false;
        }
        if (s.Cast != 0 && !now.Casts.Contains(s.Cast)) return false;
        if (s.Marker != 0 && !now.Markers.Contains(s.Marker)) return false;
        if (s.Tether != 0 && !now.Tethers.Contains(s.Tether)) return false;
        return true;
    }
}
