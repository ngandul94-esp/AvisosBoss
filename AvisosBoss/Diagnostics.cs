using System;
using System.Collections.Generic;
using System.Text;
using Lumina.Excel.Sheets;

namespace AvisosBoss;

/// <summary>
/// Registro de lo que ha pasado en los últimos minutos (casteos, avisos, alarmas, marcadores...) para el botón
/// "Informar de un problema": se copia al portapapeles y se puede pegar para que se corrija el fallo.
/// No sale de tu ordenador salvo que tú lo pegues en algún sitio.
/// </summary>
public static class Diagnostics
{
    private const int MaxSeconds = 120;
    private const int MaxLines = 600;
    private static readonly List<(DateTime Time, string Text)> Log = new();

    public static void Add(string text)
    {
        var now = DateTime.Now;
        Log.Add((now, text));
        if (Log.Count > MaxLines) Log.RemoveRange(0, Log.Count - MaxLines);
        while (Log.Count > 0 && (now - Log[0].Time).TotalSeconds > MaxSeconds) Log.RemoveAt(0);
    }

    public static string BuildReport(Plugin plugin)
    {
        var cfg = plugin.Configuration;
        var w = plugin.Watcher;
        var sb = new StringBuilder();
        var now = DateTime.Now;
        var me = Plugin.ObjectTable.LocalPlayer;

        sb.AppendLine("=== Informe de Avisos de Boss ===");
        sb.AppendLine($"Versión: {typeof(Plugin).Assembly.GetName().Version} · {now:yyyy-MM-dd HH:mm:ss}");
        try
        {
            var terr = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(Plugin.ClientState.TerritoryType);
            var place = terr?.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
            var cfc = terr?.ContentFinderCondition.ValueNullable?.Name.ExtractText() ?? "";
            sb.AppendLine($"Zona: {Plugin.ClientState.TerritoryType} {place} {(cfc.Length > 0 ? $"({cfc})" : "")}");
        }
        catch
        {
            sb.AppendLine($"Zona: {Plugin.ClientState.TerritoryType}");
        }
        sb.AppendLine($"Combate reconocido: {w.CurrentEncounter ?? "(ninguno)"} · tipo de contenido: {Profiles.CurrentKind()}");
        sb.AppendLine($"Job: {me?.ClassJob.ValueNullable?.Abbreviation.ExtractText() ?? "?"} (rol {CastWatcher.Role}) · en combate: {CastWatcher.InCombat} · en contenido: {CastWatcher.InDuty}");
        if (me != null) sb.AppendLine($"Mi posición: {me.Position.X:0.0}, {me.Position.Z:0.0} · mirando: {me.Rotation:0.00} rad");
        sb.AppendLine($"Ajustes: activado={cfg.Enabled} soloContenido={cfg.OnlyInDuty} casteoMín={cfg.MinCastTime} alarmaAoE={cfg.DangerEnabled} miradas={cfg.GazeEnabled} sobreTi={cfg.ShowCastTarget} tankbusters={cfg.TankbusterMode} perfil={cfg.ActiveProfile}");
        if (w.Events.HookError != null) sb.AppendLine($"Marcadores no disponibles: {w.Events.HookError}");
        sb.AppendLine();
        sb.AppendLine($"--- Últimos {MaxSeconds} s (segundos antes del informe) ---");
        foreach (var (time, text) in Log)
            sb.AppendLine($"[-{(now - time).TotalSeconds,5:0.0}] {text}");
        if (Log.Count == 0) sb.AppendLine("(no ha pasado nada en este tiempo)");
        return sb.ToString();
    }
}
