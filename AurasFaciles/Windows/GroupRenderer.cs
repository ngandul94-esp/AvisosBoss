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
                if (state.Visible) DrawAura(a, g, state);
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
        var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(a.IconId)).GetWrapOrEmpty();
        var pos = ImGui.GetCursorScreenPos();
        ImGui.Image(tex.Handle, size);
        var dl = ImGui.GetWindowDrawList();
        var end = pos + size;

        // En recarga o sin el buff: icono oscurecido, con la parte que falta más oscura
        if (!s.Ready) dl.AddRectFilled(pos, end, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f)));
        if (s.Remaining > 0 && s.Total > 0)
        {
            var frac = Math.Clamp(s.Remaining / s.Total, 0f, 1f);
            if (a.Kind == AuraKind.Cooldown)
                dl.AddRectFilled(pos, new Vector2(end.X, pos.Y + size.Y * frac), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.45f)));
        }

        // Marco: color del aura; más grueso cuando está lista/activa
        var glow = a.GlowWhenReady && s.Ready && (a.Kind != AuraKind.Cooldown || s.Remaining <= 0);
        dl.AddRect(pos, end, ImGui.GetColorU32(glow ? a.Color : new Vector4(0, 0, 0, 0.8f)), 3f, ImDrawFlags.None, glow ? 3f : 1f);

        // Cuenta atrás en el centro
        if (s.Remaining > 0)
        {
            var t = Format(s.Remaining);
            var fontSize = size.Y * 0.42f;
            var ts = ImGui.CalcTextSize(t) * (fontSize / ImGui.GetFontSize());
            OutlinedText(dl, pos + (size - ts) / 2, fontSize, t, new Vector4(1, 1, 1, 1));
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
            var t = Fill(a, s);
            OutlinedText(dl, pos + new Vector2(2, 1), fontSize, t, a.Color);
        }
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
