using System;
using System.Numerics;
using Dalamud.Configuration;

namespace MedidorDano;

public enum MeterMode
{
    Damage,
    Healing,
    Taken,
    Deaths,
}

public enum DeckMode
{
    Auto,
    Always,
    Never,
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool ShowWindow { get; set; } = true;
    public bool OnlyInCombat { get; set; } = false;        // ocultar fuera de combate
    public float KeepAfterCombat { get; set; } = 30f;      // segundos que se queda tras el combate (si OnlyInCombat)
    public bool OnlyInDuty { get; set; } = false;
    public bool Locked { get; set; } = false;               // no se puede mover ni redimensionar
    public bool ClickThrough { get; set; } = false;         // los clics pasan al juego (solo fijada)
    public MeterMode Mode { get; set; } = MeterMode.Damage;

    // Aspecto
    public int MaxRows { get; set; } = 8;
    public float BarHeight { get; set; } = 20f;
    public float TextScale { get; set; } = 1f;
    public float BackgroundAlpha { get; set; } = 0.6f;
    public bool ColorByJob { get; set; } = true;            // si no, por rol
    public bool ShowJobIcons { get; set; } = true;
    public bool ShowRank { get; set; } = true;
    public bool ShowPercent { get; set; } = true;
    public bool HighlightMe { get; set; } = true;
    public Vector4 MeColor { get; set; } = new(1f, 0.85f, 0.3f, 1f);
    public bool ShortNumbers { get; set; } = true;          // 12,3 k en lugar de 12.345

    // Datos
    public bool MergePets { get; set; } = true;             // sumar las mascotas a su dueño
    public bool Anonymize { get; set; } = false;            // nombres de otros como su job (para capturas)
    public bool ShowLimitBreak { get; set; } = true;
    public int HistorySize { get; set; } = 10;

    // Steam Deck: se aplica solo allí
    public bool DeckAdjust { get; set; } = true;
    public DeckMode DeckMode { get; set; } = DeckMode.Auto;
    public int DeckMaxRows { get; set; } = 5;
    public float DeckTextScale { get; set; } = 1.3f;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
