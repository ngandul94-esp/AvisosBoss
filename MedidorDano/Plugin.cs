using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using MedidorDano.Windows;

namespace MedidorDano;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    internal static Configuration Config { get; private set; } = null!;

    private const string Command = "/medidor";
    public readonly WindowSystem WindowSystem = new("MedidorDano");
    public IinactLink Link { get; }
    public MeterWindow Meter { get; }
    public BreakdownWindow Breakdown { get; }
    public ConfigWindow Settings { get; }

    public static bool InCombat => Condition[ConditionFlag.InCombat];
    public static bool InDuty => Condition[ConditionFlag.BoundByDuty] || Condition[ConditionFlag.BoundByDuty56] || Condition[ConditionFlag.BoundByDuty95];

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Link = new IinactLink();
        Meter = new MeterWindow(this);
        Breakdown = new BreakdownWindow(this);
        Settings = new ConfigWindow(this);
        WindowSystem.AddWindow(Meter);
        WindowSystem.AddWindow(Breakdown);
        WindowSystem.AddWindow(Settings);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Muestra u oculta el medidor. '/medidor ajustes': opciones. '/medidor reiniciar': empezar de cero. '/medidor daño|curacion|recibido|muertes': cambiar lo que se ve.",
        });
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMeter;
        PluginInterface.UiBuilder.OpenConfigUi += Settings.Toggle;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMeter;
        PluginInterface.UiBuilder.OpenConfigUi -= Settings.Toggle;
        WindowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(Command);
        Link.Dispose();
    }

    private void OnUpdate(IFramework framework) => Link.Tick();

    public void ToggleMeter()
    {
        Config.ShowWindow = !Config.ShowWindow;
        Config.Save();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "":
                ToggleMeter();
                break;
            case "ajustes":
            case "config":
                Settings.Toggle();
                break;
            case "reiniciar":
            case "reset":
                Link.Reset();
                ChatGui.Print("[Medidor] Combate guardado en el historial; empieza uno nuevo.");
                break;
            case "daño":
            case "dano":
            case "dps":
                SetMode(MeterMode.Damage);
                break;
            case "curacion":
            case "curación":
            case "hps":
                SetMode(MeterMode.Healing);
                break;
            case "recibido":
                SetMode(MeterMode.Taken);
                break;
            case "muertes":
                SetMode(MeterMode.Deaths);
                break;
            default:
                ChatGui.Print("[Medidor] Uso: /medidor [ajustes | reiniciar | daño | curacion | recibido | muertes]");
                break;
        }
    }

    private static void SetMode(MeterMode m)
    {
        Config.Mode = m;
        Config.ShowWindow = true;
        Config.Save();
    }
}
