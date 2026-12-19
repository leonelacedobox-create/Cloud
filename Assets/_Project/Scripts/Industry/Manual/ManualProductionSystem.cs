using Retaguardia.Core.Systems;

namespace Retaguardia.Industry.Manual
{
    /// <summary>Subsistema de puestos manuales: avanza ciclos, entrega producción y arranca la cola.</summary>
    public sealed class ManualProductionSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.manual.ops";

        private ManualProductionState _state;

        public override string Id => SystemId;

        public override string DisplayName => "PUESTOS MANUALES";

        public override SimulationPhase Phase => SimulationPhase.Production;

        protected override string Callsign => ManualOperations.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ManualProductionState>();
            for (int i = 0; i < _state.Stations.Count; i++)
            {
                ManualOperations.RefreshFactors(_state.Stations[i], Context);
            }
        }

        public override void Tick(in TickContext tick)
        {
            for (int i = 0; i < _state.Stations.Count; i++)
            {
                ManualOperations.Advance(_state.Stations[i], Context, tick);
            }
        }
    }
}
