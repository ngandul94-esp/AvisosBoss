using System;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using AvisosBoss.Windows;

namespace AvisosBoss;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IToastGui ToastGui { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static IPartyList PartyList { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;

    private IDtrBarEntry? dtrEntry;

    private const string CommandName = "/avisos";

    public Configuration Configuration { get; }
    public Overrides Overrides { get; }
    public Speech Speech { get; } = new();
    public CastWatcher Watcher { get; }

    /// <summary>Modo prueba: el marco se ve siempre y se puede arrastrar. No se guarda: al iniciar el juego está apagado.</summary>
    public bool TestMode { get; set; }

    public readonly WindowSystem WindowSystem = new("AvisosBoss");
    private MainWindow MainWindow { get; }
    private OverlayWindow OverlayWindow { get; }
    private BarsWindow Bars { get; }
    public CheatSheetWindow CheatSheet { get; }
    public SummaryWindow Summary { get; }

    private string? lastEncounter;
    private uint lastTerritory;
    private bool cheatAutoOpened;

    /// <summary>La instancia del plugin, para las partes de la interfaz que son estáticas.</summary>
    internal static Plugin Instance { get; private set; } = null!;

    public Plugin()
    {
        Instance = this;
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        foreach (var (id, _, _) in Configuration.CategoryDefaults) Configuration.Category(id);

        Database.Load();
        Extras.Load();
        Overrides = new Overrides(PluginInterface.ConfigDirectory.FullName);
        Deaths.Init(PluginInterface.ConfigDirectory.FullName);
        Notes.Init(PluginInterface.ConfigDirectory.FullName);
        Phases.Init(PluginInterface.ConfigDirectory.FullName);
        Watcher = new CastWatcher(this);

        MainWindow = new MainWindow(this);
        OverlayWindow = new OverlayWindow(this);
        CheatSheet = new CheatSheetWindow(this);
        Summary = new SummaryWindow(this);
        WindowSystem.AddWindow(MainWindow);
        WindowSystem.AddWindow(OverlayWindow);
        WindowSystem.AddWindow(CheatSheet);
        WindowSystem.AddWindow(Summary);
        Bars = new BarsWindow(this);
        WindowSystem.AddWindow(Bars);
        Watcher.FightEnded += OnFightEnded;
        Framework.Update += OnFrameworkUpdate;
        UpdateServerBar();

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Abre los ajustes. '/avisos on' y '/avisos off': encender o apagar el plugin. '/avisos informe': copiar un informe de problema. '/avisos prueba': modo prueba. '/avisos fijar': fija o desbloquea el marco. '/avisos combate': activa o desactiva el combate actual. '/avisos chuleta': chuleta del combate. '/avisos resumen': resumen del último combate.",
        });

        PluginInterface.UiBuilder.Draw += DrawHitbox;
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainUi;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.Draw -= DrawHitbox;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainUi;
        WindowSystem.RemoveAllWindows();

