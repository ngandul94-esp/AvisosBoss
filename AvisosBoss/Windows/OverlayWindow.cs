using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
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
        public uint IconId;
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
        if (!cfg.Enabled && !plugin.TestMode) return false;
        if (plugin.TestMode) return true; // modo prueba: se ve siempre, para colocarlo

        // Fuera del modo prueba, el marco solo aparece cuando hay algo que avisar
        var hasCallouts = plugin.Watcher.Active.Count > 0 || plugin.Watcher.Next != null || (cfg.DangerShowText && (plugin.Watcher.DangerNow || plugin.Watcher.GazeNow)) || plugin.Watcher.Debuffs.Count > 0;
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
        var danger = cfg.DangerShowText && plugin.Watcher.DangerNow;
        var gaze = cfg.DangerShowText && plugin.Watcher.GazeNow;
        var debuffs = plugin.Watcher.Debuffs;
        if (plugin.TestMode && debuffs.Count == 0 && cfg.DebuffStyle == DebuffStyle.Icons) debuffs = Sample(cfg);
        var hasText = lines.Count > 0 || next != null || danger || gaze;

        if (!hasText && debuffs.Count == 0)
        {
            ImGui.TextDisabled("Modo prueba: aquí saldrán los avisos de los bosses.");
            ImGui.TextDisabled("Arrástrame donde quieras. Para terminar, escribe /avisos prueba.");
            return;
        }

        // Avisos de texto en un bloque; los debuffs, como iconos, a su derecha o debajo
        if (hasText)
        {
            ImGui.BeginGroup();
            DrawCallouts(cfg, next, danger, gaze);
            ImGui.EndGroup();
        }
        if (debuffs.Count > 0)
        {
            if (hasText && cfg.DebuffPlacement == DebuffPlacement.Right) ImGui.SameLine(0, 16 * ImGuiHelpers.GlobalScale);
            ImGui.BeginGroup();
            DrawDebuffIcons(cfg, debuffs);
            ImGui.EndGroup();
        }
        ImGui.SetWindowFontScale(1f);
    }

    private void DrawCallouts(Configuration cfg, NextInfo? next, bool danger, bool gaze)
    {
        // Peligro: estás dentro de un AoE que va a caer
        if (danger)
        {
            ImGui.SetWindowFontScale(Deck.Scale(cfg) * 1.1f);
            var blink = (DateTime.Now.Millisecond / 250) % 2 == 0;
            ImGui.TextColored(blink ? new Vector4(1f, 0.15f, 0.15f, 1f) : new Vector4(1f, 0.55f, 0.2f, 1f),
                $"¡ESTÁS DENTRO DEL AoE!  {plugin.Watcher.DangerRemaining:0.0} s");
            ImGui.SetWindowFontScale(1f);
        }

        // Mirada: estás mirando hacia algo que no debes mirar
        if (gaze)
        {
            ImGui.SetWindowFontScale(Deck.Scale(cfg) * 1.1f);
            var blink = (DateTime.Now.Millisecond / 250) % 2 == 0;
            ImGui.TextColored(blink ? new Vector4(1f, 0.15f, 0.15f, 1f) : new Vector4(1f, 0.85f, 0.2f, 1f), "¡NO LO MIRES! Date la vuelta");
            ImGui.SetWindowFontScale(1f);
        }

        // Avisos que caen a la vez (con menos de X s de diferencia): en una sola línea, «CONO + JUNTA»
        var rows = new List<List<Line>>();
        if (cfg.GroupSimultaneous && lines.Count > 1)
        {
            var sorted = new List<Line>(lines);
            sorted.Sort((a, b) => a.Remaining.CompareTo(b.Remaining));
            foreach (var l in sorted)
            {
                if (rows.Count > 0 && l.Remaining - rows[^1][0].Remaining <= cfg.GroupSeconds) rows[^1].Add(l);
                else rows.Add(new List<Line> { l });
            }
        }
        else foreach (var l in lines) rows.Add(new List<Line> { l });

        // En la Deck, como mucho N avisos a la vez: los que van a caer antes
        var max = Deck.MaxLines(cfg);
        if (max > 0 && rows.Count > max)
        {
            rows.Sort((a, b) => a[0].Remaining.CompareTo(b[0].Remaining));
            rows.RemoveRange(max, rows.Count - max);
        }

        foreach (var row in rows) DrawRow(cfg, row);

        if (next != null)
        {
            var secs = (next.At - DateTime.Now).TotalSeconds;
            var when = secs > 0.5 ? $"en {secs:0} s" : "ya";
            ImGui.SetWindowFontScale(Deck.Scale(cfg) * cfg.NextScale);
            ImGui.TextColored(cfg.Category("next").Color, Deck.ShortTexts(cfg) ? $"Luego: {ShortText.Of(next.Text)} · {when}" : $"Siguiente: {next.Text} · {when}");
        }
        ImGui.SetWindowFontScale(1f);
    }

    private static string TextOf(Configuration cfg, Line l)
    {
        var text = l.Label != null ? $"► {l.Label}: {string.Join(" / ", l.Values)}" : l.Text;
        if (Deck.ShortTexts(cfg)) text = l.Label != null ? string.Join(" / ", l.Values).ToUpperInvariant() : ShortText.Of(text);
        return text;
    }

    /// <summary>Una línea del marco: un aviso, o varios que caen a la vez separados por «+».</summary>
    private static void DrawRow(Configuration cfg, List<Line> row)
    {
        var scale = 0f;
        foreach (var l in row) scale = Math.Max(scale, l.Scale);
        ImGui.SetWindowFontScale(Deck.Scale(cfg) * scale);

        var onMe = false;
        var others = new List<string>();
        for (var i = 0; i < row.Count; ++i)
        {
            var l = row[i];
            if (i > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1f, 1f, 1f, 0.9f), "+");
                ImGui.SameLine();
            }
            if (cfg.ShowActionIcons && l.IconId != 0)
            {
                var hgt = ImGui.GetTextLineHeight();
                var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(l.IconId)).GetWrapOrEmpty();
                ImGui.Image(tex.Handle, new Vector2(hgt, hgt));
                ImGui.SameLine();
            }
            ImGui.TextColored(l.Color, TextOf(cfg, l));
            onMe |= l.OnMe;
            foreach (var o in l.Others) if (!others.Contains(o)) others.Add(o);
        }

        // A quién apunta: "¡SOBRE TI!" en rojo, o el nombre de quien lo recibe
        if (onMe)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(1f, 0.3f, 0.3f, 1f), "· " + CastWatcher.OnYou);
        }
        else if (others.Count > 0)
        {
            ImGui.SameLine();
            var who = others.Count <= 2 ? string.Join(", ", others) : $"{others[0]} y {others.Count - 1} más";
            ImGui.TextColored(new Vector4(0.85f, 0.85f, 0.85f, 1f), "· " + who);
        }

        if (cfg.ShowCastBar)
        {
            // Una sola barra: la de la mecánica que cae primero (la que hay que esquivar ya). Las demás se ven por su
            // nombre en la línea; cuando la primera ya ha caído, la barra pasa a la siguiente que aún se está casteando.
            Line? first = null;
            foreach (var l in row) if (l.Remaining > 0 && (first == null || l.Remaining < first.Remaining)) first = l;
            first ??= row[0];
            ImGui.SetWindowFontScale(1f);
            var size = new Vector2(cfg.BarWidth * ImGuiHelpers.GlobalScale, cfg.BarHeight > 0 ? cfg.BarHeight * ImGuiHelpers.GlobalScale : 0);
            using (ImRaii.PushColor(ImGuiCol.PlotHistogram, cfg.BarUseCalloutColor ? first.Color : cfg.BarFillColor)
                       .Push(ImGuiCol.FrameBg, cfg.BarBackground)
                       .Push(ImGuiCol.Text, cfg.BarTextColor))
            {
                ImGui.ProgressBar(first.Fraction, size, $"{first.ActionName}  {Math.Max(first.Remaining, 0f):0.0} s");
            }
        }
    }

    /// <summary>Debuffs como en la barra de estados del juego: icono con el tiempo dentro, en fila.</summary>
    private static void DrawDebuffIcons(Configuration cfg, List<DebuffNow> debuffs)
    {
        var h = cfg.DebuffIconSize * ImGuiHelpers.GlobalScale;
        var size = new Vector2(h * 0.75f, h); // los iconos de estado del juego son más altos que anchos
        var dl = ImGui.GetWindowDrawList();
        var font = ImGui.GetFont();
        for (var i = 0; i < debuffs.Count; ++i)
        {
            var d = debuffs[i];
            if (i > 0) ImGui.SameLine(0, 4 * ImGuiHelpers.GlobalScale);
            var pos = ImGui.GetCursorScreenPos();
            var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(d.IconId)).GetWrapOrEmpty();
            ImGui.Image(tex.Handle, size);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(d.Name);

            // Borde con el color del tipo "debuff"
            dl.AddRect(pos, pos + size, ImGui.GetColorU32(d.Color), 3f, ImDrawFlags.None, 2f);

            // Tiempo dentro del icono, en la parte de abajo (rojo en los últimos 3 s)
            if (d.Remaining > 0)
            {
                var t = d.Remaining >= 60 ? $"{(int)d.Remaining / 60}m" : d.Remaining >= 10 ? $"{d.Remaining:0}" : $"{d.Remaining:0.0}";
                var fs = h * 0.36f;
                var ts = ImGui.CalcTextSize(t) * (fs / ImGui.GetFontSize());
                var tp = new Vector2(pos.X + (size.X - ts.X) / 2, pos.Y + size.Y - ts.Y - 1);
                var color = d.Remaining <= 3 ? new Vector4(1f, 0.4f, 0.35f, 1f) : new Vector4(1f, 1f, 1f, 1f);
                Outlined(dl, font, fs, tp, t, color);
            }
        }
    }

    private static readonly Dictionary<uint, uint> IconCache = new();

    // Icono del juego para la habilidad del aviso (marcadores, tethers, mitigación... no tienen)
    private static uint IconFor(ActiveCallout a)
    {
        if (a.ActionId == 0 || a.Info.Cat is "marker" or "tether" or "mitigation" or "debuff") return 0;
        if (a.Info.Cat == "tank" && a.ActionName.StartsWith("Marcador", StringComparison.Ordinal)) return 0;
        if (IconCache.TryGetValue(a.ActionId, out var cached)) return cached;
        var row = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(a.ActionId);
        var icon = row?.Icon ?? 0;
        // 405 es el icono genérico que el juego pone a muchas habilidades de enemigos: no aporta nada
        IconCache[a.ActionId] = icon == 405 ? 0u : icon;
        return IconCache[a.ActionId];
    }

    private static List<DebuffNow>? sample;

    // Debuff de ejemplo para el modo prueba (Doom), para ver dónde queda y de qué tamaño
    private static List<DebuffNow> Sample(Configuration cfg)
    {
        if (sample != null) return sample;
        var row = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().GetRowOrDefault(910);
        sample = row == null ? new() : new() { new DebuffNow(910, row.Value.Icon, row.Value.Name.ExtractText(), 8.5f, 0, cfg.Category("debuff").Color) };
        return sample;
    }

    private static void Outlined(ImDrawListPtr dl, ImFontPtr font, float size, Vector2 pos, string text, Vector4 color)
    {
        var edge = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.95f));
        for (var dx = -1; dx <= 1; ++dx)
            for (var dy = -1; dy <= 1; ++dy)
                if (dx != 0 || dy != 0) dl.AddText(font, size, pos + new Vector2(dx, dy), edge, text);
        dl.AddText(font, size, pos, ImGui.GetColorU32(color), text);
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
            if (line.IconId == 0) line.IconId = IconFor(a);
            if (a.TargetIsMe) line.OnMe = true;
            else if (a.Target != null && !line.Others.Contains(a.Target)) line.Others.Add(a.Target);
        }
    }
}
