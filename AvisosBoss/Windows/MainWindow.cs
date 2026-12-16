using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

public sealed class MainWindow : Window
{
    private const int MaxRows = 250;
    private static readonly Vector4 ErrorColor = new(1f, 0.4f, 0.4f, 1f);

    private readonly Plugin plugin;
    private string search = "";
    private bool onlyChanged;
    private string catFilter = "";
    private readonly List<BrowseRow> results = new();
    private string lastSearch = "\0";
    private bool lastOnlyChanged;
    private string lastCat = "\0";
    private int totalMatches;
    private int lastOverrideCount = -1;

    public MainWindow(Plugin plugin) : base("Avisos de Boss##main")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(760, 420),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        if (Database.LoadError != null) ImGui.TextColored(ErrorColor, $"Error en la base de datos: {Database.LoadError}");
        if (plugin.Overrides.LastError != null) ImGui.TextColored(ErrorColor, plugin.Overrides.LastError);

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;
        Tab("Comportamiento", DrawBehavior);
        Tab("Aspecto", DrawLook);
        Tab("Tipos y colores", DrawTypes);
        Tab("Sonido y mensajes", DrawSound);
        Tab("Personalizar avisos", DrawBrowser);
        Tab("Combates", DrawEncounters);
        Tab("Registro", DrawLog);
    }

    // Cada pestaña dibuja dentro de su propio panel con barra de desplazamiento
    private void Tab(string name, System.Action draw)
    {
        var flags = selectTab == name ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        using var tab = ImRaii.TabItem(name, flags);
        if (!tab) return;
        if (selectTab == name) selectTab = null;
        using var child = ImRaii.Child($"##{name}", Vector2.Zero, false);
        if (child) draw();
    }

    private void Save(bool changed)
    {
        if (changed) plugin.Configuration.Save();
    }

    // ================= Comportamiento =================

    private void DrawBehavior()
    {
        var cfg = plugin.Configuration;
        var changed = false;

        Header("Cuándo avisar");
        changed |= Check("Solo dentro de contenido (mazmorras, trials, raids...)", cfg.OnlyInDuty, v => cfg.OnlyInDuty = v);
        var min = cfg.MinCastTime;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Casteo mínimo para avisar", ref min, 0f, 6f, "%.1f s")) { cfg.MinCastTime = min; changed = true; }
        Tooltip("Los casteos más cortos suelen ser el golpe final de algo ya avisado. Tus avisos propios salen siempre.");
        changed |= Check("Describir también las habilidades que no están en la base de datos (a partir de los datos del juego)", cfg.UseGameDataFallback, v => cfg.UseGameDataFallback = v);

        Header("A quién apunta y según tu rol");
        changed |= Check("Decir a quién apunta el ataque («¡SOBRE TI!» o el nombre del jugador)", cfg.ShowCastTarget, v => cfg.ShowCastTarget = v);
        ImGui.TextUnformatted("Tankbusters:");
        if (ImGui.RadioButton("Igual para todos", cfg.TankbusterMode == TankbusterMode.Everyone)) { cfg.TankbusterMode = TankbusterMode.Everyone; changed = true; }
        if (ImGui.RadioButton("Grandes si soy tanque, pequeños si no", cfg.TankbusterMode == TankbusterMode.BigForTanks)) { cfg.TankbusterMode = TankbusterMode.BigForTanks; changed = true; }
        if (ImGui.RadioButton("Solo si soy tanque", cfg.TankbusterMode == TankbusterMode.OnlyTanks)) { cfg.TankbusterMode = TankbusterMode.OnlyTanks; changed = true; }

        Header("Peligro: un AoE te va a dar");
        ImGui.TextWrapped("Mientras un enemigo castea un AoE (círculo, cono, línea, donut, cruz o carga), el plugin calcula si estás dentro. Si lo estás, suena una alarma y sale un aviso en rojo. Es una estimación con los datos del juego: en algunas mecánicas especiales puede fallar.");
        changed |= Check("Avisar si estoy dentro de un AoE", cfg.DangerEnabled, v => cfg.DangerEnabled = v);
        using (ImRaii.Disabled(!cfg.DangerEnabled))
        {
            using var indent = ImRaii.PushIndent(20f, true);
            changed |= Check("Sonido de alarma", cfg.DangerSound, v => cfg.DangerSound = v);
            ImGui.SameLine();
            var se = cfg.DangerSoundId;
            ImGui.SetNextItemWidth(160);
            if (ImGui.SliderInt("##dangerse", ref se, 1, 16, "<se.%d>")) { cfg.DangerSoundId = se; changed = true; }
            ImGui.SameLine();
            if (ImGui.SmallButton("Probar##danger")) plugin.Watcher.PlayDanger();
            changed |= Check("Decir «¡Sal!» con la voz (pestaña Sonido y mensajes)", cfg.DangerVoice, v => cfg.DangerVoice = v);
            changed |= Check("Mostrar «¡ESTÁS DENTRO DEL AoE!» en el marco", cfg.DangerShowText, v => cfg.DangerShowText = v);
            changed |= Check("Volver a sonar si salgo y vuelvo a entrar", cfg.DangerRepeat, v => cfg.DangerRepeat = v);
            var dmin = cfg.DangerMinCastTime;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Solo casteos de al menos", ref dmin, 0f, 5f, "%.1f s")) { cfg.DangerMinCastTime = dmin; changed = true; }
        }

        Header("Marcadores sobre la cabeza y tethers");
        if (plugin.Watcher.Events.HookError != null)
            ImGui.TextColored(ErrorColor, "En esta versión del juego no se pueden leer los marcadores (habrá que actualizar el plugin). Los tethers sí funcionan.");
        changed |= Check("Avisar también de los que caen sobre otros de mi grupo (si no, solo los míos)", cfg.MarkersForParty, v => cfg.MarkersForParty = v);
        changed |= Check("Avisar también de marcadores y tethers sin nombre conocido («Marcador 123»)", cfg.ShowUnknownMarkers, v => cfg.ShowUnknownMarkers = v);
        var ms = cfg.MarkerSeconds;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Segundos que se ve un aviso de marcador", ref ms, 2f, 15f, "%.0f s")) { cfg.MarkerSeconds = ms; changed = true; }

        Header("Siguiente mecánica");
        ImGui.TextWrapped($"En los {plugin.Watcher.Timelines.Count} combates con línea de tiempo (extremes, savages, ultimates, alliance raids...) avisa de lo que hará el boss después. Se activa o se le cambia el color en «Tipos y colores».");
        var nextMax = cfg.NextMaxSeconds;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Avisar si falta como mucho", ref nextMax, 5f, 90f, "%.0f s")) { cfg.NextMaxSeconds = nextMax; changed = true; }
        changed |= Check("En combates sin línea de tiempo, aprenderla de mis intentos (a partir del segundo intento)", cfg.UseLearnedTimelines, v => cfg.UseLearnedTimelines = v);
        ImGui.TextDisabled($"Zonas aprendidas: {plugin.Watcher.Learned.Count}.");
        if (plugin.Watcher.Learned.HasZone(CastWatcher.ZoneKey))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Olvidar la de esta zona")) plugin.Watcher.Learned.Forget(CastWatcher.ZoneKey);
        }

        Save(changed);
    }

    // ================= Aspecto =================

    private void DrawLook()
    {
        var cfg = plugin.Configuration;
        var changed = false;

        Header("Marco de avisos");
        changed |= Check("Mostrar avisos en pantalla", cfg.ShowOverlay, v => cfg.ShowOverlay = v);
        var test = plugin.TestMode;
        if (ImGui.Checkbox("Modo prueba (ver el marco siempre para colocarlo y probar los colores)", ref test))
        {
            plugin.TestMode = test;
            if (test) plugin.Watcher.Test(0);
        }
        if (!plugin.TestMode) ImGui.TextDisabled("Fuera del modo prueba, el marco solo aparece cuando hay un aviso.");
        changed |= Check("Fijar (no se mueve ni recibe clics)", cfg.OverlayLocked, v => cfg.OverlayLocked = v);
        using (ImRaii.Disabled(!cfg.OverlayLocked))
        {
            var visLabel = "";
            foreach (var (mode, label) in Configuration.LockedVisibilityOptions) if (mode == cfg.LockedVisibility) visLabel = label;
            ImGui.SetNextItemWidth(320);
            using (var combo = ImRaii.Combo("Cuándo se ve el marco fijado", visLabel))
            {
                if (combo)
                {
                    foreach (var (mode, label) in Configuration.LockedVisibilityOptions)
                    {
                        if (ImGui.Selectable(label, mode == cfg.LockedVisibility))
                        {
                            cfg.LockedVisibility = mode;
                            changed = true;
                        }
                    }
                }
            }
            changed |= Check("Mostrarlo igualmente si sale un aviso fuera de esos momentos", cfg.ShowWhenCalloutsOutside, v => cfg.ShowWhenCalloutsOutside = v);
        }
        if (!cfg.OverlayLocked) ImGui.TextDisabled("Sin fijar, el marco se puede arrastrar cuando sale un aviso. Para colocarlo con calma, usa el modo prueba.");

        Header("Texto");
        var scale = cfg.OverlayScale;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Tamaño del texto", ref scale, 1f, 5f, "%.1fx")) { cfg.OverlayScale = scale; changed = true; }
        var linger = cfg.LingerSeconds;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Segundos visibles tras el casteo", ref linger, 0f, 5f, "%.1f s")) { cfg.LingerSeconds = linger; changed = true; }
        var nextScale = cfg.NextScale;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Tamaño de la línea «Siguiente»", ref nextScale, 0.3f, 1.5f, "%.1fx")) { cfg.NextScale = nextScale; changed = true; }

        Header("Fondo del marco");
        var bg = cfg.OverlayBackground;
        if (ImGui.ColorEdit4("Color de fondo (la barra de abajo es la transparencia; al mínimo, sin fondo)", ref bg, ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.AlphaPreviewHalf)) { cfg.OverlayBackground = bg; changed = true; }
        var rounding = cfg.OverlayRounding;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Esquinas redondeadas", ref rounding, 0f, 20f, "%.0f")) { cfg.OverlayRounding = rounding; changed = true; }

        Header("Barra de casteo");
        changed |= Check("Mostrar la barra con el tiempo de casteo", cfg.ShowCastBar, v => cfg.ShowCastBar = v);
        using (ImRaii.Disabled(!cfg.ShowCastBar))
        {
            changed |= Check("Usar el color del aviso para la barra", cfg.BarUseCalloutColor, v => cfg.BarUseCalloutColor = v);
            using (ImRaii.Disabled(cfg.BarUseCalloutColor))
            {
                var fill = cfg.BarFillColor;
                if (ImGui.ColorEdit4("Color de la barra", ref fill, ImGuiColorEditFlags.AlphaBar)) { cfg.BarFillColor = fill; changed = true; }
            }
            var barBg = cfg.BarBackground;
            if (ImGui.ColorEdit4("Fondo de la barra", ref barBg, ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.AlphaPreviewHalf)) { cfg.BarBackground = barBg; changed = true; }
            var barText = cfg.BarTextColor;
            if (ImGui.ColorEdit4("Texto de la barra (habilidad y segundos)", ref barText, ImGuiColorEditFlags.AlphaBar)) { cfg.BarTextColor = barText; changed = true; }
            var barW = cfg.BarWidth;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Ancho de la barra", ref barW, 80f, 800f, "%.0f")) { cfg.BarWidth = barW; changed = true; }
            var barH = cfg.BarHeight;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Alto de la barra", ref barH, 0f, 60f, barH <= 0 ? "automático" : "%.0f")) { cfg.BarHeight = barH < 2 ? 0 : barH; changed = true; }
        }

        ImGui.Spacing();
        ImGui.Separator();
        if (ImGui.Button("Restaurar fondo y barra")) { cfg.ResetFrameStyle(); changed = true; }
        ImGui.SameLine();
        if (ImGui.Button("Probar aviso##aspecto")) plugin.Watcher.Test(0);

        Save(changed);
    }

    // ================= Tipos y colores =================

    private void DrawTypes()
    {
        var cfg = plugin.Configuration;
        var changed = false;

        Header("Qué tipos de aviso mostrar y en qué color");
        ImGui.TextDisabled("Desmarca un tipo para no verlo. El color se usa en el texto (y en la barra, si así lo eliges en «Aspecto»).");
        ImGui.Spacing();
        foreach (var (id, label, _) in Configuration.CategoryDefaults)
        {
            var style = cfg.Category(id);
            using var pid = ImRaii.PushId(id);
            var on = style.Enabled;
            if (ImGui.Checkbox("##on", ref on)) { style.Enabled = on; changed = true; }
            ImGui.SameLine();
            var col = style.Color;
            if (ImGui.ColorEdit4(label, ref col, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { style.Color = col; changed = true; }
        }

        Save(changed);
    }

    // ================= Sonido y mensajes =================

    private void DrawSound()
    {
        var cfg = plugin.Configuration;
        var changed = false;

        Header("Además del texto en pantalla");
        changed |= Check("Mensaje del juego en el centro de la pantalla", cfg.ShowToast, v => cfg.ShowToast = v);
        changed |= Check("Escribirlo en el chat (solo lo ves tú)", cfg.EchoToChat, v => cfg.EchoToChat = v);

        Header("Voz");
        changed |= Check("Leer los avisos en voz alta (voz de Windows)", cfg.UseTts, v => cfg.UseTts = v);
        using (ImRaii.Disabled(!cfg.UseTts))
        {
            var rate = cfg.TtsRate;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Velocidad de la voz", ref rate, -5, 10)) { cfg.TtsRate = rate; changed = true; }
            var vol = cfg.TtsVolume;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Volumen", ref vol, 0, 100)) { cfg.TtsVolume = vol; changed = true; }
        }
        if (plugin.Speech.VoiceName != null) ImGui.TextDisabled($"Voz: {plugin.Speech.VoiceName}");
        if (plugin.Speech.LastError != null) ImGui.TextColored(ErrorColor, $"La voz no funciona en este equipo: {plugin.Speech.LastError}");
        ImGui.TextDisabled("Para que hable en español, instala una voz en español en Windows (Configuración → Hora e idioma → Voz).");

        ImGui.Spacing();
        ImGui.Separator();
        if (ImGui.Button("Probar aviso##sonido")) plugin.Watcher.Test(0);

        Save(changed);
    }

    private static void Header(string text)
    {
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), text);
        ImGui.Separator();
    }

    private static bool Check(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value)) return false;
        set(value);
        return true;
    }

    private static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    // ================= Avisos (buscador) =================

    private void DrawBrowser()
    {
        ImGui.TextDisabled($"Base de datos: {Database.Shapes.Count} habilidades descritas y {Database.Variants.Count} con elección. Tus cambios: {plugin.Overrides.Count}.");
        if (ImGui.SmallButton("Abrir carpeta de mis avisos")) OpenFolder(Path.GetDirectoryName(plugin.Overrides.FilePath)!);
        ImGui.SameLine();
        if (ImGui.SmallButton("Recargar mis avisos")) plugin.Overrides.Load();
        ImGui.Spacing();
        ImGui.TextWrapped("Busca por combate, habilidad o texto (p. ej. \"Kamlanaut\", \"Ex2\", \"donut\"). Escribe tu texto para cambiar el aviso; déjalo vacío para usar el de serie.");

        ImGui.SetNextItemWidth(300);
        ImGui.InputTextWithHint("##buscar", "Buscar...", ref search, 100);
        ImGui.SameLine();
        ImGui.Checkbox("Solo los que he cambiado", ref onlyChanged);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(200);
        var catLabel = "Todas las categorías";
        foreach (var (id, label, _) in Configuration.CategoryDefaults) if (id == catFilter) catLabel = label;
        using (var combo = ImRaii.Combo("##cat", catLabel))
        {
            if (combo)
            {
                if (ImGui.Selectable("Todas las categorías", catFilter.Length == 0)) catFilter = "";
                foreach (var (id, label, _) in Configuration.CategoryDefaults)
                    if (ImGui.Selectable(label, id == catFilter)) catFilter = id;
            }
        }

        RefreshResults();

        if (search.Length < 2 && !onlyChanged && catFilter.Length == 0)
        {
            ImGui.TextDisabled($"Escribe al menos 2 letras para buscar entre las {Database.Rows.Count} habilidades.");
            return;
        }
        ImGui.TextDisabled(totalMatches > results.Count ? $"{totalMatches} resultados (se muestran {results.Count}; afina la búsqueda)" : $"{totalMatches} resultados");

        using var table = ImRaii.Table("browser", 8, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable);
        if (!table) return;
        SetupOverrideColumns(new[] { ("Combate", 170f), ("Habilidad", 140f), ("Aviso de serie", 170f) });

        for (var i = 0; i < results.Count; ++i)
        {
            var r = results[i];
            using var id = ImRaii.PushId((int)r.Id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.TextUnformatted(r.Encounter);
            ImGui.TableNextColumn(); ImGui.TextUnformatted(r.Ability);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"ID {r.Id} · en el juego: {CastWatcher.GetActionName(r.Id)}");
            ImGui.TableNextColumn(); ImGui.TextColored(plugin.Configuration.Category(r.Cat).Color, r.DefaultText);
            DrawOverrideCells(r.Id, r.Cat);
        }
    }

    private void RefreshResults()
    {
        if (search == lastSearch && onlyChanged == lastOnlyChanged && catFilter == lastCat && (!onlyChanged || plugin.Overrides.Count == lastOverrideCount)) return;
        lastOverrideCount = plugin.Overrides.Count;
        lastSearch = search;
        lastOnlyChanged = onlyChanged;
        lastCat = catFilter;
        results.Clear();
        totalMatches = 0;

        var needle = search.Trim().ToLowerInvariant();
        if (needle.Length < 2 && !onlyChanged && catFilter.Length == 0) return;

        foreach (var r in Database.Rows)
        {
            if (needle.Length > 0 && !r.Search.Contains(needle, StringComparison.Ordinal)) continue;
            if (onlyChanged && plugin.Overrides.Get(r.Id) == null) continue;
            if (catFilter.Length > 0 && r.Cat != catFilter) continue;
            ++totalMatches;
            if (results.Count < MaxRows) results.Add(r);
        }

        // Tus avisos de habilidades que no están en la base de datos
        if (onlyChanged || catFilter == "custom")
        {
            foreach (var o in plugin.Overrides.All)
            {
                if (Database.Shapes.ContainsKey(o.ActionId) || Database.Variants.ContainsKey(o.ActionId)) continue;
                var row = new BrowseRow { Id = o.ActionId, Encounter = o.Note ?? "", Ability = CastWatcher.GetActionName(o.ActionId), DefaultText = "—", Cat = "custom" };
                if (needle.Length > 0 && !$"{row.Encounter} {row.Ability} {o.Text} {o.ActionId}".ToLowerInvariant().Contains(needle, StringComparison.Ordinal)) continue;
                ++totalMatches;
                if (results.Count < MaxRows) results.Add(row);
            }
        }
    }

    // ================= Combates =================

    private string encounterSearch = "";
    private bool onlyDisabled;
    private bool onlyWithTimeline;
    private string? selectTab;

    private void DrawEncounters()
    {
        var cfg = plugin.Configuration;
        var current = plugin.Watcher.CurrentEncounter;
        var list = EncounterCatalog.All(plugin.Watcher);

        ImGui.TextWrapped("Todos los combates que conoce el plugin, por expansión y tipo de contenido. Despliega uno para ver lo que tiene de especial. Desmarca un combate para no recibir sus avisos (tus avisos propios siguen saliendo).");
        ImGui.Spacing();

        if (current != null)
        {
            var on = !cfg.DisabledEncounters.Contains(current);
            ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), $"Combate actual: {Title(list, current)}");
            ImGui.SameLine();
            if (ImGui.SmallButton(on ? "Desactivar avisos aquí" : "Activar avisos aquí"))
            {
                if (on) cfg.DisabledEncounters.Add(current); else cfg.DisabledEncounters.Remove(current);
                cfg.Save();
            }
        }
        else
        {
            ImGui.TextDisabled("Combate actual: se sabrá en cuanto el boss lance su primera habilidad conocida (o con /avisos combate).");
        }

        ImGui.Spacing();
        ImGui.SetNextItemWidth(280);
        ImGui.InputTextWithHint("##encsearch", "Buscar (boss, contenido, Savage, M3S...)", ref encounterSearch, 80);
        ImGui.SameLine();
        ImGui.Checkbox("Solo los desactivados", ref onlyDisabled);
        ImGui.SameLine();
        ImGui.Checkbox("Solo con línea de tiempo", ref onlyWithTimeline);
        ImGui.TextDisabled($"{list.Count} combates · {cfg.DisabledEncounters.Count} desactivados");
        ImGui.Separator();

        var needle = encounterSearch.Trim().ToLowerInvariant();
        bool Visible(EncounterInfo e) =>
            (needle.Length == 0 || e.Search.Contains(needle, StringComparison.Ordinal)) &&
            (!onlyDisabled || cfg.DisabledEncounters.Contains(e.Key)) &&
            (!onlyWithTimeline || e.TimelineSteps > 0);
        var filtering = needle.Length > 0 || onlyDisabled || onlyWithTimeline;

        var i = 0;
        while (i < list.Count)
        {
            // Expansión
            var exp = list[i].Expansion;
            var j = i;
            var count = 0;
            while (j < list.Count && list[j].Expansion == exp) { if (Visible(list[j])) ++count; ++j; }
            if (count > 0)
            {
                if (filtering) ImGui.SetNextItemOpen(true, ImGuiCond.Always);
                using var expNode = ImRaii.TreeNode($"{EncounterCatalog.ExpansionName(exp)} ({count})##exp{exp}");
                if (expNode) DrawCategories(list, i, j, Visible, filtering);
            }
            i = j;
        }
    }

    private void DrawCategories(List<EncounterInfo> list, int from, int to, Func<EncounterInfo, bool> visible, bool filtering)
    {
        var i = from;
        while (i < to)
        {
            var cat = list[i].Category;
            var j = i;
            var count = 0;
            while (j < to && list[j].Category == cat) { if (visible(list[j])) ++count; ++j; }
            if (count > 0)
            {
                if (filtering) ImGui.SetNextItemOpen(true, ImGuiCond.Always);
                using var catNode = ImRaii.TreeNode($"{EncounterCatalog.CategoryName(cat)} ({count})##cat{list[i].Expansion}{cat}");
                if (catNode)
                {
                    string? group = null;
                    for (var k = i; k < j; ++k)
                    {
                        var e = list[k];
                        if (!visible(e)) continue;
                        if (e.Group != null && e.Group != group)
                        {
                            group = e.Group;
                            ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1f), group);
                        }
                        using var indent = ImRaii.PushIndent(e.Group != null ? 12f : 0f, true);
                        DrawEncounter(e);
                    }
                }
            }
            i = j;
        }
    }

    private void DrawEncounter(EncounterInfo e)
    {
        var cfg = plugin.Configuration;
        using var id = ImRaii.PushId(e.Key);
        var on = !cfg.DisabledEncounters.Contains(e.Key);
        if (ImGui.Checkbox("##on", ref on))
        {
            if (on) cfg.DisabledEncounters.Remove(e.Key); else cfg.DisabledEncounters.Add(e.Key);
            cfg.Save();
        }
        ImGui.SameLine();
        var title = e.Group != null && e.Boss.Length > 0 ? e.Boss : e.Title;
        if (e.Key == plugin.Watcher.CurrentEncounter) title += "   (ahora)";
        using var node = ImRaii.TreeNode($"{title}##node");
        ImGui.SameLine();
        ImGui.TextDisabled(Badges(e));
        if (!node) return;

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
        if (ImGui.SmallButton("Ver y personalizar sus avisos"))
        {
            var parts = e.Key.Split(" · ");
            search = parts[^1].ToLowerInvariant();
            onlyChanged = false;
            catFilter = "";
            selectTab = "Personalizar avisos";
        }
        ImGui.Spacing();
    }

    private static string Badges(EncounterInfo e)
    {
        var b = new List<string>();
        if (e.TimelineSteps > 0) b.Add("línea de tiempo");
        if (e.Choices.Count > 0) b.Add($"{e.Choices.Count} con elección");
        if (e.Sequences > 0) b.Add($"{e.Sequences} secuencias");
        if (e.Markers.Count > 0) b.Add($"{e.Markers.Count} marcadores");
        if (e.Tethers.Count > 0) b.Add($"{e.Tethers.Count} tethers");
        if (e.Debuffs.Count > 0) b.Add($"{e.Debuffs.Count} estados");
        b.Add($"{e.Abilities} habilidades");
        return string.Join(" · ", b);
    }

    private static string Title(List<EncounterInfo> list, string key)
    {
        foreach (var e in list) if (e.Key == key) return e.Title;
        return EncounterInfo.Pretty(key);
    }

    // ================= Registro =================

    private void DrawLog()
    {
        ImGui.TextWrapped("Habilidades que han lanzado los enemigos (lo más reciente arriba). Desde aquí puedes cambiar o añadir el aviso de cualquiera.");
        if (ImGui.Button("Vaciar registro")) plugin.Watcher.Recent.Clear();

        var recent = plugin.Watcher.Recent.ToArray();
        if (recent.Length == 0)
        {
            ImGui.TextDisabled("Aún no se ha visto ningún casteo. Entra en un contenido y espera a que el boss lance algo.");
            return;
        }

        using var table = ImRaii.Table("log", 9, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable);
        if (!table) return;
        SetupOverrideColumns(new[] { ("Hora", 60f), ("Lanzador / habilidad", 200f), ("Cast", 40f), ("Aviso actual", 170f) });

        for (var i = 0; i < recent.Length; ++i)
        {
            var c = recent[i];
            using var id = ImRaii.PushId(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.TextUnformatted(c.Time.ToString("HH:mm:ss"));
            ImGui.TableNextColumn(); ImGui.TextUnformatted($"{c.Caster}: {c.ActionName}");
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"ID {c.ActionId}");
            ImGui.TableNextColumn(); ImGui.TextUnformatted($"{c.CastTime:0.0}");
            ImGui.TableNextColumn();
            var info = plugin.Watcher.Resolve(c.ActionId, ignoreFilters: true);
            if (info == null)
            {
                ImGui.TextDisabled("—");
            }
            else
            {
                var hidden = plugin.Overrides.Get(c.ActionId)?.Hide == true;
                var text = info.Label != null ? $"► {info.Label}: {info.Text}" : info.Text;
                if (hidden) ImGui.TextDisabled($"(oculto) {text}");
                else ImGui.TextColored(info.Color, text);
            }
            DrawOverrideCells(c.ActionId, info?.Cat ?? "custom");
        }
    }

    // ================= Celdas de edición (compartidas) =================

    private static void SetupOverrideColumns((string, float)[] leading)
    {
        ImGui.TableSetupScrollFreeze(0, 1);
        foreach (var (name, width) in leading) ImGui.TableSetupColumn(name, ImGuiTableColumnFlags.WidthFixed, width);
        ImGui.TableSetupColumn("Mi texto", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Color", ImGuiTableColumnFlags.WidthFixed, 50);
        ImGui.TableSetupColumn("Tamaño", ImGuiTableColumnFlags.WidthFixed, 80);
        ImGui.TableSetupColumn("Ocultar", ImGuiTableColumnFlags.WidthFixed, 50);
        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 50);
        ImGui.TableHeadersRow();
    }

    private void DrawOverrideCells(uint actionId, string cat)
    {
        var ov = plugin.Overrides.Get(actionId);

        // Mi texto
        ImGui.TableNextColumn();
        var text = ov?.Text ?? "";
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##text", "(de serie)", ref text, 200))
        {
            var o = plugin.Overrides.GetOrCreate(actionId);
            o.Text = string.IsNullOrWhiteSpace(text) ? null : text;
            plugin.Overrides.Changed(actionId);
        }

        // Color
        ImGui.TableNextColumn();
        var hasColor = ov?.Color != null;
        if (ImGui.Checkbox("##hascolor", ref hasColor))
        {
            var o = plugin.Overrides.GetOrCreate(actionId);
            o.Color = hasColor ? plugin.Configuration.Category(cat).Color : null;
            plugin.Overrides.Changed(actionId);
        }
        if (ov?.Color is Vector4 c)
        {
            ImGui.SameLine();
            if (ImGui.ColorEdit4("##color", ref c, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.AlphaBar))
            {
                ov.Color = c;
                plugin.Overrides.Changed(actionId);
            }
        }

        // Tamaño (1 = el general)
        ImGui.TableNextColumn();
        var scale = ov?.Scale ?? 1f;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##scale", ref scale, 0.5f, 3f, Math.Abs(scale - 1f) < 0.01f ? "normal" : "%.1fx"))
        {
            var o = plugin.Overrides.GetOrCreate(actionId);
            o.Scale = Math.Abs(scale - 1f) < 0.05f ? null : scale;
            plugin.Overrides.Changed(actionId);
        }

        // Ocultar
        ImGui.TableNextColumn();
        var hide = ov?.Hide ?? false;
        if (ImGui.Checkbox("##hide", ref hide))
        {
            var o = plugin.Overrides.GetOrCreate(actionId);
            o.Hide = hide;
            plugin.Overrides.Changed(actionId);
        }

        // Probar
        ImGui.TableNextColumn();
        if (ImGui.SmallButton("Probar")) plugin.Watcher.Test(actionId);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "No se pudo abrir la carpeta");
            Plugin.ChatGui.Print($"[Avisos] Carpeta: {path}");
        }
    }
}
