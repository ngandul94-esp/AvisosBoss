using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace ColeccionSync;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool Enabled { get; set; } = true;
    public string Url { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public bool ChatNotice { get; set; } = true;
    public bool Relics { get; set; } = true;

    // Solo se envía lo de un personaje: el primero que se conecta
    public ulong CharacterId { get; set; }
    public string CharacterName { get; set; } = string.Empty;

    // Lo que ya se ha enviado, para mandar cada cosa una sola vez y no pisar lo que se desmarque en la web
    public Dictionary<string, HashSet<uint>> Sent { get; set; } = new();

    public bool Connected => Url.Length > 0 && Key.Length > 0;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
