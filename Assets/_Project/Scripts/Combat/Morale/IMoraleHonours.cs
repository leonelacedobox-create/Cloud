using Retaguardia.Combat.Garrison;

namespace Retaguardia.Combat.Morale
{
    /// <summary>
    /// Moral que dan los condecorados (0.0.64): la Junta de Recompensas la calcula del estado de las condecoraciones,
    /// la guarnición y la retaguardia, y la moral operativa la suma al objetivo de cada escuadra y de la retaguardia.
    /// </summary>
    public interface IMoraleHonours
    {
        /// <summary>Moral que dan a una escuadra los condecorados que sirven en ella.</summary>
        double SquadHonour(Squad q);

        /// <summary>Moral que dan a la retaguardia sus condecorados presentes.</summary>
        double RearHonour();
    }
}
