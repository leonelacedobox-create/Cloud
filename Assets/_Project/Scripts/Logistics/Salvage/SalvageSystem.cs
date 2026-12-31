using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Works;

namespace Retaguardia.Logistics.Salvage
{
    /// <summary>
    /// Salvamento en ruta (0.0.38). Con su autorización, cada minuto de campaña:
    /// <list type="number">
    /// <item>mueve los equipos de recuperación por su itinerario a la marcha del firme; esperan si
    /// el tramo está cortado o cerrado y se detienen tras un ataque;</item>
    /// <item>al llegar a los restos comprueban si están minados: una trampa localizada se desactiva
    /// (30 min más); una que estalla destruye la mitad de los restos y el equipo vuelve vacío con
    /// bajas, fuera de servicio 12 h;</item>
    /// <item>cargan al ritmo de la fase del día y de la grúa: primero carga de convoy, después
    /// repuestos, combustible y chatarra, hasta su capacidad; vuelven y entregan en Base Central;</item>
    /// <item>cada 10 minutos, con un flujo de azar propio, los equipos fuera pueden sufrir un ataque
    /// (más probable cargando): se detienen, pierden parte de lo que traen o se repliegan; y con
    /// política automática salen los equipos libres hacia los restos más rentables;</item>
    /// <item>cada hora los restos se saquean (más con actividad hostil) y caducan; las patrullas
    /// localizan vehículos abandonados en las rutas tranquilas;</item>
    /// <item>cada 6 h emite el PARTE DE SALVAMENTO si hubo actividad.</item>
    /// </list>
    /// </summary>
    public sealed class SalvageSystem : SimulationSystemBase
    {
        public const string SystemId = "log.salvage";

        private SalvageState _state;
        private RouteNetworkState _network;
        private EconomyState _economy;
        private Radio.TransitRadioState _radio;
        private readonly List<int> _order = new List<int>();

        public override string Id => SystemId;

        public override string DisplayName => "SALVAMENTO EN RUTA";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        /// <summary>Después de las obras de vías (14): los restos de sus hallazgos ya están registrados.</summary>
        public override int Order => 15;

        protected override string Callsign => SalvageState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<SalvageState>();
            _network = Context.Services.Get<RouteNetworkState>();
            _economy = Context.Services.Get<EconomyState>();
            Context.Services.TryGet(out _radio);
        }

