using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace AurasFaciles;

/// <summary>Qué vigila el aura.</summary>
public enum AuraKind
{
    Cooldown = 0,       // una habilidad mía
    BuffOnMe = 1,       // un buff o efecto sobre mí
    DebuffOnTarget = 2, // un debuff en mi objetivo (por ejemplo, mis DoTs)
}

/// <summary>Cuándo se muestra.</summary>
public enum ShowWhen
{
    Always = 0,      // siempre (con la cuenta atrás si está en recarga o activo)
    Ready = 1,       // solo cuando la habilidad está lista
    OnCooldown = 2,  // solo mientras se recarga
    Active = 3,      // solo mientras lo tengo puesto
    Missing = 4,     // solo cuando NO lo tengo puesto
    LessThan = 5,    // cuando falta o le quedan menos de X segundos
}

/// <summary>Cómo se ve.</summary>
public enum Look
{
    Icon = 0,
    Bar = 1,
    Text = 2,
}

/// <summary>Cómo se colocan las auras de un grupo (siempre sin solaparse).</summary>
public enum Layout
{
    Row = 0,     // en fila, de izquierda a derecha
    Column = 1,  // en columna, de arriba a abajo
    Grid = 2,    // en cuadrícula, N por fila
}

/// <summary>Cuándo se ve un grupo.</summary>
public enum GroupVisibility
{
    Always = 0,
    InCombat = 1,
    InDuty = 2,
}

[Serializable]
public class Aura
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public AuraKind Kind { get; set; }
    public uint ActionId { get; set; }
    public uint StatusId { get; set; }
    public uint IconId { get; set; }
    public ShowWhen When { get; set; } = ShowWhen.Always;
    public float Seconds { get; set; } = 5f;
    public bool OnlyMine { get; set; } = true;      // debuffs: solo los que he puesto yo
    public Look Look { get; set; } = Look.Icon;
    public Vector4 Color { get; set; } = new(1f, 1f, 1f, 1f);
    public string CustomText { get; set; } = "";     // vacío = automático. Admite {nombre} {tiempo} {cargas}
    public Guid GroupId { get; set; }
    public uint JobId { get; set; }                  // 0 = en todos los jobs
    public bool GlowWhenReady { get; set; } = true;  // marco brillante cuando está lista / activa

    public Aura Clone()
    {
        var a = (Aura)MemberwiseClone();
        a.Id = Guid.NewGuid();
        return a;
    }
}

[Serializable]
public class AuraGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Principal";
    public Layout Layout { get; set; } = Layout.Row;
    public int Columns { get; set; } = 5;
    public float IconSize { get; set; } = 48f;
    public float Spacing { get; set; } = 6f;
    public float BarWidth { get; set; } = 220f;
    public float BarHeight { get; set; } = 22f;
    public float TextScale { get; set; } = 1.6f;
    public Vector2 Position { get; set; } = new(500, 500);
    public GroupVisibility Visibility { get; set; } = GroupVisibility.InCombat;
    public bool HideEmpty { get; set; } = true;     // en combate, no reservar sitio a auras ocultas
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public List<Aura> Auras { get; set; } = new();
    public List<AuraGroup> Groups { get; set; } = new();
    public bool PlacingMode { get; set; } = true;   // "Colocar en pantalla": se ven todas y se pueden arrastrar

    public AuraGroup DefaultGroup()
    {
        if (Groups.Count == 0) Groups.Add(new AuraGroup());
        return Groups[0];
    }

    public AuraGroup GroupOf(Aura a)
    {
        foreach (var g in Groups) if (g.Id == a.GroupId) return g;
        var d = DefaultGroup();
        a.GroupId = d.Id;
        return d;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
