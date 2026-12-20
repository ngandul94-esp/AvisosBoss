using System;
using System.Collections.Generic;

namespace MedidorDano;

/// <summary>Un jugador (o el Limit Break) en un combate, con los números calculados por IINACT.</summary>
public sealed class Row
{
    public string Name = "";        // como lo manda IINACT ("YOU" eres tú)
    public string Job = "";         // abreviatura (PLD, WHM...)
    public double Damage;
    public double Dps;
    public double DamagePct;
    public double Healed;
    public double Hps;
    public double HealPct;
    public double OverhealPct;
    public double Taken;
    public int Deaths;
    public double CritPct;
    public double DirectPct;
    public string MaxHit = "";
    public bool IsMe => Name == "YOU";
    public bool IsLimitBreak => Name.Equals("Limit Break", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Un combate (el que está en curso o uno del historial).</summary>
public sealed class Fight
{
    public string Title = "";
    public string Zone = "";
    public double Duration;          // segundos
    public string DurationText = "";
    public bool Active;
    public double TotalDps;
    public double TotalHps;
    public DateTime Updated = DateTime.Now;
    public List<Row> Rows = new();
    public Breakdowns Abilities = new();
}

/// <summary>Una habilidad en el desglose de un jugador.</summary>
public sealed class AbilityStat
{
    public string Name = "";
    public uint ActionId;
    public bool IsDot;
    public bool IsPet;
    public long Total;
    public int Hits;
    public int Crits;
    public int Directs;
    public long Max;
}

/// <summary>Desglose por habilidad de cada jugador (daño y curación), sacado del registro de combate.</summary>
public sealed class Breakdowns
{
    public readonly Dictionary<string, Dictionary<string, AbilityStat>> Damage = new();
    public readonly Dictionary<string, Dictionary<string, AbilityStat>> Healing = new();

    public AbilityStat Get(bool heal, string who, string key, string name, uint id, bool dot, bool pet)
    {
        var table = heal ? Healing : Damage;
        if (!table.TryGetValue(who, out var d)) table[who] = d = new();
        if (!d.TryGetValue(key, out var s)) d[key] = s = new AbilityStat { Name = name, ActionId = id, IsDot = dot, IsPet = pet };
        return s;
    }
}
