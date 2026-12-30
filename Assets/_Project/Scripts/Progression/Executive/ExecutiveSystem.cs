using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Executive
{
    /// <summary>
    /// GABINETE DEL MANDO (0.0.65, Environment, orden 80: tras la Junta de Doctrina, para que las medidas que cambian
    /// en el minuto rijan ya en la producción, la logística y el frente de ese minuto). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar da parte de constitución con sus plazas y las órdenes autorizadas.</item>
    /// <item>Cesa cada orden que cumple su vigencia; cobra el mantenimiento de cada hora de vigencia y hace caducar la
    /// orden que Base Central no cubre; da parte del cese con su secuela y su enfriamiento.</item>
    /// <item>Retira cada secuela que termina y da parte de cada orden que vuelve a estar disponible.</item>
    /// <item>A cada hora en punto da parte de cada orden que el Alto Mando acaba de autorizar.</item>
    /// </list>
    /// Las órdenes se cursan y se revocan con <see cref="ExecutiveOrderCommand"/>.
    /// </summary>
    public sealed class ExecutiveSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.executive";

        public const string IssuedCounter = "prog.exo.issued";

        public const string RevokedCounter = "prog.exo.revoked";

        public const string LapsedCounter = "prog.exo.lapsed";

        private ExecutiveState _state;

        public override string Id => SystemId;

        public override string DisplayName => ExecutiveState.Callsign;

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 80;

        protected override string Callsign => ExecutiveState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ExecutiveState>();
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.ApplyAll();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started) Start(now);
            for (int i = 0; i < _state.Orders.Count; i++) Step(_state.Orders[i], now);
            if (now % 60 == 0) Announce(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            var ready = new StringBuilder();
            int authorized = 0;
            for (int i = 0; i < _state.Orders.Count; i++)
            {
                ExecutiveOrder o = _state.Orders[i];
                if (!_state.Authorized(o)) continue;
                o.Announced = true;
                authorized++;
                ready.Append(ready.Length == 0 ? string.Empty : ", ").Append(o.Abbr);
            }

            Report(LogChannel.Command, Precedence.Routine, "GABINETE DEL MANDO CONSTITUIDO: " + _state.Slots + " PLAZAS DE ORDEN EJECUTIVA SIMULTÁNEA. "
                + _state.Orders.Count + " ÓRDENES EN EL CATÁLOGO, " + authorized + " AUTORIZADAS" + (ready.Length > 0 ? ": " + ready : string.Empty) + ".");
            _state.Touch();
        }

        private void Step(ExecutiveOrder o, long now)
        {
            if (o.Active)
            {
                if (now >= o.Until) Close(o, now, ExecutiveEnd.Expired);
                else if (o.NextUpkeep >= 0 && now >= o.NextUpkeep && !_state.Upkeep(o))
                {
                    string missing = _state.Shortfall(o.Definition.Upkeep);
                    Close(o, now, ExecutiveEnd.Lapsed, missing);
                }
            }

            if (o.InAftermath && now >= o.AfterUntil)
            {
                _state.EndAftermath(o);
                Report(LogChannel.Command, Precedence.Routine, "CESA LA SECUELA DE LA ORDEN EJECUTIVA " + o.Abbr + ": " + o.Definition.AfterLegend + " SIN EFECTO.");
                _state.Note(now, "CESA LA SECUELA DE " + o.Abbr + ".");
            }

            if (o.Cooling && now >= o.ReadyAt)
            {
                _state.Release(o);
                Report(LogChannel.Command, Precedence.Routine, "ORDEN EJECUTIVA " + o.Title + " DISPONIBLE DE NUEVO.");
                _state.Note(now, o.Abbr + " DISPONIBLE.");
            }
        }

        /// <summary>Cesa la orden con su parte. Lo usa también la revocación del mando.</summary>
        internal static string Close(ExecutiveState s, ExecutiveOrder o, long now, ExecutiveEnd how, string missing = null)
        {
            long held = now - o.IssuedAt;
            s.End(o, now, how);
            ExecutiveOrderDefinitionText t = new ExecutiveOrderDefinitionText(s, o);
            string head;
            switch (how)
            {
                case ExecutiveEnd.Revoked:
                    head = "ORDEN EJECUTIVA " + o.Abbr + " REVOCADA POR EL MANDO TRAS " + ExecutiveState.Span(held) + " EN VIGOR.";
                    break;
                case ExecutiveEnd.Lapsed:
                    head = "ORDEN EJECUTIVA " + o.Abbr + " CADUCADA TRAS " + ExecutiveState.Span(held) + ": BASE CENTRAL NO CUBRE EL MANTENIMIENTO DE LA HORA ("
                        + (string.IsNullOrEmpty(missing) ? s.Describe(o.Definition.Upkeep) : missing) + ").";
                    break;
                default:
                    head = "ORDEN EJECUTIVA " + o.Abbr + " CUMPLIDA: " + ExecutiveState.Span(held) + " EN VIGOR.";
                    break;
            }

            return head + " CESAN LAS MEDIDAS." + t.After(now) + t.Ready();
        }

        private void Close(ExecutiveOrder o, long now, ExecutiveEnd how, string missing = null)
        {
            string text = Close(_state, o, now, how, missing);
            if (how == ExecutiveEnd.Lapsed) Context.Counters.Increment(LapsedCounter);
            Report(LogChannel.Command, how == ExecutiveEnd.Lapsed ? Precedence.Priority : Precedence.Routine, text);
            _state.Note(now, (how == ExecutiveEnd.Lapsed ? "CADUCADA " : "CUMPLIDA ") + o.Abbr + ".");
        }

        private void Announce(long now)
        {
            for (int i = 0; i < _state.Orders.Count; i++)
            {
                ExecutiveOrder o = _state.Orders[i];
                if (o.Announced || !_state.Authorized(o)) continue;
                o.Announced = true;
                Report(LogChannel.Command, Precedence.Routine, "ORDEN EJECUTIVA " + o.Title + " AUTORIZADA POR EL ALTO MANDO: " + o.Definition.Legend + " DURANTE "
                    + ExecutiveState.Span(o.Definition.Duration) + ".");
                _state.Note(now, "AUTORIZADA " + o.Abbr + ".");
                _state.Touch();
            }
        }
    }

    /// <summary>Textos de secuela y enfriamiento de una orden ejecutiva que acaba de cesar.</summary>
    internal readonly struct ExecutiveOrderDefinitionText
    {
        private readonly ExecutiveState _s;
        private readonly ExecutiveOrder _o;

        public ExecutiveOrderDefinitionText(ExecutiveState s, ExecutiveOrder o)
        {
            _s = s;
            _o = o;
        }

        public string After(long now) => _o.InAftermath
            ? " SECUELA HASTA " + ExecutiveState.When(_o.AfterUntil) + ": " + _o.Definition.AfterLegend + "."
            : string.Empty;

        public string Ready() => _o.Cooling
            ? " DISPONIBLE DE NUEVO " + ExecutiveState.When(_o.ReadyAt) + "."
            : " DISPONIBLE DE NUEVO EN EL ACTO.";
    }
}
