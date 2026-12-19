using Retaguardia.Core.Systems;

namespace Retaguardia.Industry.Plants
{
    /// <summary>
    /// Subsistema de plantas (0.0.21): avanza las reformas en curso. Va antes que las líneas en
    /// la fase de producción para que una reforma concluida libere sus líneas en el mismo ciclo.
    /// Las horas-máquina las suman las propias líneas al completar cada ciclo.
    /// </summary>
    public sealed class PlantSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.plants";

        private PlantState _state;

        public override string Id => SystemId;

        public override string DisplayName => "PLANTAS DE PRODUCCIÓN";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Después de la red eléctrica (5), antes de las líneas (10).</summary>
        public override int Order => 8;

        protected override string Callsign => PlantState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<PlantState>();
        }

        public override void Tick(in TickContext tick)
        {
            _state.Advance(Context, tick.DeltaSeconds);
        }
    }
}
