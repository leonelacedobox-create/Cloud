using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);
        private static readonly SalvageSource[] Sources = (SalvageSource[])Enum.GetValues(typeof(SalvageSource));
        private SalvagePolicy _hintOf = (SalvagePolicy)(-1);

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

            // Puerta de refresco (0.0.94): la firma común de la logística.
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
            // Al recomponer, los textos se componen en un búfer y conservan la cadena que dice lo mismo (0.0.94).
            TextComposer t = _text.Begin().Add("EQUIPOS DE RECUPERACIÓN ").Add(teams).Add(" · FUERA ").Add(away).Add(" · EN BASE ").Add(state.IdleTeams);
            if (recovering > 0) t.Add(" · REPONIENDO BAJAS ").Add(recovering);
            FleetSystem.AddTonnes(t.Add(" · CARGA "), SalvageSites.CapacityKg(context)).Add(" POR EQUIPO · LOCALIZACIÓN DE TRAMPAS ");
            TeamsText = AddPercent(t, SalvageSites.Detection(context)).Text(TeamsText);
            Policy = state.Policy;
            PolicyText = t.Begin().Add("POLÍTICA DE SALIDA: ").Add(SalvagePolicies.Label(state.Policy)).Text(PolicyText);
            if (state.Policy != _hintOf)
            {
                // La pista solo depende de la política.
                _hintOf = state.Policy;
                PolicyHint = PolicyHintOf(state.Policy);
            }

            double kg = state.SitesKg;
            int cargo = 0, risky = 0;
            Bind(context, state, network);
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Cargo) cargo++;
                if (_sites[i].HighRisk) risky++;
            }

            t.Begin().Add("SALVAMENTO EN RUTA: ").Add(state.Sites.Count).Add(state.Sites.Count == 1 ? " PUNTO CON RESTOS" : " PUNTOS CON RESTOS").Add(" (");
            FleetSystem.AddTonnes(t, kg).Add(')');
            if (cargo > 0) t.Add(" · ").Add(cargo).Add(cargo == 1 ? " CON CARGA DE CONVOY" : " CON CARGA DE CONVOY");
            if (recovering > 0) t.Add(" · EQUIPO CON BAJAS");
            StatusText = t.Text(StatusText);
            Alert = recovering > 0 || (cargo > 0 && state.IdleTeams > 0 && state.Policy == SalvagePolicy.Manual);

            t.Begin().Add("EN CAMPAÑA: ").Add(state.TotalSites).Add(" RESTOS REGISTRADOS · ").Add(state.TotalMissions).Add(" SALIDAS · RECUPERADAS ");
            FleetSystem.AddTonnes(t, state.TotalRecoveredKg).Add(" · SAQUEADAS ");
            FleetSystem.AddTonnes(t, state.TotalLootedKg).Add(" · ").Add(state.TotalTraps)
                .Add(state.TotalTraps == 1 ? " TRAMPA ESTALLADA · " : " TRAMPAS ESTALLADAS · ").Add(state.TotalDefused).Add(" DESACTIVADAS · ").Add(state.TotalAttacks)
                .Add(state.TotalAttacks == 1 ? " ATAQUE" : " ATAQUES");
            SummaryText = t.Text(SummaryText);

            t.Begin().Add("POR ORIGEN: ");
            for (int i = 0; i < Sources.Length; i++)
            {
                SalvageSource source = Sources[i];
                if (source != SalvageSource.Ambush) t.Add(" · ");
                t.Add(SalvageSources.Label(source)).Add(' ').Add(state.SitesFrom(source));
            }

            OriginsText = t.Text(OriginsText);

            t.Begin();
            for (int i = 0; i < state.Sites.Count; i++) t.Add(state.Sites[i].Number).Add(',');
            t.Add('|').Add(state.Teams.Count);
            if (t.Matches(_shape)) return;
            _shape = t.ToString();
            StructureRevision++;
        }

        private void Bind(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            while (_sites.Count < state.Sites.Count) _sites.Add(new SalvageSiteRow());
            while (_sites.Count > state.Sites.Count) _sites.RemoveAt(_sites.Count - 1);
            bool idle = state.IdleTeams > 0 || (state.Teams.Count < SalvageSites.TeamCount(context));
            TextComposer t = _text;
            for (int i = 0; i < state.Sites.Count; i++)
            {
                SalvageSite s = state.Sites[i];
                SalvageSiteRow row = _sites[i];
                double kg = state.Kg(s.Contents);
                row.Number = s.Number;
                row.Title = s.AddTitle(t.Begin()).Text(row.Title);
                row.Source = s.Kind.Source;
                row.RouteId = s.Edge.Definition.Id;
                SalvageSites.AddWhere(t.Begin(), s);
                if (s.Origin.Length > 0) t.Add(" · ").Add(s.Origin);
                row.WhereText = t.Text(row.WhereText);
                row.ContentsText = state.AddDescribe(t.Begin(), s.Contents).Text(row.ContentsText);
                row.Kg = kg;
                row.Cargo = state.HasCargo(s);
                double life = Math.Max(1, s.Expires - s.Created);
                row.Elapsed = Math.Max(0, Math.Min(1, (state.Minute - s.Created) / life));
                double looted = s.InitialKg > 0 ? s.LootedKg / s.InitialKg : 0;
                FleetSystem.AddTonnes(t.Begin(), kg).Add(" · SAQUEADO ");
                RouteNetworkSystem.AddHours(AddPercent(t, looted).Add(" · SAQUEO TOTAL EN "), Math.Max(0, s.Expires - state.Minute));
                if (s.Defused) t.Add(" · TRAMPA DESACTIVADA");
                row.StateText = t.Text(row.StateText);
                row.Assigned = s.Team != 0;
                // El itinerario estimado da sus km, horas, acceso y riesgo sin componerlo (0.0.94).
                bool reachable = SalvageSites.Estimate(network, s, out double hours, out double maxRisk, out double km, out RouteNodeDefinition approach);
                double risk = network.Risk(s.Edge);
                row.HighRisk = risk > SalvageState.ValuableMaxRisk || (reachable && maxRisk > SalvageState.ValuableMaxRisk);
                RouteNetworkSystem.AddPercent(t.Begin().Add("RIESGO DE LA RUTA "), risk).Add(" POR TRÁNSITO · TRAMPA ").Add(TrapText(s.Kind, s));
                row.RiskText = t.Text(row.RiskText);
                if (reachable)
                {
                    RouteNetworkSystem.AddKm(t.Begin(), km).Add(" POR ").Add(approach.Callsign).Add(" · ");
                    RouteNetworkSystem.AddHours(t, hours * 60).Add(" DE IDA · ");
                    RouteNetworkSystem.AddHours(t, SalvageSites.WorkMinutes(context, state, s)).Add(" DE CARGA");
                    if (maxRisk > risk + 1e-9) RouteNetworkSystem.AddPercent(t.Add(" · RIESGO MÁXIMO EN EL ITINERARIO "), maxRisk);
                    row.TripText = t.Text(row.TripText);
                }
                else
                {
                    row.TripText = s.Edge.Passable ? "SIN ITINERARIO DESDE BASE CENTRAL" : "RUTA DE LOS RESTOS CORTADA O CERRADA";
                }

                if (row.Assigned) row.DispatchBlock = t.Begin().Add("EN CAMINO ").Add(state.Team(s.Team)?.Callsign).Text(row.DispatchBlock);
                else if (!reachable) row.DispatchBlock = "SIN ITINERARIO";
                else if (!idle) row.DispatchBlock = "SIN EQUIPO EN BASE";
                else row.DispatchBlock = string.Empty;
                row.CanDispatch = row.DispatchBlock.Length == 0;
                row.CanDiscard = !row.Assigned;
            }

            while (_teams.Count < state.Teams.Count) _teams.Add(new SalvageTeamRow());
            while (_teams.Count > state.Teams.Count) _teams.RemoveAt(_teams.Count - 1);
            for (int i = 0; i < state.Teams.Count; i++)
            {
                SalvageTeam team = state.Teams[i];
                SalvageTeamRow row = _teams[i];
                SalvageSite site = state.Site(team.Site);
                row.Index = team.Index;
                row.Callsign = team.Callsign;
                row.Phase = team.Phase;
                row.Halted = team.HaltUntil > state.Minute || team.RouteCut;
                t.Begin().Add(SalvageTeamPhases.Label(team.Phase));
                if (team.RouteCut) t.Add(" · DETENIDO POR CORTE");
                else if (team.HaltUntil > state.Minute) t.Add(" · DETENIDO TRAS ATAQUE");
                row.PhaseText = t.Text(row.PhaseText);
                row.CanRecall = team.Phase == SalvageTeamPhase.Outbound || team.Phase == SalvageTeamPhase.Working;
                t.Begin();
                switch (team.Phase)
                {
                    case SalvageTeamPhase.Outbound:
                        if (site != null) site.AddTitle(t.Add("HACIA "));
                        else t.Add("HACIA LOS RESTOS");
                        RouteNetworkSystem.AddKm(t.Add(" · "), team.RemainingKm).Add(" RESTANTES");
                        row.Progress = Fraction(team);
                        break;
                    case SalvageTeamPhase.Working:
                        if (site != null) site.AddTitle(t.Add("CARGANDO "));
                        else t.Add("CARGANDO RESTOS");
                        RouteNetworkSystem.AddHours(t.Add(" · RESTAN "), Math.Max(0, team.WorkLeft));
                        row.Progress = team.WorkTotal > 0 ? Math.Max(0, Math.Min(1, 1 - team.WorkLeft / team.WorkTotal)) : 0;
                        break;
                    case SalvageTeamPhase.Return:
                        if (team.Load.Count > 0) FleetSystem.AddTonnes(state.AddDescribe(t.Add("TRAE "), team.Load).Add(" ("), state.Kg(team.Load)).Add(')');
                        else t.Add("SIN CARGA");
                        RouteNetworkSystem.AddKm(t.Add(" · "), team.RemainingKm).Add(" HASTA BASE CENTRAL");
                        row.Progress = Fraction(team);
                        break;
                    case SalvageTeamPhase.Recovering:
                        RouteNetworkSystem.AddHours(t.Add("DE NUEVO EN SERVICIO EN "), Math.Max(0, team.ReadyAt - state.Minute));
                        row.Progress = 1 - Math.Max(0, Math.Min(1, (team.ReadyAt - state.Minute) / (double)SalvageState.TrapRecoverMinutes));
                        break;
                    default:
                        if (team.Missions > 0) t.Add(team.Missions).Add(team.Missions == 1 ? " SALIDA COMPLETADA" : " SALIDAS COMPLETADAS");
                        else t.Add("SIN SALIDAS");
                        row.Progress = 0;
                        break;
                }

                row.DetailText = t.Text(row.DetailText);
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

        private static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(fraction * 100, "0").Add(" %");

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
