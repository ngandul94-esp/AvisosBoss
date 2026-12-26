using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace ColeccionSync;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IUnlockState UnlockState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    internal static Configuration Config { get; private set; } = null!;

    private const string Command = "/coleccion";
    private readonly WindowSystem windows = new("ColeccionSync");
    private readonly Sync sync;
    private readonly ConfigWindow window;

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        sync = new Sync();
        window = new ConfigWindow(sync);
        windows.AddWindow(window);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Abre la ventana. '/coleccion ahora': repasar y enviar ya.",
        });
        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += window.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += window.Toggle;
        ClientState.Login += sync.OnLogin;
        Framework.Update += sync.Tick;
    }

    public void Dispose()
    {
        Framework.Update -= sync.Tick;
        ClientState.Login -= sync.OnLogin;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= window.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= window.Toggle;
        windows.RemoveAllWindows();
        CommandManager.RemoveHandler(Command);
        sync.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().ToLowerInvariant() == "ahora")
        {
            sync.Soon();
            ChatGui.Print(Config.Connected ? "[Coleccionables] Repasando tu colección..." : "[Coleccionables] Primero conecta tu web con /coleccion.");
            return;
        }

        window.Toggle();
    }
}
