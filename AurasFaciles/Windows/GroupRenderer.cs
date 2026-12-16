using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AurasFaciles.Windows;

/// <summary>
/// Dibuja cada grupo en su propia ventana. Las auras de un grupo se colocan con el sistema de diseño de ImGui
/// (fila, columna o cuadrícula), así que nunca se montan unas encima de otras.
/// </summary>
public sealed class GroupRenderer
{
    private readonly Plugin plugin;

    public GroupRenderer(Plugin plugin) => this.plugin = plugin;

    public void Draw()
    {
        try
        {
            DrawAll();
        }
        finally
        {
            plugin.EndFrame();
        }
    }

    private void DrawAll()
    {
        var cfg = plugin.Configuration;
        if (Plugin.ObjectTable.LocalPlayer == null) return;
        var job = Engine.CurrentJob;
        var placing = cfg.PlacingMode;

        foreach (var g in cfg.Groups)
        {
            if (!placing && !Engine.GroupVisible(g)) continue;

            // Auras de este grupo que tocan en este job
            var count = 0;
            foreach (var a in cfg.Auras)
                if (a.GroupId == g.Id && a.Enabled && (a.JobId == 0 || a.JobId == job)) ++count;
            if (count == 0 && !placing) continue;

            DrawGroup(g, job, placing);
        }
    }

