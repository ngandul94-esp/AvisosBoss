using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace MedidorDano.Windows;

/// <summary>La ventana del medidor, estilo Details: una barra por jugador.</summary>
public sealed class MeterWindow : Window
{
    private const ImGuiWindowFlags BaseFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing;

    private readonly Plugin plugin;
    private int selected = -1;   // -1 = combate actual; 0.. = historial
    private DateTime lastCombat = DateTime.MinValue;

    private static readonly string[] ModeNames = { "Daño", "Curación", "Recibido", "Muertes" };

    public MeterWindow(Plugin plugin) : base("Medidor de Daño##meter", BaseFlags)
    {
        this.plugin = plugin;
        IsOpen = true;
        RespectCloseHotkey = false;
        Size = new Vector2(320, 230);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(200, 80), MaximumSize = new Vector2(1200, 1200) };
    }

    public override bool DrawConditions()
    {
        var c = Plugin.Config;
        if (!c.ShowWindow) return false;
        if (c.OnlyInDuty && !Plugin.InDuty) return false;
        if (Plugin.InCombat) lastCombat = DateTime.Now;
        if (c.OnlyInCombat && !Plugin.InCombat && (DateTime.Now - lastCombat).TotalSeconds > c.KeepAfterCombat) return false;
        return true;
    }

    public override void PreDraw()
    {
        var c = Plugin.Config;
        Flags = BaseFlags;
        if (c.Locked) Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        if (c.Locked && c.ClickThrough) Flags |= ImGuiWindowFlags.NoInputs;
        BgAlpha = c.BackgroundAlpha;
    }

    public override void Draw()
    {
        var c = Plugin.Config;
        var link = plugin.Link;
        var scale = ImGuiHelpers.GlobalScale;

        // Cabecera: modo y combate
        var mode = (int)c.Mode;
        for (var i = 0; i < ModeNames.Length; ++i)
        {
            if (i > 0) ImGui.SameLine(0, 2 * scale);
            using var col = ImRaii.PushColor(ImGuiCol.Button, mode == i ? new Vector4(0.25f, 0.45f, 0.75f, 0.9f) : new Vector4(0.2f, 0.2f, 0.25f, 0.6f));
            if (ImGui.SmallButton(ModeNames[i]))
            {
                c.Mode = (MeterMode)i;
                c.Save();
            }
        }
        var history = link.Read(() => new List<Fight>(link.History));
        var current = link.Current;
        if (selected >= history.Count) selected = -1;
        var fight = selected < 0 ? current : history[selected];

        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        var label = fight == null ? "Sin combate" : $"{(selected < 0 ? (fight.Active ? "● " : "") : "")}{Short(fight.Title)} · {Format.Time(fight.Duration)}";
        using (var combo = ImRaii.Combo("##fight", label))
        {
            if (combo)
            {
                if (ImGui.Selectable(current == null ? "Combate actual (ninguno)" : $"Actual: {current.Title} · {Format.Time(current.Duration)}", selected < 0)) selected = -1;
                for (var i = 0; i < history.Count; ++i)
                    if (ImGui.Selectable($"{history[i].Title} · {Format.Time(history[i].Duration)} · {history[i].Updated:HH:mm}##h{i}", selected == i)) selected = i;
            }
        }

        if (!link.Connected)
        {
            ImGui.PushTextWrapPos();
            ImGui.TextColored(new Vector4(1f, 0.75f, 0.4f, 1f), link.Problem ?? "Esperando a IINACT...");
            ImGui.PopTextWrapPos();
            if (ImGui.SmallButton("Cómo instalar IINACT")) plugin.Settings.IsOpen = true;
            return;
        }
        if (fight == null)
        {
            ImGui.TextDisabled("Empieza un combate para ver los datos.");
            return;
        }

        // Filas
        var rows = BuildRows(fight, c);
        double Value(Row r) => c.Mode switch
        {
            MeterMode.Healing => r.Hps,
            MeterMode.Taken => r.Taken,
            MeterMode.Deaths => r.Deaths,
            _ => r.Dps,
        };
        rows.RemoveAll(r => Value(r) <= 0);
        rows.Sort((a, b) => Value(b).CompareTo(Value(a)));
        var max = rows.Count > 0 ? Math.Max(1e-6, Value(rows[0])) : 1;
        var total = 0.0;
        foreach (var r in rows) total += Value(r);

        var maxRows = Math.Max(1, Deck.MaxRows(c));
        // Si no estás entre los primeros, tu fila sustituye a la última
        var shown = new List<(Row Row, int Rank)>();
        for (var i = 0; i < rows.Count && shown.Count < maxRows; ++i) shown.Add((rows[i], i + 1));
        var myIndex = rows.FindIndex(r => r.IsMe);
        if (myIndex >= maxRows && shown.Count > 0) shown[^1] = (rows[myIndex], myIndex + 1);

        ImGui.SetWindowFontScale(Deck.TextScale(c));
        var width = ImGui.GetContentRegionAvail().X;
        var height = Math.Max(ImGui.GetTextLineHeight() + 2, c.BarHeight * scale * Deck.TextScale(c));
        var draw = ImGui.GetWindowDrawList();
        foreach (var (row, rank) in shown)
        {
            var v = Value(row);
            var pos = ImGui.GetCursorScreenPos();
            var end = pos + new Vector2(width, height);
            var color = row.IsLimitBreak ? new Vector4(0.9f, 0.75f, 0.2f, 1f) : Jobs.Color(row.Job, c.ColorByJob);
            draw.AddRectFilled(pos, end, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), 3f * scale);
            draw.AddRectFilled(pos, new Vector2(pos.X + (float)(width * v / max), end.Y), ImGui.GetColorU32(color with { W = 0.72f }), 3f * scale);
            if (row.IsMe && c.HighlightMe) draw.AddRect(pos, end, ImGui.GetColorU32(c.MeColor), 3f * scale, ImDrawFlags.None, 1.5f);

            var x = pos.X + 4 * scale;
            var textY = pos.Y + (height - ImGui.GetTextLineHeight()) / 2f;
            if (c.ShowRank)
            {
                Outlined(draw, new Vector2(x, textY), $"{rank}.");
                x += ImGui.CalcTextSize("10.").X + 2 * scale;
            }
            if (c.ShowJobIcons && !row.IsLimitBreak)
            {
                var icon = Jobs.Icon(row.Job);
                if (icon != 0)
                {
                    var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
                    var s = height - 2 * scale;
                    draw.AddImage(tex.Handle, new Vector2(x, pos.Y + scale), new Vector2(x + s, pos.Y + scale + s), Vector2.Zero, Vector2.One);
                    x += s + 3 * scale;
                }
            }
            var right = c.Mode switch
            {
                MeterMode.Deaths => $"{row.Deaths}",
                MeterMode.Taken => Format.Number(row.Taken, c.ShortNumbers),
                MeterMode.Healing => $"{Format.Number(row.Hps, c.ShortNumbers)}{(c.ShowPercent ? $"  {Format.Pct(total > 0 ? 100 * v / total : 0)}" : "")}",
                _ => $"{Format.Number(row.Dps, c.ShortNumbers)}{(c.ShowPercent ? $"  {Format.Pct(total > 0 ? 100 * v / total : 0)}" : "")}",
            };
            var rightSize = ImGui.CalcTextSize(right);
            Outlined(draw, new Vector2(end.X - rightSize.X - 4 * scale, textY), right);
            var name = DisplayName(row, c);
            var room = end.X - rightSize.X - 10 * scale - x;
            while (name.Length > 3 && ImGui.CalcTextSize(name).X > room) name = name[..^2] + "…";
            Outlined(draw, new Vector2(x, textY), name);

            // Pulsar la barra: desglose por habilidad; pasar por encima: detalles
            ImGui.InvisibleButton($"##row{row.Name}", new Vector2(width, height));
            if (ImGui.IsItemHovered())
            {
                using var tt = ImRaii.Tooltip();
                ImGui.SetWindowFontScale(1f);
                ImGui.TextUnformatted(DisplayName(row, c));
                ImGui.TextDisabled($"{row.Job}");
                ImGui.TextUnformatted($"Daño: {Format.Number(row.Damage, false)} ({Format.Number(row.Dps, false)} DPS)");
                if (row.CritPct > 0 || row.DirectPct > 0) ImGui.TextUnformatted($"Críticos: {Format.Pct(row.CritPct)} · Directos: {Format.Pct(row.DirectPct)}");
                if (row.MaxHit.Length > 0) ImGui.TextUnformatted($"Golpe más fuerte: {row.MaxHit}");
                if (row.Healed > 0) ImGui.TextUnformatted($"Curación: {Format.Number(row.Healed, false)} ({Format.Number(row.Hps, false)} HPS) · sobrecuración {Format.Pct(row.OverhealPct)}");
                ImGui.TextUnformatted($"Daño recibido: {Format.Number(row.Taken, false)} · Muertes: {row.Deaths}");
                if (c.Mode is MeterMode.Damage or MeterMode.Healing && !row.IsLimitBreak) ImGui.TextDisabled("Pulsa para ver el desglose por habilidad.");
            }
            if (ImGui.IsItemClicked() && c.Mode is MeterMode.Damage or MeterMode.Healing && !row.IsLimitBreak)
                plugin.Breakdown.Show(fight, row.Name, DisplayName(row, c), c.Mode == MeterMode.Healing);
            ImGui.Dummy(new Vector2(0, 1 * scale));
        }
        if (rows.Count == 0) ImGui.TextDisabled("Nada que mostrar todavía.");

        // Pie: total del grupo
        var footer = c.Mode switch
        {
            MeterMode.Healing => $"Grupo: {Format.Number(fight.TotalHps, c.ShortNumbers)} HPS",
            MeterMode.Taken => $"Recibido en total: {Format.Number(total, c.ShortNumbers)}",
            MeterMode.Deaths => $"Muertes en total: {total:0}",
            _ => $"Grupo: {Format.Number(fight.TotalDps, c.ShortNumbers)} DPS",
        };
        ImGui.TextDisabled(footer);
        ImGui.SetWindowFontScale(1f);
    }

    /// <summary>Filas del combate, con las mascotas sumadas a su dueño y el Limit Break según los ajustes.</summary>
    private static List<Row> BuildRows(Fight fight, Configuration c)
    {
        var rows = new List<Row>();
        foreach (var r in fight.Rows)
            rows.Add(new Row
            {
                Name = r.Name, Job = r.Job, Damage = r.Damage, Dps = r.Dps, DamagePct = r.DamagePct, Healed = r.Healed, Hps = r.Hps,
                HealPct = r.HealPct, OverhealPct = r.OverhealPct, Taken = r.Taken, Deaths = r.Deaths, CritPct = r.CritPct,
                DirectPct = r.DirectPct, MaxHit = r.MaxHit,
            });
        if (!c.ShowLimitBreak) rows.RemoveAll(r => r.IsLimitBreak);
        if (!c.MergePets) return rows;

        var myName = Plugin.ObjectTable.LocalPlayer?.Name.TextValue ?? "";
        foreach (var pet in new List<Row>(rows))
        {
            // Las mascotas vienen como «Eos (Nombre del dueño)»
            var open = pet.Name.LastIndexOf(" (", StringComparison.Ordinal);
            if (open < 0 || !pet.Name.EndsWith(')')) continue;
            var ownerName = pet.Name[(open + 2)..^1];
            var owner = rows.Find(r => r.Name == ownerName || (r.IsMe && ownerName == myName));
            if (owner == null || owner == pet) continue;
            owner.Damage += pet.Damage;
            owner.Dps += pet.Dps;
            owner.Healed += pet.Healed;
            owner.Hps += pet.Hps;
            rows.Remove(pet);
        }
        return rows;
    }

    public static string DisplayName(Row row, Configuration c)
    {
        if (row.IsMe) return Plugin.ObjectTable.LocalPlayer?.Name.TextValue ?? "Tú";
        if (row.IsLimitBreak) return "Limit Break";
        if (c.Anonymize)
        {
            var cj = Jobs.Get(row.Job);
            var job = cj?.Name.ExtractText() ?? row.Job;
            return job.Length > 0 ? char.ToUpper(job[0]) + job[1..] : "Jugador";
        }
        return row.Name;
    }

    private static string Short(string s) => s.Length > 28 ? s[..27] + "…" : s;

    private static void Outlined(ImDrawListPtr draw, Vector2 at, string text)
    {
        var black = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.9f));
        draw.AddText(at + new Vector2(1, 1), black, text);
        draw.AddText(at + new Vector2(-1, 1), black, text);
        draw.AddText(at + new Vector2(1, -1), black, text);
        draw.AddText(at + new Vector2(-1, -1), black, text);
        draw.AddText(at, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), text);
    }
}
