using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de infectado (0.0.44).</summary>
    public enum InfectedKind : byte
    {
        Walker = 0,
        Runner = 1,
        Mass = 2,
        Armored = 3,
    }

    /// <summary>
    /// Clase de infectado (infected.json, 0.0.44): modifica cómo se resuelve un contacto. Tamaño del
    /// grupo, probabilidad de que la vigilancia lo detecte a distancia, eficacia del fuego normal sobre
    /// él (evasión), parte del fuego que solo baten las armas contra acorazados, desgaste de las
    /// posiciones y bajas que causa. Una clase compacta se bate siempre con el fuego contra masas.
    /// </summary>
    public sealed class InfectedDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre de la clase ("CORREDORES", "MASA").</summary>
        public string Name { get; internal set; }

        /// <summary>Sustantivo en los partes: "GRUPO DE 6 CORREDORES", "MASA DE 30 INFECTADOS".</summary>
        public string Noun { get; internal set; }

        public InfectedKind Kind { get; internal set; }

        /// <summary>Multiplicador del tamaño de los grupos de contacto ordinarios.</summary>
        public double Size { get; internal set; }

        /// <summary>Multiplicador de la probabilidad de detección a distancia.</summary>
        public double Detection { get; internal set; }

        /// <summary>Eficacia del fuego ordinario sobre la clase (1 sin evasión).</summary>
        public double Evasion { get; internal set; }

        /// <summary>Parte del fuego que solo baten las armas contra acorazados (0 a 0.95).</summary>
        public double Armor { get; internal set; }

        public double Wear { get; internal set; }

        public double Lethality { get; internal set; }

        /// <summary>Se bate siempre con el fuego contra masas, sea cual sea su número.</summary>
        public bool Compact { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }

    /// <summary>Peso de una clase de infectado en la composición de una fase de la amenaza.</summary>
    public sealed class ThreatMixEntry
    {
        public InfectedDefinition Infected { get; internal set; }

        public double Weight { get; internal set; }
    }

    /// <summary>
    /// Fase de la amenaza (threat.json, 0.0.44): desde qué día del enlace rige, frecuencia de los
    /// contactos, composición por clase, picos de actividad (intervalo medio en días, multiplicador y
    /// duración) y hordas nocturnas (cada cuántas noches, tamaño base y oleadas).
    /// </summary>
    public sealed class ThreatStageDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public int FromDay { get; internal set; }

        public double Contacts { get; internal set; }

        public IReadOnlyList<ThreatMixEntry> Mix { get; internal set; }

        public double MixTotal { get; internal set; }

        /// <summary>Intervalo medio entre picos de actividad, en días (0: sin picos).</summary>
        public double PeakEvery { get; internal set; }

        public double PeakFactor { get; internal set; }

        public double PeakHours { get; internal set; }

        /// <summary>Hordas cada tantas noches (0: sin hordas).</summary>
        public int HordeEvery { get; internal set; }

        /// <summary>Infectados de una horda antes de la amenaza del sector y del multiplicador de amenaza.</summary>
        public double HordeSize { get; internal set; }

        public int HordeWaves { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Parte de la composición de una clase (0 si no aparece).</summary>
        public double Share(InfectedDefinition infected)
        {
            if (MixTotal <= 0) return 0;
            for (int i = 0; i < Mix.Count; i++) if (Mix[i].Infected == infected) return Mix[i].Weight / MixTotal;
            return 0;
        }

        public override string ToString() => Name;
    }
}