    private void DrawGroup(AuraGroup g, uint job, bool placing)
    {
        var cfg = plugin.Configuration;
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar |
                    ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoSavedSettings;
        if (!placing) flags |= ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove;

        ImGui.SetNextWindowPos(g.Position, placing ? ImGuiCond.Appearing : ImGuiCond.Always);
        using var pad = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(placing ? 8 : 0, placing ? 8 : 0));
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(g.Spacing, g.Spacing));
        using var border = ImRaii.PushColor(ImGuiCol.Border, new Vector4(1f, 0.8f, 0.3f, placing ? 0.8f : 0f));

        if (!ImGui.Begin($"##grupo_{g.Id}", flags))
        {
            ImGui.End();
            return;
        }

        if (placing)
        {
            ImGui.TextColored(new Vector4(1f, 0.8f, 0.3f, 1f), $"{g.Name}  (arrástrame)");
        }

        var index = 0;
        foreach (var a in cfg.Auras)
        {
            if (a.GroupId != g.Id || !a.Enabled || (a.JobId != 0 && a.JobId != job)) continue;
            var state = Engine.Evaluate(a, placing);
            if (!state.Visible && g.HideEmpty) continue;

            // Colocación: fila, columna o cuadrícula
            if (index > 0)
            {
                var sameLine = g.Layout switch
                {
                    Layout.Row => true,
                    Layout.Grid => index % Math.Max(1, g.Columns) != 0,
                    _ => false,
                };
                if (sameLine) ImGui.SameLine();
            }

            using (ImRaii.PushId(a.Id.ToString()))
            {
                if (state.Visible)
                {
                    DrawAura(a, g, state);
                    plugin.ReportVisible(a);
                }
                else ImGui.Dummy(ItemSize(a, g)); // reserva el hueco para que no se muevan las demás
            }
            ++index;
        }

        if (index == 0 && placing) ImGui.TextDisabled("Grupo vacío: añade auras desde /auras");

        if (placing)
        {
            var pos = ImGui.GetWindowPos();
            if (Vector2.Distance(pos, g.Position) > 0.5f)
            {
                g.Position = pos;
                cfg.Save();
            }
        }
        ImGui.End();
    }

    private static Vector2 ItemSize(Aura a, AuraGroup g) => a.Look switch
    {
        Look.Icon => new Vector2(g.IconSize, g.IconSize) * ImGuiHelpers.GlobalScale,
        Look.Bar => new Vector2(g.BarWidth, g.BarHeight) * ImGuiHelpers.GlobalScale,
        _ => new Vector2(g.IconSize * 3, ImGui.GetTextLineHeight() * g.TextScale),
    };

    private static void DrawAura(Aura a, AuraGroup g, AuraState s)
    {
        switch (a.Look)
        {
            case Look.Icon: DrawIcon(a, g, s); break;
            case Look.Bar: DrawBar(a, g, s); break;
            default: DrawText(a, g, s); break;
        }
    }

    private static void DrawIcon(Aura a, AuraGroup g, AuraState s)
    {
        var size = new Vector2(g.IconSize, g.IconSize) * ImGuiHelpers.GlobalScale;
        var pos = ImGui.GetCursorScreenPos();
        var end = pos + size;
        var dl = ImGui.GetWindowDrawList();

        if (a.IconId != 0)
        {
            var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(a.IconId)).GetWrapOrEmpty();
            ImGui.Image(tex.Handle, size);
        }
        else
        {
            // Marcadores y tethers no tienen icono en el juego: un cuadrado de color con las iniciales
            ImGui.Dummy(size);
            dl.AddRectFilled(pos, end, ImGui.GetColorU32(a.Color with { W = 0.35f }), 6f);
            var initials = Initials(a.Name);
            var fs = size.Y * 0.38f;
            var its = ImGui.CalcTextSize(initials) * (fs / ImGui.GetFontSize());
            OutlinedText(dl, pos + (size - its) / 2, fs, initials, a.Color);
        }

        // Sin la habilidad lista o sin el buff puesto: icono oscurecido
        if (!s.Ready) dl.AddRectFilled(pos, end, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.5f)));

        // Barrido del tiempo: en habilidades, la parte oscura es lo que falta de recarga;
        // en buffs, debuffs y casteos, la parte oscura es lo que ya ha pasado
        if (s.Remaining > 0 && s.Total > 0 && a.Sweep != Sweep.None)
        {
            var left = Math.Clamp(s.Remaining / s.Total, 0f, 1f);
            var dark = a.Kind == AuraKind.Cooldown ? left : 1f - left;
            var shade = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f));
            if (a.Sweep == Sweep.Radial) RadialSweep(dl, pos, size, dark, shade);
            else dl.AddRectFilled(pos, new Vector2(end.X, pos.Y + size.Y * dark), shade);
        }

        // Marco: color del aura; más grueso cuando está lista/activa
        var glow = a.GlowWhenReady && s.Ready && (a.Kind != AuraKind.Cooldown || s.Remaining <= 0);
        dl.AddRect(pos, end, ImGui.GetColorU32(glow ? a.Color : new Vector4(0, 0, 0, 0.8f)), 3f, ImDrawFlags.None, glow ? 3f : 1f);

        // Segundos que quedan, en el centro
        if (a.ShowTimer && s.Remaining > 0)
        {
            var t = Format(s.Remaining);
            var fontSize = size.Y * 0.42f * a.TimerScale;
            var ts = ImGui.CalcTextSize(t) * (fontSize / ImGui.GetFontSize());
            var color = s.Remaining <= 3 && a.Kind != AuraKind.Cooldown ? new Vector4(1f, 0.45f, 0.35f, 1f) : new Vector4(1, 1, 1, 1);
            OutlinedText(dl, pos + (size - ts) / 2, fontSize, t, color);
        }

        // Cargas o acumulaciones abajo a la derecha
        var n = s.MaxCharges > 1 ? s.Stacks : (s.Stacks > 1 ? s.Stacks : 0);
        if (n > 0)
        {
            var fontSize = size.Y * 0.32f;
            var t = n.ToString();
            var ts = ImGui.CalcTextSize(t) * (fontSize / ImGui.GetFontSize());
            OutlinedText(dl, end - ts - new Vector2(2, 1), fontSize, t, new Vector4(1f, 0.95f, 0.6f, 1f));
        }

        if (a.CustomText.Length > 0)
        {
            var fontSize = size.Y * 0.26f;
            OutlinedText(dl, pos + new Vector2(2, 1), fontSize, Fill(a, s), a.Color);
        }
    }

    /// <summary>Sombrea una fracción del icono como las agujas de un reloj, empezando arriba.</summary>
    private static void RadialSweep(ImDrawListPtr dl, Vector2 pos, Vector2 size, float fraction, uint color)
    {
        if (fraction <= 0.001f) return;
        var center = pos + size / 2;
        var radius = size.X * 0.75f; // más grande que el icono; se recorta a su cuadrado
        dl.PushClipRect(pos, pos + size, true);
        // Se dibuja en trozos de como mucho 90° para que cada trozo sea convexo
        var start = -MathF.PI / 2;
        var total = fraction * MathF.PI * 2;
        var done = 0f;
        while (done < total - 0.0001f)
        {
            var step = MathF.Min(MathF.PI / 2, total - done);
            dl.PathLineTo(center);
            dl.PathArcTo(center, radius, start + done, start + done + step, 12);
            dl.PathFillConvex(color);
            done += step;
        }
        dl.PopClipRect();
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        if (parts.Length == 1) return parts[0].Length <= 3 ? parts[0] : parts[0][..2];
        return $"{parts[0][0]}{parts[1][0]}".ToUpperInvariant();
    }

    private static void DrawBar(Aura a, AuraGroup g, AuraState s)
    {
        var size = new Vector2(g.BarWidth, g.BarHeight) * ImGuiHelpers.GlobalScale;
        var frac = s.Total > 0 ? Math.Clamp(s.Remaining / s.Total, 0f, 1f) : (s.Ready ? 1f : 0f);
        var label = a.CustomText.Length > 0 ? Fill(a, s) : s.Remaining > 0 ? $"{a.Name}  {Format(s.Remaining)}" : a.Name;

        var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(a.IconId)).GetWrapOrEmpty();
        ImGui.Image(tex.Handle, new Vector2(size.Y, size.Y));
        ImGui.SameLine(0, 2);
        using (ImRaii.PushColor(ImGuiCol.PlotHistogram, a.Color).Push(ImGuiCol.FrameBg, new Vector4(0.1f, 0.1f, 0.12f, 0.8f)))
        {
            ImGui.ProgressBar(frac, new Vector2(size.X - size.Y - 2, size.Y), label);
        }
    }

    private static void DrawText(Aura a, AuraGroup g, AuraState s)
    {
        var text = a.CustomText.Length > 0 ? Fill(a, s) : s.Remaining > 0 ? $"{a.Name} {Format(s.Remaining)}" : a.Name;
        var dl = ImGui.GetWindowDrawList();
        var fontSize = ImGui.GetFontSize() * g.TextScale;
        var ts = ImGui.CalcTextSize(text) * g.TextScale;
        var pos = ImGui.GetCursorScreenPos();
        ImGui.Dummy(ts);
        OutlinedText(dl, pos, fontSize, text, a.Color);
    }

    private static string Fill(Aura a, AuraState s) => a.CustomText
        .Replace("{nombre}", a.Name, StringComparison.OrdinalIgnoreCase)
        .Replace("{tiempo}", s.Remaining > 0 ? Format(s.Remaining) : "", StringComparison.OrdinalIgnoreCase)
        .Replace("{cargas}", s.Stacks > 0 ? s.Stacks.ToString() : "", StringComparison.OrdinalIgnoreCase);

    public static string Format(float secs) => secs >= 60 ? $"{(int)secs / 60}:{(int)secs % 60:00}" : secs >= 10 ? $"{secs:0}" : $"{secs:0.0}";

    private static void OutlinedText(ImDrawListPtr dl, Vector2 pos, float size, string text, Vector4 color)
    {
        var font = ImGui.GetFont();
        var edge = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f));
        for (var dx = -1; dx <= 1; ++dx)
            for (var dy = -1; dy <= 1; ++dy)
                if (dx != 0 || dy != 0) dl.AddText(font, size, pos + new Vector2(dx, dy), edge, text);
        dl.AddText(font, size, pos, ImGui.GetColorU32(color), text);
    }
}
