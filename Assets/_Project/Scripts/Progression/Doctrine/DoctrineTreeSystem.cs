using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>
    /// JUNTA DE DOCTRINA (0.0.62, Environment, orden 74: antes de la Oficina de Doctrina, para que con normas heredadas
    /// la oficina se constituya en el mismo minuto). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar una campaña con normas permanentes: autoriza la pestaña DOCTRINA, concede las autorizaciones
    /// de las normas, entrega su acopio en Base Central y da parte de lo que rige.</item>
    /// <item>La primera vez en la campaña que la Junta admite órdenes da su parte de sesión: expedientes en archivo,
    /// normas al alcance y la bonificación del archivo que se resiente al invertir.</item>
    /// </list>
    /// La adopción la cursa <see cref="AdoptDoctrineNodeCommand"/>.
    /// </summary>
    public sealed class DoctrineTreeSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.tree";

        public const string RanksCounter = "prog.tree.ranks";

        public const string SpentCounter = "prog.tree.spent";

        private DoctrineTreeState _state;

        public override string Id => SystemId;

        public override string DisplayName => "JUNTA DE DOCTRINA";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 74;

        protected override string Callsign => DoctrineTreeState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DoctrineTreeState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started) Start(now);
            if (!_state.Announced && _state.Open) Session(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.Touch();
            if (_state.RanksAdopted() == 0)
            {
                // 0.0.88: tras un repliegue la Oficina de Doctrina ya existe: la junta se reúne desde el primer minuto de la campaña
                // aunque aún no rija ninguna norma, y el mando invierte los expedientes del repliegue antes del primer ciclo.
                if (_state.Campaign > 1) _state.OpenTab();
                return;
            }

            _state.OpenTab();
            int granted = 0;
            var delivered = new System.Text.StringBuilder();
            for (int i = 0; i < _state.Nodes.Count; i++)
            {
                DoctrineTreeNode n = _state.Nodes[i];
                if (n.Rank <= 0) continue;
                granted += _state.Grant(n.Definition);
                string d = _state.Deliver(n.Definition, n.Rank);
                if (d.Length > 0) delivered.Append(delivered.Length == 0 ? string.Empty : ", ").Append(d);
            }

            _state.Delivered = delivered.ToString();
            Report(LogChannel.Command, Precedence.Routine, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO DE LA CAMPAÑA " + _state.Campaign + ": "
                + _state.RanksAdopted() + " DE " + _state.RanksTotal() + " RANGOS EN " + _state.NodesAdopted() + " NORMAS. " + _state.InForce() + "."
                + (_state.Delivered.Length > 0 ? " ACOPIO ENTREGADO EN BASE CENTRAL: " + _state.Delivered + "." : string.Empty)
                + (granted > 0 ? " " + granted + " AUTORIZACIONES CONCEDIDAS SIN ESPERA." : string.Empty));
            _state.Note(now, "CAMPAÑA " + _state.Campaign + " ABIERTA CON " + _state.RanksAdopted() + " RANGOS EN VIGOR.");
        }

        private void Session(long now)
        {
            _state.Announced = true;
            _state.Touch();
            var reach = new System.Text.StringBuilder();
            for (int i = 0; i < _state.Nodes.Count; i++)
            {
                DoctrineTreeNode n = _state.Nodes[i];
                if (_state.StatusOf(n) != DoctrineTreeStatus.Available) continue;
                reach.Append(reach.Length == 0 ? string.Empty : ", ").Append(n.Name).Append(" (").Append(n.NextCost).Append(')');
            }

            Report(LogChannel.Command, Precedence.Routine, "JUNTA DE DOCTRINA EN SESIÓN: " + DoctrineTreeState.Number(_state.Held) + " " + _state.ItemAbbr + " EN EL ARCHIVO. "
                + (reach.Length > 0 ? "NORMAS AL ALCANCE: " + reach + ". " : "NINGUNA NORMA AL ALCANCE DEL ARCHIVO. ")
                + "LO INVERTIDO RIGE EN TODAS LAS CAMPAÑAS, SALE DEL ARCHIVO Y DEJA DE CONTAR PARA SU BONIFICACIÓN.");
            _state.Note(now, "EN SESIÓN CON " + DoctrineTreeState.Number(_state.Held) + " " + _state.ItemAbbr + " EN EL ARCHIVO.");
        }
    }
}
