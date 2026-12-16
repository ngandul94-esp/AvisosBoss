using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

/// <summary>Avisos en grande sobre el juego, con barra del tiempo de casteo que queda.</summary>
public sealed class OverlayWindow : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoCollapse;

    // El fondo ya no se quita al fijar: se controla con su color (transparencia 0 = sin fondo)
    private const ImGuiWindowFlags LockedFlags =
        ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoMove;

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
        public bool OnMe;
        public readonly List<string> Others = new();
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
        if (!cfg.ShowOverlay) return false;
        if (plugin.TestMode) return true; // modo prueba: se ve siempre, para colocarlo

        // Fuera del modo prueba, el marco solo aparece cuando hay algo que avisar
        var hasCallouts = plugin.Watcher.Active.Count > 0 || plugin.Watcher.Next != null || (cfg.DangerShowText && (plugin.Watcher.DangerNow || plugin.Watcher.GazeNow));
        if (!hasCallouts) return false;
        if (!cfg.OverlayLocked) return true;

        var allowed = cfg.LockedVisibility switch
        {
            LockedVisibility.InCombat => CastWatcher.InCombat,
            LockedVisibility.InDuty => CastWatcher.InDuty,
            LockedVisibility.InDutyInCombat => CastWatcher.InDuty && CastWatcher.InCombat,
            _ => true,
        };
        return allowed || cfg.ShowWhenCalloutsOutside;
    }

    public override void PreDraw()
    {
        var cfg = plugin.Configuration;
        Flags = cfg.OverlayLocked && !plugin.TestMode ? BaseFlags | LockedFlags : BaseFlags;
        if (cfg.OverlayBackground.W <= 0.001f) Flags |= ImGuiWindowFlags.NoBackground;

        ImGui.PushStyleColor(ImGuiCol.WindowBg, cfg.OverlayBackground);
        ImGui.PushStyleColor(ImGuiCol.Border, plugin.TestMode ? new Vector4(1f, 0.8f, 0.3f, 0.8f) : Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, cfg.OverlayRounding);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(1);
        ImGui.PopStyleColor(2);
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;
        BuildLines();

        var next = plugin.Watcher.Next;

        // Peligro: estás dentro de un AoE que va a caer
        var danger = cfg.DangerShowText && plugin.Watcher.DangerNow;
        if (danger)
        {
            ImGui.SetWindowFontScale(cfg.OverlayScale * 1.1f);
            var blink = (DateTime.Now.Millisecond / 250) % 2 == 0;
            ImGui.TextColored(blink ? new Vector4(1f, 0.15f, 0.15f, 1f) : new Vector4(1f, 0.55f, 0.2f, 1f),
                $"¡ESTÁS DENTRO DEL AoE!  {plugin.Watcher.DangerRemaining:0.0} s");
            ImGui.SetWindowFontScale(1f);
        }

        // Mirada: estás mirando hacia algo que no debes mirar
        var gaze = cfg.DangerShowText && plugin.Watcher.GazeNow;
        if (gaze)
        {
            ImGui.SetWindowFontScale(cfg.OverlayScale * 1.1f);
            var blink = (DateTime.Now.Millisecond / 250) % 2 == 0;
            ImGui.TextColored(blink ? new Vector4(1f, 0.15f, 0.15f, 1f) : new Vector4(1f, 0.85f, 0.2f, 1f), "¡NO LO MIRES! Date la vuelta");
            ImGui.SetWindowFontScale(1f);
        }

        if (lines.Count == 0 && next == null && !danger && !gaze)
        {
            ImGui.TextDisabled("Modo prueba: aquí saldrán los avisos de los bosses.");
            ImGui.TextDisabled("Arrástrame donde quieras. Para terminar, escribe /avisos prueba.");
            return;
        }

        foreach (var l in lines)
        {
            var text = l.Label != null ? $"► {l.Label}: {string.Join(" / ", l.Values)}" : l.Text;
            ImGui.SetWindowFontScale(cfg.OverlayScale * l.Scale);
            ImGui.TextColored(l.Color, text);
            // A quién apunta: "¡SOBRE TI!" en rojo, o el nombre de quien lo recibe
            if (l.OnMe)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1f, 0.3f, 0.3f, 1f), "· " + CastWatcher.OnYou);
            }
            else if (l.Others.Count > 0)
            {
                ImGui.SameLine();
                var who = l.Others.Count <= 2 ? string.Join(", ", l.Others) : $"{l.Others[0]} y {l.Others.Count - 1} más";
                ImGui.TextColored(new Vector4(0.85f, 0.85f, 0.85f, 1f), "· " + who);
            }

            if (cfg.ShowCastBar)
            {
                ImGui.SetWindowFontScale(1f);
                var size = new Vector2(cfg.BarWidth * ImGuiHelpers.GlobalScale, cfg.BarHeight > 0 ? cfg.BarHeight * ImGuiHelpers.GlobalScale : 0);
                using (ImRaii.PushColor(ImGuiCol.PlotHistogram, cfg.BarUseCalloutColor ? l.Color : cfg.BarFillColor)
                           .Push(ImGuiCol.FrameBg, cfg.BarBackground)
                           .Push(ImGuiCol.Text, cfg.BarTextColor))
                {
                    ImGui.ProgressBar(l.Fraction, size, $"{l.ActionName}  {l.Remaining:0.0} s");
                }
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
            if (a.TargetIsMe) line.OnMe = true;
            else if (a.Target != null && !line.Others.Contains(a.Target)) line.Others.Add(a.Target);
        }
    }
}
