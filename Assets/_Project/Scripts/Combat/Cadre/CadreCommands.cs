using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Cadre
{
    /// <summary>
    /// Designa para el cuadro de veteranos a un hombre de la guarnición o a un efectivo de retaguardia, o retira la
    /// designación (0.0.63). El designado va por delante de la experiencia en la propuesta del repliegue. Exige el
    /// mínimo del cuadro, plazas sin designar y, en la retaguardia, plaza en su oficio.
    /// </summary>
    public sealed class DesignateCadreCommand : ISimCommand
    {
        public DesignateCadreCommand(CadreKind kind, int serial)
        {
            Kind = kind;
            Serial = serial;
        }

        public string Name => "cadre.designate";

        public CadreKind Kind { get; }

        public int Serial { get; }

        public CadreResult Result { get; private set; } = CadreResult.NotConfigured;

        /// <summary>Queda designado tras la orden.</summary>
        public bool Designated { get; private set; }

        public string Detail { get; private set; } = string.Empty;

        public static string Describe(CadreResult r)
        {
            switch (r)
            {
                case CadreResult.Ok: return "CURSADA";
                case CadreResult.NotConfigured: return "CUADRO NO CONSTITUIDO";
                case CadreResult.Unknown: return "NO FIGURA EN LA RELACIÓN";
                case CadreResult.BelowMinimum: return "POR DEBAJO DEL MÍNIMO";
                case CadreResult.Full: return "PLAZAS DESIGNADAS AL COMPLETO";
                case CadreResult.TradeFull: return "OFICIO CON MAESTRO DESIGNADO";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            CadreState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = CadreResult.NotConfigured;
                Detail = "CUADRO NO CONSTITUIDO";
                return;
            }

            string name, detail;
            Result = s.CanDesignate(Kind, Serial, out name, out detail);
            Detail = detail;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (Result != CadreResult.Ok)
            {
                if (name.Length > 0) context.Log.Routine(LogChannel.Command, CadreState.Callsign, "DESIGNACIÓN DENEGADA: " + name + ". " + detail + ".");
                return;
            }

            Designated = s.Toggle(Kind, Serial);
            string cadre = Kind == CadreKind.Front ? "CUADRO DE VETERANOS DEL FRENTE" : "MAESTROS DE RETAGUARDIA";
            int designated = Kind == CadreKind.Front ? s.FrontDesignated.Count : s.RearDesignated.Count;
            string text = Designated
                ? "DESIGNADO PARA EL " + cadre + ": " + name + ". PASARÁ CON EL REPLIEGUE POR DELANTE DE LA EXPERIENCIA. " + designated + " DE " + s.CapacityOf(Kind) + " PLAZAS DESIGNADAS."
                : "RETIRADA LA DESIGNACIÓN PARA EL " + cadre + ": " + name + ". LA PLAZA VUELVE AL ORDEN DE EXPERIENCIA.";
            context.Log.Routine(LogChannel.Command, CadreState.Callsign, text);
            s.Note(now, (Designated ? "DESIGNADO " : "SIN DESIGNACIÓN ") + name + ".");
        }
    }
}
