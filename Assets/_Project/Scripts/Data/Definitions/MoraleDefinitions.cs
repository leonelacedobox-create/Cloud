using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Nivel de moral operativa (0.0.58). El valor es el escalón: 0 el peor.</summary>
    public enum MoraleLevel : byte
    {
        /// <summary>Moral quebrantada: la unidad apenas cumple; fuego y rendimiento muy por debajo de lo normal.</summary>
        Broken = 0,

        /// <summary>Moral baja: menos fuego y rendimiento, más bajas y accidentes.</summary>
        Low = 1,

        /// <summary>Moral firme: la unidad rinde lo normal. Nivel neutro.</summary>
        Steady = 2,

        /// <summary>Moral alta: algo más de fuego y rendimiento.</summary>
        High = 3,

        /// <summary>Moral excelente.</summary>
        Excellent = 4,
    }

    /// <summary>Clase de entrada del documento de moral (morale.json, 0.0.58).</summary>
    public enum MoraleKind : byte
    {
        /// <summary>Nivel de moral: umbral, margen y efectos en el frente y en la retaguardia.</summary>
        Level = 0,

        /// <summary>Moral de las escuadras del frente: base, ritmos, golpes, alivios y factores.</summary>
        Front = 1,

        /// <summary>Moral de la retaguardia: base, ritmos, golpes, alivios y factores.</summary>
        Rear = 2,

        /// <summary>Rancho caliente al frente: raciones por hombre, hora, duración y efecto.</summary>
        Mess = 3,
    }

    /// <summary>
    /// Entrada de morale.json (0.0.58). Los niveles dan los efectos de la moral; las entradas del frente y de
    /// la retaguardia dan el objetivo hacia el que tiende la moral (base más factores menos golpes más
    /// alivios) y los ritmos a los que sube o baja; el rancho caliente da su coste y su efecto.
    /// </summary>
    public sealed class MoraleDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Nivel: abreviatura para partes y bandas.</summary>
        public string Abbr { get; internal set; } = string.Empty;

        public MoraleKind Kind { get; internal set; }

        /// <summary>Nivel: escalón.</summary>
        public MoraleLevel Level { get; internal set; }

        /// <summary>Nivel: puntos de moral desde los que rige.</summary>
        public double From { get; internal set; }

        /// <summary>Nivel: puntos por debajo del umbral que hay que caer para perderlo (histéresis).</summary>
        public double Margin { get; internal set; }

        /// <summary>Nivel: factor del fuego de las escuadras.</summary>
        public double Fire { get; internal set; } = 1;

        /// <summary>Nivel: factor de las bajas de las escuadras en los contactos.</summary>
        public double Risk { get; internal set; } = 1;

        /// <summary>Nivel: factor del rendimiento de los oficios de retaguardia.</summary>
        public double Efficiency { get; internal set; } = 1;

        /// <summary>Nivel: factor del riesgo de accidente de servicio en la retaguardia.</summary>
        public double Accidents { get; internal set; } = 1;

        /// <summary>Nivel: factor del aprendizaje de los oficios de retaguardia.</summary>
        public double Learning { get; internal set; } = 1;

        /// <summary>Frente y retaguardia: moral al empezar.</summary>
        public double Start { get; internal set; }

        /// <summary>Frente y retaguardia: objetivo sin factores.</summary>
        public double Base { get; internal set; }

        /// <summary>Frente y retaguardia: puntos por hora que sube la moral hacia el objetivo.</summary>
        public double Rise { get; internal set; }

        /// <summary>Frente y retaguardia: puntos por hora que baja la moral hacia el objetivo.</summary>
        public double Fall { get; internal set; }

        /// <summary>Frente y retaguardia: horas en que golpes y alivios pierden la mitad de su peso.</summary>
        public double HalfLife { get; internal set; }

        /// <summary>Frente y retaguardia: tope de los golpes acumulados.</summary>
        public double ShockCap { get; internal set; }

        /// <summary>Frente y retaguardia: tope de los alivios acumulados.</summary>
        public double LiftCap { get; internal set; }

        /// <summary>Frente: golpe por cada muerto de la escuadra.</summary>
        public double Killed { get; internal set; }

        /// <summary>Frente: golpe por cada herido de la escuadra.</summary>
        public double Wounded { get; internal set; }

        /// <summary>Frente: golpe a las demás escuadras del sector por cada muerto.</summary>
        public double Comrade { get; internal set; }

        /// <summary>Frente: alivio de las escuadras del sector por cada horda rechazada.</summary>
        public double Repelled { get; internal set; }

        /// <summary>Frente: puntos por nivel de fatiga (descansada, operativa, cansada, agotada, extenuada).</summary>
        public IReadOnlyList<double> Fatigue { get; internal set; } = new double[0];

        /// <summary>Frente: puntos por estado de la munición (normal, escasa, agotada).</summary>
        public IReadOnlyList<double> Ammo { get; internal set; } = new double[0];

        /// <summary>Frente: puntos con el mando accidental.</summary>
        public double Acting { get; internal set; }

        /// <summary>Frente: puntos sin mando en la escuadra.</summary>
        public double Leaderless { get; internal set; }

        /// <summary>Frente: días de autonomía del puesto por debajo de los que pesa el abastecimiento.</summary>
        public double SupplyDays { get; internal set; }

        /// <summary>Frente: puntos con la autonomía por debajo de <see cref="SupplyDays"/>.</summary>
        public double Supply { get; internal set; }

        /// <summary>Frente: días de autonomía por debajo de los que el abastecimiento es crítico.</summary>
        public double CriticalDays { get; internal set; }

        /// <summary>Frente: puntos con la autonomía crítica.</summary>
        public double Critical { get; internal set; }

        /// <summary>Retaguardia: puntos por estado de ración (completa, reducida, media, sin ración).</summary>
        public IReadOnlyList<double> Ration { get; internal set; } = new double[0];

        /// <summary>Retaguardia: puntos por orden de racionamiento (normal, reducida, mínima, extraordinaria).</summary>
        public IReadOnlyList<double> Orders { get; internal set; } = new double[0];

        /// <summary>Retaguardia: golpe por accidente de servicio.</summary>
        public double Accident { get; internal set; }

        /// <summary>Retaguardia: golpe por herido grave evacuado.</summary>
        public double Evacuated { get; internal set; }

        /// <summary>Retaguardia: golpe por cada muerto en el frente.</summary>
        public double FrontKilled { get; internal set; }

        /// <summary>Retaguardia: golpe por cada sector caído.</summary>
        public double SectorFall { get; internal set; }

        /// <summary>Retaguardia: alivio por cada sector recapturado.</summary>
        public double Recapture { get; internal set; }

        /// <summary>Retaguardia: puntos por cada efectivo que falta en la plantilla.</summary>
        public double Understaffed { get; internal set; }

        /// <summary>Retaguardia: tope de los puntos por plantilla incompleta.</summary>
        public double UnderstaffedCap { get; internal set; }

        /// <summary>Rancho: raciones por hombre servido.</summary>
        public double Share { get; internal set; }

        /// <summary>Rancho: minuto del día en que se sirve.</summary>
        public int Minute { get; internal set; }

        /// <summary>Rancho: horas que dura su efecto.</summary>
        public int Hours { get; internal set; }

        /// <summary>Rancho: puntos de moral con el rancho servido entero.</summary>
        public double Bonus { get; internal set; }

        public Precedence Precedence { get; internal set; } = Precedence.Routine;

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
