using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace MedidorDano.Windows;

public sealed class ConfigWindow : Window
{
    private const string IinactRepo = "https://raw.githubusercontent.com/marzent/IINACT/main/repo.json";
    private readonly Plugin plugin;

    public ConfigWindow(Plugin plugin) : base("Medidor de Daño · ajustes")
    {
        this.plugin = plugin;
        Size = new Vector2(520, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var c = Plugin.Config;
        var changed = false;

        // Estado de IINACT
        var link = plugin.Link;
        if (link.Connected)
            ImGui.TextColored(new Vector4(0.5f, 1f, 0.6f, 1f), "Conectado con IINACT: los datos llegan bien.");
        else
        {
            ImGui.TextColored(new Vector4(1f, 0.75f, 0.4f, 1f), link.Problem ?? "Esperando a IINACT...");
            ImGui.TextWrapped("Este medidor muestra los datos que calcula IINACT, otro plugin de Dalamud (no hace falta ACT ni navegador). Para instalarlo:");
            ImGui.TextWrapped("1. Escribe /xlsettings → pestaña Experimental → «Custom Plugin Repositories».");
            ImGui.TextWrapped("2. Pega esta dirección, pulsa + y marca «Enabled». Guarda.");
            ImGui.SetNextItemWidth(-90);
            var repo = IinactRepo;
            ImGui.InputText("##repo", ref repo, 200, ImGuiInputTextFlags.ReadOnly);
            ImGui.SameLine();
            if (ImGui.Button("Copiar")) ImGui.SetClipboardText(IinactRepo);
            ImGui.TextWrapped("3. En /xlplugins busca IINACT e instálalo. Ya está: este medidor se conecta solo.");
        }
        ImGui.Separator();

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;

        using (var tab = ImRaii.TabItem("General"))
        {
            if (tab)
            {
                changed |= Check("Mostrar el medidor", c.ShowWindow, v => c.ShowWindow = v);
                changed |= Check("Solo dentro de contenido (mazmorras, pruebas, raids...)", c.OnlyInDuty, v => c.OnlyInDuty = v);
                changed |= Check("Solo en combate", c.OnlyInCombat, v => c.OnlyInCombat = v);
                if (c.OnlyInCombat)
                {
                    using var ind = ImRaii.PushIndent(20f, true);
                    var k = c.KeepAfterCombat;
                    ImGui.SetNextItemWidth(200);
                    if (ImGui.SliderFloat("Seguir viéndolo tras el combate", ref k, 0f, 120f, "%.0f s")) { c.KeepAfterCombat = k; changed = true; }
                }
                changed |= Check("Fijar la ventana (no se mueve ni cambia de tamaño)", c.Locked, v => c.Locked = v);
                if (c.Locked)
                {
                    using var ind = ImRaii.PushIndent(20f, true);
                    changed |= Check("Que los clics pasen al juego (no podrás pulsar las barras)", c.ClickThrough, v => c.ClickThrough = v);
                }
                ImGui.Spacing();
                ImGui.TextDisabled("Comandos: /medidor (mostrar u ocultar) · /medidor ajustes · /medidor reiniciar · /medidor daño | curacion | recibido | muertes");
                ImGui.TextDisabled("Solo lo ves tú. Recuerda: comentar el DPS de otros jugadores va contra las normas del juego.");
            }
        }

        using (var tab = ImRaii.TabItem("Aspecto"))
        {
            if (tab)
            {
                var rows = c.MaxRows;
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Jugadores que se ven", ref rows, 1, 24)) { c.MaxRows = rows; changed = true; }
                var h = c.BarHeight;
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderFloat("Alto de las barras", ref h, 12f, 40f, "%.0f")) { c.BarHeight = h; changed = true; }
                var t = c.TextScale;
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderFloat("Tamaño del texto", ref t, 0.7f, 2f, "%.1fx")) { c.TextScale = t; changed = true; }
                var bg = c.BackgroundAlpha;
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderFloat("Opacidad del fondo", ref bg, 0f, 1f, "%.2f")) { c.BackgroundAlpha = bg; changed = true; }
                changed |= Check("Color de cada job (si no, por rol: tanque, sanador, DPS)", c.ColorByJob, v => c.ColorByJob = v);
                changed |= Check("Iconos de job", c.ShowJobIcons, v => c.ShowJobIcons = v);
                changed |= Check("Número de puesto", c.ShowRank, v => c.ShowRank = v);
                changed |= Check("Porcentaje del total", c.ShowPercent, v => c.ShowPercent = v);
                changed |= Check("Números cortos (12,3 k)", c.ShortNumbers, v => c.ShortNumbers = v);
                changed |= Check("Resaltar mi barra", c.HighlightMe, v => c.HighlightMe = v);
                if (c.HighlightMe)
                {
                    ImGui.SameLine();
                    var mc = c.MeColor;
                    if (ImGui.ColorEdit4("##me", ref mc, ImGuiColorEditFlags.NoInputs)) { c.MeColor = mc; changed = true; }
                }
            }
        }

        using (var tab = ImRaii.TabItem("Datos"))
        {
            if (tab)
            {
                changed |= Check("Sumar las mascotas (hadas, carbuncle, torretas...) a su dueño", c.MergePets, v => c.MergePets = v);
                changed |= Check("Mostrar el Limit Break", c.ShowLimitBreak, v => c.ShowLimitBreak = v);
                changed |= Check("Ocultar los nombres de los demás (se ve su job; útil para capturas)", c.Anonymize, v => c.Anonymize = v);
                var hs = c.HistorySize;
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Combates que se guardan en el historial", ref hs, 1, 30)) { c.HistorySize = hs; changed = true; }
                if (ImGui.Button("Empezar de cero (guarda el combate actual en el historial)")) plugin.Link.Reset();
            }
        }

        using (var tab = ImRaii.TabItem("Steam Deck"))
        {
            if (tab)
            {
                ImGui.TextWrapped(Deck.Detected ? "Estás en la Steam Deck: se usan estos ajustes." : "No estás en la Steam Deck. Estos ajustes se aplican solos cuando el plugin se abre allí.");
                changed |= Check("Usar ajustes propios en la Steam Deck", c.DeckAdjust, v => c.DeckAdjust = v);
                using (ImRaii.Disabled(!c.DeckAdjust))
                {
                    var mode = (int)c.DeckMode;
                    ImGui.SetNextItemWidth(220);
                    if (ImGui.Combo("Cuándo", ref mode, "Solo en la Steam Deck (automático)\0Siempre (para probarlo en el PC)\0Nunca\0")) { c.DeckMode = (DeckMode)mode; changed = true; }
                    var dr = c.DeckMaxRows;
                    ImGui.SetNextItemWidth(200);
                    if (ImGui.SliderInt("Jugadores que se ven en la Deck", ref dr, 1, 24)) { c.DeckMaxRows = dr; changed = true; }
                    var dt = c.DeckTextScale;
                    ImGui.SetNextItemWidth(200);
                    if (ImGui.SliderFloat("Tamaño del texto en la Deck", ref dt, 0.7f, 2.5f, "%.1fx")) { c.DeckTextScale = dt; changed = true; }
                }
            }
        }

        if (changed) c.Save();
    }

    private static bool Check(string label, bool value, Action<bool> set)
    {
        var v = value;
        if (!ImGui.Checkbox(label, ref v)) return false;
        set(v);
        return true;
    }
}
