using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de cadre.json (0.0.63).</summary>
    public enum CadreKind
    {
        /// <summary>Veteranos de la guarnición: experiencia de combate.</summary>
        Front = 0,
        /// <summary>Maestros del personal de retaguardia: días en su oficio.</summary>
        Rear = 1,
    }

    /// <summary>
    /// Cuadro de veteranos que pasa con el repliegue estratégico (0.0.63): plazas, mínimo para entrar, parte
    /// de la experiencia que se conserva, instrucción entre campañas y tope. En el frente la experiencia es la
    /// de combate; en la retaguardia, los días en el oficio.
    /// </summary>
    public sealed class CadreDefinition : IDefinition
    {
        public string Id { get; internal set; }
        public CadreKind Kind { get; internal set; }
        public string Name { get; internal set; }
        public string Abbr { get; internal set; }

        /// <summary>Plazas del cuadro sin mejoras.</summary>
        public int Capacity { get; internal set; }

        /// <summary>Plazas por oficio (solo retaguardia).</summary>
        public int PerTrade { get; internal set; }

        /// <summary>Experiencia mínima para entrar (puntos de combate o días en el oficio).</summary>
        public double Minimum { get; internal set; }

        /// <summary>Parte de la experiencia que se conserva entre campañas.</summary>
        public double Retain { get; internal set; }

        /// <summary>Experiencia que se suma por la instrucción entre campañas.</summary>
        public double Bonus { get; internal set; }

        /// <summary>Tope de la experiencia que pasa.</summary>
        public double Cap { get; internal set; }

        public int Order { get; internal set; }
        public string Description { get; internal set; }

        /// <summary>Experiencia con la que se abre la campaña siguiente: (experiencia × conservación + instrucción), con tope.</summary>
        public double Carried(double experience)
        {
            double x = experience < 0 ? 0 : experience;
            double carried = x * Retain + Bonus;
            return carried > Cap ? Cap : carried;
        }
    }
}
