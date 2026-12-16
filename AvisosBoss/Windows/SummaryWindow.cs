using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace AvisosBoss.Windows;

/// <summary>Resumen del último combate: en qué AoE estabas dentro cuando cayeron.</summary>
public sealed class SummaryWindow : Window
{
    private readonly Plugin plugin;

    public SummaryWindow(Plugin plugin) : base("Resumen del combate##resumen", ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        Size = new Vector2(460, 340);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var s = plugin.Watcher.LastSummary;
        if (s == null)
        {
            ImGui.TextWrapped("Todavía no hay ningún resumen. Aparecerá al acabar un combate (o un wipe) en el que el plugin haya podido calcular los AoE.");
            return;
        }

        var title = s.Encounter != null ? EncounterInfo.Pretty(s.Encounter) : "Combate";
        foreach (var e in EncounterCatalog.All(plugin.Watcher)) if (e.Key == s.Encounter) { title = e.Title; break; }
        ImGui.TextColored(new Vector4(1f, 0.8f, 0.4f, 1f), title);
        ImGui.TextDisabled($"Duración: {(int)s.Duration.TotalMinutes}:{s.Duration.Seconds:00}");

        var inside = 0;
        var total = 0;
        foreach (var st in s.Stats) { inside += st.Inside; total += st.Inside + st.Dodged; }
        if (total > 0) ImGui.TextWrapped(inside == 0
            ? $"¡Perfecto! Esquivaste los {total} AoE que se pudieron calcular."
            : $"Estabas dentro de {inside} de {total} AoE cuando cayeron. Los que más te pillaron están arriba.");
        ImGui.TextDisabled("«Dentro» no siempre es daño: puede que llevaras mitigación o invulnerabilidad.");
        if (s.Deaths.Count > 0)
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), $"Has muerto {s.Deaths.Count} {(s.Deaths.Count == 1 ? "vez" : "veces")}: {string.Join(", ", s.Deaths)}");
        var top = Deaths.Top(s.Encounter ?? plugin.Watcher.FightKey, 3);
        if (top.Count > 0)
            ImGui.TextWrapped("Donde más mueres en este combate: " + string.Join(" · ", top.ConvertAll(t => $"{t.Cause} ({t.Count})")));
        ImGui.Separator();

        using var table = ImRaii.Table("resumen", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY);
        if (!table) return;
        ImGui.TableSetupColumn("Habilidad", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Te pilló", ImGuiTableColumnFlags.WidthFixed, 70);
        ImGui.TableSetupColumn("Esquivada", ImGuiTableColumnFlags.WidthFixed, 80);
        ImGui.TableHeadersRow();
        foreach (var st in s.Stats)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(st.Name);
            ImGui.TableNextColumn();
            if (st.Inside > 0) ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), st.Inside.ToString());
            else ImGui.TextDisabled("0");
            ImGui.TableNextColumn();
            ImGui.TextColored(new Vector4(0.5f, 1f, 0.6f, 1f), st.Dodged.ToString());
        }
    }
}
