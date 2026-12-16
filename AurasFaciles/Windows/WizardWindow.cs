using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AurasFaciles.Windows;

/// <summary>Asistente de 4 pasos para crear (o editar) un aura sin escribir IDs.</summary>
public sealed class WizardWindow : Window
{
    private const int MaxResults = 120;
    private static readonly Vector4 Accent = new(1f, 0.8f, 0.3f, 1f);

    private readonly Plugin plugin;
    private Aura draft = new();
    private Aura? editing;           // si no es null, estamos editando esta
    private int step;
    private string search = "";
    private bool searchAll;
    private bool onlyThisJob = true;
    private uint jobForAura;

    public WizardWindow(Plugin plugin) : base("Nueva aura##wizard", ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        Size = new Vector2(620, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void StartNew()
    {
        editing = null;
        draft = new Aura { GroupId = plugin.Configuration.DefaultGroup().Id, JobId = Engine.CurrentJob };
        step = 0;
        search = "";
        searchAll = false;
        onlyThisJob = true;
        jobForAura = Engine.CurrentJob;
        WindowName = "Nueva aura##wizard";
        IsOpen = true;
    }

    public void StartEdit(Aura a)
    {
        editing = a;
        draft = a.Clone();
        draft.Id = a.Id;
        step = 2; // directamente a "cuándo"; con "Atrás" se puede cambiar lo demás
        search = "";
        onlyThisJob = a.JobId != 0;
        jobForAura = a.JobId != 0 ? a.JobId : Engine.CurrentJob;
        WindowName = $"Editar: {a.Name}##wizard";
        IsOpen = true;
    }

    public override void Draw()
    {
        DrawSteps();
        ImGui.Separator();
        ImGui.Spacing();

        using (var child = ImRaii.Child("paso", new Vector2(0, -ImGui.GetFrameHeightWithSpacing() - 8), false))
        {
            if (child)
            {
                switch (step)
                {
                    case 0: StepKind(); break;
                    case 1: StepPick(); break;
                    case 2: StepWhen(); break;
                    default: StepLook(); break;
                }
            }
        }

        ImGui.Separator();
        if (step > 0 && ImGui.Button("◄ Atrás")) step--;
        ImGui.SameLine();
        if (ImGui.Button("Cancelar")) IsOpen = false;
        ImGui.SameLine();
        var canNext = step switch
        {
            1 => draft.ActionId != 0 || draft.StatusId != 0,
            0 => false, // en el paso 0 se avanza pulsando una opción
            _ => true,
        };
        if (step < 3)
        {
            using (ImRaii.Disabled(!canNext))
                if (step > 0 && ImGui.Button("Siguiente ►")) step++;
        }
        else if (ImGui.Button(editing != null ? "Guardar cambios" : "Crear aura")) Finish();
    }

    private void DrawSteps()
    {
        string[] names = { "1. Qué vigilar", "2. Elegir", "3. Cuándo", "4. Cómo se ve" };
        for (var i = 0; i < names.Length; ++i)
        {
            if (i > 0) { ImGui.SameLine(); ImGui.TextDisabled("›"); ImGui.SameLine(); }
            if (i == step) ImGui.TextColored(Accent, names[i]);
            else ImGui.TextDisabled(names[i]);
        }
        if (draft.Name.Length > 0 && step > 1)
        {
            ImGui.SameLine();
            ImGui.TextDisabled($"   ({draft.Name})");
        }
    }

    // ---------- Paso 1 ----------

    private void StepKind()
    {
        ImGui.TextWrapped("¿Qué quieres vigilar?");
        ImGui.Spacing();
        var w = new Vector2(-1, 60 * ImGuiHelpers.GlobalScale);
        if (ImGui.Button("Una habilidad mía\nAvisar cuando esté lista o mostrar su recarga", w)) SetKind(AuraKind.Cooldown);
        ImGui.Spacing();
        if (ImGui.Button("Un buff o efecto sobre mí\nVer cuánto le queda, o avisar si me falta", w)) SetKind(AuraKind.BuffOnMe);
        ImGui.Spacing();
        if (ImGui.Button("Un debuff en mi objetivo (por ejemplo, mis DoTs)\nVer cuánto le queda, o avisar si falta o se acaba", w)) SetKind(AuraKind.DebuffOnTarget);
    }

    private void SetKind(AuraKind kind)
    {
        draft.Kind = kind;
        draft.When = kind == AuraKind.Cooldown ? ShowWhen.Always : kind == AuraKind.BuffOnMe ? ShowWhen.Active : ShowWhen.LessThan;
        draft.ActionId = 0;
        draft.StatusId = 0;
        search = "";
        step = 1;
    }

    // ---------- Paso 2 ----------

    private void StepPick()
    {
        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##buscar", "Buscar por nombre...", ref search, 60);

        if (draft.Kind == AuraKind.Cooldown)
        {
            ImGui.SameLine();
            ImGui.Checkbox("Buscar en todas las habilidades", ref searchAll);
            var job = Engine.CurrentJob;
            if (!searchAll)
            {
                ImGui.TextDisabled(job != 0 ? $"Habilidades de {GameLists.JobName(job)}:" : "Entra en el juego con un personaje para ver tus habilidades.");
                DrawGrid(GameLists.ActionsForJob(job), true);
            }
            else
            {
                DrawGrid(GameLists.AllActions(), true, requireSearch: true);
            }
            return;
        }

        var onTarget = draft.Kind == AuraKind.DebuffOnTarget;
        if (search.Length == 0)
        {
            var now = onTarget ? GameLists.CurrentOnTarget() : GameLists.CurrentOnMe();
            ImGui.TextColored(Accent, onTarget ? "En tu objetivo ahora mismo (puestos por ti):" : "Lo que tienes puesto ahora mismo:");
            if (now.Count == 0) ImGui.TextDisabled(onTarget ? "Nada. Selecciona un enemigo y ponle tus DoTs para que aparezcan aquí." : "Nada ahora mismo. Usa tu habilidad y aparecerá aquí.");
            else DrawGrid(now, false);

            var recent = new List<Pickable>();
            foreach (var id in onTarget ? GameLists.RecentOnTarget : GameLists.RecentOnMe)
                if (GameLists.Status(id) is { } p) recent.Add(p);
            if (recent.Count > 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(Accent, "Vistos hace poco:");
                DrawGrid(recent, false);
            }
            ImGui.Spacing();
            ImGui.TextDisabled("¿No está? Escribe su nombre arriba para buscar entre todos.");
        }
        else
        {
            DrawGrid(GameLists.AllStatuses(), false, requireSearch: true);
        }
    }

    private void DrawGrid(List<Pickable> items, bool isAction, bool requireSearch = false)
    {
        var needle = search.Trim();
        if (requireSearch && needle.Length < 2)
        {
            ImGui.TextDisabled("Escribe al menos 2 letras.");
            return;
        }

        var icon = 40 * ImGuiHelpers.GlobalScale;
        var cellW = 190 * ImGuiHelpers.GlobalScale;
        var perRow = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cellW));
        var shown = 0;
        foreach (var p in items)
        {
            if (needle.Length > 0 && !p.Name.Contains(needle, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (shown >= MaxResults) { ImGui.TextDisabled("… hay más: afina la búsqueda."); break; }
            if (shown % perRow != 0) ImGui.SameLine();

            var selected = isAction ? draft.ActionId == p.Id : draft.StatusId == p.Id;
            using var id = ImRaii.PushId($"{p.Id}");
            using var col = ImRaii.PushColor(ImGuiCol.Button, new Vector4(0.9f, 0.6f, 0.1f, 0.6f), selected);
            var start = ImGui.GetCursorScreenPos();
            if (ImGui.Button("##pick", new Vector2(cellW - 6, icon + 6)))
            {
                if (isAction) draft.ActionId = p.Id; else draft.StatusId = p.Id;
                draft.IconId = p.IconId;
                draft.Name = p.Name;
            }
            if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) step = 2;
            var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(p.IconId)).GetWrapOrEmpty();
            var dl = ImGui.GetWindowDrawList();
            dl.AddImage(tex.Handle, start + new Vector2(3, 3), start + new Vector2(3 + icon, 3 + icon));
            dl.AddText(start + new Vector2(icon + 8, 4), ImGui.GetColorU32(ImGuiCol.Text), p.Name);
            if (p.Extra.Length > 0) dl.AddText(start + new Vector2(icon + 8, 4 + ImGui.GetTextLineHeight()), ImGui.GetColorU32(ImGuiCol.TextDisabled), p.Extra);
            ++shown;
        }
        if (shown == 0) ImGui.TextDisabled("No hay resultados.");
    }

