using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AurasFaciles.Windows;

public sealed class MainWindow : Window
{
    private const string ExportPrefix = "AURAS1:";
    private static readonly Vector4 Accent = new(1f, 0.8f, 0.3f, 1f);
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private readonly Plugin plugin;
    private string message = "";
    private bool onlyThisJob = true;

    public MainWindow(Plugin plugin) : base("Auras Fáciles##main")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(620, 420), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;

        using (ImRaii.PushColor(ImGuiCol.Button, new Vector4(0.85f, 0.55f, 0.1f, 0.85f)))
        {
            if (ImGui.Button("+ Nueva aura", new Vector2(160, 32) * ImGuiHelpers.GlobalScale)) plugin.Wizard.StartNew();
        }
        ImGui.SameLine();
        var placing = cfg.PlacingMode;
        if (ImGui.Checkbox("Colocar en pantalla (ver todas y arrastrar los grupos)", ref placing))
        {
            cfg.PlacingMode = placing;
            cfg.Save();
        }
        if (message.Length > 0) ImGui.TextColored(Accent, message);

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;
        using (var tab = ImRaii.TabItem("Mis auras")) if (tab) DrawAuras();
        using (var tab = ImRaii.TabItem("Grupos")) if (tab) DrawGroups();
        using (var tab = ImRaii.TabItem("Compartir")) if (tab) DrawShare();
    }

    // ================= Mis auras =================

    private void DrawAuras()
    {
        var cfg = plugin.Configuration;
        var job = Engine.CurrentJob;
        ImGui.Checkbox($"Mostrar solo las de {GameLists.JobName(job)} y las de todos los jobs", ref onlyThisJob);

        if (cfg.Auras.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextWrapped("Aún no tienes auras. Pulsa «+ Nueva aura» y elige qué quieres vigilar: una habilidad tuya, un buff o un debuff en tu objetivo.");
            return;
        }

        Aura? remove = null, duplicate = null;
        (Aura A, int Dir)? move = null;

        foreach (var g in cfg.Groups)
        {
            var any = false;
            foreach (var a in cfg.Auras) if (a.GroupId == g.Id && Shown(a, job)) { any = true; break; }
            if (!any) continue;

            ImGui.Spacing();
            ImGui.TextColored(Accent, g.Name);
            ImGui.Separator();

            using var table = ImRaii.Table($"t{g.Id}", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
            if (!table) continue;
            ImGui.TableSetupColumn("on", ImGuiTableColumnFlags.WidthFixed, 26);
            ImGui.TableSetupColumn("icono", ImGuiTableColumnFlags.WidthFixed, 30);
            ImGui.TableSetupColumn("nombre", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("grupo", ImGuiTableColumnFlags.WidthFixed, 130);
            ImGui.TableSetupColumn("acciones", ImGuiTableColumnFlags.WidthFixed, 190);

            foreach (var a in cfg.Auras)
            {
                if (a.GroupId != g.Id || !Shown(a, job)) continue;
                using var id = ImRaii.PushId(a.Id.ToString());
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                var on = a.Enabled;
                if (ImGui.Checkbox("##on", ref on)) { a.Enabled = on; cfg.Save(); }

                ImGui.TableNextColumn();
                var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(a.IconId)).GetWrapOrEmpty();
                ImGui.Image(tex.Handle, new Vector2(24, 24) * ImGuiHelpers.GlobalScale);

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(a.Name);
                ImGui.SameLine();
                ImGui.TextDisabled($"· {Describe(a)}");

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                using (var combo = ImRaii.Combo("##g", g.Name))
                {
                    if (combo)
                        foreach (var other in cfg.Groups)
                            if (ImGui.Selectable(other.Name, other.Id == a.GroupId)) { a.GroupId = other.Id; cfg.Save(); }
                }

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Editar")) plugin.Wizard.StartEdit(a);
                ImGui.SameLine();
                if (ImGui.ArrowButton("##up", ImGuiDir.Up)) move = (a, -1);
                ImGui.SameLine();
                if (ImGui.ArrowButton("##down", ImGuiDir.Down)) move = (a, 1);
                ImGui.SameLine();
                if (ImGui.SmallButton("Copiar")) duplicate = a;
                ImGui.SameLine();
                if (ImGui.SmallButton("X")) remove = a;
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Borrar (mantén Ctrl)");
            }
        }

        if (remove != null && ImGui.GetIO().KeyCtrl) { cfg.Auras.Remove(remove); cfg.Save(); }
        else if (remove != null) message = "Para borrar un aura, mantén Ctrl y pulsa X.";
        if (duplicate != null) { var c = duplicate.Clone(); c.Name += " (copia)"; cfg.Auras.Insert(cfg.Auras.IndexOf(duplicate) + 1, c); cfg.Save(); }
        if (move is { } m) MoveWithinGroup(m.A, m.Dir);
    }

    private bool Shown(Aura a, uint job) => !onlyThisJob || a.JobId == 0 || a.JobId == job;

    // Mueve un aura delante/detrás de la anterior/siguiente de su mismo grupo (el orden es el de la pantalla)
    private void MoveWithinGroup(Aura a, int dir)
    {
        var list = plugin.Configuration.Auras;
        var i = list.IndexOf(a);
        for (var j = i + dir; j >= 0 && j < list.Count; j += dir)
        {
            if (list[j].GroupId != a.GroupId) continue;
            (list[i], list[j]) = (list[j], list[i]);
            plugin.Configuration.Save();
            return;
        }
    }

    private static string Describe(Aura a)
    {
        var what = a.Kind switch
        {
            AuraKind.Cooldown => "habilidad",
            AuraKind.BuffOnMe => "buff en mí",
            AuraKind.DebuffOnTarget => "debuff en objetivo",
            AuraKind.EnemyCast => a.Scope == Scope.MyTarget ? "casteo de mi objetivo" : "casteo de enemigo",
            AuraKind.HeadMarker => $"marcador {a.MarkerId} {ScopeText(a.Scope)}",
            _ => $"tether {a.TetherId} {ScopeText(a.Scope)}",
        };
        if (a.Kind is AuraKind.EnemyCast or AuraKind.HeadMarker or AuraKind.Tether)
        {
            var lk = a.Look switch { Look.Bar => "barra", Look.Text => "texto", _ => "icono" };
            var snd = a.Sound == SoundMode.None ? "" : a.Sound == SoundMode.Voice ? ", con voz" : ", con sonido";
            return $"{what}, {lk}{snd}, {(a.JobId == 0 ? "todos los jobs" : GameLists.JobName(a.JobId))}";
        }
        var when = a.When switch
        {
            ShowWhen.Ready => "cuando esté lista",
            ShowWhen.OnCooldown => "mientras se recarga",
            ShowWhen.Active => "mientras esté puesto",
            ShowWhen.Missing => "cuando falte",
            ShowWhen.LessThan => $"si falta o quedan < {a.Seconds:0} s",
            _ => "siempre",
        };
        var look = a.Look switch { Look.Bar => "barra", Look.Text => "texto", _ => "icono" };
        var job = a.JobId == 0 ? "todos los jobs" : GameLists.JobName(a.JobId);
        return $"{what}, {when}, {look}, {job}";
    }

    private static string ScopeText(Scope s) => s switch
    {
        Scope.Me => "sobre mí",
        Scope.Party => "sobre mi grupo",
        _ => "sobre cualquiera",
    };

    // ================= Grupos =================

    private void DrawGroups()
    {
        var cfg = plugin.Configuration;
        ImGui.TextWrapped("Cada grupo es un bloque en pantalla. Sus auras se colocan solas, en el orden de la lista, sin montarse unas encima de otras. Para moverlo, activa «Colocar en pantalla» y arrástralo.");
        if (ImGui.Button("Añadir grupo"))
        {
            cfg.Groups.Add(new AuraGroup { Name = $"Grupo {cfg.Groups.Count + 1}", Position = cfg.DefaultGroup().Position + new Vector2(0, 80 * cfg.Groups.Count) });
            cfg.Save();
        }

        AuraGroup? remove = null;
        foreach (var g in cfg.Groups)
        {
            using var id = ImRaii.PushId(g.Id.ToString());
            ImGui.Spacing();
            ImGui.Separator();
            var changed = false;

            var name = g.Name;
            ImGui.SetNextItemWidth(200);
            if (ImGui.InputText("Nombre", ref name, 40)) { g.Name = name; changed = true; }

            ImGui.TextUnformatted("Colocación:");
            ImGui.SameLine();
            if (ImGui.RadioButton("En fila", g.Layout == Layout.Row)) { g.Layout = Layout.Row; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("En columna", g.Layout == Layout.Column)) { g.Layout = Layout.Column; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("En cuadrícula", g.Layout == Layout.Grid)) { g.Layout = Layout.Grid; changed = true; }
            if (g.Layout == Layout.Grid)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(100);
                var cols = g.Columns;
                if (ImGui.SliderInt("por fila", ref cols, 1, 12)) { g.Columns = cols; changed = true; }
            }

            ImGui.TextUnformatted("Se ve:");
            ImGui.SameLine();
            if (ImGui.RadioButton("Solo en combate", g.Visibility == GroupVisibility.InCombat)) { g.Visibility = GroupVisibility.InCombat; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("Solo en contenido", g.Visibility == GroupVisibility.InDuty)) { g.Visibility = GroupVisibility.InDuty; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("Siempre", g.Visibility == GroupVisibility.Always)) { g.Visibility = GroupVisibility.Always; changed = true; }

            var hide = g.HideEmpty;
            if (ImGui.Checkbox("Juntar las auras visibles (no dejar huecos)", ref hide)) { g.HideEmpty = hide; changed = true; }

            ImGui.SetNextItemWidth(160);
            var icon = g.IconSize;
            if (ImGui.SliderFloat("Tamaño de iconos", ref icon, 20f, 128f, "%.0f")) { g.IconSize = icon; changed = true; }
            ImGui.SameLine();
            ImGui.SetNextItemWidth(160);
            var sp = g.Spacing;
            if (ImGui.SliderFloat("Separación", ref sp, 0f, 40f, "%.0f")) { g.Spacing = sp; changed = true; }

            ImGui.SetNextItemWidth(160);
            var bw = g.BarWidth;
            if (ImGui.SliderFloat("Ancho de barras", ref bw, 80f, 600f, "%.0f")) { g.BarWidth = bw; changed = true; }
            ImGui.SameLine();
            ImGui.SetNextItemWidth(160);
            var bh = g.BarHeight;
            if (ImGui.SliderFloat("Alto de barras", ref bh, 10f, 60f, "%.0f")) { g.BarHeight = bh; changed = true; }

            ImGui.SetNextItemWidth(160);
            var ts = g.TextScale;
            if (ImGui.SliderFloat("Tamaño de textos", ref ts, 0.8f, 4f, "%.1fx")) { g.TextScale = ts; changed = true; }

            if (cfg.Groups.Count > 1)
            {
                if (ImGui.SmallButton("Borrar grupo (sus auras pasan al primero)") && ImGui.GetIO().KeyCtrl) remove = g;
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mantén Ctrl y pulsa");
            }
            if (changed) cfg.Save();
        }

        if (remove != null)
        {
            cfg.Groups.Remove(remove);
            var first = cfg.DefaultGroup();
            foreach (var a in cfg.Auras) if (a.GroupId == remove.Id) a.GroupId = first.Id;
            cfg.Save();
        }
    }

    // ================= Compartir =================

    private sealed class Package
    {
        public List<Aura> Auras { get; set; } = new();
        public List<AuraGroup> Groups { get; set; } = new();
    }

    private void DrawShare()
    {
        var cfg = plugin.Configuration;
        ImGui.TextWrapped("Exporta tus auras como un texto que puedes pegar en Discord o donde quieras. Quien lo importe recibirá las auras y sus grupos.");
        ImGui.Spacing();
        if (ImGui.Button("Copiar todas mis auras al portapapeles"))
        {
            ImGui.SetClipboardText(Export(new Package { Auras = cfg.Auras, Groups = cfg.Groups }));
            message = $"Copiadas {cfg.Auras.Count} auras al portapapeles.";
        }
        var job = Engine.CurrentJob;
        if (job != 0 && ImGui.Button($"Copiar solo las de {GameLists.JobName(job)}"))
        {
            var pkg = new Package { Groups = cfg.Groups };
            foreach (var a in cfg.Auras) if (a.JobId == job) pkg.Auras.Add(a);
            ImGui.SetClipboardText(Export(pkg));
            message = $"Copiadas {pkg.Auras.Count} auras al portapapeles.";
        }
        ImGui.Spacing();
        if (ImGui.Button("Importar desde el portapapeles")) Import(ImGui.GetClipboardText() ?? "");
    }

    private static string Export(Package p)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(p, Json);
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal)) gz.Write(json);
        return ExportPrefix + Convert.ToBase64String(ms.ToArray());
    }

    private void Import(string text)
    {
        try
        {
            text = text.Trim();
            if (!text.StartsWith(ExportPrefix, StringComparison.Ordinal)) { message = "El portapapeles no contiene auras exportadas."; return; }
            var bytes = Convert.FromBase64String(text[ExportPrefix.Length..]);
            using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            gz.CopyTo(outMs);
            var p = JsonSerializer.Deserialize<Package>(Encoding.UTF8.GetString(outMs.ToArray()), Json);
            if (p == null) { message = "No se pudo leer."; return; }

            var cfg = plugin.Configuration;
            // Los grupos importados se añaden como nuevos (con su nombre); las auras se enganchan a ellos
            var map = new Dictionary<Guid, Guid>();
            foreach (var g in p.Groups)
            {
                var used = false;
                foreach (var a in p.Auras) if (a.GroupId == g.Id) { used = true; break; }
                if (!used) continue;
                var ng = new AuraGroup
                {
                    Name = g.Name + " (importado)", Layout = g.Layout, Columns = g.Columns, IconSize = g.IconSize, Spacing = g.Spacing,
                    BarWidth = g.BarWidth, BarHeight = g.BarHeight, TextScale = g.TextScale, Position = g.Position, Visibility = g.Visibility, HideEmpty = g.HideEmpty,
                };
                map[g.Id] = ng.Id;
                cfg.Groups.Add(ng);
            }
            foreach (var a in p.Auras)
            {
                var na = a.Clone();
                na.GroupId = map.TryGetValue(a.GroupId, out var gid) ? gid : cfg.DefaultGroup().Id;
                cfg.Auras.Add(na);
            }
            cfg.Save();
            message = $"Importadas {p.Auras.Count} auras.";
        }
        catch (Exception e)
        {
            message = $"No se pudo importar: {e.Message}";
        }
    }
}
