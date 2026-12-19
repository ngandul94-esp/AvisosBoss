using System.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

public sealed class MainWindow : Window
{
    private const int MaxRows = 250;
    private static readonly Vector4 ErrorColor = new(1f, 0.4f, 0.4f, 1f);

    private readonly Plugin plugin;
    private bool reportRequested;
    private readonly Dalamud.Interface.ImGuiFileDialog.FileDialogManager fileDialog = new();
    private bool exportLearned = true;
    private string importText = "";
    private Backup.Data? pendingImport;
    private string? backupMessage;
    private bool backupOk;
    private DateTime reportMessageUntil;

    /// <summary>Pide copiar el informe (desde el comando /avisos informe): se hace al dibujar la ventana.</summary>
    public void RequestReport()
    {
        reportRequested = true;
        IsOpen = true;
    }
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
        fileDialog.Draw();
        if (Database.LoadError != null) ImGui.TextColored(ErrorColor, $"Error en la base de datos: {Database.LoadError}");
        if (plugin.Overrides.LastError != null) ImGui.TextColored(ErrorColor, plugin.Overrides.LastError);

        // Interruptor general e informe de problemas, siempre a mano
        var cfgTop = plugin.Configuration;
        var enabled = cfgTop.Enabled;
        if (ImGui.Checkbox("Avisos activados", ref enabled)) plugin.SetEnabled(enabled);
        ImGui.SameLine();
        ImGui.TextDisabled("(también en la barra de arriba, junto al minimapa)");
        ImGui.SameLine(ImGui.GetContentRegionAvail().X - 190 * ImGuiHelpers.GlobalScale + ImGui.GetCursorPosX());
        if (ImGui.Button("Informar de un problema")) reportRequested = true;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Copia al portapapeles lo que ha pasado en los últimos 2 minutos (casteos, avisos, alarmas...). Pégalo en el chat para que se pueda corregir.");
        if (reportRequested)
        {
            reportRequested = false;
            ImGui.SetClipboardText(Diagnostics.BuildReport(plugin));
            reportMessageUntil = DateTime.Now.AddSeconds(8);
        }
        if (DateTime.Now < reportMessageUntil)
            ImGui.TextColored(new Vector4(0.5f, 1f, 0.6f, 1f), "Informe copiado al portapapeles. Pégalo en el chat explicando qué esperabas que pasara.");

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;
        Tab("Comportamiento", DrawBehavior);
        Tab("Aspecto", DrawLook);
        Tab("Tipos y colores", DrawTypes);
        Tab("Sonido y mensajes", DrawSound);
        Tab("Personalizar avisos", DrawBrowser);
        Tab("Ayuda para resolver", DrawSolutions);
        Tab("Combates", DrawEncounters);
        Tab("Perfiles", DrawProfiles);
        Tab("Exportar / importar", DrawBackup);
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
            changed |= Check("Avisar también si miro hacia una mirada (gaze): «¡NO LO MIRES! Date la vuelta»", cfg.GazeEnabled, v => cfg.GazeEnabled = v);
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
        var tls = plugin.Watcher.Timelines;
        ImGui.TextWrapped($"En los {tls.Count - tls.CactbotBosses} combates con línea de tiempo de BossMod (extremes, savages, ultimates, alliance raids...) avisa de lo que hará el boss después. Se activa o se le cambia el color en «Tipos y colores».");
        changed |= Check($"Usar también las líneas de tiempo de cactbot ({UsableCactbot(tls)} zonas más: mazmorras, pruebas y raids normales...)", cfg.UseCactbotTimelines, v => cfg.UseCactbotTimelines = v);
        ImGui.TextDisabled("Solo en las zonas en las que BossMod no tiene línea de tiempo. No hace falta tener cactbot instalado.");
        var zoneNow = Plugin.ClientState.TerritoryType;
        if (tls.ZoneHasBossMod(zoneNow)) ImGui.TextDisabled("Aquí: línea de tiempo de BossMod.");
        else if (tls.ZoneHasCactbot(zoneNow)) ImGui.TextDisabled("Aquí: línea de tiempo de cactbot.");
        var nextMax = cfg.NextMaxSeconds;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Avisar si falta como mucho", ref nextMax, 5f, 90f, "%.0f s")) { cfg.NextMaxSeconds = nextMax; changed = true; }
        changed |= Check("En combates sin línea de tiempo, aprenderla de mis intentos", cfg.UseLearnedTimelines, v => cfg.UseLearnedTimelines = v);
        ImGui.TextDisabled($"Se aprende por boss y solo avisa cuando al menos 2 intentos coinciden; si el boss ha variado, avisa «A o B». Bosses aprendidos: {plugin.Watcher.Learned.Count} (lista en la pestaña Combates).");