        public static bool IsUnlocked(SimulationContext context) => SalvageSites.IsUnlocked(context);

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasCatalog || !_network.HasNetwork) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            _state.EnsureTeams(SalvageSites.TeamCount(Context));
            if (!_state.Announced)
            {
                _state.Announced = true;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "SALVAMENTO EN RUTA EN SERVICIO: " + _state.Teams.Count
                    + (_state.Teams.Count == 1 ? " EQUIPO" : " EQUIPOS") + " DE RECUPERACIÓN EN BASE CENTRAL, CAPACIDAD " + FleetSystem.Tonnes(SalvageSites.CapacityKg(Context))
                    + " POR EQUIPO. SE REGISTRAN LOS RESTOS DE EMBOSCADAS, CORTES DESPEJADOS Y OBRAS. POLÍTICA DE SALIDA: " + SalvagePolicies.Label(_state.Policy));
            }

            _state.Minute++;
            double rate = RoadWorksState.PhaseRate(tick.DayPhase);
            for (int i = 0; i < _state.TeamList.Count; i++) Advance(_state.TeamList[i], rate);
            if (_state.Minute % SalvageState.EventMinutes == 0)
            {
                Attacks(tick);
                if (_state.Policy != SalvagePolicy.Manual) AutoDispatch();
            }

            if (_state.Minute % 60 == 0)
            {
                Loot();
                Discover();
            }

            if (_state.Minute % SalvageState.ReportMinutes == 0) PeriodicReport();
        }

        private void Advance(SalvageTeam t, double rate)
        {
            switch (t.Phase)
            {
                case SalvageTeamPhase.Recovering:
                    if (_state.Minute < t.ReadyAt) return;
                    t.Phase = SalvageTeamPhase.Idle;
                    t.Casualties = false;
                    _state.Touch();
                    Report(LogChannel.Logistics, Precedence.Routine, t.Callsign + " REPONE SUS BAJAS: DE NUEVO EN SERVICIO");
                    return;
                case SalvageTeamPhase.Idle:
                    return;
            }

            if (t.HaltUntil > _state.Minute) return;
            if (t.Phase == SalvageTeamPhase.Working)
            {
                t.WorkLeft -= rate;
                if (t.WorkLeft <= 1e-9) Load(t);
                return;
            }

            double minutes = 1;
            while (minutes > 1e-9 && t.Leg < t.Legs.Count)
            {
                SalvageLeg leg = t.Legs[t.Leg];
                if (!leg.Edge.Passable)
                {
                    if (!t.RouteCut)
                    {
                        t.RouteCut = true;
                        _state.Touch();
                        Report(LogChannel.Logistics, Precedence.Priority, t.Callsign + " DETENIDO: " + RouteNetworkSystem.Label(leg.Edge)
                            + (leg.Edge.Closed ? " CERRADA POR EL MANDO" : " CORTADA") + ". ESPERA A QUE SE DESPEJE");
                    }

                    return;
                }

                if (t.RouteCut)
                {
                    t.RouteCut = false;
                    _state.Touch();
                }

                double kmPerMinute = _network.SpeedOn(leg.Edge, SalvageState.TeamKmh) / 60.0;
                double left = leg.Length - t.LegKm;
                double reach = kmPerMinute * minutes;
                if (reach + 1e-9 < left)
                {
                    t.LegKm += reach;
                    minutes = 0;
                }
                else
                {
                    minutes -= kmPerMinute > 0 ? left / kmPerMinute : minutes;
                    t.Leg++;
                    t.LegKm = 0;
                }
            }

            if (t.Leg >= t.Legs.Count) Arrive(t);
        }

        private void Arrive(SalvageTeam t)
        {
            _state.Touch();
            if (t.Phase == SalvageTeamPhase.Return)
            {
                Deliver(t);
                return;
            }

            SalvageSite site = _state.Site(t.Site);
            if (site == null)
            {
                Report(LogChannel.Logistics, Precedence.Routine, t.Callsign + " LLEGA AL PUNTO Y NO ENCUENTRA NADA APROVECHABLE: REGRESA VACÍO");
                SalvageSites.TurnBack(_state, t);
                return;
            }

            DeterministicRandom rng = Context.GetRandomStream(SalvageSites.RandomStream);
            double roll = rng.NextDouble();
            t.Phase = SalvageTeamPhase.Working;
            t.Leg = t.Legs.Count;
            t.LegKm = 0;
            t.WorkTotal = SalvageSites.WorkMinutes(Context, _state, site);
            string where = SalvageSites.Where(site);
            if (site.Trapped)
            {
                site.Trapped = false;
                if (roll < SalvageSites.Detection(Context))
                {
                    site.Defused = true;
                    t.WorkTotal += SalvageState.DefuseMinutes;
                    _state.TotalDefused++;
                    Context.Counters.Increment(LogisticsCounters.SalvageDefused);
                    Report(LogChannel.Logistics, Precedence.Priority, t.Callsign + " LOCALIZA UNA TRAMPA EXPLOSIVA EN " + site.Title + " (" + where
                        + ") Y LA DESACTIVA. LA CARGA SE RETRASA " + RouteNetworkSystem.Hours(SalvageState.DefuseMinutes));
                }
                else
                {
                    Trap(t, site, where);
                    return;
                }
            }

            t.WorkLeft = t.WorkTotal;
            Report(LogChannel.Logistics, Precedence.Routine, t.Callsign + " EN " + site.Title + " (" + where + "): ASEGURA LA ZONA Y CARGA, "
                + RouteNetworkSystem.Hours(t.WorkTotal) + " DE TRABAJO");
        }

        private void Trap(SalvageTeam t, SalvageSite site, string where)
        {
            double before = _state.Kg(site.Contents);
            for (int i = site.Contents.Count - 1; i >= 0; i--)
            {
                double left = site.Contents[i].Amount * (1 - SalvageState.TrapLoss);
                if (left <= 1e-9) site.Contents.RemoveAt(i);
                else site.Contents[i] = new ConvoyLoad(site.Contents[i].Item, left);
            }

            double destroyed = Math.Max(0, before - _state.Kg(site.Contents));
            t.Casualties = true;
            _state.TotalTraps++;
            Context.Counters.Increment(LogisticsCounters.SalvageTraps);
            _network.RaiseActivity(site.Edge, SalvageState.AttackActivity);
            Report(LogChannel.Logistics, Precedence.Immediate, "TRAMPA EXPLOSIVA EN " + site.Title + " (" + where + "): " + t.Callsign
                + " SUFRE BAJAS Y SE REPLIEGA SIN CARGA. DESTRUIDAS " + FleetSystem.Tonnes(destroyed) + " DE LOS RESTOS. EL EQUIPO QUEDA FUERA DE SERVICIO "
                + RouteNetworkSystem.Hours(SalvageState.TrapRecoverMinutes) + " AL REGRESAR");
            MapIncidents.Record(Context, MapIncidentKind.Trap, site.Point, site.Edge.Definition.Id, string.Empty,
                "TRAMPA EXPLOSIVA EN " + site.Kind.Name + ": " + t.Callsign + " CON BAJAS", Precedence.Immediate);
            SalvageSites.TurnBack(_state, t);
            if (_state.Kg(site.Contents) < SalvageState.MinKg) Remove(site, "DESTRUIDOS POR LA EXPLOSIÓN");
        }

        private void Load(SalvageTeam t)
        {
            SalvageSite site = _state.Site(t.Site);
            if (site == null)
            {
                SalvageSites.TurnBack(_state, t);
                return;
            }

            ItemCatalog items = _state.Catalog.Items;
            double room = SalvageSites.CapacityKg(Context);
            _order.Clear();
            for (int i = 0; i < site.Contents.Count; i++) _order.Add(i);
            _order.Sort((a, b) =>
            {
                int pa = Priority(items[site.Contents[a].Item].Category);
                int pb = Priority(items[site.Contents[b].Item].Category);
                return pa != pb ? pa.CompareTo(pb) : a.CompareTo(b);
            });
            var taken = new List<ConvoyLoad>();
            var left = new double[site.Contents.Count];
            for (int i = 0; i < site.Contents.Count; i++) left[i] = site.Contents[i].Amount;
            for (int k = 0; k < _order.Count; k++)
            {
                int i = _order[k];
                ItemId item = site.Contents[i].Item;
                double mass = items[item].UnitMassKg;
                double fit = mass > 1e-9 ? room / mass : left[i];
                double take = _state.Whole(item, Math.Min(left[i], fit));
                if (take <= 1e-9) continue;
                left[i] -= take;
                room -= take * mass;
                ConvoyState.AddTo(t.Load, item, take);
                ConvoyState.AddTo(taken, item, take);
            }

            for (int i = site.Contents.Count - 1; i >= 0; i--)
            {
                if (left[i] <= 1e-9) site.Contents.RemoveAt(i);
                else site.Contents[i] = new ConvoyLoad(site.Contents[i].Item, left[i]);
            }

            double kg = _state.Kg(taken);
            double rest = _state.Kg(site.Contents);
            string title = site.Title;
            SalvageSites.TurnBack(_state, t);
            Report(LogChannel.Logistics, Precedence.Routine, t.Callsign + " TERMINA DE CARGAR EN " + title + ": " + _state.Describe(taken) + " (" + FleetSystem.Tonnes(kg)
                + "). " + (rest < SalvageState.MinKg ? "RESTOS RECUPERADOS POR COMPLETO" : "QUEDAN " + FleetSystem.Tonnes(rest) + " PARA OTRA SALIDA") + ". REGRESA A BASE CENTRAL");
            if (rest < SalvageState.MinKg) Remove(site, null);
        }

        /// <summary>Primero la carga de convoy y el suministro, después repuestos, combustible y el resto.</summary>
        private static int Priority(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Cargo:
                case ItemCategory.Supply:
                case ItemCategory.Ammunition:
                case ItemCategory.Provision:
                    return 0;
                case ItemCategory.Parts:
                case ItemCategory.Component:
                    return 1;
                case ItemCategory.Fuel:
                    return 2;
                default:
                    return 3;
            }
        }

        private void Deliver(SalvageTeam t)
        {
            t.Missions++;
            _state.TotalMissions++;
            Context.Counters.Increment(LogisticsCounters.SalvageMissions);
            double kg = _state.Kg(t.Load);
            double wasted = 0;
            var text = new StringBuilder(t.Callsign).Append(" EN BASE CENTRAL TRAS ").Append(RouteNetworkSystem.Hours(_state.Minute - t.Departed));
            if (t.Load.Count > 0)
            {
                var lines = new List<ItemAmount>(t.Load.Count);
                for (int i = 0; i < t.Load.Count; i++) lines.Add(new ItemAmount(t.Load[i].Item, t.Load[i].Amount));
                wasted = _economy.Base.AddAll(new ItemBundle(lines));
                for (int i = 0; i < t.Load.Count; i++) ConvoyState.AddTo(_state.Recovered, t.Load[i].Item, t.Load[i].Amount);
                _state.TotalRecoveredKg += kg;
                _state.PeriodRecoveredKg += kg;
                _state.TotalWastedKg += Math.Max(0, wasted);
                Context.Counters.Add(LogisticsCounters.SalvageKg, kg);
                text.Append(": ENTREGA ").Append(_state.Describe(t.Load)).Append(" (").Append(FleetSystem.Tonnes(kg)).Append(')');
                if (wasted > 1e-6) text.Append(". SIN CAPACIDAD EN ALMACÉN PARA ").Append(Math.Round(wasted, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(" UNIDADES: SE PIERDEN");
            }
            else
            {
                text.Append(" SIN CARGA");
            }

            t.Load.Clear();
            t.Clear();
            if (t.Casualties)
            {
                t.Phase = SalvageTeamPhase.Recovering;
                t.ReadyAt = _state.Minute + SalvageState.TrapRecoverMinutes;
                text.Append(". FUERA DE SERVICIO ").Append(RouteNetworkSystem.Hours(SalvageState.TrapRecoverMinutes)).Append(" PARA REPONER BAJAS");
            }
            else
            {
                t.Phase = SalvageTeamPhase.Idle;
            }

            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, text.ToString());
        }

        private void Attacks(in TickContext tick)
        {
            DeterministicRandom rng = Context.GetRandomStream(SalvageSites.RandomStream);
            for (int i = 0; i < _state.TeamList.Count; i++)
            {
                SalvageTeam t = _state.TeamList[i];
                // Una tirada por equipo y evaluación, esté fuera o no.
                double roll = rng.NextDouble();
                if (!t.Away || t.HaltUntil > _state.Minute || t.RouteCut) continue;
                SalvageSite site = _state.Site(t.Site);
                RouteEdgeState edge = t.Current?.Edge ?? site?.Edge;
                if (edge == null) continue;
                double exposure = _network.Risk(edge) / RouteNetworkState.ReferenceRisk * (t.Phase == SalvageTeamPhase.Working ? SalvageState.WorkingExposure : 1);
                // Red de tránsito (0.0.39): el equipo avisado de la amenaza de su ruta reduce la exposición.
                if (_radio != null) exposure *= _radio.TeamFactor(t.Index, edge);
                if (roll >= SalvageState.AttackChance * exposure) continue;
                double halt = Math.Round(rng.Range(SalvageState.MinAttackHalt, SalvageState.MaxAttackHalt));
                double second = rng.NextDouble();
                t.HaltUntil = _state.Minute + (long)halt;
                _state.TotalAttacks++;
                Context.Counters.Increment(LogisticsCounters.SalvageAttacks);
                _network.RaiseActivity(edge, SalvageState.AttackActivity);
                _state.Touch();
                string label = RouteNetworkSystem.Label(edge);
                var text = new StringBuilder("ATAQUE CONTRA ").Append(t.Callsign).Append(" EN ").Append(label).Append(": ");
                if (t.Phase == SalvageTeamPhase.Return && t.Load.Count > 0)
                {
                    double fraction = SalvageState.MinAttackLoss + (SalvageState.MaxAttackLoss - SalvageState.MinAttackLoss) * second;
                    var lost = new List<ConvoyLoad>();
                    for (int k = t.Load.Count - 1; k >= 0; k--)
                    {
                        double gone = _state.Whole(t.Load[k].Item, t.Load[k].Amount * fraction);
                        if (gone <= 1e-9) continue;
                        ConvoyState.AddTo(lost, t.Load[k].Item, gone);
                        double rest = t.Load[k].Amount - gone;
                        if (rest <= 1e-9) t.Load.RemoveAt(k);
                        else t.Load[k] = new ConvoyLoad(t.Load[k].Item, rest);
                    }

                    text.Append(lost.Count > 0 ? "PERDIDOS " + _state.Describe(lost) + " (" + FleetSystem.Tonnes(_state.Kg(lost)) + ")" : "SIN PÉRDIDA DE CARGA");
                }
                else if (t.Phase != SalvageTeamPhase.Return && second < SalvageState.AbortChance)
                {
                    text.Append("SE REPLIEGA A BASE CENTRAL SIN COMPLETAR LA SALIDA");
                    SalvageSites.TurnBack(_state, t);
                }
                else
                {
                    text.Append(t.Phase == SalvageTeamPhase.Working ? "SUSPENDE LA CARGA" : "REPELE EL ATAQUE");
                }

                text.Append(". DETENIDO ").Append(RouteNetworkSystem.Hours(halt));
                Report(LogChannel.Logistics, Precedence.Immediate, text.ToString());
                MapIncidents.Record(Context, MapIncidentKind.SalvageAttack, t.PointOn(_network), edge.Definition.Id, string.Empty,
                    "ATAQUE CONTRA " + t.Callsign + " EN " + edge.Definition.Name, Precedence.Immediate);
            }
        }

        private void AutoDispatch()
        {
            while (true)
            {
                SalvageTeam team = FirstIdle();
                if (team == null) return;
                SalvageSite best = null;
                double bestScore = 0;
                double capacity = SalvageSites.CapacityKg(Context);
                for (int i = 0; i < _state.SiteList.Count; i++)
                {
                    SalvageSite s = _state.SiteList[i];
                    if (s.Team != 0) continue;
                    double kg = Math.Min(_state.Kg(s.Contents), capacity);
                    bool cargo = _state.HasCargo(s);
                    if (_state.Policy == SalvagePolicy.Valuable && !cargo && kg < SalvageState.ValuableKg) continue;
                    // Se puntúa sin componer el itinerario (0.0.82); la salida compone el del elegido.
                    double hours, maxRisk;
                    if (!SalvageSites.Estimate(_network, s, out hours, out maxRisk)) continue;
                    if (_state.Policy == SalvagePolicy.Valuable && maxRisk > SalvageState.ValuableMaxRisk) continue;
                    double arrival = _state.Minute + hours * 60;
                    if (arrival >= s.Expires) continue;
                    double score = (kg * (cargo ? 2 : 1)) / (2 * hours + 1);
                    if (best == null || score > bestScore + 1e-9)
                    {
                        best = s;
                        bestScore = score;
                    }
                }

                if (best == null) return;
                string detail;
                if (SalvageSites.Dispatch(Context, _state, _network, best, team, true, out detail) != SalvageOrderResult.Done) return;
            }
        }

        private SalvageTeam FirstIdle()
        {
            for (int i = 0; i < _state.TeamList.Count; i++)
            {
                if (_state.TeamList[i].Phase == SalvageTeamPhase.Idle) return _state.TeamList[i];
            }

            return null;
        }

        private void Loot()
        {
            List<SalvageSite> sites = _state.SiteList;
            for (int i = sites.Count - 1; i >= 0; i--)
            {
                SalvageSite s = sites[i];
                SalvageTeam team = _state.Team(s.Team);
                if (team != null && team.Phase == SalvageTeamPhase.Working && team.Site == s.Number) continue;
                double before = _state.Kg(s.Contents);
                double fraction = Math.Min(1, s.Kind.LootPerHour * (1 + 2 * s.Edge.Activity));
                for (int k = s.Contents.Count - 1; k >= 0; k--)
                {
                    double rest = s.Contents[k].Amount * (1 - fraction);
                    if (rest <= 1e-9) s.Contents.RemoveAt(k);
                    else s.Contents[k] = new ConvoyLoad(s.Contents[k].Item, rest);
                }

                double looted = Math.Max(0, before - _state.Kg(s.Contents));
                s.LootedKg += looted;
                _state.TotalLootedKg += looted;
                _state.PeriodLootedKg += looted;
                if (looted > 0)
                {
                    Context.Counters.Add(LogisticsCounters.SalvageLootedKg, looted);
                    _state.Touch();
                }

                if (_state.Minute >= s.Expires || _state.Kg(s.Contents) < SalvageState.MinKg) Remove(s, "SAQUEADOS");
            }
        }

        private void Remove(SalvageSite site, string reason)
        {
            _state.SiteList.Remove(site);
            _state.Touch();
            SalvageTeam team = _state.Team(site.Team);
            if (reason == null) return;
            _state.TotalExpired++;
            double lost = site.LootedKg;
            Report(LogChannel.Logistics, Precedence.Routine, site.Title + " EN " + SalvageSites.Where(site) + " " + reason + ": PERDIDAS " + FleetSystem.Tonnes(lost)
                + " DE " + FleetSystem.Tonnes(site.InitialKg) + (team != null && team.Site == site.Number && team.Phase == SalvageTeamPhase.Outbound
                    ? ". " + team.Callsign + " REGRESA SIN CARGA" : string.Empty));
            if (team != null && team.Site == site.Number && team.Phase == SalvageTeamPhase.Outbound) SalvageSites.TurnBack(_state, team);
        }

        private void Discover()
        {
            DeterministicRandom rng = Context.GetRandomStream(SalvageSites.RandomStream);
            IReadOnlyList<RouteEdgeState> edges = _network.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                RouteEdgeState e = edges[i];
                // Una tirada por ruta y hora, se pueda buscar en ella o no.
                double roll = rng.NextDouble();
                if (!e.Opened || e.Status == RouteStatus.Blocked || e.Activity >= SalvageState.DiscoveryMaxActivity) continue;
                if (_state.SiteOn(e) != null || _state.SiteList.Count >= SalvageState.MaxSites) continue;
                if (roll >= SalvageState.DiscoveryPerKmHour * e.Definition.DistanceKm) continue;
                SalvageSites.Record(Context, SalvageSource.Abandoned, e, MapGeometry.Spot(e.Definition, _state.TotalSites + 41), "LOCALIZADOS POR LAS PATRULLAS DE RUTA");
            }
        }

        private void PeriodicReport()
        {
            bool away = false;
            for (int i = 0; i < _state.TeamList.Count; i++) away |= _state.TeamList[i].Away;
            if (_state.SiteList.Count == 0 && !away && _state.PeriodRecoveredKg <= 0 && _state.PeriodLootedKg <= 0 && _state.PeriodSites == 0) return;
            var sb = new StringBuilder("PARTE DE SALVAMENTO EN RUTA: ");
            sb.Append(_state.SiteList.Count).Append(_state.SiteList.Count == 1 ? " PUNTO CON RESTOS (" : " PUNTOS CON RESTOS (").Append(FleetSystem.Tonnes(_state.SitesKg)).Append(")");
            for (int i = 0; i < _state.TeamList.Count; i++)
            {
                SalvageTeam t = _state.TeamList[i];
                sb.Append(", ").Append(t.Callsign).Append(' ').Append(SalvageTeamPhases.Label(t.Phase));
            }

            sb.Append(". EN 6 H: ").Append(_state.PeriodSites).Append(" REGISTRADOS, RECUPERADAS ").Append(FleetSystem.Tonnes(_state.PeriodRecoveredKg))
                .Append(", SAQUEADAS ").Append(FleetSystem.Tonnes(_state.PeriodLootedKg)).Append(". POLÍTICA: ").Append(SalvagePolicies.Label(_state.Policy));
            Report(LogChannel.Logistics, Precedence.Routine, sb.ToString());
            _state.PeriodRecoveredKg = 0;
            _state.PeriodLootedKg = 0;
            _state.PeriodSites = 0;
        }
    }
}
