using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;

namespace Retaguardia.Industry.Lines
{
    /// <summary>Subsistema de líneas automáticas: carga ciclos, entrega producción e informa de detenciones.</summary>
    public sealed class LineSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "ind.lines.ops";

        private LineState _state;

        public override string Id => SystemId;

        public override string DisplayName => "LÍNEAS AUTOMÁTICAS";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Después de los puestos manuales: en el mismo ciclo, la mano de obra carga antes que la línea.</summary>
        public override int Order => 10;

        protected override string Callsign => LineOperations.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<LineState>();
            for (int i = 0; i < _state.Lines.Count; i++)
            {
                LineOperations.RefreshFactors(_state.Lines[i], Context);
            }
        }

        /// <summary>
        /// Factores derivados (reforma de planta, consumo, plazas extra) tras cargar: la red
        /// eléctrica los lee antes que este subsistema en el primer ciclo.
        /// </summary>
        public void OnRestoreCompleted(RestoreContext context)
        {
            for (int i = 0; i < _state.Lines.Count; i++)
            {
                LineOperations.RefreshFactors(_state.Lines[i], Context);
            }
        }

        public override void Tick(in TickContext tick)
        {
            for (int i = 0; i < _state.Lines.Count; i++)
            {
                LineOperations.Advance(_state.Lines[i], Context, tick);
            }
        }
    }
}