        Header("Recordatorio de mitigación");
        ImGui.TextWrapped("En los combates con línea de tiempo, avisa unos segundos antes de un raidwide o un tankbuster para que prepares la mitigación.");
        var mit = cfg.Category("mitigation");
        var mitOn = mit.Enabled;
        if (ImGui.Checkbox("Recordarme la mitigación", ref mitOn)) { mit.Enabled = mitOn; changed = true; }
        using (ImRaii.Disabled(!mit.Enabled))
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var lead = cfg.MitigationLead;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Con cuánta antelación", ref lead, 2f, 15f, "%.0f s")) { cfg.MitigationLead = lead; changed = true; }
            if (ImGui.RadioButton("Tanques y healers (los tankbusters, solo a tanques)", cfg.MitigationWho == MitigationWho.TanksAndHealers)) { cfg.MitigationWho = MitigationWho.TanksAndHealers; changed = true; }
            if (ImGui.RadioButton("Solo tanques", cfg.MitigationWho == MitigationWho.OnlyTanks)) { cfg.MitigationWho = MitigationWho.OnlyTanks; changed = true; }
            if (ImGui.RadioButton("Todos los roles", cfg.MitigationWho == MitigationWho.Everyone)) { cfg.MitigationWho = MitigationWho.Everyone; changed = true; }
        }

        Header("Mi plan de mitigación");
        ImGui.TextWrapped("En la chuleta de cada combate con línea de tiempo eliges qué habilidad tuya usar en cada raidwide y tankbuster (un plan por job). El plugin te avisa antes: «¡Usa Reprisal!», y te dice si está en recarga.");
        changed |= Check("Avisarme de mi plan de mitigación", cfg.PlanEnabled, v => cfg.PlanEnabled = v);
        if (cfg.PlanEnabled)
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var pl = cfg.PlanLead;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Con cuánta antelación", ref pl, 2f, 15f, "%.0f s")) { cfg.PlanLead = pl; changed = true; }
        }

        Header("Cambios de fase");
        ImGui.TextWrapped("Avisa cuando la vida del boss se acerca al % en el que cambia de fase («Cambio de fase al 65 % · queda 3 %»). El plugin aprende esos % de tus intentos (cuando el boss se vuelve inatacable a mitad de pelea) y también puedes escribirlos en la chuleta.");
        changed |= Check("Avisar de los cambios de fase", cfg.PhaseWarnings, v => cfg.PhaseWarnings = v);
        if (cfg.PhaseWarnings)
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var pp = cfg.PhaseLeadPct;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Avisar cuando falte menos de", ref pp, 1f, 15f, "%.0f %% de vida")) { cfg.PhaseLeadPct = pp; changed = true; }
        }

        Header("Para aprender los combates");
        changed |= Check("Abrir la chuleta del combate al empezar uno conocido", cfg.CheatSheetAuto, v => cfg.CheatSheetAuto = v);
        if (!cfg.CheatSheetAuto)
            changed |= Check("...o solo si tengo notas escritas de ese combate", cfg.CheatSheetIfNotes, v => cfg.CheatSheetIfNotes = v);
        changed |= Check("Apuntar con qué muero (sale en el resumen y en la chuleta: «Donde más mueres»)", cfg.TrackDeaths, v => cfg.TrackDeaths = v);
        var deathsHere = Deaths.Total(plugin.Watcher.FightKey);
        if (deathsHere > 0)
        {
            ImGui.TextDisabled($"Muertes apuntadas en este combate: {deathsHere}.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Borrarlas")) Deaths.Forget(plugin.Watcher.FightKey);
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Abrir chuleta")) { plugin.CheatSheet.Encounter = null; plugin.CheatSheet.IsOpen = true; }
        ImGui.TextUnformatted("Al acabar un combate o un wipe, resumen de los AoE que te pillaron:");
        if (ImGui.RadioButton("En una ventana", cfg.SummaryMode == SummaryMode.Window)) { cfg.SummaryMode = SummaryMode.Window; changed = true; }
        ImGui.SameLine();
        if (ImGui.RadioButton("En el chat", cfg.SummaryMode == SummaryMode.Chat)) { cfg.SummaryMode = SummaryMode.Chat; changed = true; }
        ImGui.SameLine();
        if (ImGui.RadioButton("No mostrarlo", cfg.SummaryMode == SummaryMode.Off)) { cfg.SummaryMode = SummaryMode.Off; changed = true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("Ver el último")) plugin.Summary.IsOpen = true;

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

        Header("Punto en los pies");
        ImGui.TextWrapped("Para saber si un AoE te da, el juego mira el centro de tu personaje (un punto), no todo el cuerpo. Este punto marca justo ese centro: si el punto está fuera del AoE, no te da.");
        changed |= Check("Mostrar un punto en los pies de mi personaje", cfg.HitboxDot, v => cfg.HitboxDot = v);
        using (ImRaii.Disabled(!cfg.HitboxDot))
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var hs = cfg.HitboxSize;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Tamaño del punto", ref hs, 1f, 15f, "%.0f px")) { cfg.HitboxSize = hs; changed = true; }
            var hc = cfg.HitboxColor;
            if (ImGui.ColorEdit4("Color del punto", ref hc, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { cfg.HitboxColor = hc; changed = true; }
            changed |= Check("Borde alrededor del punto", cfg.HitboxOutline, v => cfg.HitboxOutline = v);
            if (cfg.HitboxOutline)
            {
                ImGui.SameLine();
                var oc = cfg.HitboxOutlineColor;
                if (ImGui.ColorEdit4("##hitboxborde", ref oc, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { cfg.HitboxOutlineColor = oc; changed = true; }
            }
            changed |= Check("Cambiar de color si estoy dentro de un AoE", cfg.HitboxDangerColor, v => cfg.HitboxDangerColor = v);
            if (cfg.HitboxDangerColor)
            {
                ImGui.SameLine();
                var dc = cfg.HitboxDangerColorValue;
                if (ImGui.ColorEdit4("##hitboxpeligro", ref dc, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { cfg.HitboxDangerColorValue = dc; changed = true; }
                ImGui.TextDisabled("Usa el mismo cálculo que la alarma de AoE (funciona aunque la alarma esté apagada).");
            }
            changed |= Check("Anillo del tamaño de mi personaje (orientativo: lo que cuenta es el punto)", cfg.HitboxRing, v => cfg.HitboxRing = v);
            changed |= Check("Solo en combate", cfg.HitboxOnlyInCombat, v => cfg.HitboxOnlyInCombat = v);
            changed |= Check("Solo dentro de contenido (mazmorras, pruebas, raids...)", cfg.HitboxOnlyInDuty, v => cfg.HitboxOnlyInDuty = v);
        }

        Header("Barras de próximas habilidades");
        ImGui.TextWrapped("Como las de cactbot: un panel aparte con lo que va a hacer el boss en los próximos segundos; cada barra se llena hasta que la habilidad cae. Sale en los combates con línea de tiempo (BossMod o cactbot); con las aprendidas, solo la siguiente.");
        changed |= Check("Mostrar el panel de barras", cfg.BarsEnabled, v => cfg.BarsEnabled = v);
        using (ImRaii.Disabled(!cfg.BarsEnabled))
        {
            using var indent = ImRaii.PushIndent(20f, true);
            changed |= Check("Solo en combate", cfg.BarsOnlyInCombat, v => cfg.BarsOnlyInCombat = v);
            changed |= Check("Fijar el panel (no se puede mover ni pulsar; sin fondo)", cfg.BarsLocked, v => cfg.BarsLocked = v);
            var bs = cfg.BarsSeconds;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Mostrar lo que viene en los próximos", ref bs, 10f, 60f, "%.0f s")) { cfg.BarsSeconds = bs; changed = true; }
            var bm = cfg.BarsMax;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Barras como mucho", ref bm, 1, 10)) { cfg.BarsMax = bm; changed = true; }
            var bw = cfg.BarsWidth;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Ancho de las barras", ref bw, 150f, 700f, "%.0f")) { cfg.BarsWidth = bw; changed = true; }
            var bh = cfg.BarsHeight;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Alto de las barras", ref bh, 14f, 50f, "%.0f")) { cfg.BarsHeight = bh; changed = true; }
            var bt = cfg.BarsTextScale;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Tamaño del texto de las barras", ref bt, 0.7f, 2.5f, "%.1fx")) { cfg.BarsTextScale = bt; changed = true; }
            var soon = cfg.BarsSoonSeconds;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Resaltar cuando falten menos de", ref soon, 0f, 10f, "%.0f s")) { cfg.BarsSoonSeconds = soon; changed = true; }
            changed |= Check("Color de cada barra según el tipo de aviso", cfg.BarsUseCategoryColor, v => cfg.BarsUseCategoryColor = v);
            if (!cfg.BarsUseCategoryColor)
            {
                var c = cfg.BarsColor;
                if (ImGui.ColorEdit4("Color de las barras", ref c, ImGuiColorEditFlags.NoInputs)) { cfg.BarsColor = c; changed = true; }
            }
            var barsBg = cfg.BarsBackground;
            if (ImGui.ColorEdit4("Fondo de las barras", ref barsBg, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { cfg.BarsBackground = barsBg; changed = true; }
            ImGui.TextDisabled("Con el modo prueba activado se ven barras de ejemplo para colocarlo.");
        }

        Header("Iconos y barra de arriba");
        changed |= Check("Icono de la habilidad delante de cada aviso", cfg.ShowActionIcons, v => cfg.ShowActionIcons = v);
        var bar = cfg.ShowInServerBar;
        if (ImGui.Checkbox("Interruptor «Avisos: ON/OFF» en la barra de arriba, junto al minimapa", ref bar))
        {
            cfg.ShowInServerBar = bar;
            changed = true;
            plugin.UpdateServerBar();
        }

        Header("Texto");
        var scale = cfg.OverlayScale;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Tamaño del texto", ref scale, 1f, 5f, "%.1fx")) { cfg.OverlayScale = scale; changed = true; }
        changed |= Check("Textos cortos: solo la palabra clave («CONO», «JUNTA», «REPARTE»...)", cfg.ShortTexts, v => cfg.ShortTexts = v);
        changed |= Check("Juntar en una línea los avisos que caen a la vez («CONO + JUNTA»)", cfg.GroupSimultaneous, v => cfg.GroupSimultaneous = v);
        if (cfg.GroupSimultaneous)
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var gs = cfg.GroupSeconds;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Se juntan si caen con menos de", ref gs, 0.2f, 3f, "%.1f s de diferencia")) { cfg.GroupSeconds = gs; changed = true; }
        }
        var linger = cfg.LingerSeconds;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Segundos visibles tras el casteo", ref linger, 0f, 5f, "%.1f s")) { cfg.LingerSeconds = linger; changed = true; }
        var nextScale = cfg.NextScale;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Tamaño de la línea «Siguiente»", ref nextScale, 0.3f, 1.5f, "%.1fx")) { cfg.NextScale = nextScale; changed = true; }

        Header("Steam Deck");
        ImGui.TextWrapped(Deck.Detected
            ? "Estás en la Steam Deck: se usan estos ajustes en lugar de los de arriba."
            : "No estás en la Steam Deck. Estos ajustes se aplican solos cuando el plugin se abre en la Deck (y se copian al exportar).");
        changed |= Check("Usar ajustes propios en la Steam Deck", cfg.DeckAdjust, v => cfg.DeckAdjust = v);
        using (ImRaii.Disabled(!cfg.DeckAdjust))
        {
            using var indent = ImRaii.PushIndent(20f, true);
            var mode = (int)cfg.DeckMode;
            ImGui.SetNextItemWidth(220);
            if (ImGui.Combo("Cuándo", ref mode, "Solo en la Steam Deck (automático)\0Siempre (para probarlo en el PC)\0Nunca\0")) { cfg.DeckMode = (DeckMode)mode; changed = true; }
            var ds = cfg.DeckScale;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Tamaño del texto en la Deck", ref ds, 1f, 5f, "%.1fx")) { cfg.DeckScale = ds; changed = true; }
            changed |= Check("Textos cortos en la Deck", cfg.DeckShortTexts, v => cfg.DeckShortTexts = v);
            var dm = cfg.DeckMaxLines;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Avisos a la vez como mucho", ref dm, 0, 8, dm == 0 ? "sin límite" : "%d")) { cfg.DeckMaxLines = dm; changed = true; }
            ImGui.TextDisabled("Si hay más, se ven los que van a caer antes. Los perfiles no cambian estos ajustes.");
        }

        Header("Debuffs de bosses sobre ti");
        if (ImGui.RadioButton("Como en el juego: icono con el tiempo dentro", cfg.DebuffStyle == DebuffStyle.Icons)) { cfg.DebuffStyle = DebuffStyle.Icons; changed = true; }
        ImGui.SameLine();
        if (ImGui.RadioButton("Como un aviso más (texto y barra)", cfg.DebuffStyle == DebuffStyle.Text)) { cfg.DebuffStyle = DebuffStyle.Text; changed = true; }
        using (ImRaii.Disabled(cfg.DebuffStyle != DebuffStyle.Icons))
        {
            ImGui.TextUnformatted("Posición:");
            ImGui.SameLine();
            if (ImGui.RadioButton("A la derecha de los avisos", cfg.DebuffPlacement == DebuffPlacement.Right)) { cfg.DebuffPlacement = DebuffPlacement.Right; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("Debajo de los avisos", cfg.DebuffPlacement == DebuffPlacement.Below)) { cfg.DebuffPlacement = DebuffPlacement.Below; changed = true; }
            var dsz = cfg.DebuffIconSize;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderFloat("Tamaño de los iconos", ref dsz, 24f, 96f, "%.0f")) { cfg.DebuffIconSize = dsz; changed = true; }
        }
        ImGui.TextDisabled("El color del borde se cambia en «Tipos y colores» (Debuffs de bosses sobre ti).");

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

    // ================= Ayuda para resolver =================

    private Solution? editing;
    private Solution? editingOriginal;
    private bool editingIsNew;
    private string solutionFilter = "";

    private void DrawSolutions()
    {
        var cfg = plugin.Configuration;
        var changed = false;
        ImGui.TextWrapped("Te dice qué hacer en algunas mecánicas según el debuff que llevas: «Ponte en el lado ROJO», «Ve a la zona ALTA»... Sale en el marco de avisos, en su propio color (se cambia en «Tipos y colores»).");
        changed |= Check("Ayuda para resolver activada", cfg.SolutionsEnabled, v => cfg.SolutionsEnabled = v);

        using (ImRaii.Disabled(!cfg.SolutionsEnabled))
        {
            Header("Mis soluciones");
            ImGui.TextWrapped("Crea las tuyas: elige cuándo (un debuff tuyo, la habilidad que castea el boss, un marcador sobre tu cabeza o un tether contigo; se pueden combinar) y el texto que quieres ver.");
            if (ImGui.Button("+ Nueva solución"))
            {
                editing = new Solution { Id = Guid.NewGuid().ToString("N")[..8], Source = "Mío", Zone = Plugin.ClientState.TerritoryType };
                editingIsNew = true;
            }
            Solution? remove = null;
            foreach (var s in cfg.MySolutions)
            {
                using var id = ImRaii.PushId(s.Id);
                var on = s.Enabled;
                if (ImGui.Checkbox("##on", ref on)) { s.Enabled = on; changed = true; }
                ImGui.SameLine();
                ImGui.TextColored(cfg.Category("solution").Color, s.Text);
                ImGui.SameLine();
                ImGui.TextDisabled(Describe(s));
                ImGui.SameLine();
                if (ImGui.SmallButton("Editar"))
                {
                    editingOriginal = s;
                    editing = new Solution { Id = s.Id, Encounter = s.Encounter, Zone = s.Zone, Status = s.Status, Subject = s.Subject, Roles = s.Roles, MinStacks = s.MinStacks, Cast = s.Cast, Marker = s.Marker, Tether = s.Tether, Text = s.Text, Source = s.Source, Enabled = s.Enabled };
                    editingIsNew = false;
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Borrar") && ImGui.GetIO().KeyCtrl) remove = s;
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mantén Ctrl pulsado al hacer clic.");
            }
            if (cfg.MySolutions.Count == 0) ImGui.TextDisabled("Todavía no has creado ninguna.");
            if (remove != null) { cfg.MySolutions.Remove(remove); changed = true; }

            if (editing != null) changed |= DrawSolutionEditor(cfg);

            Header($"Soluciones incluidas ({Solutions.BuiltIn.Count})");
            ImGui.TextWrapped("Sacadas de BossMod y traducidas, más alguna hecha a mano (como la de Angra Mainyu). Desmarca las que no quieras.");
            ImGui.SetNextItemWidth(260);
            ImGui.InputTextWithHint("##solfilter", "Buscar combate o texto", ref solutionFilter, 60);
            foreach (var s in Solutions.BuiltIn)
            {
                var label = Solutions.EncounterLabel(s.Encounter);
                if (solutionFilter.Length > 0 && !label.Contains(solutionFilter, StringComparison.OrdinalIgnoreCase) && !s.Text.Contains(solutionFilter, StringComparison.OrdinalIgnoreCase)) continue;
                using var id = ImRaii.PushId(s.Id);
                var on = !cfg.DisabledSolutions.Contains(s.Id);
                if (ImGui.Checkbox("##on", ref on))
                {
                    if (on) cfg.DisabledSolutions.Remove(s.Id);
                    else cfg.DisabledSolutions.Add(s.Id);
                    changed = true;
                }
                ImGui.SameLine();
                ImGui.TextColored(cfg.Category("solution").Color, s.Text);
                ImGui.SameLine();
                ImGui.TextDisabled($"{label} · {Describe(s)}");
            }
            ImGui.Spacing();
            ImGui.TextUnformatted("Contadores de gente dentro del círculo:");
            foreach (var r in Solutions.CountRules)
            {
                using var id = ImRaii.PushId(r.Id);
                var on = !cfg.DisabledSolutions.Contains(r.Id);
                if (ImGui.Checkbox("##on", ref on))
                {
                    if (on) cfg.DisabledSolutions.Remove(r.Id);
                    else cfg.DisabledSolutions.Add(r.Id);
                    changed = true;
                }
                ImGui.SameLine();
                ImGui.TextColored(cfg.Category("solution").Color, $"{r.Name}: «dentro N · bien / ¡que salga o entre uno!»");
                ImGui.SameLine();
                ImGui.TextDisabled($"{Solutions.EncounterLabel(r.Encounter)} · seguro si el número no es múltiplo de {r.Multiple}");
            }
            ImGui.TextDisabled("Las soluciones de BossMod son las sencillas que dependen de un debuff tuyo. Para posiciones más complicadas, el radar de BossMod.");
        }
        if (changed) cfg.Save();
    }

    private string Describe(Solution s)
    {
        var parts = new List<string>();
        if (s.Status != 0)
        {
            var who = s.Subject switch { 1 => "si un enemigo tiene", 2 => "si tu objetivo tiene", _ => "si tienes" };
            parts.Add($"{who} «{Solutions.StatusName(s.Status)}»{(s.MinStacks > 0 ? $" ×{s.MinStacks}" : "")}");
        }
        if (s.Roles.Length > 0)
        {
            var names = new List<string>();
            foreach (var r in s.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var i = Array.IndexOf(Solutions.RoleIds, r);
                names.Add(i >= 0 ? Solutions.RoleNames[i] : r);
            }
            parts.Add("solo " + string.Join("/", names));
        }
        if (s.Cast != 0) parts.Add($"mientras castea «{Solutions.ActionName(s.Cast)}»");
        if (s.Marker != 0) parts.Add($"si te ponen el marcador {s.Marker}{MarkerName(s.Marker)}");
        if (s.Tether != 0) parts.Add($"si tienes el tether {s.Tether}{TetherName(s.Tether)}");
        if (s.Zone != 0)
        {
            var terr = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(s.Zone);
            parts.Add($"en {terr?.PlaceName.ValueNullable?.Name.ExtractText() ?? s.Zone.ToString()}");
        }
        return string.Join(", ", parts);
    }

    private string MarkerName(uint id)
    {
        var t = Extras.IconText(id, plugin.Watcher.CurrentEncounter);
        return t != null ? $" ({t})" : "";
    }

    private string TetherName(uint id)
    {
        var t = Extras.TetherText(id, plugin.Watcher.CurrentEncounter);
        return t != null ? $" ({t})" : "";
    }

    private bool DrawSolutionEditor(Configuration cfg)
    {
        var s = editing!;
        var changed = false;
        using var child = ImRaii.Child("##soleditor", new Vector2(-1, 470 * ImGuiHelpers.GlobalScale), true);
        ImGui.TextColored(new Vector4(1f, 0.85f, 0.4f, 1f), editingIsNew ? "Nueva solución" : "Editar solución");

        var text = s.Text;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##soltext", "Texto que quieres ver (p. ej. «Ponte en el lado ROJO»)", ref text, 120)) s.Text = text;

        // Debuff: los que llevas ahora, o su número
        ImGui.TextUnformatted($"Debuff: {(s.Status == 0 ? "(ninguno)" : $"{Solutions.StatusName(s.Status)} ({s.Status})")}");
        ImGui.SameLine();
        if (s.Status != 0 && ImGui.SmallButton("Quitar##st")) s.Status = 0;
        var mine = new List<uint>();
        var player = Plugin.ObjectTable.LocalPlayer;
        if (player != null)
            foreach (var status in player.StatusList)
                if (status.StatusId != 0 && !mine.Contains(status.StatusId)) mine.Add(status.StatusId);
        if (mine.Count > 0)
        {
            ImGui.TextDisabled("Lo que llevas ahora (pulsa para elegirlo):");
            foreach (var sid in mine)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"{Solutions.StatusName(sid)}##st{sid}")) s.Status = sid;
            }
        }
        else ImGui.TextDisabled("Cuando lleves el debuff, ábrelo aquí y podrás elegirlo con un clic.");
        var subject = s.Subject;
        ImGui.SetNextItemWidth(220);
        if (ImGui.Combo("Sobre quién está el estado", ref subject, "Sobre mí\0Sobre un enemigo (el boss...)\0Sobre mi objetivo\0")) s.Subject = subject;
        if (s.Subject != 0)
        {
            var tgt = Plugin.TargetManager.Target as Dalamud.Game.ClientState.Objects.Types.IBattleChara;
            if (tgt != null && tgt.StatusList.Length > 0)
            {
                ImGui.TextDisabled("Estados de tu objetivo ahora:");
                foreach (var status in tgt.StatusList)
                {
                    if (status.StatusId == 0) continue;
                    ImGui.SameLine();
                    if (ImGui.SmallButton($"{Solutions.StatusName(status.StatusId)}##tst{status.StatusId}")) s.Status = status.StatusId;
                }
            }
        }
        var st = (int)s.Status;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("Número del estado", ref st)) s.Status = (uint)Math.Max(0, st);
        var stacks = s.MinStacks;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("Acumulaciones mínimas (0 = da igual)", ref stacks)) s.MinStacks = Math.Max(0, stacks);

        // Casteo: opcional, de los recientes
        ImGui.Spacing();
        ImGui.TextUnformatted($"Solo mientras el boss castea: {(s.Cast == 0 ? "(no hace falta)" : $"{Solutions.ActionName(s.Cast)} ({s.Cast})")}");
        ImGui.SameLine();
        if (s.Cast != 0 && ImGui.SmallButton("Quitar##cast")) s.Cast = 0;
        var recent = plugin.Watcher.Recent;
        if (recent.Count > 0)
        {
            var label = "Elegir de los casteos recientes...";
            ImGui.SetNextItemWidth(320);
            using var combo = ImRaii.Combo("##recentcasts", label);
            if (combo)
            {
                var seen = new HashSet<uint>();
                for (var i = recent.Count - 1; i >= 0 && seen.Count < 30; --i)
                {
                    var c = recent[i];
                    if (!seen.Add(c.ActionId)) continue;
                    if (ImGui.Selectable($"{c.ActionName} ({c.ActionId}) · {c.Caster}")) s.Cast = c.ActionId;
                }
            }
        }
        var ca = (int)s.Cast;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("Número de la habilidad", ref ca)) s.Cast = (uint)Math.Max(0, ca);

        // Marcador sobre tu cabeza
        ImGui.Spacing();
        ImGui.TextUnformatted($"Si te ponen el marcador: {(s.Marker == 0 ? "(no hace falta)" : $"{s.Marker}{MarkerName(s.Marker)}")}");
        ImGui.SameLine();
        if (s.Marker != 0 && ImGui.SmallButton("Quitar##mk")) s.Marker = 0;
        var recentMarkers = plugin.Watcher.RecentMyMarkers;
        if (recentMarkers.Count > 0)
        {
            ImGui.TextDisabled("Últimos marcadores que te han puesto:");
            foreach (var m in recentMarkers)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"{m}{MarkerName(m)}##mk{m}")) s.Marker = m;
            }
        }
        var mk = (int)s.Marker;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("Número del marcador", ref mk)) s.Marker = (uint)Math.Max(0, mk);

        // Tether contigo
        ImGui.Spacing();
        ImGui.TextUnformatted($"Si tienes el tether: {(s.Tether == 0 ? "(no hace falta)" : $"{s.Tether}{TetherName(s.Tether)}")}");
        ImGui.SameLine();
        if (s.Tether != 0 && ImGui.SmallButton("Quitar##tt")) s.Tether = 0;
        var tethersNow = new List<TetherNow>();
        Events.ReadTethers(tethersNow);
        var mineT = tethersNow.FindAll(t => Events.IsMe(t.SourceId) || Events.IsMe(t.TargetId));
        if (mineT.Count > 0)
        {
            ImGui.TextDisabled("Tethers que tienes ahora:");
            foreach (var t in mineT)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"{t.TetherId}{TetherName(t.TetherId)}##tt{t.TetherId}")) s.Tether = t.TetherId;
            }
        }
        var tt = (int)s.Tether;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt("Número del tether", ref tt)) s.Tether = (uint)Math.Max(0, tt);

        // Para qué roles
        ImGui.Spacing();
        ImGui.TextUnformatted("Solo para estos roles (ninguno marcado = todos):");
        var roles = new List<string>(s.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries));
        for (var r = 0; r < Solutions.RoleIds.Length; ++r)
        {
            ImGui.SameLine();
            var on = roles.Contains(Solutions.RoleIds[r]);
            if (ImGui.Checkbox($"{Solutions.RoleNames[r]}##role{r}", ref on))
            {
                if (on) roles.Add(Solutions.RoleIds[r]);
                else roles.Remove(Solutions.RoleIds[r]);
                s.Roles = string.Join(",", roles);
            }
        }

        // Dónde
        ImGui.Spacing();
        var here = Plugin.ClientState.TerritoryType;
        var onlyHere = s.Zone != 0;
        if (ImGui.Checkbox("Solo en esta zona", ref onlyHere)) s.Zone = onlyHere ? (s.Zone != 0 ? s.Zone : here) : 0;
        if (s.Zone != 0 && s.Zone != here)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Cambiar a la zona actual")) s.Zone = here;
        }
        ImGui.TextDisabled(s.Zone == 0 ? "Valdrá en cualquier sitio en el que lleves ese debuff." : Describe(new Solution { Zone = s.Zone }));

        ImGui.Spacing();
        var valid = s.Text.Trim().Length > 0 && Solutions.HasCondition(s);
        using (ImRaii.Disabled(!valid))
        {
            if (ImGui.Button("Guardar"))
            {
                s.Text = s.Text.Trim();
                if (editingIsNew) cfg.MySolutions.Add(s);
                else
                {
                    var i = editingOriginal != null ? cfg.MySolutions.IndexOf(editingOriginal) : -1;
                    if (i >= 0) cfg.MySolutions[i] = s;
                    else cfg.MySolutions.Add(s);
                }
                editing = null;
                editingOriginal = null;
                changed = true;
            }
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancelar")) editing = null;
        if (!valid) ImGui.TextDisabled("Pon un texto y al menos una condición: debuff, habilidad, marcador o tether.");
        return changed;
    }

    private int? usableCactbot;
    private int UsableCactbot(Timelines tls) => usableCactbot ??= tls.UsableCactbotZones();

    private void DrawBackup()
    {
        ImGui.TextWrapped("Para tener las mismas opciones en otro ordenador (por ejemplo, en el PC y en la Steam Deck): exporta aquí y luego importa allí. Se copian todos los ajustes, los colores, los perfiles y sus reglas, los combates desactivados, tus avisos personalizados, tus notas de los combates y el registro de muertes.");
        ImGui.Checkbox("Incluir también las líneas de tiempo aprendidas", ref exportLearned);
        ImGui.Spacing();

        Header("Exportar");
        if (ImGui.Button("Guardar en un archivo..."))
        {
            fileDialog.SaveFileDialog("Guardar opciones de Avisos de Boss", ".json", $"AvisosBoss-{DateTime.Now:yyyy-MM-dd}", ".json", (ok, path) =>
            {
                if (!ok) return;
                try
                {
                    System.IO.File.WriteAllText(path, Backup.ToJson(Backup.Collect(plugin, exportLearned)), System.Text.Encoding.UTF8);
                    SetBackupMessage(true, $"Guardado en {path}");
                }
                catch (Exception e)
                {
                    SetBackupMessage(false, $"No se pudo guardar: {e.Message}");
                }
            }, null, true);
        }
        ImGui.SameLine();
        if (ImGui.Button("Copiar como código"))
        {
            ImGui.SetClipboardText(Backup.ToCode(Backup.Collect(plugin, exportLearned)));
            SetBackupMessage(true, "Código copiado al portapapeles. Pégalo donde puedas abrirlo en el otro ordenador (un mensaje a ti mismo, una nota...).");
        }
        ImGui.TextDisabled("El archivo lo puedes pasar con un USB, una carpeta en la nube... En la Steam Deck, el diálogo te deja elegir la carpeta.");

        Header("Importar");
        if (ImGui.Button("Cargar desde un archivo..."))
        {
            fileDialog.OpenFileDialog("Cargar opciones de Avisos de Boss", ".json", (ok, path) =>
            {
                if (!ok) return;
                try
                {
                    PrepareImport(System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8));
                }
                catch (Exception e)
                {
                    SetBackupMessage(false, $"No se pudo leer el archivo: {e.Message}");
                }
            });
        }
        ImGui.SameLine();
        if (ImGui.Button("Pegar código del portapapeles")) PrepareImport(ImGui.GetClipboardText());
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##codigo", "...o pega aquí el código (empieza por AVISOS1:) y pulsa Leer", ref importText, 200000);
        if (importText.Length > 0 && ImGui.Button("Leer código")) PrepareImport(importText);

        if (pendingImport != null)
        {
            var d = pendingImport;
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(1f, 0.85f, 0.4f, 1f), "¿Sustituir tus opciones actuales por esta copia?");
            ImGui.BulletText($"Exportada el {d.Exported:dd/MM/yyyy HH:mm} con la versión {d.PluginVersion}");
            ImGui.BulletText($"{d.Profiles.Count} perfiles · {d.DisabledEncounters.Count} combates desactivados");
            ImGui.BulletText(d.CustomCallouts != null ? "Incluye tus avisos personalizados (sustituyen a los de aquí)" : "Sin avisos personalizados (se conservan los de aquí)");
            ImGui.BulletText(d.Learned != null ? "Incluye líneas aprendidas (sustituyen a las de aquí)" : "Sin líneas aprendidas (se conservan las de aquí)");
            if (ImGui.Button("Sí, importar"))
            {
                var ok = Backup.Apply(plugin, d, out var msg);
                SetBackupMessage(ok, msg);
                pendingImport = null;
                importText = "";
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancelar")) pendingImport = null;
        }

        if (backupMessage != null)
        {
            ImGui.Spacing();
            ImGui.PushTextWrapPos();
            ImGui.TextColored(backupOk ? new Vector4(0.5f, 1f, 0.6f, 1f) : ErrorColor, backupMessage);
            ImGui.PopTextWrapPos();
        }
    }

    private void PrepareImport(string text)
    {
        pendingImport = Backup.Parse(text, out var err);
        if (pendingImport == null) SetBackupMessage(false, err ?? "No se pudo leer.");
        else backupMessage = null;
    }

    private void SetBackupMessage(bool ok, string msg)
    {
        backupOk = ok;
        backupMessage = msg;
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

    private void DrawLearned()
    {
        var learned = plugin.Watcher.Learned;
        using var node = ImRaii.TreeNode($"Líneas de tiempo aprendidas ({learned.Count} bosses)###learned");
        if (!node) return;
        ImGui.TextWrapped("Bosses sin línea de tiempo de BossMod que el plugin ha aprendido de tus intentos. «Siguiente» se avisa a partir de 2 intentos que coincidan.");
        if (learned.Count == 0)
        {
            ImGui.TextDisabled("Todavía ninguno.");
            return;
        }
        var current = learned.CurrentKey;
        string? forget = null;
        var terr = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>();
        foreach (var (key, line) in learned.Lines.OrderByDescending(kv => kv.Value.Updated))
        {
            using var id = ImRaii.PushId(key);
            var place = terr.GetRowOrDefault(line.Territory)?.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
            var longest = line.Attempts.Count == 0 ? 0 : line.Attempts.Max(a => a.Count == 0 ? 0 : a[^1].T);
            var ready = line.Attempts.Count >= 2;
            var color = key == current ? new Vector4(1f, 0.8f, 0.4f, 1f) : ready ? new Vector4(0.6f, 1f, 0.6f, 1f) : new Vector4(0.75f, 0.75f, 0.75f, 1f);
            ImGui.TextColored(color, $"{line.Name}");
            ImGui.SameLine();
            ImGui.TextDisabled($"{place} · {line.Attempts.Count} intentos · el más largo {longest / 60:0}:{longest % 60:00} · {(ready ? "ya avisa" : "falta 1 intento")}");
            ImGui.SameLine();
            if (ImGui.SmallButton("Olvidar")) forget = key;
        }
        if (forget != null) learned.Forget(forget);
        if (ImGui.SmallButton("Olvidar todas") && ImGui.GetIO().KeyCtrl) learned.ForgetAll();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mantén Ctrl pulsado al hacer clic.");
        ImGui.Spacing();
    }

    private void DrawEncounters()
    {
        var cfg = plugin.Configuration;
        var current = plugin.Watcher.CurrentEncounter;
        var list = EncounterCatalog.All(plugin.Watcher);

        ImGui.TextWrapped("Todos los combates que conoce el plugin, por expansión y tipo de contenido. Despliega uno para ver lo que tiene de especial. Desmarca un combate para no recibir sus avisos (tus avisos propios siguen saliendo).");
        ImGui.Spacing();
        DrawLearned();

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

        CheatSheetWindow.DrawDetails(e, cfg);
        if (ImGui.SmallButton("Abrir como chuleta"))
        {
            plugin.CheatSheet.Encounter = e.Key;
            plugin.CheatSheet.IsOpen = true;
        }
        ImGui.SameLine();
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
        if (Notes.Has(e.Key)) b.Add("mis notas");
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

    // ================= Perfiles =================

    private string newProfileName = "";

    private void DrawProfiles()
    {
        var cfg = plugin.Configuration;
        ImGui.TextWrapped("Un perfil es una copia de todos tus ajustes (qué avisar, colores, tamaños, sonidos...). Puedes tener varios, por ejemplo uno discreto para mazmorras y otro con todo para savage, y hacer que cambien solos según el contenido. Los combates desactivados son comunes a todos los perfiles.");
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), cfg.ActiveProfile.Length > 0 ? $"Perfil en uso: {cfg.ActiveProfile}" : "Perfil en uso: ninguno (ajustes sueltos)");

        Header("Guardar los ajustes actuales");
        ImGui.SetNextItemWidth(220);
        ImGui.InputTextWithHint("##newprofile", "Nombre (p. ej. Savage)", ref newProfileName, 40);
        ImGui.SameLine();
        using (ImRaii.Disabled(newProfileName.Trim().Length == 0))
        {
            if (ImGui.Button("Guardar como perfil"))
            {
                var name = newProfileName.Trim();
                var existing = cfg.Profiles.Find(p => p.Name == name);
                if (existing != null) existing.Json = Profiles.Snapshot(cfg);
                else cfg.Profiles.Add(new Profile { Name = name, Json = Profiles.Snapshot(cfg) });
                cfg.ActiveProfile = name;
                newProfileName = "";
                cfg.Save();
            }
        }

        Header("Mis perfiles");
        if (cfg.Profiles.Count == 0) ImGui.TextDisabled("Todavía no tienes perfiles. Ajusta el plugin a tu gusto y guárdalo arriba con un nombre.");
        Profile? remove = null;
        foreach (var p in cfg.Profiles)
        {
            using var id = ImRaii.PushId(p.Name);
            ImGui.TextUnformatted(p.Name == cfg.ActiveProfile ? $"{p.Name}  (en uso)" : p.Name);
            ImGui.SameLine(220);
            if (ImGui.SmallButton("Aplicar")) Profiles.Apply(cfg, p);
            ImGui.SameLine();
            if (ImGui.SmallButton("Guardar aquí los ajustes actuales")) { p.Json = Profiles.Snapshot(cfg); cfg.ActiveProfile = p.Name; cfg.Save(); }
            ImGui.SameLine();
            if (ImGui.SmallButton("Borrar") && ImGui.GetIO().KeyCtrl) remove = p;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mantén Ctrl y pulsa");
        }
        if (remove != null)
        {
            cfg.Profiles.Remove(remove);
            foreach (var k in new List<string>(cfg.ProfileRules.Keys)) if (cfg.ProfileRules[k] == remove.Name) cfg.ProfileRules.Remove(k);
            if (cfg.ActiveProfile == remove.Name) cfg.ActiveProfile = "";
            cfg.Save();
        }

        DrawSharedProfiles();

        Header("Cambiar de perfil automáticamente");
        ImGui.TextDisabled($"Al entrar en una zona se aplica el perfil de su tipo de contenido. Ahora estás en: {Profiles.KindLabel(Profiles.CurrentKind())}.");
        foreach (var (kind, label) in Profiles.ContentKinds)
        {
            using var id = ImRaii.PushId(kind);
            cfg.ProfileRules.TryGetValue(kind, out var current);
            ImGui.TextUnformatted(label);
            ImGui.SameLine(220);
            ImGui.SetNextItemWidth(200);
            using var combo = ImRaii.Combo("##rule", string.IsNullOrEmpty(current) ? "(no cambiar)" : current);
            if (!combo) continue;
            if (ImGui.Selectable("(no cambiar)", string.IsNullOrEmpty(current))) { cfg.ProfileRules.Remove(kind); cfg.Save(); }
            foreach (var p in cfg.Profiles)
                if (ImGui.Selectable(p.Name, p.Name == current)) { cfg.ProfileRules[kind] = p.Name; cfg.Save(); }
        }
    }

    private string sharedImportName = "";
    private string? sharedSelected;
    private SharedProfiles.Shared? sharedLoaded;
    private bool sharedBusy;
    private bool sharedIncludeCallouts = true;
    private bool sharedApplyNow = true;
    private bool sharedIncludeSolutions = true;
    private string? sharedMessage;
    private bool sharedOk;
    private int shareIndex;
    private string shareDescription = "";
    private string shareAuthor = "";

    private void DrawSharedProfiles()
    {
        Header("Perfiles compartidos");
        ImGui.TextWrapped("Perfiles que se han subido al repositorio del plugin para que todos los puedan usar. Llevan los ajustes y también sus avisos personalizados.");
        if (SharedProfiles.Loading) ImGui.TextDisabled("Descargando la lista...");
        else if (ImGui.Button(SharedProfiles.List == null ? "Ver perfiles compartidos" : "Actualizar la lista")) SharedProfiles.Refresh();
        if (SharedProfiles.Error != null) ImGui.TextColored(ErrorColor, SharedProfiles.Error);

        var list = SharedProfiles.List;
        if (list != null)
        {
            if (list.Count == 0) ImGui.TextDisabled("Todavía no hay ningún perfil compartido.");
            foreach (var e in list)
            {
                using var id = ImRaii.PushId(e.Id);
                ImGui.TextColored(new Vector4(0.6f, 0.85f, 1f, 1f), e.Name);
                ImGui.SameLine();
                ImGui.TextDisabled($"{(e.Author.Length > 0 ? "de " + e.Author + " · " : "")}{(e.Callouts > 0 ? $"{e.Callouts} avisos editados · " : "")}{(e.Solutions > 0 ? $"{e.Solutions} soluciones · " : "")}{e.Updated}");
                ImGui.SameLine();
                using (ImRaii.Disabled(sharedBusy))
                {
                    if (ImGui.SmallButton("Importar..."))
                    {
                        sharedSelected = e.Id;
                        sharedLoaded = null;
                        sharedMessage = null;
                        sharedImportName = e.Name;
                        sharedBusy = true;
                        SharedProfiles.Download(e.Id).ContinueWith(t =>
                        {
                            sharedBusy = false;
                            if (t.IsCompletedSuccessfully && t.Result != null) sharedLoaded = t.Result;
                            else
                            {
                                sharedSelected = null;
                                sharedOk = false;
                                sharedMessage = "No se pudo descargar ese perfil.";
                            }
                        });
                    }
                }
                if (e.Description.Length > 0)
                {
                    using var ind = ImRaii.PushIndent(14f, true);
                    ImGui.PushTextWrapPos();
                    ImGui.TextDisabled(e.Description);
                    ImGui.PopTextWrapPos();
                }

                if (sharedSelected == e.Id && sharedLoaded != null)
                {
                    using var ind = ImRaii.PushIndent(14f, true);
                    ImGui.SetNextItemWidth(220);
                    ImGui.InputText("Guardarlo en Mis perfiles como", ref sharedImportName, 40);
                    if (plugin.Configuration.Profiles.Exists(p => p.Name == sharedImportName.Trim()))
                        ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), "Ya tienes un perfil con ese nombre: se sustituirá.");
                    ImGui.Checkbox($"Incluir sus avisos personalizados ({sharedLoaded.Callouts.Count})", ref sharedIncludeCallouts);
                    if (sharedIncludeCallouts && sharedLoaded.Callouts.Count > 0)
                        ImGui.TextDisabled("En esas habilidades sustituyen a los tuyos; el resto de tus avisos se queda igual.");
                    if (sharedLoaded.Solutions.Count > 0)
                    {
                        ImGui.Checkbox($"Incluir sus soluciones de «Ayuda para resolver» ({sharedLoaded.Solutions.Count})", ref sharedIncludeSolutions);
                        if (sharedIncludeSolutions) ImGui.TextDisabled("Se añaden a «Mis soluciones» (las tuyas se quedan).");
                    }
                    ImGui.Checkbox("Usarlo ya", ref sharedApplyNow);
                    using (ImRaii.Disabled(sharedImportName.Trim().Length == 0))
                    {
                        if (ImGui.Button("Importar"))
                        {
                            sharedMessage = SharedProfiles.Import(plugin, sharedLoaded, sharedImportName.Trim(), sharedIncludeCallouts, sharedApplyNow, sharedIncludeSolutions);
                            sharedOk = true;
                            sharedSelected = null;
                            sharedLoaded = null;
                        }
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancelar")) { sharedSelected = null; sharedLoaded = null; }
                }
            }
        }
        if (sharedMessage != null) ImGui.TextColored(sharedOk ? new Vector4(0.5f, 1f, 0.6f, 1f) : ErrorColor, sharedMessage);

        Header("Compartir un perfil mío");
        var cfg = plugin.Configuration;
        if (cfg.Profiles.Count == 0)
        {
            ImGui.TextDisabled("Guarda primero un perfil arriba.");
            return;
        }
        shareIndex = Math.Clamp(shareIndex, 0, cfg.Profiles.Count - 1);
        ImGui.SetNextItemWidth(220);
        using (var combo = ImRaii.Combo("Perfil##share", cfg.Profiles[shareIndex].Name))
        {
            if (combo)
                for (var i = 0; i < cfg.Profiles.Count; ++i)
                    if (ImGui.Selectable(cfg.Profiles[i].Name, i == shareIndex)) shareIndex = i;
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##sharedesc", "Descripción (para qué sirve, p. ej. «Discreto para mazmorras»)", ref shareDescription, 200);
        ImGui.SetNextItemWidth(220);
        ImGui.InputTextWithHint("##shareauthor", "Tu nombre (opcional)", ref shareAuthor, 40);
        if (ImGui.Button("Copiar para compartir"))
        {
            ImGui.SetClipboardText(SharedProfiles.ShareCode(plugin, cfg.Profiles[shareIndex], shareDescription, shareAuthor));
            sharedOk = true;
            sharedMessage = "Código copiado. Envíaselo al dueño del repositorio para que lo añada a la lista de perfiles compartidos.";
        }
        ImGui.TextDisabled($"Lleva los ajustes del perfil, tus {plugin.Overrides.Count} avisos personalizados y tus {plugin.Configuration.MySolutions.Count} soluciones. No lleva tus notas, muertes ni líneas aprendidas.");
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
