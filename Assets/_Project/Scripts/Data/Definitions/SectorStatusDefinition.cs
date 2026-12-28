using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Estado de un sector del perímetro (0.0.46), de mejor a peor.</summary>
    public enum SectorStatus : byte
    {
        Green = 0,
        Amber = 1,
        Red = 2,
        Fallen = 3,
    }

    /// <summary>Factor del índice de integridad de un sector (0.0.46).</summary>
    public enum IntegrityFactor : byte
    {
        /// <summary>Solidez del frente: fuego y retención de los accesos ponderados por su exposición.</summary>
        Solidity = 0,

        /// <summary>Integridad de las posiciones construidas.</summary>
        Positions = 1,

        /// <summary>Hombres en posición frente a la guarnición de plantilla del sector.</summary>
        Manning = 2,

        /// <summary>Munición a mano de las escuadras frente a su dotación.</summary>
        Ammunition = 3,

        /// <summary>Días de autonomía del puesto avanzado del sector.</summary>
        Supply = 4,
    }

    /// <summary>
    /// Factor del índice de integridad (integrity.json, 0.0.46): cuánto pesa en el índice y con qué
    /// valor cuenta entero. El índice es la suma de cada factor, entre 0 y 1, por su peso; los pesos
    /// suman 1.
    /// </summary>
    public sealed class IntegrityFactorDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre en los paneles ("SOLIDEZ DEL FRENTE").</summary>
        public string Name { get; internal set; }

        /// <summary>Nombre corto en los partes ("SOLIDEZ").</summary>
        public string Short { get; internal set; }

        public IntegrityFactor Factor { get; internal set; }

        public double Weight { get; internal set; }

        /// <summary>Valor medido a partir del cual el factor cuenta entero (solidez 0.40, autonomía 3 días…).</summary>
        public double Reference { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }

    /// <summary>
    /// Estado de sector (sectorstatus.json, 0.0.46). Verde, ámbar y rojo se fijan por el índice de
    /// integridad: rige el peor estado cuyo suelo (<see cref="Floor"/>) supera el índice, y para volver
    /// a un estado mejor el índice tiene que pasar su suelo más el margen de histéresis
    /// (<see cref="Margin"/>). Cada estado marca cómo evoluciona el control del interior: lo que se
    /// recupera por hora sin infiltraciones (<see cref="ControlPerHour"/>) y lo que cuesta cada infectado
    /// que se infiltra (<see cref="BreachLoss"/>). El estado caído no depende del índice: llega cuando
    /// el control del interior se agota; fija el repliegue (<see cref="RoutLoss"/>), la pérdida de
    /// control de un sector sin nadie en posición (<see cref="AbandonPerHour"/>) y la presión que pasa a
    /// los vecinos (<see cref="Pressure"/>, <see cref="Flank"/>).
    /// </summary>
    public sealed class SectorStatusDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"VERDE", "ÁMBAR", "ROJO", "CAÍDO".</summary>
        public string Name { get; internal set; }

        public SectorStatus Status { get; internal set; }

        /// <summary>Índice mínimo del estado (no se aplica al caído).</summary>
        public double Floor { get; internal set; }

        /// <summary>Histéresis: para volver a este estado desde uno peor, el índice pasa de suelo + margen (0 en el rojo).</summary>
        public double Margin { get; internal set; }

        /// <summary>Puntos de control del interior recuperados por hora sin infiltraciones recientes.</summary>
        public double ControlPerHour { get; internal set; }

        /// <summary>Puntos de control del interior perdidos por cada infectado infiltrado.</summary>
        public double BreachLoss { get; internal set; }

        /// <summary>Tope de puntos de control que puede costar una sola infiltración, sea cual sea el grupo.</summary>
        public double BreachCap { get; internal set; }

        /// <summary>Precedencia del parte al entrar en el estado (0 rutina, 1 prioridad, 2 inmediata, 3 flash).</summary>
        public int Precedence { get; internal set; }

        /// <summary>Caído: parte de los hombres de cada escuadra que se pierde en el repliegue bajo presión.</summary>
        public double RoutLoss { get; internal set; }

        /// <summary>Caído: puntos de control por hora que pierde un sector sin nadie en posición.</summary>
        public double AbandonPerHour { get; internal set; }

        /// <summary>Caído: contactos añadidos a cada sector vecino, en proporción a los suyos.</summary>
        public double Pressure { get; internal set; }

        /// <summary>Caído: multiplicador del peso de los accesos de los vecinos en el flanco que da al sector caído.</summary>
        public double Flank { get; internal set; }

        /// <summary>Caído (0.0.47): infectados que ocupan el sector al caer, por el nivel de amenaza del sector.</summary>
        public double InfestStart { get; internal set; }

        /// <summary>Caído (0.0.47): infectados que entran por hora, por el nivel de amenaza, la amenaza de campaña y la fase del día.</summary>
        public double InfestPerHour { get; internal set; }

        /// <summary>Caído (0.0.47): tope de la infestación, por el nivel de amenaza del sector.</summary>
        public double InfestCap { get; internal set; }

        /// <summary>Parte de la bonificación estratégica que da el sector en este estado (0.0.51): entera en VERDE, nula caído.</summary>
        public double Hold { get; internal set; } = 1;

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }
}
