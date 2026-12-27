using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Logistics.Works
{
    /// <summary>
    /// Obras de vías (0.0.37). Con su autorización, cada minuto de campaña:
    /// <list type="number">
    /// <item>toma las secciones de zapadores que el centro de control de rutas no emplea en despejar
    /// bloqueos y las reparte, una por obra, por orden de cola;</item>
    /// <item>la obra avanza al ritmo de la fase del día (noche ×0.5) y de la maquinaria de obra; no
    /// avanza con la ruta bloqueada ni durante el repliegue tras un ataque;</item>
    /// <item>al terminar el reconocimiento de la traza puede aparecer un obstáculo que alarga la obra;</item>
    /// <item>cada 10 minutos, con un flujo de azar propio, las obras en curso pueden sufrir un ataque:
    /// pierden trabajo, la sección se repliega una hora y la ruta gana actividad hostil;</item>
    /// <item>al terminar aplica el efecto a la ruta (abrirla, afirmarla o fortificarla) y comunica qué
    /// itinerarios mejoran y cuántos puntos únicos de fallo quedan en la red;</item>
    /// <item>cada 6 h emite el PARTE DE OBRAS si hay obras en la cola.</item>
    /// </list>
    /// </summary>
    public sealed class RoadWorksSystem : SimulationSystemBase
    {
        public const string SystemId = "log.works";

        /// <summary>Flujo de azar de reconocimientos y ataques contra las obras.</summary>
        public const string RandomStream = "log.works";

        private RoadWorksState _state;
        private RouteNetworkState _network;
        private readonly List<RoadWork> _queue = new List<RoadWork>(RoadWorksState.MaxOrdered);

        public override string Id => SystemId;

        public override string DisplayName => "OBRAS DE VÍAS";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        /// <summary>Después del centro de control de rutas (5), que reparte primero las secciones al despeje.</summary>
        public override int Order => 14;

        protected override string Callsign => RoadWorksState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RoadWorksState>();
            _network = Context.Services.Get<RouteNetworkState>();
        }

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return RouteNetworkSystem.IsUnlocked(context) && context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(RoadWorksState.Unlock);
        }

        /// <summary>Obras de vías autorizadas y, si la obra la exige, su autorización adicional.</summary>
        public static bool Authorized(SimulationContext context, RoadWorkDefinition definition)
        {
            if (definition == null || !IsUnlocked(context)) return false;
            if (string.IsNullOrEmpty(definition.Unlock)) return true;
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(definition.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasWorks || !_network.HasNetwork) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            if (!_state.Announced)
            {
                _state.Announced = true;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "SECCIÓN DE OBRAS DE VÍAS EN SERVICIO: " + _state.Works.Count + " OBRAS EN CATÁLOGO, "
                    + _network.UnopenedCount + " VÍAS SECUNDARIAS SIN ABRIR. TRABAJAN LAS SECCIONES DE ZAPADORES SIN BLOQUEOS QUE DESPEJAR");
            }

            _state.Minute++;
            _state.Queue(_queue);
            int free = _network.IdleEngineers;
            double rate = RoadWorksState.PhaseRate(tick.DayPhase) * Math.Max(0, Context.Modifiers.Factor(StatKeys.RoadWorksSpeed));
            for (int i = 0; i < _queue.Count; i++)
            {
                RoadWork w = _queue[i];
                RouteEdgeState edge = _network.Edge(w.Definition.Route);
                RoadWorkHold hold;
                if (w.HaltedUntil > _state.Minute) hold = RoadWorkHold.Halted;
                else if (edge != null && edge.Opened && edge.Status == RouteStatus.Blocked) hold = RoadWorkHold.RouteBlocked;
                else if (free <= 0) hold = RoadWorkHold.NoSection;
                else hold = RoadWorkHold.None;
                bool resumed = hold == RoadWorkHold.None && w.Hold == RoadWorkHold.Halted;
                if (hold != w.Hold)
                {
                    w.Hold = hold;
                    _state.Touch();
                }

                w.Working = hold == RoadWorkHold.None;
                if (!w.Working) continue;
                free--;
                if (resumed)
                {
                    Report(LogChannel.Logistics, Precedence.Routine, "SE REANUDA " + w.Name + ": RESTAN " + RouteNetworkSystem.Hours(w.RemainingMinutes) + " DE TRABAJO");
                }
                else if (w.Progress <= 0 && w.Attacks == 0)
                {
                    Report(LogChannel.Logistics, Precedence.Routine, "SECCIÓN DE ZAPADORES INICIA " + w.Name + ": "
                        + (w.InRecon ? "RECONOCIMIENTO DE LA TRAZA (" + RouteNetworkSystem.Hours(w.ReconMinutes) + ")" : "OBRA DE " + RouteNetworkSystem.Hours(w.TotalMinutes)));
                }

                w.Progress += rate;
                if (!w.ReconDone && w.Progress + 1e-9 >= w.ReconMinutes) Recon(w, edge);
                if (w.Progress + 1e-9 >= w.TotalMinutes) Complete(w, edge);
            }

            if (_state.Minute % RoadWorksState.EventMinutes == 0) Attacks(tick);
            if (_state.Minute % RoadWorksState.ReportMinutes == 0) PeriodicReport();
        }

        private void Recon(RoadWork w, RouteEdgeState edge)
        {
            w.ReconDone = true;
            _state.Touch();
            if (w.ReconMinutes <= 0) return;
            DeterministicRandom rng = Context.GetRandomStream(RandomStream);
            double roll = rng.NextDouble();
            int cause = rng.NextInt(RoadWorksState.Findings.Length);
            RouteDefinition d = w.Definition.Route;
            double exposure = Math.Max(0.5, Math.Min(2, (edge != null ? edge.BaseRisk : d.BaseRisk) / RouteNetworkState.ReferenceRisk * d.SectorThreat));
            string label = RouteNetworkSystem.Label(d);
            if (roll < RoadWorksState.FindingChance * exposure)
            {
                w.Finding = cause;
                w.Extra = Math.Round(w.Definition.BuildMinutes * RoadWorksState.FindingSurcharge[cause] / 10.0) * 10.0;
                _state.TotalFindings++;
                Context.Counters.Increment(LogisticsCounters.WorksFindings);
                Report(LogChannel.Logistics, Precedence.Priority, "RECONOCIMIENTO DE " + label + ": " + RoadWorksState.Findings[cause] + ". " + w.Name
                    + " SE ALARGA " + RouteNetworkSystem.Hours(w.Extra) + "; RESTAN " + RouteNetworkSystem.Hours(w.RemainingMinutes) + " DE TRABAJO");

                // Salvamento en ruta (0.0.38): los restos apartados de la traza quedan para los equipos de recuperación.
                if (cause == RoadWorksState.WreckFinding && edge != null)
                {
                    SalvageSites.Record(Context, SalvageSource.Finding, edge, MapGeometry.Spot(d, w.Definition.Index + 7), "APARTADOS POR " + w.Name);
                }

                return;
            }

            Report(LogChannel.Logistics, Precedence.Routine, "RECONOCIMIENTO DE " + label + " SIN OBSTÁCULOS. COMIENZA " + w.Name + ": "
                + RouteNetworkSystem.Hours(w.RemainingMinutes) + " DE TRABAJO");
        }

        private void Complete(RoadWork w, RouteEdgeState edge)
        {
            RoadWorkDefinition d = w.Definition;
            double speed = RouteNetworkSystem.ReferenceSpeed(_network);
            int weakBefore = RouteRedundancy.WeakPoints(_network).Count;
            var before = new RoutePlan[_network.Outposts.Count];
            for (int i = 0; i < before.Length; i++) before[i] = RoutePlanner.Plan(_network, _network.Base, _network.Outposts[i].Node, speed, RouteCriterion.Fastest);

            w.Status = RoadWorkStatus.Done;
            w.Working = false;
            w.Hold = RoadWorkHold.None;
            w.Progress = w.TotalMinutes;
            w.FinishedAt = _state.Minute;
            _state.TotalCompleted++;
            _state.PeriodCompleted++;
            _state.Touch();
            Context.Counters.Increment(LogisticsCounters.WorksCompleted);
            if (edge != null)
            {
                switch (d.Kind)
                {
                    case RoadWorkKind.Open:
                        edge.Opened = true;
                        edge.Status = RouteStatus.Open;
                        edge.Since = _network.Minute;
                        _state.TotalOpened++;
                        Context.Counters.Increment(LogisticsCounters.WorksOpened);
                        break;
                    case RoadWorkKind.Pave:
                        edge.Road = RoadClasses.Improved(edge.Road);
                        break;
                    default:
                        edge.Fortification = Math.Max(0.1, edge.Fortification * d.RiskFactor);
                        break;
                }

                _network.Touch();
            }

            var gains = new StringBuilder();
            for (int i = 0; i < before.Length; i++)
            {
                RoutePlan after = RoutePlanner.Plan(_network, _network.Base, _network.Outposts[i].Node, speed, RouteCriterion.Fastest);
                if (!after.Reachable) continue;
                bool better = !before[i].Reachable || after.Hours < before[i].Hours - 1.0 / 60 || after.Risk < before[i].Risk - 0.001;
                if (!better) continue;
                if (gains.Length > 0) gains.Append(", ");
                gains.Append(_network.Outposts[i].Node.Callsign).Append(' ');
                gains.Append(before[i].Reachable ? RouteNetworkSystem.Hours(before[i].Hours * 60) : "SIN RUTA").Append(" → ").Append(RouteNetworkSystem.Hours(after.Hours * 60));
            }

            int weakAfter = RouteRedundancy.WeakPoints(_network).Count;
            string label = RouteNetworkSystem.Label(d.Route);
            string head;
            switch (d.Kind)
            {
                case RoadWorkKind.Open:
                    head = "VÍA SECUNDARIA ABIERTA AL TRÁFICO: " + label + ", " + RoadClasses.Label(edge != null ? edge.Road : d.Route.Road) + " DE "
                        + RouteNetworkSystem.Km(d.Route.DistanceKm);
                    break;
                case RoadWorkKind.Pave:
                    head = "AFIRMADO TERMINADO EN " + label + ": FIRME DE " + RoadClasses.Label(edge != null ? edge.Road : RoadClasses.Improved(d.Route.Road));
                    break;
                default:
                    head = "PUESTOS DE CONTROL OPERATIVOS EN " + label + ": RIESGO BASE ×" + (edge != null ? edge.Fortification : d.RiskFactor).ToString("0.00", CultureInfo.InvariantCulture);
                    break;
            }

            Report(LogChannel.Logistics, Precedence.Priority, head + " TRAS " + RouteNetworkSystem.Hours(_state.Minute - w.OrderedAt) + ". "
                + (gains.Length > 0 ? "ITINERARIOS MEJORADOS: " + gains : "SIN CAMBIO EN LOS ITINERARIOS MÁS RÁPIDOS: VÍA DE RESERVA")
                + ". PUNTOS ÚNICOS DE FALLO EN LA RED: " + weakBefore + (weakAfter != weakBefore ? " → " + weakAfter : string.Empty));
        }

        private void Attacks(in TickContext tick)
        {
            if (_queue.Count == 0) return;
            DeterministicRandom rng = Context.GetRandomStream(RandomStream);
            double phase = RouteNetworkState.PhaseRisk(tick.DayPhase);
            for (int i = 0; i < _queue.Count; i++)
            {
                RoadWork w = _queue[i];
                // Una tirada por obra ordenada y evaluación, trabaje o no.
                double roll = rng.NextDouble();
                if (!w.Working || !w.Ordered) continue;
                RouteEdgeState edge = _network.Edge(w.Definition.Route);
                if (edge == null) continue;
                RouteDefinition d = edge.Definition;
                double exposure = edge.BaseRisk / RouteNetworkState.ReferenceRisk * d.SectorThreat * phase
                    * (1 + RouteNetworkState.ActivityRiskWeight * edge.Activity) * Math.Max(0, _network.RiskFactor);
                if (roll >= RoadWorksState.AttackChance * exposure) continue;
                double setback = Math.Round(rng.Range(RoadWorksState.MinSetbackMinutes, RoadWorksState.MaxSetbackMinutes) / 10.0) * 10.0;
                double floor = w.ReconDone ? w.ReconMinutes : 0;
                double lost = Math.Max(0, Math.Min(setback, w.Progress - floor));
                w.Progress -= lost;
                w.LostMinutes += lost;
                w.Attacks++;
                w.HaltedUntil = _state.Minute + RoadWorksState.HaltMinutes;
                w.Working = false;
                w.Hold = RoadWorkHold.Halted;
                _state.TotalAttacks++;
                _state.PeriodAttacks++;
                _state.TotalLostMinutes += lost;
                _state.Touch();
                _network.RaiseActivity(edge, RoadWorksState.AttackActivity);
                Context.Counters.Increment(LogisticsCounters.WorksAttacks);
                string label = RouteNetworkSystem.Label(edge);
                string text = "ATAQUE CONTRA " + w.Name + " EN " + label + ": LA SECCIÓN DE ZAPADORES SE REPLIEGA. "
                    + (lost > 0 ? "PERDIDAS " + RouteNetworkSystem.Hours(lost) + " DE TRABAJO" : "SIN TRABAJO PERDIDO") + ". REANUDACIÓN EN "
                    + RouteNetworkSystem.Hours(RoadWorksState.HaltMinutes);
                Report(LogChannel.Logistics, Precedence.Immediate, text);
                MapIncidents.Record(Context, MapIncidentKind.WorksAttack, MapGeometry.OnRoute(d, MapGeometry.Spot(d, _state.TotalAttacks + 23)), d.Id, string.Empty,
                    "ATAQUE CONTRA LA OBRA EN " + d.Name, Precedence.Immediate);
            }
        }

        private void PeriodicReport()
        {
            if (_queue.Count == 0 && _state.PeriodAttacks == 0 && _state.PeriodCompleted == 0) return;
            var sb = new StringBuilder("PARTE DE OBRAS DE VÍAS: ");
            if (_queue.Count == 0) sb.Append("SIN OBRAS EN LA COLA");
            for (int i = 0; i < _queue.Count; i++)
            {
                RoadWork w = _queue[i];
                if (i > 0) sb.Append(", ");
                sb.Append(w.Name).Append(' ').Append((w.Fraction * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" %");
                sb.Append(w.Working ? " (" + (w.InRecon ? "RECONOCIMIENTO" : "OBRA") + ", RESTAN " + RouteNetworkSystem.Hours(w.RemainingMinutes) + ")" : " (" + RoadWorkHolds.Label(w.Hold) + ")");
            }

            sb.Append(". SECCIONES DE ZAPADORES ").Append(_network.Engineers).Append(": EN OBRA ").Append(_state.WorkingCount);
            sb.Append(". EN 6 H: ").Append(_state.PeriodCompleted).Append(" TERMINADAS, ").Append(_state.PeriodAttacks).Append(_state.PeriodAttacks == 1 ? " ATAQUE" : " ATAQUES");
            Report(LogChannel.Logistics, _state.PeriodAttacks > 0 ? Precedence.Priority : Precedence.Routine, sb.ToString());
            _state.PeriodAttacks = 0;
            _state.PeriodCompleted = 0;
        }
    }
}
