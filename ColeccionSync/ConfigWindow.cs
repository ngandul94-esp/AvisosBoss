using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;

namespace ColeccionSync;

public sealed class ConfigWindow : Window
{
    private static readonly Vector4 Good = new(0.5f, 1f, 0.6f, 1f);
    private static readonly Vector4 Bad = new(1f, 0.7f, 0.4f, 1f);
    private readonly Sync sync;
    private string link = string.Empty;

    public ConfigWindow(Sync sync) : base("Coleccionables a la web")
    {
        this.sync = sync;
        Size = new Vector2(480, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var c = Plugin.Config;
        ImGui.PushStyleColor(ImGuiCol.Text, sync.Error ? Bad : c.Connected ? Good : Bad);
        ImGui.TextWrapped(sync.Status);
        ImGui.PopStyleColor();
        if (sync.LastOk is { } t) ImGui.TextDisabled($"Último repaso: {t:HH:mm:ss}");
        ImGui.Separator();

        if (!c.Connected)
        {
            ImGui.TextWrapped("1. Abre tu web de coleccionables y pulsa «Conexión» → «Copiar enlace».");
            ImGui.TextWrapped("2. Pulsa este botón:");
            ImGui.BeginDisabled(sync.Busy);
            if (ImGui.Button("Pegar enlace y conectar")) sync.Connect(ImGui.GetClipboardText());
            ImGui.Spacing();
            ImGui.TextWrapped("O escríbelo aquí:");
            ImGui.SetNextItemWidth(-100);
            var enter = ImGui.InputTextWithHint("##link", "https://mi-web.workers.dev/#k=...", ref link, 300, ImGuiInputTextFlags.Password | ImGuiInputTextFlags.EnterReturnsTrue);
            ImGui.SameLine();
            if (ImGui.Button("Conectar") || enter) { sync.Connect(link); link = string.Empty; }
            ImGui.EndDisabled();
            return;
        }

        ImGui.TextWrapped($"Web: {c.Url}");
        if (c.CharacterName.Length > 0) ImGui.TextWrapped($"Personaje: {c.CharacterName} (los demás no se envían)");
        if (ImGui.Button("Abrir la web")) Util.OpenLink(c.Url);
        ImGui.SameLine();
        if (ImGui.Button("Repasar ahora")) sync.Soon();
        ImGui.Spacing();

        var on = c.Enabled;
        if (ImGui.Checkbox("Enviar automáticamente lo que consiga", ref on)) { c.Enabled = on; c.Save(); }
        var chat = c.ChatNotice;
        if (ImGui.Checkbox("Avisar en el chat (solo lo ves tú)", ref chat)) { c.ChatNotice = chat; c.Save(); }
        var rel = c.Relics;
        if (ImGui.Checkbox("Incluir las reliquias que lleve encima", ref rel)) { c.Relics = rel; c.Save(); }

        ImGui.Spacing();
        if (!Plugin.UnlockState.IsAchievementListLoaded)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Bad);
            ImGui.TextWrapped("Logros: abre la ventana de Logros del juego una vez para que se puedan leer todos.");
            ImGui.PopStyleColor();
        }

        if (!Plugin.UnlockState.IsTitleListLoaded)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Bad);
            ImGui.TextWrapped("Títulos: abre la lista de títulos en la ventana de tu personaje una vez para que se puedan leer.");
            ImGui.PopStyleColor();
        }

        ImGui.Separator();
        ImGui.BeginDisabled(sync.Busy);
        if (ImGui.Button("Volver a enviar todo")) sync.SendAll();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Vuelve a marcar en la web todo lo que tienes, incluido lo que hayas desmarcado a mano.");
        ImGui.SameLine();
        if (ImGui.Button("Desconectar")) sync.Disconnect();
        ImGui.EndDisabled();
    }
}
