using System;
using System.Collections.Generic;
using Dalamud.Interface.Utility;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

/// <summary>Chuleta del combate actual: lo que tiene de especial, para tenerlo a mano durante el pull.</summary>
public sealed class CheatSheetWindow : Window
{
    private readonly Plugin plugin;
    public string? Encounter;      // si es null, se usa el combate actual

    public CheatSheetWindow(Plugin plugin) : base("Chuleta del combate##chuleta", ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        Size = new Vector2(420, 360);
        SizeCondition = ImGuiCond.FirstUseEver;
        BgAlpha = 0.85f;
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;
        var key = Encounter ?? plugin.Watcher.CurrentEncounter;
        if (key == null)
        {
            ImGui.TextWrapped("Todavía no sé en qué combate estás. La chuleta se rellenará en cuanto el boss lance su primera habilidad conocida.");
            return;
        }

        EncounterInfo? info = null;
        foreach (var e in EncounterCatalog.All(plugin.Watcher)) if (e.Key == key) { info = e; break; }
        if (info == null)
        {
            ImGui.TextWrapped($"No hay datos de este combate ({key}).");
            return;
        }

        ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), info.Title);
        ImGui.TextDisabled($"{EncounterCatalog.ExpansionName(info.Expansion)} · {EncounterCatalog.CategoryName(info.Category)}");
        ImGui.Separator();
        DrawDetails(info, cfg);

        ImGui.Spacing();
        var auto = cfg.CheatSheetAuto;
        if (ImGui.Checkbox("Abrirla sola al empezar un combate conocido", ref auto)) { cfg.CheatSheetAuto = auto; cfg.Save(); }
    }

    /// <summary>Lo especial de un combate (se usa aquí y en la pestaña Combates).</summary>
    private static string? editingKey;
    private static string editingText = "";

    /// <summary>Tus notas del combate: se ven arriba y se editan con el botón (o directamente en el recuadro).</summary>
    private static void DrawNotes(EncounterInfo e)
    {
        var note = Notes.Get(e.Key);
        if (editingKey == e.Key)
        {
            ImGui.TextColored(new Vector4(0.6f, 0.85f, 1f, 1f), "Mis notas:");
            var size = new Vector2(-1, 5 * ImGui.GetTextLineHeightWithSpacing());
            ImGui.InputTextMultiline("##notas", ref editingText, 4000, size);
            if (ImGui.SmallButton("Guardar"))
            {
                Notes.Set(e.Key, editingText);
                editingKey = null;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Cancelar")) editingKey = null;
        }
        else if (note.Trim().Length > 0)
        {
            ImGui.TextColored(new Vector4(0.6f, 0.85f, 1f, 1f), "Mis notas:");
            ImGui.SameLine();
            if (ImGui.SmallButton("Editar##notas")) { editingKey = e.Key; editingText = note; }
            using (ImRaii.PushIndent(14f, true))
            {
                ImGui.PushTextWrapPos();
                ImGui.TextUnformatted(note);
                ImGui.PopTextWrapPos();
            }
        }
        else if (ImGui.SmallButton("Escribir mis notas de este combate"))
        {
            editingKey = e.Key;
            editingText = "";
        }
        ImGui.Separator();
    }

    /// <summary>Plan de mitigación: qué habilidad tuya usar en cada raidwide y tankbuster de la línea de tiempo.</summary>
    private static void DrawPlan(EncounterInfo e, Configuration cfg)
    {
        var plugin = Plugin.Instance;
        var tl = plugin.Watcher.Timelines.FindByKey(e.Key);
        if (tl == null) return;
        var job = MitigationPlan.CurrentJob;
        using var node = ImRaii.TreeNode($"Mi plan de mitigación{(job.Length > 0 ? $" ({job})" : "")}###plan");
        if (!node) return;
        if (job.Length == 0 || !MitigationPlan.Actions.TryGetValue(job, out var actions))
        {
            ImGui.TextDisabled("Entra con un job de combate para preparar tu plan (se guarda uno por job).");
            return;
        }
        ImGui.TextDisabled($"Elige qué usar en cada golpe fuerte. Te avisará {cfg.PlanLead:0} s antes: «¡Usa ...!».");
        var changed = false;
        var shown = 0;
        var scale = ImGuiHelpers.GlobalScale;
        for (var i = 0; i < tl.Events.Count; ++i)
        {
            var ev = tl.Events[i];
            Resolved? info = null;
            foreach (var aid in ev.Aids)
            {
                info = plugin.Watcher.Resolve(aid, ignoreFilters: true);
                if (info != null) break;
            }
            if (info == null || info.Cat is not ("raidwide" or "tank")) continue;
            shown++;
            using var id = ImRaii.PushId(i);
            var key = MitigationPlan.Key(tl.Encounter, i, job);
            cfg.MitigationPlan.TryGetValue(key, out var current);
            ImGui.TextUnformatted($"{(int)(ev.T / 60)}:{(int)(ev.T % 60):00}");
            ImGui.SameLine(55 * scale);
            ImGui.SetNextItemWidth(170 * scale);
            using (var combo = ImRaii.Combo("##act", current == 0 ? "—" : Solutions.ActionName(current)))
            {
                if (combo)
                {
                    if (ImGui.Selectable("— (nada)", current == 0)) { cfg.MitigationPlan.Remove(key); changed = true; }
                    foreach (var a in actions)
                        if (ImGui.Selectable(Solutions.ActionName(a), a == current)) { cfg.MitigationPlan[key] = a; changed = true; }
                }
            }
            ImGui.SameLine();
            ImGui.TextColored(cfg.Category(info.Cat).Color, plugin.Watcher.DescribeEvent(ev));
        }
        if (shown == 0) ImGui.TextDisabled("En esta línea de tiempo no hay raidwides ni tankbusters reconocidos.");
        if (changed) cfg.Save();
    }

    private static string phaseInput = "";

    /// <summary>Cambios de fase por vida del boss: aprendidos de tus intentos o escritos por ti.</summary>
    private static void DrawPhases(EncounterInfo e)
    {
        var key = Phases.KeyForEncounter(e.Key);
        if (key == null) return;
        var points = Phases.PointsFor(key);
        using var node = ImRaii.TreeNode($"Cambios de fase por vida ({points.Count})###phases");
        if (!node) return;
        ImGui.TextDisabled("Se aprenden solos cuando el boss se vuelve inatacable a mitad de pelea; también puedes añadirlos tú.");
        Phases.Point? remove = null;
        foreach (var p in points)
        {
            using var id = ImRaii.PushId($"{p.Pct}");
            ImGui.BulletText($"{p.Pct:0.#} %  ({(p.Manual ? "escrito por ti" : $"aprendido, visto {p.Seen} {(p.Seen == 1 ? "vez" : "veces")}")})");
            ImGui.SameLine();
            if (ImGui.SmallButton("Quitar")) remove = p;
        }
        if (remove != null) Phases.Remove(key, remove);
        ImGui.SetNextItemWidth(70 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##phase", "65", ref phaseInput, 6);
        ImGui.SameLine();
        if (ImGui.SmallButton("Añadir %") && float.TryParse(phaseInput.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct) && pct is > 0 and < 100)
        {
            Phases.Add(key, e.Boss, pct, true);
            phaseInput = "";
        }
    }

    public static void DrawDetails(EncounterInfo e, Configuration cfg)
    {
        DrawNotes(e);
        DrawPlan(e, cfg);
        DrawPhases(e);
        var deaths = Deaths.Top(e.Key, 3);
        if (deaths.Count > 0)
        {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), $"Donde más mueres ({Deaths.Total(e.Key)} muertes):");
            ImGui.SameLine();
            ImGui.TextWrapped(string.Join(" · ", deaths.ConvertAll(d => $"{d.Cause} ({d.Count})")));
        }
        if (e.TimelineSteps > 0) ImGui.TextUnformatted($"Línea de tiempo de BossMod: {e.TimelineSteps} pasos (avisa de lo «Siguiente»).");
        else ImGui.TextDisabled("Sin línea de tiempo de BossMod: el plugin la aprenderá de tus intentos.");

        if (e.Choices.Count > 0)
        {
            ImGui.TextColored(cfg.Category("variant").Color, $"Mecánicas en las que el boss elige ({e.Choices.Count}):");
            using var ind = ImRaii.PushIndent(14f, true);
            foreach (var c in e.Choices) ImGui.TextWrapped(c);
        }
        if (e.Sequences > 0)
        {
            ImGui.TextColored(cfg.Category("aoe").Color, $"Habilidades que encadenan golpes ({e.Sequences}):");
            using var ind = ImRaii.PushIndent(14f, true);
            foreach (var c in e.SequenceExamples) ImGui.TextWrapped(c);
        }
        if (e.Markers.Count > 0)
        {
            ImGui.TextColored(cfg.Category("marker").Color, "Marcadores:");
            ImGui.SameLine();
            ImGui.TextWrapped(string.Join(" · ", e.Markers));
        }
        if (e.Tethers.Count > 0)
        {
            ImGui.TextColored(cfg.Category("tether").Color, "Tethers:");
            ImGui.SameLine();
            ImGui.TextWrapped(string.Join(" · ", e.Tethers));
        }
        if (e.Debuffs.Count > 0)
        {
            var names = new List<string>();
            foreach (var d in e.Debuffs) { var n = EncounterCatalog.StatusName(d); if (!names.Contains(n)) names.Add(n); }
            ImGui.TextColored(cfg.Category("debuff").Color, "Estados del combate:");
            ImGui.SameLine();
            ImGui.TextWrapped(string.Join(" · ", names));
        }
    }
}
