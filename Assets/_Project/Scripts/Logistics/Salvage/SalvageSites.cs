using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Salvage
{
    /// <summary>Itinerario de un equipo de recuperación desde Base Central hasta unos restos.</summary>
    public sealed class SalvageItinerary
    {
        internal SalvageItinerary(List<SalvageLeg> legs, double km, double hours, double maxRisk, RouteNodeDefinition approach)
        {
            Legs = legs;
            Km = km;
            Hours = hours;
            MaxRisk = maxRisk;
            Approach = approach;
        }

        public List<SalvageLeg> Legs { get; }

        public double Km { get; }

        /// <summary>Horas de marcha de ida.</summary>
        public double Hours { get; }

        /// <summary>Mayor riesgo por tránsito entre las rutas recorridas.</summary>
        public double MaxRisk { get; }

        /// <summary>Nodo por el que se entra en la ruta de los restos.</summary>
        public RouteNodeDefinition Approach { get; }
    }

    /// <summary>
    /// Operaciones del salvamento en ruta (0.0.38) que comparten el sistema, los comandos y los
    /// ganchos de los demás sistemas logísticos: registrar restos, trazar itinerarios y hacer salir o
    /// regresar a los equipos. Los ganchos no hacen nada sin la autorización del salvamento.
    /// </summary>
    public static class SalvageSites
    {
        /// <summary>Flujo de azar del salvamento (contenido, trampas, ataques, hallazgos).</summary>
        public const string RandomStream = "log.salvage";

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return RouteNetworkSystem.IsUnlocked(context) && context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(SalvageState.Unlock);
        }

        /// <summary>
        /// Registra unos restos sobre la ruta, en la fracción <paramref name="at"/> desde su nodo de origen.
        /// <paramref name="lostCargo"/> es la carga perdida de una emboscada (solo cuenta su fracción recuperable).
        /// Devuelve los restos o null (sin autorización, sin catálogo o sin nada aprovechable).
        /// </summary>
        public static SalvageSite Record(SimulationContext context, SalvageSource source, RouteEdgeState edge, double at, string origin,
            List<ConvoyLoad> lostCargo = null)
        {
            SalvageState state;
            if (context == null || edge == null || !context.Services.TryGet(out state) || !state.HasCatalog || !IsUnlocked(context)) return null;
            SalvageKindDefinition kind = state.Catalog.SalvageKindOf(source);
            if (kind == null) return null;
            DeterministicRandom rng = context.GetRandomStream(RandomStream);
            var contents = new List<ConvoyLoad>();
            double yield = Math.Max(0, context.Modifiers.Factor(StatKeys.SalvageYield));
            foreach (SalvageLineDefinition line in kind.Contents)
            {
                double amount = Math.Round(rng.Range(line.Min, line.Max) * yield);
                if (amount > 0) ConvoyState.AddTo(contents, line.Item, amount);
            }

            if (lostCargo != null && kind.CargoFraction > 0)
            {
                foreach (ConvoyLoad lost in lostCargo)
                {
                    double amount = state.Whole(lost.Item, lost.Amount * kind.CargoFraction);
                    if (amount > 1e-9) ConvoyState.AddTo(contents, lost.Item, amount);
                }
            }

            double trapRoll = rng.NextDouble();
            double kg = state.Kg(contents);
            if (kg < SalvageState.MinKg) return null;
            List<SalvageSite> sites = state.SiteList;
            if (sites.Count >= SalvageState.MaxSites && !Evict(context, state)) return null;
            RouteDefinition d = edge.Definition;
            var site = new SalvageSite(state.NextNumber++, kind, edge, Math.Max(0, Math.Min(1, double.IsNaN(at) ? 0.5 : at)))
            {
                Origin = origin ?? string.Empty,
                Created = state.Minute,
                Trapped = trapRoll < kind.TrapChance * Math.Max(0.5, Math.Min(1.5, d.SectorThreat)),
                InitialKg = kg,
            };
            site.Contents.AddRange(contents);
            sites.Add(site);
            state.TotalSites++;
            state.CountSource(source);
            state.PeriodSites++;
            state.Touch();
            context.Counters.Increment(LogisticsCounters.SalvageSites);
            bool cargo = state.HasCargo(site);
            Precedence precedence = cargo ? Precedence.Priority : Precedence.Routine;
            string where = Where(site);
            Log(context, precedence, "RESTOS EN RUTA N.º " + site.Number + ": " + kind.Name + " EN " + where + (site.Origin.Length > 0 ? " (" + site.Origin + ")" : string.Empty)
                + ". APROVECHABLE: " + state.Describe(site.Contents) + ", " + FleetSystem.Tonnes(kg) + ". SAQUEADOS POR COMPLETO EN "
                + RouteNetworkSystem.Hours(kind.LifetimeHours * 60) + " COMO MUCHO");
            MapIncidents.Record(context, MapIncidentKind.Salvage, site.Point, d.Id, string.Empty, kind.Name + " EN " + d.Name + ": " + FleetSystem.Tonnes(kg), precedence);
            return site;
        }

        /// <summary>Con el registro lleno, da por perdidos los restos sin equipo más antiguos.</summary>
        private static bool Evict(SimulationContext context, SalvageState state)
        {
            List<SalvageSite> sites = state.SiteList;
            for (int i = 0; i < sites.Count; i++)
            {
                if (sites[i].Team != 0) continue;
                SalvageSite old = sites[i];
                sites.RemoveAt(i);
                state.TotalExpired++;
                state.Touch();
                Log(context, Precedence.Routine, "RESTOS EN RUTA N.º " + old.Number + " SE DAN POR PERDIDOS: REGISTRO COMPLETO (" + SalvageState.MaxSites + " PUNTOS)");
                return true;
            }

            return false;
        }

        /// <summary>"RUTA (A–B) A 4.2 KM DE A".</summary>
        public static string Where(SalvageSite site)
        {
            RouteDefinition d = site.Edge.Definition;
            double km = site.At * d.DistanceKm;
            bool nearFrom = site.At <= 0.5;
            return RouteNetworkSystem.Label(d) + " A " + RouteNetworkSystem.Km(nearFrom ? km : d.DistanceKm - km) + " DE " + (nearFrom ? d.From.Callsign : d.To.Callsign);
        }

        /// <summary>El mismo texto que <see cref="Where"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddWhere(TextComposer into, SalvageSite site)
        {
            RouteDefinition d = site.Edge.Definition;
            double km = site.At * d.DistanceKm;
            bool nearFrom = site.At <= 0.5;
            RouteNetworkSystem.AddLabel(into, d).Add(" A ");
            return RouteNetworkSystem.AddKm(into, nearFrom ? km : d.DistanceKm - km).Add(" DE ").Add(nearFrom ? d.From.Callsign : d.To.Callsign);
        }

        /// <summary>Capacidad de carga de un equipo con la grúa actual (kg).</summary>
        public static double CapacityKg(SimulationContext context) => SalvageState.BaseCapacityKg * Math.Max(0.1, context.Modifiers.Factor(StatKeys.SalvageCapacity));

        /// <summary>Ritmo de carga con la grúa actual (kg por minuto a pleno rendimiento).</summary>
        public static double LoadRate(SimulationContext context) => SalvageState.LoadRateKg * Math.Max(0.1, context.Modifiers.Factor(StatKeys.SalvageCapacity));

        /// <summary>Probabilidad de localizar una trampa antes de tocar los restos.</summary>
        public static double Detection(SimulationContext context) => Math.Max(0, Math.Min(1, context.Modifiers.Apply(StatKeys.SalvageEod, SalvageState.EodBase)));

        /// <summary>Equipos de recuperación con las mejoras actuales.</summary>
        public static int TeamCount(SimulationContext context) =>
            Math.Max(1, Math.Min(SalvageState.MaxTeams, (int)Math.Floor(context.Modifiers.Apply(StatKeys.SalvageTeams, 1) + 1e-9)));

        /// <summary>Minutos de trabajo sobre los restos para cargar lo que cabe (sin desactivación).</summary>
        public static double WorkMinutes(SimulationContext context, SalvageState state, SalvageSite site)
        {
            double kg = Math.Min(state.Kg(site.Contents), CapacityKg(context));
            return SalvageState.SetupMinutes + kg / LoadRate(context);
        }

        /// <summary>
        /// Itinerario más rápido desde Base Central hasta los restos: por el extremo de su ruta que
        /// antes se alcanza. Null si la ruta de los restos no es transitable o no hay itinerario.
        /// </summary>
        public static SalvageItinerary Plan(RouteNetworkState network, SalvageSite site)
        {
            if (network == null || !network.HasNetwork || site == null || !site.Edge.Passable) return null;
            RouteDefinition d = site.Edge.Definition;
            SalvageItinerary best = null;
            for (int side = 0; side < 2; side++)
            {
                RouteNodeDefinition node = side == 0 ? d.From : d.To;
                double partial = side == 0 ? site.At * d.DistanceKm : (1 - site.At) * d.DistanceKm;
                var legs = new List<SalvageLeg>();
                double hours = 0;
                double km = 0;
                double risk = network.Risk(site.Edge);
                if (node != network.Base)
                {
                    RoutePlan plan = RoutePlanner.Plan(network, network.Base, node, SalvageState.TeamKmh, RouteCriterion.Fastest);
                    if (!plan.Reachable) continue;
                    for (int i = 0; i < plan.Legs.Count; i++)
                    {
                        RouteEdgeState e = plan.Legs[i];
                        legs.Add(new SalvageLeg(e, plan.Nodes[i], 0, e.Definition.DistanceKm));
                        hours += e.Definition.DistanceKm / network.SpeedOn(e, SalvageState.TeamKmh);
                        km += e.Definition.DistanceKm;
                        risk = Math.Max(risk, network.Risk(e));
                    }
                }

                legs.Add(new SalvageLeg(site.Edge, node, 0, partial));
                hours += partial / network.SpeedOn(site.Edge, SalvageState.TeamKmh);
                km += partial;
                if (best == null || hours < best.Hours - 1e-9) best = new SalvageItinerary(legs, km, hours, risk, node);
            }

            return best;
        }

        /// <summary>
        /// Horas de ida y mayor riesgo del itinerario que daría <see cref="Plan"/>, sin componerlo
        /// (0.0.96). La salida automática puntúa así todos los restos y compone solo el elegido.
        /// Son las mismas sumas, en el mismo orden, y el mismo desempate entre los dos accesos.
        /// </summary>
        public static bool Estimate(RouteNetworkState network, SalvageSite site, out double hours, out double maxRisk) =>
            Estimate(network, site, out hours, out maxRisk, out _, out _);

        /// <summary>
        /// Como <see cref="Estimate(RouteNetworkState, SalvageSite, out double, out double)"/>, con los km y el acceso del
        /// itinerario, sumados en el mismo orden que <see cref="Plan"/> (0.0.96): el panel los escribe sin componerlo.
        /// </summary>
        public static bool Estimate(RouteNetworkState network, SalvageSite site, out double hours, out double maxRisk, out double km, out RouteNodeDefinition approach)
        {
            hours = 0;
            maxRisk = 0;
            km = 0;
            approach = null;
            if (network == null || !network.HasNetwork || site == null || !site.Edge.Passable) return false;
            RouteDefinition d = site.Edge.Definition;
            bool found = false;
            for (int side = 0; side < 2; side++)
            {
                RouteNodeDefinition node = side == 0 ? d.From : d.To;
                double partial = side == 0 ? site.At * d.DistanceKm : (1 - site.At) * d.DistanceKm;
                double h = 0;
                double k = 0;
                double risk = network.Risk(site.Edge);
                if (node != network.Base)
                {
                    int count = RoutePlanner.Legs(network, network.Base, node, SalvageState.TeamKmh, RouteCriterion.Fastest, null);
                    if (count < 0) continue;
                    RouteEdgeState[] legs = network.SearchLegs;
                    for (int i = 0; i < count; i++)
                    {
                        RouteEdgeState e = legs[i];
                        h += e.Definition.DistanceKm / network.SpeedOn(e, SalvageState.TeamKmh);
                        k += e.Definition.DistanceKm;
                        risk = Math.Max(risk, network.Risk(e));
                    }
                }

                h += partial / network.SpeedOn(site.Edge, SalvageState.TeamKmh);
                k += partial;
                if (!found || h < hours - 1e-9)
                {
                    hours = h;
                    maxRisk = risk;
                    km = k;
                    approach = node;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Resultado de hacer salir un equipo hacia unos restos.</summary>
        public static SalvageOrderResult Dispatch(SimulationContext context, SalvageState state, RouteNetworkState network, SalvageSite site, SalvageTeam team,
            bool automatic, out string detail)
        {
            detail = string.Empty;
            if (site == null) return SalvageOrderResult.Invalid;
            if (site.Team != 0)
            {
                detail = "YA VA EN CAMINO " + state.Team(site.Team)?.Callsign;
                return SalvageOrderResult.NoChange;
            }

            if (team == null)
            {
                detail = "SIN EQUIPO DE RECUPERACIÓN DISPONIBLE";
                return SalvageOrderResult.NoTeam;
            }

            SalvageItinerary route = Plan(network, site);
            if (route == null)
            {
                detail = site.Edge.Passable ? "SIN ITINERARIO TRANSITABLE DESDE BASE CENTRAL" : "RUTA DE LOS RESTOS CORTADA O CERRADA";
                return SalvageOrderResult.NoRoute;
            }

            team.Clear();
            team.Load.Clear();
            team.Legs.AddRange(route.Legs);
            team.Phase = SalvageTeamPhase.Outbound;
            team.Site = site.Number;
            team.Departed = state.Minute;
            team.Casualties = false;
            team.HaltUntil = 0;
            site.Team = team.Index;
            state.Touch();
            double work = WorkMinutes(context, state, site);
            detail = team.Callsign + " SALE HACIA " + site.Title + " EN " + Where(site) + ": " + RouteNetworkSystem.Km(route.Km) + " POR "
                + route.Approach.Callsign + ", LLEGADA EN " + RouteNetworkSystem.Hours(route.Hours * 60) + ", " + RouteNetworkSystem.Hours(work) + " DE CARGA, "
                + FleetSystem.Tonnes(Math.Min(state.Kg(site.Contents), CapacityKg(context))) + " PREVISTAS";
            Log(context, Precedence.Routine, (automatic ? "SALIDA AUTOMÁTICA (" + SalvagePolicies.Label(state.Policy) + "): " : string.Empty) + detail);
            return SalvageOrderResult.Done;
        }

        /// <summary>Da media vuelta al equipo desde donde esté y libera los restos.</summary>
        public static void TurnBack(SalvageState state, SalvageTeam team)
        {
            if (team == null || !team.Away || team.Phase == SalvageTeamPhase.Return) return;
            var back = new List<SalvageLeg>();
            int last = Math.Min(team.Leg, team.Legs.Count);
            if (last < team.Legs.Count)
            {
                SalvageLeg current = team.Legs[last];
                back.Add(new SalvageLeg(current.Edge, current.From, current.Offset(team.LegKm), current.Start));
            }

            for (int i = last - 1; i >= 0; i--)
            {
                SalvageLeg l = team.Legs[i];
                back.Add(new SalvageLeg(l.Edge, l.From, l.End, l.Start));
            }

            SalvageSite site = state.Site(team.Site);
            if (site != null && site.Team == team.Index) site.Team = 0;
            team.Legs.Clear();
            team.Legs.AddRange(back);
            team.Leg = 0;
            team.LegKm = 0;
            team.WorkLeft = 0;
            team.WorkTotal = 0;
            team.RouteCut = false;
            team.Phase = SalvageTeamPhase.Return;
            state.Touch();
        }

        public static string Text(SalvageOrderResult result)
        {
            switch (result)
            {
                case SalvageOrderResult.Done: return "ORDEN CURSADA";
                case SalvageOrderResult.Locked: return "SALVAMENTO EN RUTA NO AUTORIZADO";
                case SalvageOrderResult.NoTeam: return "SIN EQUIPO DISPONIBLE";
                case SalvageOrderResult.NoRoute: return "SIN ITINERARIO";
                case SalvageOrderResult.NoChange: return "SIN CAMBIOS";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static void Log(SimulationContext context, Precedence precedence, string text)
        {
            switch (precedence)
            {
                case Precedence.Flash: context.Log.Flash(LogChannel.Logistics, SalvageState.Callsign, text); break;
                case Precedence.Immediate: context.Log.Immediate(LogChannel.Logistics, SalvageState.Callsign, text); break;
                case Precedence.Priority: context.Log.Priority(LogChannel.Logistics, SalvageState.Callsign, text); break;
                default: context.Log.Routine(LogChannel.Logistics, SalvageState.Callsign, text); break;
            }
        }

        internal static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
    }

    public enum SalvageOrderResult
    {
        Invalid = 0,
        Locked = 1,
        NoTeam = 2,
        NoRoute = 3,
        NoChange = 4,
        Done = 5,
    }
}
