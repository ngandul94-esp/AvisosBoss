using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

/// <summary>
/// Barras de las próximas habilidades del boss, como las de cactbot: cada barra se va llenando hasta que la
/// habilidad cae. Salen de la línea de tiempo del combate (BossMod o cactbot); con las aprendidas, solo la siguiente.
/// </summary>
public sealed class BarsWindow : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoCollapse;
    private const ImGuiWindowFlags LockedFlags = ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground;

    private readonly Plugin plugin;
    private readonly List<Bar> bars = new();

    private readonly record struct Bar(string Text, float In, Vector4 Color);

    public BarsWindow(Plugin plugin) : base("Avisos de Boss · próximas##bars", BaseFlags)
    {
        this.plugin = plugin;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
    }

    public override bool DrawConditions()
    {
        var cfg = plugin.Configuration;
        if (!cfg.BarsEnabled) return false;
        Collect();
        if (plugin.TestMode) return true;
        if (!cfg.Enabled || bars.Count == 0) return false;
        return !cfg.BarsOnlyInCombat || CastWatcher.InCombat;
    }

    public override void PreDraw()
    {
        Flags = BaseFlags | (plugin.Configuration.BarsLocked && !plugin.TestMode ? LockedFlags : 0);
    }

    /// <summary>Próximas habilidades de la línea de tiempo (o la siguiente aprendida).</summary>
    private void Collect()
    {
        var cfg = plugin.Configuration;
        var w = plugin.Watcher;
        bars.Clear();
        var seen = new HashSet<string>();
        foreach (var (ev, _, inSecs) in w.Timelines.Upcoming(cfg.BarsSeconds))
        {
            if (inSecs < -0.5f) continue;
            if (ev.Aids.Count == 0 && (ev.Name.Length == 0 || ev.Name.StartsWith("--", StringComparison.Ordinal))) continue;
            var text = w.DescribeEvent(ev);
            if (string.IsNullOrWhiteSpace(text)) continue;
            // La misma mecánica lanzada a la vez por varios enemigos: una sola barra
            if (!seen.Add($"{text}|{MathF.Round(inSecs)}")) continue;
            bars.Add(new Bar(text, inSecs, ColorFor(ev)));
            if (bars.Count >= cfg.BarsMax) break;
        }

        if (bars.Count == 0 && w.Next is { } next && next.Encounter == "aprendida")
        {
            var inSecs = (float)(next.At - DateTime.Now).TotalSeconds;
            if (inSecs > -0.5f && inSecs <= cfg.BarsSeconds) bars.Add(new Bar(next.Text, inSecs, cfg.Category("next").Color));
        }

        if (bars.Count == 0 && plugin.TestMode) Sample();
    }

    private Vector4 ColorFor(TimelineEvent ev)
    {
        var cfg = plugin.Configuration;
        if (!cfg.BarsUseCategoryColor) return cfg.BarsColor;
        foreach (var aid in ev.Aids)
        {
            var info = plugin.Watcher.Resolve(aid, ignoreFilters: true);
            if (info != null) return cfg.Category(info.Cat).Color;
        }
        return cfg.BarsColor;
    }

    private void Sample()
    {
        var cfg = plugin.Configuration;
        var t = (float)(DateTime.Now.TimeOfDay.TotalSeconds % 30);
        (string Text, float At, string Cat)[] demo =
        {
            ("Cruz", 6f, "aoe"),
            ("Daño a toda la sala", 13f, "raidwide"),
            ("Tankbuster", 19f, "tank"),
            ("► Half Full: ¿DERECHA o IZQUIERDA?", 24f, "variant"),
            ("Juntarse", 29f, "group"),
        };
        foreach (var d in demo)
        {
            var inSecs = (d.At - t + 30f) % 30f;
            bars.Add(new Bar(d.Text, inSecs, cfg.BarsUseCategoryColor ? cfg.Category(d.Cat).Color : cfg.BarsColor));
        }
        bars.Sort((a, b) => a.In.CompareTo(b.In));
        if (bars.Count > cfg.BarsMax) bars.RemoveRange(cfg.BarsMax, bars.Count - cfg.BarsMax);
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;
        var scale = ImGuiHelpers.GlobalScale;
        var width = cfg.BarsWidth * scale;
        var height = cfg.BarsHeight * scale;
        var draw = ImGui.GetWindowDrawList();
        var shortTexts = Deck.ShortTexts(cfg);

        if (plugin.TestMode && !cfg.BarsLocked)
            ImGui.TextDisabled("Próximas habilidades (arrastra para mover)");

        ImGui.SetWindowFontScale(cfg.BarsTextScale);
        foreach (var bar in bars)
        {
            var pos = ImGui.GetCursorScreenPos();
            var end = pos + new Vector2(width, height);
            var fill = Math.Clamp(1f - bar.In / Math.Max(1f, cfg.BarsSeconds), 0f, 1f);
            var soon = bar.In <= cfg.BarsSoonSeconds;

            // Fondo, relleno (se llena según se acerca) y borde
            draw.AddRectFilled(pos, end, ImGui.GetColorU32(cfg.BarsBackground), 4f * scale);
            var fillColor = bar.Color with { W = soon ? 0.95f : 0.75f };
            if (fill > 0) draw.AddRectFilled(pos, new Vector2(pos.X + width * fill, end.Y), ImGui.GetColorU32(fillColor), 4f * scale);
            draw.AddRect(pos, end, ImGui.GetColorU32(soon ? new Vector4(1f, 1f, 1f, 0.9f) : new Vector4(1f, 1f, 1f, 0.25f)), 4f * scale, ImDrawFlags.None, soon ? 2f : 1f);

            // Texto a la izquierda y segundos a la derecha, con contorno para que se lea sobre cualquier color
            var text = shortTexts ? ShortText.Of(bar.Text) : bar.Text;
            var secs = bar.In < 0.05f ? "¡ya!" : $"{bar.In:0.0}";
            var th = ImGui.CalcTextSize(text).Y;
            var ty = pos.Y + (height - th) / 2f;
            var secsSize = ImGui.CalcTextSize(secs);
            Outlined(draw, new Vector2(pos.X + 6 * scale, ty), text, width - secsSize.X - 18 * scale);
            Outlined(draw, new Vector2(end.X - secsSize.X - 6 * scale, ty), secs, secsSize.X + 2);

            ImGui.Dummy(new Vector2(width, height));
            ImGui.Dummy(new Vector2(0, 2 * scale));
        }
        ImGui.SetWindowFontScale(1f);
    }

    private static void Outlined(ImDrawListPtr draw, Vector2 at, string text, float maxWidth)
    {
        // Recorta el texto si no cabe
        while (text.Length > 3 && ImGui.CalcTextSize(text).X > maxWidth) text = text[..^2] + "…";
        var black = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.9f));
        for (var dx = -1; dx <= 1; ++dx)
            for (var dy = -1; dy <= 1; ++dy)
                if (dx != 0 || dy != 0) draw.AddText(at + new Vector2(dx, dy), black, text);
        draw.AddText(at, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), text);
    }
}
