using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Strategic;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Presentation
{
    /// <summary>Barra de reserva de un calibre en la tarjeta de un sector (0.0.52).</summary>
    public sealed class MonitorCaliberBar
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"7.62 MM".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Arma principal de alguna escuadra en posición.</summary>
        public bool Main { get; internal set; }

        /// <summary>Calibre que antes se agota en el sector.</summary>
        public bool Limiting { get; internal set; }

        /// <summary>Horas de fuego en el sector (a mano y en el depósito) sobre el horizonte de la barra (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>Horas de fuego contando lo que va en camino sobre el horizonte de la barra (0–1, no menor que <see cref="Fill"/>).</summary>
        public double InboundFill { get; internal set; }

        public EnduranceLevel Level { get; internal set; }

        /// <summary>"31 H" / "SIN CONSUMO".</summary>
        public string HoursText { get; internal set; } = string.Empty;

        /// <summary>"12.400 CARTUCHOS · 3 ESCUADRAS".</summary>
        public string StockText { get; internal set; } = string.Empty;

        /// <summary>"+3.000 EN 1 H 20 · CONVOY 14" (vacío sin nada en camino).</summary>
        public string InboundText { get; internal set; } = string.Empty;
    }

    /// <summary>Escuadra de la tarjeta de un sector (0.0.52).</summary>
    public sealed class MonitorSquadChip
    {
        public int Id { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        public SquadStatus Status { get; internal set; }

        public AmmoStatus Ammo { get; internal set; }

        public FatigueLevel Fatigue { get; internal set; }

        /// <summary>Hombres presentes sobre la plantilla (0–1).</summary>
        public double Manning { get; internal set; }

        /// <summary>"A-1 · 6/8".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"EN POSICIÓN · CANSADA 58 · MUNICIÓN ESCASA".</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Sin munición, agotada o por debajo de la mitad de su plantilla.</summary>
        public bool Alert { get; internal set; }
    }

    /// <summary>Tarjeta de un sector en el monitor del frente (0.0.52).</summary>
    public sealed class MonitorCard
    {
        private readonly List<MonitorCaliberBar> _calibers = new List<MonitorCaliberBar>();
        private readonly List<MonitorSquadChip> _squads = new List<MonitorSquadChip>();

        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Title { get; internal set; } = string.Empty;

        public bool Selected { get; internal set; }

        public SectorStatus Status { get; internal set; }

        public bool Fallen { get; internal set; }

        /// <summary>"VERDE" (vacío sin seguimiento de integridad).</summary>
        public string StatusLabel { get; internal set; } = string.Empty;

        /// <summary>Índice de integridad del sector (0–1).</summary>
        public double Integrity { get; internal set; }

        /// <summary>"INTEGRIDAD 82 %" / "CAÍDO".</summary>
        public string IntegrityText { get; internal set; } = string.Empty;

        public ThreatBand Threat { get; internal set; }

        /// <summary>"AMENAZA ALTA".</summary>
        public string ThreatLabel { get; internal set; } = string.Empty;

        /// <summary>"0.42 CONTACTOS/H DE NOCHE · PICO DE ACTIVIDAD HASTA LAS 0300 · PRESIÓN ELEVADA".</summary>
        public string ThreatText { get; internal set; } = string.Empty;

        public EnduranceLevel Endurance { get; internal set; }

        /// <summary>"TRC 31 H · AJUSTADO" (vacío sin seguimiento).</summary>
        public string EnduranceText { get; internal set; } = string.Empty;

        public IReadOnlyList<MonitorCaliberBar> Calibers => _calibers;

        public IReadOnlyList<MonitorSquadChip> Squads => _squads;

        /// <summary>"4/4 ESCUADRAS · 26 DE 26 HOMBRES · 1 CANSADA · 1 MUNICIÓN ESCASA".</summary>
        public string SquadsText { get; internal set; } = string.Empty;

        /// <summary>"CONSOLIDADO 100 %" (vacío si el sector ha caído).</summary>
        public string HoldText { get; internal set; } = string.Empty;

        /// <summary>"MORAL MEDIA 58 FIRME · MÁS BAJA PN-2 BAJA 31 · RANCHO CALIENTE" (vacío sin moral o caído, 0.0.58).</summary>
        public string MoraleText { get; internal set; } = string.Empty;

        /// <summary>Nivel de la escuadra más baja del sector (0 QUEBRANTADA – 4 EXCELENTE).</summary>
        public int MoraleLevel { get; internal set; } = 2;

        /// <summary>Convoy urgente posible: centro de convoyes constituido y puesto en pie.</summary>
        public bool CanRoad { get; internal set; }

        /// <summary>Vuelo urgente posible: puente aéreo constituido y puesto en pie.</summary>
        public bool CanAir { get; internal set; }

        /// <summary>"CONVOY URGENTE · 3 PALÉS" / "CONVOY URGENTE · CUBIERTO".</summary>
        public string RoadText { get; internal set; } = string.Empty;

        /// <summary>Plan del convoy urgente: "3 PALÉS: 2 DE CAJAS 7.62MM, 1 DE CAJAS COHETES AT · 2 EN EL MUELLE".</summary>
        public string RoadPlan { get; internal set; } = string.Empty;

        /// <summary>Palés que pide el plan del convoy urgente.</summary>
        public int RoadPallets { get; internal set; }

        /// <summary>"PUENTE AÉREO · TOMA" / "PUENTE AÉREO · LANZAMIENTO".</summary>
        public string AirText { get; internal set; } = string.Empty;

        /// <summary>Lo que llega primero: "EN CAMINO: CONVOY 14, 1 H 20" (vacío sin nada en camino).</summary>
        public string InboundText { get; internal set; } = string.Empty;

        /// <summary>Resultado de la última orden urgente dada desde la tarjeta (vacío sin órdenes).</summary>
        public string OrderText { get; internal set; } = string.Empty;

        /// <summary>Urgencia para ordenar el monitor (mayor, más urgente).</summary>
        public double Urgency { get; internal set; }

        /// <summary>Precedencia más alta de las alertas sin acuse del sector (Routine sin ninguna; 0.0.53).</summary>
        public Precedence AlertPending { get; internal set; }

        /// <summary>Alerta más grave sin acuse del sector ("Z 14 · MUNICIÓN AGOTÁNDOSE") o vacío.</summary>
        public string AlertText { get; internal set; } = string.Empty;

        /// <summary>"EVACUANDO · TOTAL 40 %" con una evacuación en curso (0.0.54), "CEDIDO" si se cedió, o vacío.</summary>
        public string EvacuationText { get; internal set; } = string.Empty;

        /// <summary>Sector en ROJO, con el tiempo de combate en BAJO o peor, una escuadra sin munición o una horda encima.</summary>
        public bool Alert { get; internal set; }

        internal List<MonitorCaliberBar> CaliberList => _calibers;

        internal List<MonitorSquadChip> SquadList => _squads;
    }

    /// <summary>Orden de las tarjetas del monitor.</summary>
    public enum MonitorSort : byte
    {
        /// <summary>El orden del anillo del perímetro.</summary>
        Ring = 0,

        /// <summary>Primero los sectores más urgentes.</summary>
        Urgency = 1,
    }

    /// <summary>
    /// Monitor del frente (0.0.52): una tarjeta por sector con su estado e integridad, el escalón de
    /// amenaza, las barras de reserva de munición por calibre (horas de fuego hasta el horizonte del
    /// tiempo restante de combate, con lo que va en camino), sus escuadras y las órdenes rápidas de
    /// reabastecimiento urgente por carretera y por aire.
    /// </summary>
    public sealed class FrontMonitorPanel
    {
        /// <summary>Horas de fuego que llenan una barra.</summary>
        public const double BarHours = EnduranceState.HorizonHours;

        private readonly List<MonitorCard> _cards = new List<MonitorCard>();
        private readonly List<MonitorCard> _ordered = new List<MonitorCard>();
        private readonly Dictionary<string, UrgentResupplyCommand> _orders = new Dictionary<string, UrgentResupplyCommand>();
        private readonly List<double> _marks = new List<double>();
        private string _shapeText;

        public bool Visible { get; private set; }

        /// <summary>Tarjetas en el orden elegido.</summary>
        public IReadOnlyList<MonitorCard> Cards => _ordered;

        public MonitorSort Sort { get; private set; }

        /// <summary>"6 SECTORES · 5 SOSTENIDOS · 1 CAÍDO · 2 EN ALERTA · TRC MÍNIMO ZI 14 H · AMENAZA MÁXIMA DF (HORDA)".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>Marcas de las barras: el suelo de cada nivel del tiempo de combate sobre el horizonte (0–1).</summary>
        public IReadOnlyList<double> Marks => _marks;

        /// <summary>Sectores en alerta (con algún aviso en su tarjeta).</summary>
        public int Alerts { get; private set; }

        /// <summary>Sectores cuyo convoy urgente pide palés (para la orden de conjunto).</summary>
        public int RoadDue { get; private set; }

        public string SortText => Sort == MonitorSort.Urgency ? "ORDEN: URGENCIA" : "ORDEN: ANILLO";

        public void ToggleSort()
        {
            Sort = Sort == MonitorSort.Ring ? MonitorSort.Urgency : MonitorSort.Ring;
            Order();
        }

        /// <summary>Forma de las tarjetas para la vista; se guarda hasta el siguiente refresco u ordenación (0.0.78).</summary>
        public string Shape()
        {
            if (_shapeText != null) return _shapeText;
            var sb = new StringBuilder();
            for (int i = 0; i < _ordered.Count; i++)
            {
                MonitorCard c = _ordered[i];
                sb.Append(c.Id).Append(':').Append(c.Calibers.Count).Append('/').Append(c.Squads.Count).Append(';');
            }

            return _shapeText = sb.ToString();
        }

        public void Refresh(GameManager game, string selectedId)
        {
            _shapeText = null;
            PerimeterState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Active || state.Sectors.Count == 0)
            {
                Visible = false;
                return;
            }

            Visible = true;
            ThreatState threat;
            if (!game.Context.Services.TryGet(out threat)) threat = null;
            EnduranceState endurance;
            if (!game.Context.Services.TryGet(out endurance) || !endurance.Active) endurance = null;
            SectorIntegrityState integrity;
            if (!game.Context.Services.TryGet(out integrity) || !integrity.Active) integrity = null;
            FatigueState fatigue;
            if (!game.Context.Services.TryGet(out fatigue) || !fatigue.Active) fatigue = null;
            MoraleState morale;
            if (!game.Context.Services.TryGet(out morale) || !morale.Configured) morale = null;
            FireSupportState fires;
            if (!game.Context.Services.TryGet(out fires) || !fires.Active) fires = null;
            StrategicState strategic;
            if (!game.Context.Services.TryGet(out strategic) || !strategic.Active) strategic = null;
            FrontAlertState alerts;
            if (!game.Context.Services.TryGet(out alerts) || !alerts.Active) alerts = null;
            EvacuationState evacuation;
            if (!game.Context.Services.TryGet(out evacuation) || !evacuation.Configured) evacuation = null;
            FleetState fleet;
            bool road = game.Context.Services.TryGet(out fleet) && ConvoySystem.IsUnlocked(game.Context, fleet);
            bool air = AirOps.IsActive(game.Context);
            DayPhase phase = game.CurrentPhase;

            _marks.Clear();
            if (endurance != null)
            {
                for (int i = 0; i < endurance.Catalog.EnduranceLevels.Count; i++)
                {
                    double floor = endurance.Catalog.EnduranceLevels[i].FloorHours;
                    if (floor > 1e-9 && floor < BarHours) _marks.Add(floor / BarHours);
                }
            }

            while (_cards.Count < state.Sectors.Count) _cards.Add(new MonitorCard());
            while (_cards.Count > state.Sectors.Count) _cards.RemoveAt(_cards.Count - 1);
            int held = 0, fallen = 0;
            Alerts = 0;
            RoadDue = 0;
            MonitorCard least = null, hottest = null;
            double leastHours = double.PositiveInfinity;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                FrontSector s = state.Sectors[i];
                MonitorCard card = _cards[i];
                card.Id = s.Sector.Id;
                card.Callsign = s.Callsign;
                card.Title = s.Callsign + " · " + s.Sector.Name.ToUpperInvariant();
                card.Selected = s.Sector.Id == selectedId;
                BindStatus(card, s, integrity);
                BindThreat(card, s, threat, fires, phase);
                SectorEndurance e = endurance != null ? endurance.Of(s) : null;
                BindCalibers(card, e, endurance);
                BindSquads(card, s, fatigue, morale);
                BindHold(card, strategic != null ? strategic.Of(s) : null, strategic);
                BindResupply(game, card, s, road, air);
                BindOrder(card);
                BindAlert(card, s, alerts);
                BindEvacuation(card, s, evacuation);
                card.Alert = card.Status >= SectorStatus.Red || (e != null && e.Tracked && card.Endurance >= EnduranceLevel.Low) || card.Threat == ThreatBand.Horde
                    || AnyDry(card);
                card.Urgency = Urgency(card, e);
                if (card.Fallen) fallen++;
                else held++;
                if (card.Alert) Alerts++;
                if (card.CanRoad && card.RoadPallets > 0 && card.Endurance >= EnduranceLevel.Low) RoadDue++;
                if (e != null && e.Tracked && !card.Fallen && e.Hours < leastHours)
                {
                    leastHours = e.Hours;
                    least = card;
                }

                if (!card.Fallen && (hottest == null || card.Threat > hottest.Threat)) hottest = card;
            }

            var sb = new StringBuilder();
            sb.Append(state.Sectors.Count).Append(" SECTORES · ").Append(held).Append(held == 1 ? " SOSTENIDO" : " SOSTENIDOS");
            if (fallen > 0) sb.Append(" · ").Append(fallen).Append(fallen == 1 ? " CAÍDO" : " CAÍDOS");
            sb.Append(" · ").Append(Alerts).Append(" EN ALERTA");
            if (least != null && !double.IsInfinity(leastHours)) sb.Append(" · TRC MÍNIMO ").Append(least.Callsign).Append(' ').Append(EnduranceState.Duration(leastHours));
            if (hottest != null) sb.Append(" · AMENAZA MÁXIMA ").Append(hottest.Callsign).Append(" (").Append(BandName(threat, hottest.Threat)).Append(')');
            HeaderText = sb.ToString();
            Order();
        }

        /// <summary>Última orden urgente cursada desde el monitor para el sector (null si no hay).</summary>
        public UrgentResupplyCommand OrderOf(string sectorId)
        {
            UrgentResupplyCommand cmd;
            return sectorId != null && _orders.TryGetValue(sectorId, out cmd) ? cmd : null;
        }

        /// <summary>Ordena el reabastecimiento urgente del sector de la tarjeta por el medio indicado.</summary>
        public static UrgentResupplyCommand Resupply(GameManager game, FrontMonitorPanel panel, MonitorCard card, ResupplyMeans means)
        {
            if (game == null || panel == null || card == null || game.State != GameState.Running) return null;
            if (means == ResupplyMeans.Air ? !card.CanAir : !card.CanRoad) return null;
            var cmd = new UrgentResupplyCommand(card.Id, means);
            game.Enqueue(cmd);
            panel._orders[card.Id] = cmd;
            return cmd;
        }

        /// <summary>
        /// Convoy urgente a cada sector con el tiempo de combate en BAJO o peor y palés que pedir, del más
        /// urgente al menos. Devuelve las órdenes cursadas.
        /// </summary>
        public static int ResupplyAlerted(GameManager game, FrontMonitorPanel panel)
        {
            if (game == null || panel == null || game.State != GameState.Running) return 0;
            var due = new List<MonitorCard>();
            for (int i = 0; i < panel._cards.Count; i++)
            {
                MonitorCard c = panel._cards[i];
                if (c.CanRoad && c.RoadPallets > 0 && c.Endurance >= EnduranceLevel.Low) due.Add(c);
            }

            due.Sort((a, b) => b.Urgency != a.Urgency ? b.Urgency.CompareTo(a.Urgency) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < due.Count; i++) Resupply(game, panel, due[i], ResupplyMeans.Road);
            return due.Count;
        }

        private void Order()
        {
            _shapeText = null;
            _ordered.Clear();
            _ordered.AddRange(_cards);
            if (Sort == MonitorSort.Urgency)
            {
                // Orden estable: a igual urgencia, el del anillo.
                var index = new Dictionary<MonitorCard, int>();
                for (int i = 0; i < _cards.Count; i++) index[_cards[i]] = i;
                _ordered.Sort((a, b) => b.Urgency != a.Urgency ? b.Urgency.CompareTo(a.Urgency) : index[a].CompareTo(index[b]));
            }
        }

        private static void BindEvacuation(MonitorCard card, FrontSector s, EvacuationState evacuation)
        {
            card.EvacuationText = string.Empty;
            if (evacuation == null) return;
            if (s.Fallen)
            {
                if (evacuation.IsCeded(s)) card.EvacuationText = "CEDIDO";
                return;
            }

            EvacuationOperation op = evacuation.OperationIn(s);
            if (op == null) return;
            card.EvacuationText = "EVACUANDO · " + op.Plan.Short + (op.LiftingDepot ? " " + Math.Round(op.Progress * 100).ToString("0", CultureInfo.InvariantCulture) + " %" : string.Empty)
                + (op.Plan.Withdraw != EvacuationScope.None && op.Squads > 0 ? " · " + op.Squads + " FUERA" : string.Empty);
        }

        private static void BindAlert(MonitorCard card, FrontSector s, FrontAlertState alerts)
        {
            card.AlertPending = Precedence.Routine;
            card.AlertText = string.Empty;
            if (alerts == null) return;
            FrontAlert worst = null;
            for (int i = 0; i < alerts.Alerts.Count; i++)
            {
                FrontAlert a = alerts.Alerts[i];
                if (a.Front != s || a.Acknowledged) continue;
                if (worst == null || a.Precedence > worst.Precedence) worst = a;
            }

            if (worst == null) return;
            card.AlertPending = worst.Precedence;
            card.AlertText = FrontAlertState.Prosign(worst.Precedence) + " " + worst.Number + " · " + worst.Rule.Name;
        }

        private static void BindStatus(MonitorCard card, FrontSector s, SectorIntegrityState integrity)
        {
            SectorIntegrity si = integrity != null ? integrity.Of(s) : null;
            card.Status = si != null ? si.Status : s.Status;
            card.Fallen = s.Fallen;
            card.StatusLabel = si != null ? integrity.Label(si.Status) : string.Empty;
            card.Integrity = si != null ? Math.Max(0, Math.Min(1, si.Index)) : s.Integrity;
            card.IntegrityText = s.Fallen ? "SECTOR CAÍDO" : si != null ? "INTEGRIDAD " + SectorIntegrityState.IndexPercent(si.Index) : "SOLIDEZ " + PerimeterState.Percent(s.Solidity);
        }

        private static void BindThreat(MonitorCard card, FrontSector s, ThreatState threat, FireSupportState fires, DayPhase phase)
        {
            if (s.Fallen)
            {
                card.Threat = ThreatBand.Low;
                card.ThreatLabel = "SIN GUARNICIÓN";
                card.ThreatText = string.Empty;
                return;
            }

            // Previsión con el hostigamiento de la central de fuegos, igual que el tirador de contactos del perímetro.
            double perHour = threat != null ? threat.ContactsPerHour(s, phase, fires != null ? fires.ContactFactor(s) : 1) : 0;
            card.Threat = threat != null ? threat.BandOf(s, perHour) : ThreatBand.Low;
            card.ThreatLabel = "AMENAZA " + BandName(threat, card.Threat);
            var sb = new StringBuilder();
            sb.Append(perHour.ToString("0.00", CultureInfo.InvariantCulture)).Append(" CONTACTOS/H ").Append(PhaseText(phase));
            bool peak, horde;
            string mark = ThreatPanel.SectorMark(threat, s, out peak, out horde);
            if (mark.Length > 0) sb.Append(" · ").Append(mark);
            SectorFires f = fires != null ? fires.Of(s) : null;
            if (f != null && f.Level != PressureLevel.Normal) sb.Append(" · PRESIÓN ").Append(FireSupportState.Label(f.Level));
            card.ThreatText = sb.ToString();
        }

        private static void BindCalibers(MonitorCard card, SectorEndurance e, EnduranceState state)
        {
            List<MonitorCaliberBar> bars = card.CaliberList;
            int n = 0;
            if (e != null && e.Tracked && !e.Front.Fallen)
            {
                for (int i = 0; i < e.Lines.Length; i++)
                {
                    EnduranceLine l = e.Lines[i];
                    if (!l.InUse) continue;
                    if (bars.Count <= n) bars.Add(new MonitorCaliberBar());
                    MonitorCaliberBar b = bars[n++];
                    b.Id = l.Definition.Id;
                    b.Name = EnduranceState.CaliberText(l.Definition);
                    b.Main = l.Main;
                    b.Limiting = e.Limiting == l;
                    b.Level = state.LevelFor(l.Hours);
                    b.Fill = Fraction(l.OnSiteHours);
                    b.InboundFill = Math.Max(b.Fill, Fraction(l.Hours));
                    b.HoursText = double.IsInfinity(l.Hours) ? "SIN CONSUMO" : EnduranceState.Duration(l.Hours);
                    double site = l.OnHand + l.Depot;
                    b.StockText = EnduranceState.Rounds(site) + " " + EnduranceState.RoundsWord(l.Definition, site) + " · " + l.Squads + (l.Squads == 1 ? " ESCUADRA" : " ESCUADRAS");
                    b.InboundText = l.InboundLots > 0 && l.FirstEta >= 0
                        ? "+" + EnduranceState.Rounds(l.Inbound) + " · " + EnduranceState.CarrierText(l) + " EN " + EnduranceState.Duration(l.FirstEta / 60)
                        : string.Empty;
                }
            }

            while (bars.Count > n) bars.RemoveAt(bars.Count - 1);
            if (e == null || !e.Tracked || e.Front.Fallen)
            {
                card.Endurance = EnduranceLevel.Sustained;
                card.EnduranceText = string.Empty;
                return;
            }

            card.Endurance = e.Level;
            card.EnduranceText = "TRC " + EnduranceState.Duration(e.Hours) + " · " + state.Label(e.Level);
        }

        private static void BindSquads(MonitorCard card, FrontSector s, FatigueState fatigue, MoraleState morale)
        {
            List<MonitorSquadChip> chips = card.SquadList;
            int n = 0, tired = 0, scarce = 0, dry = 0, resting = 0;
            for (int i = 0; i < s.Squads.Count; i++)
            {
                Squad q = s.Squads[i];
                if (q.Status == SquadStatus.Withdrawing) continue;
                if (chips.Count <= n) chips.Add(new MonitorSquadChip());
                MonitorSquadChip c = chips[n++];
                c.Id = q.Id;
                c.Callsign = q.Callsign;
                c.Status = q.Status;
                c.Ammo = q.Ammo;
                c.Fatigue = q.FatigueLevel;
                c.Manning = q.Definition.Men > 0 ? (double)q.Present / q.Definition.Men : 0;
                c.Text = q.Callsign + " · " + q.Present + "/" + q.Definition.Men;
                var d = new StringBuilder(StatusText(q.Status));
                if (fatigue != null && q.FatigueLevel >= FatigueLevel.Tired) d.Append(" · ").Append(fatigue.LevelName(q)).Append(' ').Append(FatigueState.Points(q.Fatigue));
                if (q.Ammo != AmmoStatus.Normal) d.Append(" · ").Append(AmmunitionLabel(q.Ammo));
                if (morale != null && q.MoraleLevel != Data.Definitions.MoraleLevel.Steady) d.Append(" · MORAL ").Append(morale.LevelName(q.MoraleLevel)).Append(' ').Append(MoraleState.Points(q.Morale));
                c.Detail = d.ToString();
                c.Alert = q.Ammo == AmmoStatus.Dry || q.FatigueLevel >= FatigueLevel.Exhausted || c.Manning < 0.5;
                if (q.Status == SquadStatus.Resting) resting++;
                if (q.FatigueLevel >= FatigueLevel.Tired) tired++;
                if (q.Ammo == AmmoStatus.Scarce) scarce++;
                else if (q.Ammo == AmmoStatus.Dry) dry++;
            }

            while (chips.Count > n) chips.RemoveAt(chips.Count - 1);
            var sb = new StringBuilder();
            sb.Append(n).Append('/').Append(s.Definition.GarrisonSlots).Append(" ESCUADRAS · ").Append(s.Manned).Append(" DE ").Append(s.Establishment).Append(" HOMBRES EN POSICIÓN");
            if (resting > 0) sb.Append(" · ").Append(resting).Append(" EN DESCANSO");
            if (tired > 0) sb.Append(" · ").Append(tired).Append(tired == 1 ? " CANSADA O PEOR" : " CANSADAS O PEOR");
            if (dry > 0) sb.Append(" · ").Append(dry).Append(" SIN MUNICIÓN");
            if (scarce > 0) sb.Append(" · ").Append(scarce).Append(" CON MUNICIÓN ESCASA");
            card.SquadsText = s.Fallen ? "SIN GUARNICIÓN EN EL SECTOR" : sb.ToString();
            card.MoraleText = string.Empty;
            card.MoraleLevel = 2;
            double avg = morale != null && !s.Fallen ? morale.SectorMorale(s) : -1;
            if (avg < 0) return;
            Squad low = morale.Lowest(s);
            SectorMess mess = morale.MessOf(s);
            var m = new StringBuilder("MORAL MEDIA ");
            m.Append(MoraleState.Points(avg)).Append(' ').Append(morale.LevelName(morale.Catalog.MoraleLevelFor(avg, Data.Definitions.MoraleLevel.Steady)));
            if (low != null)
            {
                card.MoraleLevel = (int)low.MoraleLevel;
                m.Append(" · MÁS BAJA ").Append(low.Callsign).Append(' ').Append(morale.LevelName(low.MoraleLevel)).Append(' ').Append(MoraleState.Points(low.Morale));
            }

            if (mess != null && mess.Ordered) m.Append(" · RANCHO CALIENTE");
            card.MoraleText = m.ToString();
        }

        private static void BindHold(MonitorCard card, SectorHold h, StrategicState state)
        {
            if (h == null || h.Front.Fallen)
            {
                card.HoldText = string.Empty;
                return;
            }

            HoldGradeDefinition g = state.Def(h.Grade);
            card.HoldText = (g != null ? g.Name : h.Grade.ToString().ToUpperInvariant()) + " " + StrategicState.Percent(h.Factor);
        }

        private static void BindResupply(GameManager game, MonitorCard card, FrontSector s, bool road, bool air)
        {
            card.CanRoad = road && !s.Fallen;
            card.CanAir = air && !s.Fallen;
            List<ResupplyLine> plan = card.CanRoad ? UrgentResupply.Plan(game.Context, s.Sector) : new List<ResupplyLine>();
            card.RoadPallets = UrgentResupply.Pallets(plan);
            int ready = UrgentResupply.Available(plan);
            card.RoadText = "CONVOY URGENTE · " + (card.RoadPallets == 0 ? "CUBIERTO" : UrgentResupply.PalletsText(card.RoadPallets));
            card.RoadPlan = card.RoadPallets == 0
                ? "MUNICIÓN PARA " + UrgentResupply.TargetHours.ToString("0", CultureInfo.InvariantCulture) + " H DE GASTO CON LO QUE VA EN CAMINO"
                : UrgentResupply.PlanText(game.Context.Services.Get<ConvoyState>().Catalog, plan) + " · " + ready + " EN EL MUELLE";
            card.AirText = "PUENTE AÉREO · " + (s.Sector.Landing != LandingZone.None ? "TOMA" : "LANZAMIENTO");
            card.InboundText = string.Empty;
            double eta = double.PositiveInfinity;
            SectorEndurance e;
            EnduranceState endurance;
            if (game.Context.Services.TryGet(out endurance) && (e = endurance.Of(s)) != null)
            {
                for (int i = 0; i < e.Lines.Length; i++)
                {
                    EnduranceLine l = e.Lines[i];
                    if (l.InboundLots == 0 || l.FirstEta < 0 || l.FirstEta >= eta) continue;
                    eta = l.FirstEta;
                    card.InboundText = "EN CAMINO: " + EnduranceState.CarrierText(l) + ", " + EnduranceState.Duration(l.FirstEta / 60);
                }
            }
        }

        private void BindOrder(MonitorCard card)
        {
            UrgentResupplyCommand cmd;
            if (!_orders.TryGetValue(card.Id, out cmd))
            {
                card.OrderText = string.Empty;
                return;
            }

            if (cmd.Result == ResupplyResult.Pending)
            {
                card.OrderText = "ORDEN CURSADA: " + UrgentResupply.MeansText(cmd.Means);
                return;
            }

            card.OrderText = cmd.Result == ResupplyResult.Done
                ? "ÚLTIMA ORDEN: " + cmd.Detail
                : "ÚLTIMA ORDEN " + UrgentResupply.MeansText(cmd.Means) + ": " + UrgentResupply.Label(cmd.Result) + (cmd.Detail.Length > 0 ? " · " + cmd.Detail : string.Empty);
        }

        private static double Urgency(MonitorCard card, SectorEndurance e)
        {
            if (card.Fallen) return -1;
            double u = (int)card.Status * 10 + (int)card.Threat * 4;
            if (e != null && e.Tracked) u += (int)e.Level * 8 + (double.IsInfinity(e.Hours) ? 0 : Math.Max(0, BarHours - e.Hours) / BarHours * 6);
            for (int i = 0; i < card.Squads.Count; i++) if (card.Squads[i].Alert) u += 3;
            return u;
        }

        private static bool AnyDry(MonitorCard card)
        {
            for (int i = 0; i < card.Squads.Count; i++) if (card.Squads[i].Ammo == AmmoStatus.Dry && card.Squads[i].Status == SquadStatus.Posted) return true;
            return false;
        }

        private static double Fraction(double hours)
        {
            if (double.IsNaN(hours)) return 0;
            if (double.IsPositiveInfinity(hours)) return 1;
            return Math.Max(0, Math.Min(1, hours / BarHours));
        }

        private static string BandName(ThreatState threat, ThreatBand band)
        {
            ThreatBandDefinition d = threat != null ? threat.Catalog.BandOf(band) : null;
            return d != null ? d.Name : band.ToString().ToUpperInvariant();
        }

        private static string PhaseText(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Night: return "DE NOCHE";
                case DayPhase.Dawn: return "AL ALBA";
                case DayPhase.Dusk: return "AL ANOCHECER";
                default: return "DE DÍA";
            }
        }

        private static string StatusText(SquadStatus status)
        {
            switch (status)
            {
                case SquadStatus.Forming: return "EN INSTRUCCIÓN";
                case SquadStatus.Moving: return "EN MARCHA";
                case SquadStatus.Posted: return "EN POSICIÓN";
                case SquadStatus.Assaulting: return "EN ASALTO";
                case SquadStatus.Resting: return "EN DESCANSO";
                default: return "EN REPLIEGUE";
            }
        }

        private static string AmmunitionLabel(AmmoStatus ammo) => ammo == AmmoStatus.Dry ? "SIN MUNICIÓN" : ammo == AmmoStatus.Scarce ? "MUNICIÓN ESCASA" : "MUNICIÓN NORMAL";
    }
}
