using System;

namespace MedidorDano;

/// <summary>¿Estamos en una Steam Deck? (Steam lo indica con SteamDeck=1, que llega a través de Proton/Wine.)</summary>
public static class Deck
{
    private static bool? detected;

    public static bool Detected => detected ??= Environment.GetEnvironmentVariable("SteamDeck") == "1"
        || Environment.GetEnvironmentVariable("SteamOS") == "1";

    public static bool Active(Configuration c) => c.DeckAdjust && c.DeckMode switch
    {
        DeckMode.Always => true,
        DeckMode.Never => false,
        _ => Detected,
    };

    public static int MaxRows(Configuration c) => Active(c) ? c.DeckMaxRows : c.MaxRows;
    public static float TextScale(Configuration c) => Active(c) ? c.DeckTextScale : c.TextScale;
}