        CommandManager.RemoveHandler(CommandName);
        Framework.Update -= OnFrameworkUpdate;
        Watcher.FightEnded -= OnFightEnded;
        dtrEntry?.Remove();
        Watcher.Dispose();
        Overrides.Save();
        Speech.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "prueba":
                TestMode = !TestMode;
                if (TestMode) Watcher.Test(0);
                ChatGui.Print(TestMode ? "[Avisos] Modo prueba activado: arrastra el marco donde quieras. Escribe /avisos prueba para terminar." : "[Avisos] Modo prueba desactivado: el marco solo saldrá cuando haya avisos.");
                break;
            case "on":
                SetEnabled(true);
                break;
            case "off":
                SetEnabled(false);
                break;
            case "informe":
                MainWindow.RequestReport();
                break;
            case "chuleta":
                CheatSheet.Encounter = null;
                CheatSheet.Toggle();
                break;
            case "resumen":
                Summary.Toggle();
                break;
            case "combate":
                var enc = Watcher.CurrentEncounter;
                if (enc == null)
                {
                    ChatGui.Print("[Avisos] Todavía no sé en qué combate estás: espera a que el boss lance algo.");
                    break;
                }
                if (Configuration.DisabledEncounters.Remove(enc)) ChatGui.Print($"[Avisos] Avisos activados en {enc}.");
                else { Configuration.DisabledEncounters.Add(enc); ChatGui.Print($"[Avisos] Avisos desactivados en {enc}."); }
                Configuration.Save();
                break;
            case "fijar":
                Configuration.OverlayLocked = !Configuration.OverlayLocked;
                Configuration.Save();
                ChatGui.Print(Configuration.OverlayLocked ? "[Avisos] Texto en pantalla fijado." : "[Avisos] Desbloqueado: arrástralo donde quieras.");
                break;
            default:
                MainWindow.Toggle();
                break;
        }
    }

    public void ToggleMainUi() => MainWindow.Toggle();

    private void DrawHitbox()
    {
        try
        {
            HitboxDot.Draw(this);
        }
        catch (Exception e)
        {
            Log.Debug(e, "[Avisos] Error dibujando el punto de los pies");
        }
    }

    /// <summary>Enciende o apaga todos los avisos (sin tocar el resto de ajustes).</summary>
    public void SetEnabled(bool on)
    {
        Configuration.Enabled = on;
        Configuration.Save();
        UpdateServerBar();
        ChatGui.Print(on ? "[Avisos] Avisos de Boss activado." : "[Avisos] Avisos de Boss desactivado (escribe /avisos on o pulsa en la barra de arriba para volver a activarlo).");
    }

    /// <summary>Indicador en la barra de información del servidor (arriba, junto al minimapa).</summary>
    public void UpdateServerBar()
    {
        try
        {
            if (!Configuration.ShowInServerBar)
            {
                dtrEntry?.Remove();
                dtrEntry = null;
                return;
            }
            dtrEntry ??= DtrBar.Get("Avisos de Boss");
            var on = Configuration.Enabled;
            dtrEntry.Text = new Dalamud.Game.Text.SeStringHandling.SeStringBuilder()
                .AddText("Avisos: ")
                .AddUiForeground(on ? (ushort)45 : (ushort)17)
                .AddText(on ? "ON" : "OFF")
                .AddUiForegroundOff()
                .Build();
            dtrEntry.Tooltip = on
                ? "Avisos de Boss está activado.\nClic: desactivar · Clic derecho: abrir ajustes"
                : "Avisos de Boss está desactivado.\nClic: activar · Clic derecho: abrir ajustes";
            dtrEntry.OnClick = e =>
            {
                if (e.ClickType == Dalamud.Game.Gui.Dtr.MouseClickType.Right) MainWindow.Toggle();
                else SetEnabled(!Configuration.Enabled);
            };
            dtrEntry.Shown = true;
        }
        catch (Exception e)
        {
            Log.Debug(e, "[Avisos] No se pudo actualizar la barra del servidor");
        }
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        try
        {
            // Chuleta: se abre sola al reconocer un combate nuevo, y se cierra al salir del contenido
            var enc = Watcher.CurrentEncounter;
            if (enc != lastEncounter)
            {
                lastEncounter = enc;
                if (enc != null && (Configuration.CheatSheetAuto || (Configuration.CheatSheetIfNotes && Notes.Has(enc))) && !CheatSheet.IsOpen)
                {
                    CheatSheet.Encounter = null;
                    CheatSheet.IsOpen = true;
                    cheatAutoOpened = true;
                }
                else if (enc == null && cheatAutoOpened)
                {
                    CheatSheet.IsOpen = false;
                    cheatAutoOpened = false;
                }
            }

            // Perfiles: al cambiar de zona, aplicar el que toque según el tipo de contenido
            var terr = (uint)ClientState.TerritoryType;
            if (terr != lastTerritory)
            {
                lastTerritory = terr;
                var kind = Profiles.CurrentKind();
                if (Configuration.ProfileRules.TryGetValue(kind, out var name) && name.Length > 0 && name != Configuration.ActiveProfile)
                {
                    foreach (var p in Configuration.Profiles)
                    {
                        if (p.Name != name) continue;
                        if (Profiles.Apply(Configuration, p)) ChatGui.Print($"[Avisos] Perfil «{name}» aplicado ({Profiles.KindLabel(kind)}).");
                        break;
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Debug(e, "[Avisos] Error en la actualización");
        }
    }

    private void OnFightEnded(FightSummary s)
    {
        switch (Configuration.SummaryMode)
        {
            case SummaryMode.Window:
                Summary.IsOpen = true;
                break;
            case SummaryMode.Chat:
                var inside = 0;
                var total = 0;
                foreach (var st in s.Stats) { inside += st.Inside; total += st.Inside + st.Dodged; }
                ChatGui.Print($"[Avisos] Resumen: estabas dentro de {inside} de {total} AoE.");
                if (s.Deaths.Count > 0) ChatGui.Print($"   Has muerto {s.Deaths.Count} {(s.Deaths.Count == 1 ? "vez" : "veces")}: {string.Join(", ", s.Deaths)}");
                var n = 0;
                foreach (var st in s.Stats)
                {
                    if (st.Inside == 0 || ++n > 5) break;
                    ChatGui.Print($"   {st.Name}: te pilló {st.Inside} {(st.Inside == 1 ? "vez" : "veces")}");
                }
                break;
        }
    }
}
