using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;

namespace AvisosBoss;

/// <summary>
/// Cambios de fase por vida del boss. BossMod casi nunca guarda estos porcentajes, así que el plugin los aprende de
/// tus intentos (cuando el boss se vuelve inatacable a mitad de pelea, eso suele ser un cambio de fase) y también
/// puedes escribirlos tú en la chuleta. Avisa al acercarse: «Cambio de fase al 65 % · queda 3 %».
/// Se guarda en fases.json por zona y boss.
/// </summary>
public static class Phases
{
    public const string FileName = "fases.json";

    public sealed class Point
    {
        public float Pct { get; set; }
        public int Seen { get; set; }
        public bool Manual { get; set; }
    }

    public sealed class BossPhases
    {
        public string Name { get; set; } = "";
        public List<Point> Points { get; set; } = new();
    }

    private static string path = "";
    private static Dictionary<string, BossPhases> data = new();

    // Seguimiento durante el combate
    private static uint trackedId;
    private static bool trackedTargetable;
    private static float trackedPct = 100f;
    private static readonly HashSet<float> warnedCrossed = new();
    private static DateTime crossedAt = DateTime.MinValue;
    private static float crossedPct;

    public static void Init(string directory)
    {
        path = Path.Combine(directory, FileName);
        Reload();
    }

    public static void Reload()
    {
        data = new();
        try
        {
            if (File.Exists(path)) data = JsonSerializer.Deserialize<Dictionary<string, BossPhases>>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron leer las fases");
        }
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(data));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "[Avisos] No se pudieron guardar las fases");
        }
    }

    public static string Key(uint zone, uint nameId) => $"{zone}:{nameId}";

    /// <summary>Clave del boss de un combate de la lista (zona + nombre), si BossMod la conoce.</summary>
    public static string? KeyForEncounter(string encounterKey)
    {
        if (!Extras.Modules.TryGetValue(encounterKey, out var m) || m.NameId == 0 || m.Cfc == 0) return null;
        var cfc = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>().GetRowOrDefault(m.Cfc);
        if (cfc == null || cfc.Value.TerritoryType.RowId == 0) return null;
        return Key(cfc.Value.TerritoryType.RowId, m.NameId);
    }

    public static List<Point> PointsFor(string? key) =>
        key != null && data.TryGetValue(key, out var b) ? b.Points.OrderByDescending(p => p.Pct).ToList() : new();

    /// <summary>Añade un punto (si ya hay uno a menos de 3 %, lo junta).</summary>
    public static void Add(string key, string name, float pct, bool manual)
    {
        pct = MathF.Round(Math.Clamp(pct, 1f, 99f), 1);
        if (!data.TryGetValue(key, out var b)) data[key] = b = new BossPhases();
        if (name.Length > 0) b.Name = name;
        var near = b.Points.FirstOrDefault(p => MathF.Abs(p.Pct - pct) < 3f);
        if (near != null)
        {
            if (manual) { near.Pct = pct; near.Manual = true; }
            else if (!near.Manual) near.Pct = MathF.Round((near.Pct * near.Seen + pct) / (near.Seen + 1), 1);
            near.Seen++;
        }
        else b.Points.Add(new Point { Pct = pct, Seen = 1, Manual = manual });
        Save();
    }

    public static void Remove(string key, Point p)
    {
        if (data.TryGetValue(key, out var b) && b.Points.Remove(p)) Save();
    }

    /// <summary>
    /// Llamar cada frame en combate. Sigue al boss (el enemigo con más vida máxima), aprende cuándo se vuelve
    /// inatacable y devuelve el aviso que toca mostrar, si hay alguno.
    /// </summary>
    public static (string Text, bool Crossed, float Remaining)? Update(bool inCombat, float leadPct)
    {
        if (!inCombat)
        {
            trackedId = 0;
            warnedCrossed.Clear();
            return null;
        }

        IBattleNpc? boss = null;
        foreach (var o in Plugin.ObjectTable)
            if (o is IBattleNpc npc && npc.BattleNpcKind == BattleNpcSubKind.Combatant && npc.MaxHp > 0 && npc.NameId != 0
                && (boss == null || npc.MaxHp > boss.MaxHp))
                boss = npc;
        var me = Plugin.ObjectTable.LocalPlayer;
        if (boss == null || me == null || boss.MaxHp < me.MaxHp * 12) return null;

        var zone = Plugin.ClientState.TerritoryType;
        var key = Key(zone, boss.NameId);
        var pct = boss.CurrentHp * 100f / boss.MaxHp;

        if (boss.EntityId != trackedId)
        {
            trackedId = boss.EntityId;
            trackedTargetable = boss.IsTargetable;
            trackedPct = pct;
        }
        else
        {
            // Se ha vuelto inatacable con vida a mitad de pelea: cambio de fase
            if (trackedTargetable && !boss.IsTargetable && boss.CurrentHp > 0 && trackedPct is > 2f and < 98f)
            {
                Add(key, boss.Name.TextValue, trackedPct, false);
                Diagnostics.Add($"FASE aprendida: {boss.Name.TextValue} al {trackedPct:0.0} %");
            }
            trackedTargetable = boss.IsTargetable;
            if (boss.IsTargetable) trackedPct = pct;
        }

        if (!boss.IsTargetable) return null;
        var now = DateTime.Now;
        foreach (var p in PointsFor(key))
        {
            if (pct <= p.Pct && warnedCrossed.Add(p.Pct))
            {
                crossedAt = now;
                crossedPct = p.Pct;
            }
            if (pct > p.Pct && pct - p.Pct <= leadPct)
                return ($"Cambio de fase al {p.Pct:0} % · queda {pct - p.Pct:0.0} %", false, 0);
        }
        if ((now - crossedAt).TotalSeconds < 3)
            return ($"¡Cambio de fase! ({crossedPct:0} %)", true, (float)(3 - (now - crossedAt).TotalSeconds));
        return null;
    }
}
