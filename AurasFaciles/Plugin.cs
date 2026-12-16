using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using AurasFaciles.Windows;

namespace AurasFaciles;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static IPartyList PartyList { get; private set; } = null!;

    internal static Events Events { get; private set; } = null!;

    private const string CommandName = "/auras";

    public Configuration Configuration { get; }
    public WizardWindow Wizard { get; }
    public Speech Speech { get; } = new();

    private readonly WindowSystem windowSystem = new("AurasFaciles");
    private readonly MainWindow mainWindow;
    private readonly GroupRenderer renderer;
    private DateTime nextTrack;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.DefaultGroup();
        Events = new Events();

        mainWindow = new MainWindow(this);
        Wizard = new WizardWindow(this);
        renderer = new GroupRenderer(this);
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(Wizard);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Abre Auras Fáciles. '/auras nueva': crear un aura. '/auras colocar': activa o desactiva el modo de colocar en pantalla.",
        });

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMain;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMain;
        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        Events.Dispose();
        Speech.Dispose();
    }

    private void Draw()
    {
        try
        {
            renderer.Draw();
        }
        catch (Exception e)
        {
            Log.Error(e, "[Auras] Error dibujando");
        }
        windowSystem.Draw();
    }

    // ---- Sonido al aparecer un aura ----
    private readonly System.Collections.Generic.HashSet<Guid> visibleLastFrame = new();
    private readonly System.Collections.Generic.HashSet<Guid> visibleNow = new();

    /// <summary>El dibujo avisa de qué auras se ven; si una acaba de aparecer, suena.</summary>
    public void ReportVisible(Aura a)
    {
        visibleNow.Add(a.Id);
        if (visibleLastFrame.Contains(a.Id) || Configuration.PlacingMode) return;
        PlaySound(a);
    }

    public void EndFrame()
    {
        visibleLastFrame.Clear();
        visibleLastFrame.UnionWith(visibleNow);
        visibleNow.Clear();
    }

    public unsafe void PlaySound(Aura a)
    {
        try
        {
            switch (a.Sound)
            {
                case SoundMode.GameSound:
                    FFXIVClientStructs.FFXIV.Client.UI.UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(a.SoundId, 1, 16));
                    break;
                case SoundMode.Voice:
                    Speech.Speak(a.SoundText.Length > 0 ? a.SoundText : a.Name, 1, 100);
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Debug(e, "[Auras] No se pudo reproducir el sonido");
        }
    }

    private void OnUpdate(IFramework framework)
    {
        if (DateTime.UtcNow < nextTrack) return;
        nextTrack = DateTime.UtcNow.AddSeconds(1);
        try
        {
            GameLists.TrackRecent();
        }
        catch (Exception e)
        {
            Log.Debug(e, "[Auras] Error leyendo estados");
        }
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "nueva":
                Wizard.StartNew();
                break;
            case "colocar":
                Configuration.PlacingMode = !Configuration.PlacingMode;
                Configuration.Save();
                ChatGui.Print(Configuration.PlacingMode ? "[Auras] Modo colocar: arrastra los grupos." : "[Auras] Auras fijadas.");
                break;
            default:
                ToggleMain();
                break;
        }
    }

    private void ToggleMain() => mainWindow.Toggle();
}
