using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

/// <summary>Avisos en grande sobre el juego, con barra del tiempo de casteo que queda.</summary>
public sealed class OverlayWindow : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoCollapse;

    private const ImGuiWindowFlags LockedFlags =
        ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove;

    private sealed class Line
    {
        public string Text = "";
        public string? Label;
        public readonly List<string> Values = new();
        public Vector4 Color;
        public float Scale;
        public string ActionName = "";
        public float Remaining;
        public float Fraction;
    }

    private readonly Plugin plugin;
    private readonly List<Line> lines = new();
    private readonly Dictionary<string, Line> byKey = new();

    public OverlayWindow(Plugin plugin) : base("Avisos de Boss##overlay", BaseFlags)
    {
        this.plugin = plugin;
        IsOpen = true;
        RespectCloseHotkey = false;
        Position = new Vector2(ImGuiHelpers.MainViewport.Size.X / 2 - 200, 160);
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    public override bool DrawConditions()
    {
        var cfg = plugin.Configuration;
        return cfg.ShowOverlay && (!cfg.OverlayLocked || plugin.Watcher.Active.Count > 0 || plugin.Watcher.Next != null);
    }

    public override void PreDraw()
    {
        Flags = plugin.Configuration.OverlayLocked ? BaseFlags | LockedFlags : BaseFlags;
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;
        BuildLines();

        var next = plugin.Watcher.Next;
        if (lines.Count == 0 && next == null)
        {
            ImGui.TextDisabled("Aquí saldrán los avisos de los bosses.");
            ImGui.TextDisabled("Arrástrame donde quieras y escribe /avisos fijar.");
            return;
        }

        foreach (var l in lines)
        {
            var text = l.Label != null ? $"► {l.Label}: {string.Join(" / ", l.Values)}" : l.Text;
            ImGui.SetWindowFontScale(cfg.OverlayScale * l.Scale);
            ImGui.TextColored(l.Color, text);

            if (cfg.ShowCastBar)
            {
                ImGui.SetWindowFontScale(1f);
                ImGui.ProgressBar(l.Fraction, new Vector2(260 * ImGuiHelpers.GlobalScale, 0), $"{l.ActionName}  {l.Remaining:0.0} s");
            }
        }

        if (next != null)
        {
            var secs = (next.At - DateTime.Now).TotalSeconds;
            var when = secs > 0.5 ? $"en {secs:0} s" : "ya";
            ImGui.SetWindowFontScale(cfg.OverlayScale * cfg.NextScale);
            ImGui.TextColored(cfg.Category("next").Color, $"Siguiente: {next.Text} · {when}");
        }
        ImGui.SetWindowFontScale(1f);
    }

    // Junta los avisos iguales (varios enemigos lanzando lo mismo) y las variantes de la misma mecánica
    private void BuildLines()
    {
        lines.Clear();
        byKey.Clear();
        var now = DateTime.Now;
        foreach (var a in plugin.Watcher.Active.ToArray())
        {
            var info = a.Info;
            var key = info.Group ?? info.Text;
            var elapsed = (float)(now - a.Start).TotalSeconds;
            var remaining = Math.Max(0f, a.CastTime - elapsed);

            if (!byKey.TryGetValue(key, out var line))
            {
                line = new Line
                {
                    Text = info.Text,
                    Label = info.Label,
                    Color = info.Color,
                    Scale = info.Scale,
                    ActionName = a.ActionName,
                    Remaining = remaining,
                    Fraction = Math.Clamp(elapsed / a.CastTime, 0f, 1f),
                };
                byKey[key] = line;
                lines.Add(line);
            }
            else if (remaining > line.Remaining)
            {
                line.Remaining = remaining;
                line.Fraction = Math.Clamp(elapsed / a.CastTime, 0f, 1f);
            }

            if (info.Label != null && !line.Values.Contains(info.Text)) line.Values.Add(info.Text);
        }
    }
}
