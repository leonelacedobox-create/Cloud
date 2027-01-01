using System.Text;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Simulation.Integrity
{
    /// <summary>
    /// Inspección horaria de integridad (0.0.89). Va la última del minuto, con todo ya liquidado; calla mientras la campaña
    /// cuadra y da parte de prioridad al jefe de sistemas cuando encuentra una falta.
    /// </summary>
    public sealed class IntegritySystem : SimulationSystemBase
    {
        public const string SystemId = "sim.integrity";

        /// <summary>Faltas citadas en el parte.</summary>
        public const int ReportedFindings = 3;

        private IntegrityState _state;

        public override string Id => SystemId;

        public override string DisplayName => "INSPECCIÓN DE INTEGRIDAD";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        /// <summary>Después del registro de campaña: inspecciona el estado de cierre del minuto.</summary>
        public override int Order => 990;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<IntegrityState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            long minute = (long)(tick.CampaignTime.TotalSeconds / 60);
            if (!_state.Due(minute)) return;
            IntegrityInspection inspection = _state.Run(Context.Services.All, minute);
            if (inspection.Clean) return;
            Report(LogChannel.System, Precedence.Priority, Text(inspection));
        }

        public static string Text(IntegrityInspection inspection)
        {
            var sb = new StringBuilder("INSPECCIÓN DE INTEGRIDAD: ").Append(inspection.Faults).Append(inspection.Faults == 1 ? " FALTA" : " FALTAS")
                .Append(" EN ").Append(inspection.Checks).Append(" COMPROBACIONES");
            for (int i = 0; i < inspection.Findings.Count && i < ReportedFindings; i++) sb.Append(i == 0 ? ". " : "; ").Append(inspection.Findings[i]);
            if (inspection.Faults > ReportedFindings) sb.Append("; Y ").Append(inspection.Faults - ReportedFindings).Append(" MÁS");
            return sb.ToString();
        }
    }
}
