using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace MedidorDano.Windows;

/// <summary>Desglose por habilidad de un jugador en un combate.</summary>
public sealed class BreakdownWindow : Window
{
    private readonly Plugin plugin;
    private Fight? fight;
    private string who = "";
    private string display = "";
    private bool heal;

    public BreakdownWindow(Plugin plugin) : base("Desglose##breakdown")
    {
        this.plugin = plugin;
        Size = new Vector2(520, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Show(Fight f, string name, string displayName, bool healing)
    {
        fight = f;
        who = name;
        display = displayName;
        heal = healing;
        WindowName = $"{(heal ? "Curación" : "Daño")} de {display} · {f.Title}###breakdown";
        IsOpen = true;
    }

    public override void Draw()
    {
        if (fight == null) return;
        var c = Plugin.Config;
        var list = plugin.Link.Read(() =>
        {
            var table = heal ? fight.Abilities.Healing : fight.Abilities.Damage;
            return table.TryGetValue(who, out var d) ? new List<AbilityStat>(d.Values) : new List<AbilityStat>();
        });
        if (list.Count == 0)
        {
            ImGui.TextWrapped("Todavía no hay desglose para este jugador. Se va rellenando con el registro de combate mientras el combate está en marcha.");
            return;
        }
        list.Sort((a, b) => b.Total.CompareTo(a.Total));
        long total = 0;
        foreach (var s in list) total += s.Total;

        ImGui.TextDisabled($"Total del desglose: {Format.Number(total, false)}. Es aproximado: los DoT que el juego no atribuye a nadie los reparte IINACT y no salen aquí.");
        var scale = ImGuiHelpers.GlobalScale;
        using var table = ImRaii.Table("##abilities", 7, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable);
        if (!table) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Habilidad", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Total", ImGuiTableColumnFlags.WidthFixed, 80 * scale);
        ImGui.TableSetupColumn("%", ImGuiTableColumnFlags.WidthFixed, 45 * scale);
        ImGui.TableSetupColumn("Golpes", ImGuiTableColumnFlags.WidthFixed, 50 * scale);
        ImGui.TableSetupColumn("Máximo", ImGuiTableColumnFlags.WidthFixed, 70 * scale);
        ImGui.TableSetupColumn("Crít.", ImGuiTableColumnFlags.WidthFixed, 45 * scale);
        ImGui.TableSetupColumn(heal ? "" : "Directo", ImGuiTableColumnFlags.WidthFixed, 50 * scale);
        ImGui.TableHeadersRow();
        var actions = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        foreach (var s in list)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (s.ActionId != 0 && actions.GetRowOrDefault(s.ActionId) is { } row && row.Icon != 0)
            {
                var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty();
                var h = ImGui.GetTextLineHeight();
                ImGui.Image(tex.Handle, new Vector2(h, h));
                ImGui.SameLine();
            }
            ImGui.TextUnformatted(s.Name.Length > 0 ? s.Name : $"#{s.ActionId}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Format.Number(s.Total, c.ShortNumbers));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Format.Pct(total > 0 ? 100.0 * s.Total / total : 0));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{s.Hits}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Format.Number(s.Max, c.ShortNumbers));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.IsDot || s.Hits == 0 ? "—" : Format.Pct(100.0 * s.Crits / s.Hits));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(heal ? "" : s.IsDot || s.Hits == 0 ? "—" : Format.Pct(100.0 * s.Directs / s.Hits));
        }
    }
}
