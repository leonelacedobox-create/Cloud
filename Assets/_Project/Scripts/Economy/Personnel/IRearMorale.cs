using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy.Personnel
{
    /// <summary>
    /// Contrato de la retaguardia con la moral operativa (0.0.58). Lo publica <see cref="RearPersonnelState"/>
    /// y lo usa la moral, que se lleva en Combate porque depende del frente, sin que Economía dependa de
    /// Combate: la cámara de víveres sirve el rancho caliente al frente, y el nivel de moral de la
    /// retaguardia pasa al rendimiento, al aprendizaje y a los accidentes de los oficios.
    /// </summary>
    public interface IRearMorale
    {
        /// <summary>La jefatura de personal de retaguardia está constituida.</summary>
        bool Configured { get; }

        /// <summary>Raciones en la cámara de víveres.</summary>
        double Stock { get; }

        /// <summary>Nivel de moral de la retaguardia en vigor.</summary>
        MoraleLevel MoraleLevel { get; }

        /// <summary>
        /// Retira de la cámara de víveres las raciones del rancho caliente al frente, como mucho las que
        /// haya, y las asienta como consumo del día. Devuelve las retiradas.
        /// </summary>
        double DrawFieldRations(double rations);

        /// <summary>Pone en vigor el nivel de moral de la retaguardia y recalcula sus efectos.</summary>
        void SetMorale(MoraleLevel level);
    }
}