    // ---------- Paso 3 ----------

    private void StepWhen()
    {
        ImGui.TextWrapped("¿Cuándo quieres verla?");
        ImGui.Spacing();
        if (draft.Kind == AuraKind.Cooldown)
        {
            Radio("Siempre, con la cuenta atrás mientras se recarga", ShowWhen.Always);
            Radio("Solo cuando esté lista para usar", ShowWhen.Ready);
            Radio("Solo mientras se recarga", ShowWhen.OnCooldown);
        }
        else
        {
            Radio("Mientras lo tenga puesto (con lo que le queda)", ShowWhen.Active);
            Radio("Solo cuando NO lo tenga puesto", ShowWhen.Missing);
            Radio("Cuando falte o se esté acabando", ShowWhen.LessThan);
            if (draft.When == ShowWhen.LessThan)
            {
                using var indent = ImRaii.PushIndent(24f, true);
                var secs = draft.Seconds;
                if (ImGui.SliderFloat("segundos antes de acabarse", ref secs, 1f, 30f, "%.0f s")) draft.Seconds = secs;
            }
            Radio("Siempre", ShowWhen.Always);
            if (draft.Kind == AuraKind.DebuffOnTarget)
            {
                ImGui.Spacing();
                var mine = draft.OnlyMine;
                if (ImGui.Checkbox("Solo los que pongo yo (no los de otros jugadores)", ref mine)) draft.OnlyMine = mine;
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Checkbox($"Solo con {GameLists.JobName(jobForAura)} (desmárcalo para verla en todos los jobs)", ref onlyThisJob);
        draft.JobId = onlyThisJob ? jobForAura : 0;
    }

    private void Radio(string label, ShowWhen value)
    {
        if (ImGui.RadioButton(label, draft.When == value)) draft.When = value;
    }

    // ---------- Paso 4 ----------

    private void StepLook()
    {
        var cfg = plugin.Configuration;
        ImGui.TextWrapped("¿Cómo quieres que se vea?");
        ImGui.Spacing();
        if (ImGui.RadioButton("Icono con cuenta atrás", draft.Look == Look.Icon)) draft.Look = Look.Icon;
        ImGui.SameLine();
        if (ImGui.RadioButton("Barra", draft.Look == Look.Bar)) draft.Look = Look.Bar;
        ImGui.SameLine();
        if (ImGui.RadioButton("Texto", draft.Look == Look.Text)) draft.Look = Look.Text;

        var color = draft.Color;
        if (ImGui.ColorEdit4("Color", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) draft.Color = color;
        var glow = draft.GlowWhenReady;
        if (draft.Look == Look.Icon && ImGui.Checkbox("Marco de color cuando esté lista / puesta", ref glow)) draft.GlowWhenReady = glow;

        var name = draft.Name;
        ImGui.SetNextItemWidth(260);
        if (ImGui.InputText("Nombre", ref name, 60)) draft.Name = name;
        var text = draft.CustomText;
        ImGui.SetNextItemWidth(260);
        if (ImGui.InputTextWithHint("Texto (opcional)", "p. ej. ¡{nombre} lista!  ·  {tiempo}  ·  {cargas}", ref text, 80)) draft.CustomText = text;

        ImGui.Spacing();
        ImGui.TextColored(Accent, "Grupo");
        ImGui.TextDisabled("Las auras de un grupo se colocan solas una al lado de otra, sin solaparse.");
        var current = cfg.GroupOf(draft);
        ImGui.SetNextItemWidth(260);
        using (var combo = ImRaii.Combo("##grupo", current.Name))
        {
            if (combo)
            {
                foreach (var g in cfg.Groups)
                    if (ImGui.Selectable(g.Name, g.Id == draft.GroupId)) draft.GroupId = g.Id;
            }
        }
        ImGui.SameLine();
        if (ImGui.Button("Grupo nuevo"))
        {
            var g = new AuraGroup { Name = $"Grupo {cfg.Groups.Count + 1}", Position = current.Position + new Vector2(0, 80) };
            cfg.Groups.Add(g);
            draft.GroupId = g.Id;
            cfg.Save();
        }
    }

    private void Finish()
    {
        var cfg = plugin.Configuration;
        if (string.IsNullOrWhiteSpace(draft.Name)) draft.Name = "Aura";
        if (editing != null)
        {
            var i = cfg.Auras.IndexOf(editing);
            if (i >= 0) cfg.Auras[i] = draft; else cfg.Auras.Add(draft);
        }
        else
        {
            cfg.Auras.Add(draft);
        }
        cfg.Save();
        IsOpen = false;
    }
}
