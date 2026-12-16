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
            1 => draft.ActionId != 0 || draft.StatusId != 0 || draft.MarkerId != 0 || draft.TetherId != 0,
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
        ImGui.Spacing();
        ImGui.TextColored(Accent, "Bosses");
        if (ImGui.Button("Una habilidad que lanza un boss o enemigo\nAvisar mientras la castea, con su tiempo", w)) SetKind(AuraKind.EnemyCast);
        ImGui.Spacing();
        if (ImGui.Button("Un marcador sobre la cabeza\nStack, spread, tankbuster... sobre mí o sobre alguien del grupo", w)) SetKind(AuraKind.HeadMarker);
        ImGui.Spacing();
        if (ImGui.Button("Un tether (unión entre dos personajes)\nAvisar cuando me unan a mí o a alguien", w)) SetKind(AuraKind.Tether);
    }

    private void SetKind(AuraKind kind)
    {
        draft.Kind = kind;
        draft.When = kind switch
        {
            AuraKind.Cooldown => ShowWhen.Always,
            AuraKind.DebuffOnTarget => ShowWhen.LessThan,
            _ => ShowWhen.Active,
        };
        draft.Scope = kind == AuraKind.EnemyCast ? Scope.Anyone : Scope.Me;
        draft.ActionId = 0;
        draft.StatusId = 0;
        draft.MarkerId = 0;
        draft.TetherId = 0;
        draft.IconId = 0;
        draft.Name = "";
        // Los avisos de bosses suelen ir mejor con sonido y en todos los jobs
        if (kind is AuraKind.EnemyCast or AuraKind.HeadMarker or AuraKind.Tether)
        {
            draft.Sound = SoundMode.GameSound;
            draft.Color = new Vector4(1f, 0.55f, 0.2f, 1f);
            onlyThisJob = false;
        }
        search = "";
        step = 1;
    }

    // ---------- Paso 2 ----------

    private void StepPick()
    {
        if (draft.Kind == AuraKind.HeadMarker) { PickMarkerOrTether(true); return; }
        if (draft.Kind == AuraKind.Tether) { PickMarkerOrTether(false); return; }

        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##buscar", "Buscar por nombre...", ref search, 60);

        if (draft.Kind == AuraKind.EnemyCast)
        {
            if (search.Length == 0)
            {
                var now = new List<Pickable>();
                foreach (var c in Plugin.Events.Casts)
                    if (GameLists.Action(c.ActionId) is { } p && now.TrueForAll(x => x.Id != p.Id)) now.Add(p with { Extra = c.Caster });
                ImGui.TextColored(Accent, "Lanzándose ahora mismo:");
                if (now.Count == 0) ImGui.TextDisabled("Nada. Cuando un boss castee algo, aparecerá aquí.");
                else DrawGrid(now, true);

                var recent = new List<Pickable>();
                foreach (var id in Plugin.Events.RecentCasts)
                    if (GameLists.Action(id) is { } p) recent.Add(p);
                if (recent.Count > 0)
                {
                    ImGui.Spacing();
                    ImGui.TextColored(Accent, "Vistas hace poco:");
                    DrawGrid(recent, true);
                }
                ImGui.Spacing();
                ImGui.TextDisabled("¿No está? Escribe su nombre arriba para buscar entre todas.");
            }
            else
            {
                DrawGrid(GameLists.AllEnemyActions(), true, requireSearch: true);
            }
            return;
        }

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

    // Marcadores y tethers no tienen nombre ni icono en los datos del juego: se eligen de lo visto hace poco
    private void PickMarkerOrTether(bool marker)
    {
        var recent = marker ? Plugin.Events.RecentMarkers : Plugin.Events.RecentTethers;
        if (marker && Plugin.Events.HookError != null)
            ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), "No se pueden leer los marcadores en esta versión del juego. Habrá que actualizar el plugin.");

        ImGui.TextWrapped(marker
            ? "Elige el marcador entre los que han salido hace poco. Truco: entra en el combate, espera a que salga el marcador y vuelve aquí."
            : "Elige el tether entre los que han salido hace poco. Truco: entra en el combate, espera a que salga el tether y vuelve aquí.");
        ImGui.Spacing();

        if (recent.Count == 0) ImGui.TextDisabled("Todavía no se ha visto ninguno en esta sesión.");
        foreach (var id in recent)
        {
            var who = "";
            if (marker)
            {
                foreach (var m in Plugin.Events.Markers) if (m.MarkerId == id) who = $" (último: sobre {m.Who})";
            }
            else
            {
                foreach (var t in Plugin.Events.Tethers) if (t.TetherId == id) who = $" (ahora: {t.Source} → {t.Target})";
            }
            var selected = marker ? draft.MarkerId == id : draft.TetherId == id;
            if (ImGui.Selectable($"{(marker ? "Marcador" : "Tether")} {id}{who}", selected))
            {
                if (marker) draft.MarkerId = id; else draft.TetherId = id;
                if (draft.Name.Length == 0 || draft.Name.StartsWith("Marcador") || draft.Name.StartsWith("Tether"))
                    draft.Name = marker ? $"Marcador {id}" : $"Tether {id}";
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextDisabled("Si sabes su número, escríbelo:");
        var value = (int)(marker ? draft.MarkerId : draft.TetherId);
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("número", ref value))
        {
            value = Math.Max(0, value);
            if (marker) draft.MarkerId = (uint)value; else draft.TetherId = (uint)value;
            draft.Name = marker ? $"Marcador {value}" : $"Tether {value}";
        }
        ImGui.TextDisabled("En el paso 4 puedes ponerle un nombre como «Stack» o «Spread».");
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
        if (draft.Kind is AuraKind.EnemyCast or AuraKind.HeadMarker or AuraKind.Tether)
        {
            StepWhenBoss();
            return;
        }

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

    private void StepWhenBoss()
    {
        ImGui.TextWrapped(draft.Kind switch
        {
            AuraKind.EnemyCast => "Se verá mientras el enemigo la esté lanzando, con el tiempo que le queda. ¿De qué enemigo?",
            AuraKind.HeadMarker => "Se verá cuando salga el marcador. ¿Sobre quién?",
            _ => "Se verá mientras exista el tether. ¿A quién tiene que afectar?",
        });
        ImGui.Spacing();
        if (draft.Kind == AuraKind.EnemyCast)
        {
            ScopeRadio("Cualquier enemigo", Scope.Anyone);
            ScopeRadio("Solo mi objetivo", Scope.MyTarget);
        }
        else
        {
            ScopeRadio("Sobre mí", Scope.Me);
            ScopeRadio("Sobre mí o alguien de mi grupo", Scope.Party);
            ScopeRadio("Sobre cualquiera", Scope.Anyone);
        }

        if (draft.Kind == AuraKind.HeadMarker)
        {
            ImGui.Spacing();
            var d = draft.Duration;
            ImGui.SetNextItemWidth(200);
            if (ImGui.SliderFloat("segundos que se ve el aviso", ref d, 1f, 20f, "%.0f s")) draft.Duration = d;
            ImGui.TextDisabled("El juego no dice cuánto dura un marcador; elige cuánto quieres verlo.");
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Checkbox($"Solo con {GameLists.JobName(jobForAura)} (desmárcalo para verla en todos los jobs)", ref onlyThisJob);
        draft.JobId = onlyThisJob ? jobForAura : 0;
    }

    private void ScopeRadio(string label, Scope value)
    {
        if (ImGui.RadioButton(label, draft.Scope == value)) draft.Scope = value;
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

        if (draft.Look == Look.Icon)
        {
            ImGui.Spacing();
            ImGui.TextColored(Accent, "Tiempo en el icono");
            var timer = draft.ShowTimer;
            if (ImGui.Checkbox("Mostrar los segundos que quedan", ref timer)) draft.ShowTimer = timer;
            if (draft.ShowTimer)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(120);
                var ts = draft.TimerScale;
                if (ImGui.SliderFloat("tamaño##timer", ref ts, 0.5f, 2f, "%.1fx")) draft.TimerScale = ts;
            }
            ImGui.TextUnformatted("Sombreado del tiempo:");
            ImGui.SameLine();
            if (ImGui.RadioButton("Como un reloj", draft.Sweep == Sweep.Radial)) draft.Sweep = Sweep.Radial;
            ImGui.SameLine();
            if (ImGui.RadioButton("De arriba a abajo", draft.Sweep == Sweep.Vertical)) draft.Sweep = Sweep.Vertical;
            ImGui.SameLine();
            if (ImGui.RadioButton("Ninguno", draft.Sweep == Sweep.None)) draft.Sweep = Sweep.None;
            ImGui.TextDisabled(draft.Kind == AuraKind.Cooldown
                ? "En habilidades, la parte oscura es lo que le falta para estar lista."
                : "En buffs, debuffs y casteos, la parte oscura es el tiempo que ya ha pasado.");
        }

        ImGui.Spacing();
        ImGui.TextColored(Accent, "Sonido al aparecer");
        if (ImGui.RadioButton("Sin sonido", draft.Sound == SoundMode.None)) draft.Sound = SoundMode.None;
        ImGui.SameLine();
        if (ImGui.RadioButton("Sonido del juego", draft.Sound == SoundMode.GameSound)) draft.Sound = SoundMode.GameSound;
        ImGui.SameLine();
        if (ImGui.RadioButton("Voz", draft.Sound == SoundMode.Voice)) draft.Sound = SoundMode.Voice;
        if (draft.Sound == SoundMode.GameSound)
        {
            var se = draft.SoundId;
            ImGui.SetNextItemWidth(160);
            if (ImGui.SliderInt("sonido (como <se.N> en el chat)", ref se, 1, 16)) draft.SoundId = se;
        }
        else if (draft.Sound == SoundMode.Voice)
        {
            var st = draft.SoundText;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputTextWithHint("texto que se lee", "vacío = el nombre del aura", ref st, 80)) draft.SoundText = st;
        }
        if (draft.Sound != SoundMode.None)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Probar sonido")) plugin.PlaySound(draft);
        }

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
