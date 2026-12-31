using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de restos del panel SALVAMENTO EN RUTA.</summary>
    public sealed class SalvageSiteRow
    {
        public int Number { get; internal set; }

        /// <summary>"RESTOS CALCINADOS Nº 4".</summary>
        public string Title { get; internal set; } = string.Empty;

        public SalvageSource Source { get; internal set; }

        /// <summary>"AUTOVÍA A-3 (BC–DIE) A 4.5 KM DE BC · APARTADOS AL DESPEJAR EL CORTE".</summary>
        public string WhereText { get; internal set; } = string.Empty;

        public string RouteId { get; internal set; } = string.Empty;

        public string ContentsText { get; internal set; } = string.Empty;

        /// <summary>"0.31 T · SAQUEADO 12 % · QUEDAN 41 H".</summary>
        public string StateText { get; internal set; } = string.Empty;

        /// <summary>"14 KM POR DIN · 21 MIN DE IDA · 46 MIN DE CARGA · RIESGO 4.2 %".</summary>
        public string TripText { get; internal set; } = string.Empty;

        public string RiskText { get; internal set; } = string.Empty;

        public double Kg { get; internal set; }

        /// <summary>Fracción de vida consumida (1: saqueados por completo).</summary>
        public double Elapsed { get; internal set; }

        public bool Cargo { get; internal set; }

        public bool Assigned { get; internal set; }

        public bool HighRisk { get; internal set; }

        public bool CanDispatch { get; internal set; }

        public string DispatchBlock { get; internal set; } = string.Empty;

        public bool CanDiscard { get; internal set; }
    }

    /// <summary>Fila de equipo del panel SALVAMENTO EN RUTA.</summary>
    public sealed class SalvageTeamRow
    {
        public int Index { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        public SalvageTeamPhase Phase { get; internal set; }

        public string PhaseText { get; internal set; } = string.Empty;

        /// <summary>"HACIA RESTOS CALCINADOS Nº 4 · 6.1 KM RESTANTES".</summary>
        public string DetailText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public bool Halted { get; internal set; }

        public bool CanRecall { get; internal set; }
    }

    /// <summary>
    /// Panel SALVAMENTO EN RUTA de la pestaña LOGÍSTICA (0.0.38): equipos de recuperación, capacidad,
    /// detección de trampas, política de salida automática, restos registrados con su contenido,
    /// saqueo, caducidad, itinerario y riesgo, y totales de campaña.
    /// </summary>
    public sealed class SalvageModel
    {
        private readonly List<SalvageSiteRow> _sites = new List<SalvageSiteRow>();
        private readonly List<SalvageTeamRow> _teams = new List<SalvageTeamRow>();
        private string _shape = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        public bool Alert { get; private set; }

        public string StatusText { get; private set; } = string.Empty;

        public string TeamsText { get; private set; } = string.Empty;

        public SalvagePolicy Policy { get; private set; }

        /// <summary>"POLÍTICA DE SALIDA: CARGA Y RESTOS MAYORES".</summary>
        public string PolicyText { get; private set; } = string.Empty;

        public string PolicyHint { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"POR ORIGEN: CARGA DISPERSA 4 · RESTOS CALCINADOS 2 · …".</summary>
        public string OriginsText { get; private set; } = string.Empty;

        public IReadOnlyList<SalvageSiteRow> Sites => _sites;

        public IReadOnlyList<SalvageTeamRow> Teams => _teams;

        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            SalvageState state;
            RouteNetworkState network;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out network) || !state.HasCatalog || !network.HasNetwork)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = SalvageSystem.IsUnlocked(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.82): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            int away = 0, recovering = 0;
            for (int i = 0; i < state.Teams.Count; i++)
            {
                if (state.Teams[i].Away) away++;
                if (state.Teams[i].Phase == SalvageTeamPhase.Recovering) recovering++;
            }

            int teams = Math.Max(state.Teams.Count, SalvageSites.TeamCount(context));
            TeamsText = "EQUIPOS DE RECUPERACIÓN " + teams + " · FUERA " + away + " · EN BASE " + state.IdleTeams
                + (recovering > 0 ? " · REPONIENDO BAJAS " + recovering : string.Empty) + " · CARGA " + FleetSystem.Tonnes(SalvageSites.CapacityKg(context))
                + " POR EQUIPO · LOCALIZACIÓN DE TRAMPAS " + Percent(SalvageSites.Detection(context));
            Policy = state.Policy;
            PolicyText = "POLÍTICA DE SALIDA: " + SalvagePolicies.Label(state.Policy);
            PolicyHint = PolicyHintOf(state.Policy);

            double kg = state.SitesKg;
            int cargo = 0, risky = 0;
            Bind(context, state, network);
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Cargo) cargo++;
                if (_sites[i].HighRisk) risky++;
            }

            var sb = new StringBuilder("SALVAMENTO EN RUTA: ").Append(state.Sites.Count).Append(state.Sites.Count == 1 ? " PUNTO CON RESTOS" : " PUNTOS CON RESTOS")
                .Append(" (").Append(FleetSystem.Tonnes(kg)).Append(')');
            if (cargo > 0) sb.Append(" · ").Append(cargo).Append(cargo == 1 ? " CON CARGA DE CONVOY" : " CON CARGA DE CONVOY");
            if (recovering > 0) sb.Append(" · EQUIPO CON BAJAS");
            StatusText = sb.ToString();
            Alert = recovering > 0 || (cargo > 0 && state.IdleTeams > 0 && state.Policy == SalvagePolicy.Manual);

            SummaryText = "EN CAMPAÑA: " + state.TotalSites + " RESTOS REGISTRADOS · " + state.TotalMissions + " SALIDAS · RECUPERADAS "
                + FleetSystem.Tonnes(state.TotalRecoveredKg) + " · SAQUEADAS " + FleetSystem.Tonnes(state.TotalLootedKg) + " · " + state.TotalTraps
                + (state.TotalTraps == 1 ? " TRAMPA ESTALLADA · " : " TRAMPAS ESTALLADAS · ") + state.TotalDefused + " DESACTIVADAS · " + state.TotalAttacks
                + (state.TotalAttacks == 1 ? " ATAQUE" : " ATAQUES");

            var origins = new StringBuilder("POR ORIGEN: ");
            foreach (SalvageSource source in (SalvageSource[])Enum.GetValues(typeof(SalvageSource)))
            {
                if (source != SalvageSource.Ambush) origins.Append(" · ");
                origins.Append(SalvageSources.Label(source)).Append(' ').Append(state.SitesFrom(source));
            }

            OriginsText = origins.ToString();

            string shape = Shape(state);
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private static string Shape(SalvageState state)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < state.Sites.Count; i++) sb.Append(state.Sites[i].Number).Append(',');
            sb.Append('|').Append(state.Teams.Count);
            return sb.ToString();
        }

        private void Bind(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            while (_sites.Count < state.Sites.Count) _sites.Add(new SalvageSiteRow());
            while (_sites.Count > state.Sites.Count) _sites.RemoveAt(_sites.Count - 1);
            bool idle = state.IdleTeams > 0 || (state.Teams.Count < SalvageSites.TeamCount(context));
            for (int i = 0; i < state.Sites.Count; i++)
            {
                SalvageSite s = state.Sites[i];
                SalvageSiteRow row = _sites[i];
                double kg = state.Kg(s.Contents);
                row.Number = s.Number;
                row.Title = s.Title;
                row.Source = s.Kind.Source;
                row.RouteId = s.Edge.Definition.Id;
                row.WhereText = SalvageSites.Where(s) + (s.Origin.Length > 0 ? " · " + s.Origin : string.Empty);
                row.ContentsText = state.Describe(s.Contents);
                row.Kg = kg;
                row.Cargo = state.HasCargo(s);
                double life = Math.Max(1, s.Expires - s.Created);
                row.Elapsed = Math.Max(0, Math.Min(1, (state.Minute - s.Created) / life));
                double looted = s.InitialKg > 0 ? s.LootedKg / s.InitialKg : 0;
                row.StateText = FleetSystem.Tonnes(kg) + " · SAQUEADO " + Percent(looted) + " · SAQUEO TOTAL EN " + RouteNetworkSystem.Hours(Math.Max(0, s.Expires - state.Minute))
                    + (s.Defused ? " · TRAMPA DESACTIVADA" : string.Empty);
                row.Assigned = s.Team != 0;
                SalvageItinerary route = SalvageSites.Plan(network, s);
                double risk = network.Risk(s.Edge);
                row.HighRisk = risk > SalvageState.ValuableMaxRisk || (route != null && route.MaxRisk > SalvageState.ValuableMaxRisk);
                row.RiskText = "RIESGO DE LA RUTA " + RouteNetworkSystem.Percent(risk) + " POR TRÁNSITO · TRAMPA " + TrapText(s.Kind, s);
                if (route != null)
                {
                    row.TripText = RouteNetworkSystem.Km(route.Km) + " POR " + route.Approach.Callsign + " · " + RouteNetworkSystem.Hours(route.Hours * 60) + " DE IDA · "
                        + RouteNetworkSystem.Hours(SalvageSites.WorkMinutes(context, state, s)) + " DE CARGA"
                        + (route.MaxRisk > risk + 1e-9 ? " · RIESGO MÁXIMO EN EL ITINERARIO " + RouteNetworkSystem.Percent(route.MaxRisk) : string.Empty);
                }
                else
                {
                    row.TripText = s.Edge.Passable ? "SIN ITINERARIO DESDE BASE CENTRAL" : "RUTA DE LOS RESTOS CORTADA O CERRADA";
                }

                string block = string.Empty;
                if (row.Assigned) block = "EN CAMINO " + state.Team(s.Team)?.Callsign;
                else if (route == null) block = "SIN ITINERARIO";
                else if (!idle) block = "SIN EQUIPO EN BASE";
                row.DispatchBlock = block;
                row.CanDispatch = block.Length == 0;
                row.CanDiscard = !row.Assigned;
            }

            while (_teams.Count < state.Teams.Count) _teams.Add(new SalvageTeamRow());
            while (_teams.Count > state.Teams.Count) _teams.RemoveAt(_teams.Count - 1);
            for (int i = 0; i < state.Teams.Count; i++)
            {
                SalvageTeam t = state.Teams[i];
                SalvageTeamRow row = _teams[i];
                SalvageSite site = state.Site(t.Site);
                row.Index = t.Index;
                row.Callsign = t.Callsign;
                row.Phase = t.Phase;
                row.Halted = t.HaltUntil > state.Minute || t.RouteCut;
                row.PhaseText = SalvageTeamPhases.Label(t.Phase) + (t.RouteCut ? " · DETENIDO POR CORTE" : t.HaltUntil > state.Minute ? " · DETENIDO TRAS ATAQUE" : string.Empty);
                row.CanRecall = t.Phase == SalvageTeamPhase.Outbound || t.Phase == SalvageTeamPhase.Working;
                switch (t.Phase)
                {
                    case SalvageTeamPhase.Outbound:
                        row.DetailText = "HACIA " + (site != null ? site.Title : "LOS RESTOS") + " · " + RouteNetworkSystem.Km(t.RemainingKm) + " RESTANTES";
                        row.Progress = Fraction(t);
                        break;
                    case SalvageTeamPhase.Working:
                        row.DetailText = "CARGANDO " + (site != null ? site.Title : "RESTOS") + " · RESTAN " + RouteNetworkSystem.Hours(Math.Max(0, t.WorkLeft));
                        row.Progress = t.WorkTotal > 0 ? Math.Max(0, Math.Min(1, 1 - t.WorkLeft / t.WorkTotal)) : 0;
                        break;
                    case SalvageTeamPhase.Return:
                        row.DetailText = (t.Load.Count > 0 ? "TRAE " + state.Describe(t.Load) + " (" + FleetSystem.Tonnes(state.Kg(t.Load)) + ")" : "SIN CARGA")
                            + " · " + RouteNetworkSystem.Km(t.RemainingKm) + " HASTA BASE CENTRAL";
                        row.Progress = Fraction(t);
                        break;
                    case SalvageTeamPhase.Recovering:
                        row.DetailText = "DE NUEVO EN SERVICIO EN " + RouteNetworkSystem.Hours(Math.Max(0, t.ReadyAt - state.Minute));
                        row.Progress = 1 - Math.Max(0, Math.Min(1, (t.ReadyAt - state.Minute) / (double)SalvageState.TrapRecoverMinutes));
                        break;
                    default:
                        row.DetailText = t.Missions > 0 ? t.Missions + (t.Missions == 1 ? " SALIDA COMPLETADA" : " SALIDAS COMPLETADAS") : "SIN SALIDAS";
                        row.Progress = 0;
                        break;
                }
            }
        }

        private static double Fraction(SalvageTeam t)
        {
            double total = 0;
            for (int i = 0; i < t.Legs.Count; i++) total += t.Legs[i].Length;
            return total > 1e-9 ? Math.Max(0, Math.Min(1, 1 - t.RemainingKm / total)) : 1;
        }

        private static string TrapText(SalvageKindDefinition kind, SalvageSite site)
        {
            if (site.Defused) return "DESACTIVADA";
            if (kind.TrapChance <= 0) return "ZONA BATIDA";
            return kind.TrapChance >= 0.2 ? "PROBABLE" : "POSIBLE";
        }

        private static string PolicyHintOf(SalvagePolicy policy)
        {
            switch (policy)
            {
                case SalvagePolicy.Valuable:
                    return "SALEN SOLOS A POR LA CARGA DISPERSA Y LOS RESTOS DE MÁS DE " + FleetSystem.Tonnes(SalvageState.ValuableKg) + ", SIN ENTRAR EN RUTAS DE RIESGO SUPERIOR AL "
                        + RouteNetworkSystem.Percent(SalvageState.ValuableMaxRisk);
                case SalvagePolicy.All:
                    return "SALEN SOLOS A POR TODO RESTO CON ITINERARIO, DEL MÁS RENTABLE AL MENOS, SEA CUAL SEA EL RIESGO";
                default:
                    return "LOS EQUIPOS SOLO SALEN POR ORDEN DEL MANDO";
            }
        }

        private static string Percent(double fraction) => (fraction * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>RECUPERAR los restos de la fila con el primer equipo en Base Central.</summary>
        public static DispatchSalvageCommand Dispatch(GameManager game, SalvageSiteRow row)
        {
            if (game == null || row == null || !row.CanDispatch || game.State != GameState.Running) return null;
            var cmd = new DispatchSalvageCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>RECUPERAR los restos indicados por número (ficha del plano).</summary>
        public static DispatchSalvageCommand Dispatch(GameManager game, int site)
        {
            if (game == null || site <= 0 || game.State != GameState.Running) return null;
            var cmd = new DispatchSalvageCommand(site);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>DAR DE BAJA los restos de la fila.</summary>
        public static DiscardSalvageCommand Discard(GameManager game, SalvageSiteRow row)
        {
            if (game == null || row == null || !row.CanDiscard || game.State != GameState.Running) return null;
            var cmd = new DiscardSalvageCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>REPLEGAR el equipo de la fila.</summary>
        public static RecallSalvageCommand Recall(GameManager game, SalvageTeamRow row)
        {
            if (game == null || row == null || !row.CanRecall || game.State != GameState.Running) return null;
            var cmd = new RecallSalvageCommand(row.Index);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa a la política siguiente (MANUAL → CARGA Y RESTOS MAYORES → TODO RESTO ACCESIBLE).</summary>
        public static SetSalvagePolicyCommand CyclePolicy(GameManager game, SalvageModel model)
        {
            if (game == null || model == null || !model.Visible || game.State != GameState.Running) return null;
            var cmd = new SetSalvagePolicyCommand(SalvagePolicies.Next(model.Policy));
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
