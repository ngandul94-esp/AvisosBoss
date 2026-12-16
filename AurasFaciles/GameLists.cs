using System;
using System.Collections.Generic;
using System.Reflection;
using Dalamud.Game.ClientState.Objects.Types;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;
using LuminaStatus = Lumina.Excel.Sheets.Status;

namespace AurasFaciles;

/// <summary>Algo que se puede elegir en el asistente (una habilidad o un estado), con su icono.</summary>
public sealed record Pickable(uint Id, string Name, uint IconId, string Extra);

/// <summary>Listas para el asistente: habilidades del job, estados actuales, búsquedas.</summary>
public static class GameLists
{
    private static readonly Dictionary<uint, List<Pickable>> JobActions = new();
    private static List<Pickable>? allStatuses;
    private static List<Pickable>? allActions;
    private static List<Pickable>? enemyActions;

    // Estados vistos recientemente sobre ti o puestos por ti en tus objetivos
    public static readonly List<uint> RecentOnMe = new();
    public static readonly List<uint> RecentOnTarget = new();

    public static string JobName(uint jobId)
    {
        if (jobId == 0) return "Todos los jobs";
        var row = Plugin.DataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(jobId);
        return row?.Abbreviation.ExtractText() ?? $"Job {jobId}";
    }

    /// <summary>Habilidades que puede usar el job (incluidas las de rol).</summary>
    public static List<Pickable> ActionsForJob(uint jobId)
    {
        if (JobActions.TryGetValue(jobId, out var cached)) return cached;
        var list = new List<Pickable>();
        var job = Plugin.DataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(jobId);
        if (job != null)
        {
            var abbr = job.Value.Abbreviation.ExtractText();
            var parent = job.Value.ClassJobParent.ValueNullable?.Abbreviation.ExtractText() ?? "";
            var propJob = typeof(ClassJobCategory).GetProperty(abbr, BindingFlags.Public | BindingFlags.Instance);
            var propParent = parent.Length > 0 && parent != abbr ? typeof(ClassJobCategory).GetProperty(parent, BindingFlags.Public | BindingFlags.Instance) : null;

            foreach (var a in Plugin.DataManager.GetExcelSheet<LuminaAction>())
            {
                if (!a.IsPlayerAction || a.IsPvP || a.Icon == 0) continue;
                var name = a.Name.ExtractText();
                if (string.IsNullOrWhiteSpace(name)) continue;
                // Habilidades de la clase/job (o de su clase base) y, si se puede leer la categoría, las de rol
                var ok = a.ClassJob.RowId == jobId || (job.Value.ClassJobParent.RowId != 0 && a.ClassJob.RowId == job.Value.ClassJobParent.RowId);
                var cat = a.ClassJobCategory.ValueNullable;
                if (!ok && cat != null)
                {
                    object boxed = cat.Value;
                    ok = (propJob?.GetValue(boxed) as bool? ?? false) || (propParent?.GetValue(boxed) as bool? ?? false);
                }
                if (!ok) continue;
                var lvl = a.ClassJobLevel;
                list.Add(new Pickable(a.RowId, name, a.Icon, lvl > 0 ? $"nivel {lvl}" : ""));
            }
            list.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
        }
        JobActions[jobId] = list;
        return list;
    }

    public static List<Pickable> AllActions()
    {
        if (allActions != null) return allActions;
        allActions = new();
        foreach (var a in Plugin.DataManager.GetExcelSheet<LuminaAction>())
        {
            if (!a.IsPlayerAction || a.IsPvP || a.Icon == 0) continue;
            var name = a.Name.ExtractText();
            if (!string.IsNullOrWhiteSpace(name)) allActions.Add(new Pickable(a.RowId, name, a.Icon, $"#{a.RowId}"));
        }
        return allActions;
    }

    /// <summary>Habilidades de enemigos (para buscar por nombre una que no se haya visto aún).</summary>
    public static List<Pickable> AllEnemyActions()
    {
        if (enemyActions != null) return enemyActions;
        enemyActions = new();
        foreach (var a in Plugin.DataManager.GetExcelSheet<LuminaAction>())
        {
            if (a.IsPlayerAction || a.IsPvP) continue;
            var name = a.Name.ExtractText();
            if (!string.IsNullOrWhiteSpace(name)) enemyActions.Add(new Pickable(a.RowId, name, a.Icon, $"#{a.RowId}"));
        }
        return enemyActions;
    }

    public static List<Pickable> AllStatuses()
    {
        if (allStatuses != null) return allStatuses;
        allStatuses = new();
        foreach (var st in Plugin.DataManager.GetExcelSheet<LuminaStatus>())
        {
            var name = st.Name.ExtractText();
            if (string.IsNullOrWhiteSpace(name) || st.Icon == 0) continue;
            allStatuses.Add(new Pickable(st.RowId, name, st.Icon, st.StatusCategory == 2 ? "debuff" : "buff"));
        }
        return allStatuses;
    }

    public static Pickable? Status(uint id)
    {
        var st = Plugin.DataManager.GetExcelSheet<LuminaStatus>().GetRowOrDefault(id);
        if (st == null) return null;
        return new Pickable(id, st.Value.Name.ExtractText(), st.Value.Icon, st.Value.StatusCategory == 2 ? "debuff" : "buff");
    }

    public static Pickable? Action(uint id)
    {
        var a = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(id);
        if (a == null) return null;
        return new Pickable(id, a.Value.Name.ExtractText(), a.Value.Icon, "");
    }

    /// <summary>Estados que tienes ahora mismo.</summary>
    public static List<Pickable> CurrentOnMe()
    {
        var list = new List<Pickable>();
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return list;
        foreach (var st in me.StatusList)
            if (st.StatusId != 0 && Status(st.StatusId) is { } p && p.Name.Length > 0) list.Add(p);
        return list;
    }

    /// <summary>Estados que has puesto tú en tu objetivo actual.</summary>
    public static List<Pickable> CurrentOnTarget()
    {
        var list = new List<Pickable>();
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null || Plugin.TargetManager.Target is not IBattleChara t) return list;
        foreach (var st in t.StatusList)
            if (st.StatusId != 0 && st.SourceId == me.EntityId && Status(st.StatusId) is { } p && p.Name.Length > 0) list.Add(p);
        return list;
    }

    /// <summary>Se llama de vez en cuando para recordar los estados vistos (para la lista "Recientes").</summary>
    public static void TrackRecent()
    {
        foreach (var p in CurrentOnMe()) Remember(RecentOnMe, p.Id);
        foreach (var p in CurrentOnTarget()) Remember(RecentOnTarget, p.Id);
    }

    private static void Remember(List<uint> list, uint id)
    {
        list.Remove(id);
        list.Insert(0, id);
        if (list.Count > 40) list.RemoveAt(list.Count - 1);
    }
}
