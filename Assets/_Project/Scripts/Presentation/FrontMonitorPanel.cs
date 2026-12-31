using System;
using System.Collections.Generic;
using System.Globalization;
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
using Retaguardia.Core.Text;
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
        private readonly Dictionary<MonitorCard, int> _index = new Dictionary<MonitorCard, int>();
        private readonly Comparison<MonitorCard> _byUrgency;
        private readonly List<ResupplyLine> _plan = new List<ResupplyLine>();
        private readonly TextComposer _text = new TextComposer(256);
        private string _shapeText;
        private string _shapeLast;

        public FrontMonitorPanel()
        {
            // Orden estable: a igual urgencia, el del anillo.
            _byUrgency = (a, b) => b.Urgency != a.Urgency ? b.Urgency.CompareTo(a.Urgency) : _index[a].CompareTo(_index[b]);
        }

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

        /// <summary>Forma de las tarjetas para la vista; se guarda hasta el siguiente refresco u ordenación (0.0.87).</summary>
        public string Shape()
        {
            if (_shapeText != null) return _shapeText;
            TextComposer t = _text.Begin();
            for (int i = 0; i < _ordered.Count; i++)
            {
                MonitorCard c = _ordered[i];
                t.Add(c.Id).Add(':').Add(c.Calibers.Count).Add('/').Add(c.Squads.Count).Add(';');
            }

            // La misma cadena mientras la forma no cambia (0.0.87).
            return _shapeText = _shapeLast = t.Text(_shapeLast);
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

            // 0.0.87: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                FrontSector s = state.Sectors[i];
                MonitorCard card = _cards[i];
                card.Id = s.Sector.Id;
                card.Callsign = s.Callsign;
                card.Title = t.Begin().Add(s.Callsign).Add(" · ").AddUpperInvariant(s.Sector.Name).Text(card.Title);
                card.Selected = s.Sector.Id == selectedId;
                BindStatus(t, card, s, integrity);
                BindThreat(t, card, s, threat, fires, phase);
                SectorEndurance e = endurance != null ? endurance.Of(s) : null;
                BindCalibers(t, card, e, endurance);
                BindSquads(t, card, s, fatigue, morale);
                BindHold(t, card, strategic != null ? strategic.Of(s) : null, strategic);
                BindResupply(t, game, card, s, road, air);
                BindOrder(t, card);
                BindAlert(t, card, s, alerts);
                BindEvacuation(t, card, s, evacuation);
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

            t.Begin().Add(state.Sectors.Count).Add(" SECTORES · ").Add(held).Add(held == 1 ? " SOSTENIDO" : " SOSTENIDOS");
            if (fallen > 0) t.Add(" · ").Add(fallen).Add(fallen == 1 ? " CAÍDO" : " CAÍDOS");
            t.Add(" · ").Add(Alerts).Add(" EN ALERTA");
            if (least != null && !double.IsInfinity(leastHours)) EnduranceState.AddDuration(t.Add(" · TRC MÍNIMO ").Add(least.Callsign).Add(' '), leastHours);
            if (hottest != null) AddBandName(t.Add(" · AMENAZA MÁXIMA ").Add(hottest.Callsign).Add(" ("), threat, hottest.Threat).Add(')');
            HeaderText = t.Text(HeaderText);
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
                _index.Clear();
                for (int i = 0; i < _cards.Count; i++) _index[_cards[i]] = i;
                _ordered.Sort(_byUrgency);
            }
        }

        private static void BindEvacuation(TextComposer t, MonitorCard card, FrontSector s, EvacuationState evacuation)
        {
            EvacuationOperation op = evacuation == null || s.Fallen ? null : evacuation.OperationIn(s);
            if (op == null)
            {
                card.EvacuationText = evacuation != null && s.Fallen && evacuation.IsCeded(s) ? "CEDIDO" : string.Empty;
                return;
            }

            t.Begin().Add("EVACUANDO · ").Add(op.Plan.Short);
            if (op.LiftingDepot) t.Add(' ').Add(Math.Round(op.Progress * 100), "0").Add(" %");
            if (op.Plan.Withdraw != EvacuationScope.None && op.Squads > 0) t.Add(" · ").Add(op.Squads).Add(" FUERA");
            card.EvacuationText = t.Text(card.EvacuationText);
        }

        private static void BindAlert(TextComposer t, MonitorCard card, FrontSector s, FrontAlertState alerts)
        {
            card.AlertPending = Precedence.Routine;
            if (alerts == null)
            {
                card.AlertText = string.Empty;
                return;
            }

            FrontAlert worst = null;
            for (int i = 0; i < alerts.Alerts.Count; i++)
            {
                FrontAlert a = alerts.Alerts[i];
                if (a.Front != s || a.Acknowledged) continue;
                if (worst == null || a.Precedence > worst.Precedence) worst = a;
            }

            if (worst == null)
            {
                card.AlertText = string.Empty;
                return;
            }

            card.AlertPending = worst.Precedence;
            card.AlertText = t.Begin().Add(worst.Precedence.ToProsign()).Add(' ').Add(worst.Number).Add(" · ").Add(worst.Rule.Name).Text(card.AlertText);
        }

        private static void BindStatus(TextComposer t, MonitorCard card, FrontSector s, SectorIntegrityState integrity)
        {
            SectorIntegrity si = integrity != null ? integrity.Of(s) : null;
            card.Status = si != null ? si.Status : s.Status;
            card.Fallen = s.Fallen;
            card.StatusLabel = si != null ? integrity.Label(si.Status) : string.Empty;
            card.Integrity = si != null ? Math.Max(0, Math.Min(1, si.Index)) : s.Integrity;
            card.IntegrityText = s.Fallen ? "SECTOR CAÍDO"
                : si != null ? SectorIntegrityState.AddIndexPercent(t.Begin().Add("INTEGRIDAD "), si.Index).Text(card.IntegrityText)
                : PerimeterState.AddPercent(t.Begin().Add("SOLIDEZ "), s.Solidity).Text(card.IntegrityText);
        }

        private static void BindThreat(TextComposer t, MonitorCard card, FrontSector s, ThreatState threat, FireSupportState fires, DayPhase phase)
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
            card.ThreatLabel = AddBandName(t.Begin().Add("AMENAZA "), threat, card.Threat).Text(card.ThreatLabel);
            t.Begin().Add(perHour, "0.00").Add(" CONTACTOS/H ").Add(PhaseText(phase));
            bool peak, horde;
            int mark = t.Add(" · ").Length;
            ThreatPanel.AddSectorMark(t, threat, s, out peak, out horde);
            if (t.Length == mark) t.Truncate(mark - 3); // sin marca, sin su separador
            SectorFires f = fires != null ? fires.Of(s) : null;
            if (f != null && f.Level != PressureLevel.Normal) t.Add(" · PRESIÓN ").Add(FireSupportState.Label(f.Level));
            card.ThreatText = t.Text(card.ThreatText);
        }

        private static void BindCalibers(TextComposer t, MonitorCard card, SectorEndurance e, EnduranceState state)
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
                    b.Name = EnduranceState.AddCaliberText(t.Begin(), l.Definition).Text(b.Name);
                    b.Main = l.Main;
                    b.Limiting = e.Limiting == l;
                    b.Level = state.LevelFor(l.Hours);
                    b.Fill = Fraction(l.OnSiteHours);
                    b.InboundFill = Math.Max(b.Fill, Fraction(l.Hours));
                    b.HoursText = double.IsInfinity(l.Hours) ? "SIN CONSUMO" : EnduranceState.AddDuration(t.Begin(), l.Hours).Text(b.HoursText);
                    double site = l.OnHand + l.Depot;
                    EnduranceState.AddRoundsWord(EnduranceState.AddRounds(t.Begin(), site).Add(' '), l.Definition, site).Add(" · ").Add(l.Squads).Add(l.Squads == 1 ? " ESCUADRA" : " ESCUADRAS");
                    b.StockText = t.Text(b.StockText);
                    if (l.InboundLots > 0 && l.FirstEta >= 0)
                    {
                        EnduranceState.AddCarrierText(EnduranceState.AddRounds(t.Begin().Add('+'), l.Inbound).Add(" · "), l).Add(" EN ");
                        b.InboundText = EnduranceState.AddDuration(t, l.FirstEta / 60).Text(b.InboundText);
                    }
                    else
                    {
                        b.InboundText = string.Empty;
                    }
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
            card.EnduranceText = EnduranceState.AddDuration(t.Begin().Add("TRC "), e.Hours).Add(" · ").Add(state.Label(e.Level)).Text(card.EnduranceText);
        }

        private static void BindSquads(TextComposer t, MonitorCard card, FrontSector s, FatigueState fatigue, MoraleState morale)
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
                c.Text = t.Begin().Add(q.Callsign).Add(" · ").Add(q.Present).Add('/').Add(q.Definition.Men).Text(c.Text);
                t.Begin().Add(StatusText(q.Status));
                if (fatigue != null && q.FatigueLevel >= FatigueLevel.Tired) FatigueState.AddPoints(t.Add(" · ").Add(fatigue.LevelName(q)).Add(' '), q.Fatigue);
                if (q.Ammo != AmmoStatus.Normal) t.Add(" · ").Add(AmmunitionLabel(q.Ammo));
                if (morale != null && q.MoraleLevel != Data.Definitions.MoraleLevel.Steady) MoraleState.AddPoints(t.Add(" · MORAL ").Add(morale.LevelName(q.MoraleLevel)).Add(' '), q.Morale);
                c.Detail = t.Text(c.Detail);
                c.Alert = q.Ammo == AmmoStatus.Dry || q.FatigueLevel >= FatigueLevel.Exhausted || c.Manning < 0.5;
                if (q.Status == SquadStatus.Resting) resting++;
                if (q.FatigueLevel >= FatigueLevel.Tired) tired++;
                if (q.Ammo == AmmoStatus.Scarce) scarce++;
                else if (q.Ammo == AmmoStatus.Dry) dry++;
            }

            while (chips.Count > n) chips.RemoveAt(chips.Count - 1);
            if (s.Fallen)
            {
                card.SquadsText = "SIN GUARNICIÓN EN EL SECTOR";
            }
            else
            {
                t.Begin().Add(n).Add('/').Add(s.Definition.GarrisonSlots).Add(" ESCUADRAS · ").Add(s.Manned).Add(" DE ").Add(s.Establishment).Add(" HOMBRES EN POSICIÓN");
                if (resting > 0) t.Add(" · ").Add(resting).Add(" EN DESCANSO");
                if (tired > 0) t.Add(" · ").Add(tired).Add(tired == 1 ? " CANSADA O PEOR" : " CANSADAS O PEOR");
                if (dry > 0) t.Add(" · ").Add(dry).Add(" SIN MUNICIÓN");
                if (scarce > 0) t.Add(" · ").Add(scarce).Add(" CON MUNICIÓN ESCASA");
                card.SquadsText = t.Text(card.SquadsText);
            }

            card.MoraleLevel = 2;
            double avg = morale != null && !s.Fallen ? morale.SectorMorale(s) : -1;
            if (avg < 0)
            {
                card.MoraleText = string.Empty;
                return;
            }

            Squad low = morale.Lowest(s);
            SectorMess mess = morale.MessOf(s);
            MoraleState.AddPoints(t.Begin().Add("MORAL MEDIA "), avg).Add(' ').Add(morale.LevelName(morale.Catalog.MoraleLevelFor(avg, Data.Definitions.MoraleLevel.Steady)));
            if (low != null)
            {
                card.MoraleLevel = (int)low.MoraleLevel;
                MoraleState.AddPoints(t.Add(" · MÁS BAJA ").Add(low.Callsign).Add(' ').Add(morale.LevelName(low.MoraleLevel)).Add(' '), low.Morale);
            }

            if (mess != null && mess.Ordered) t.Add(" · RANCHO CALIENTE");
            card.MoraleText = t.Text(card.MoraleText);
        }

        private static void BindHold(TextComposer t, MonitorCard card, SectorHold h, StrategicState state)
        {
            if (h == null || h.Front.Fallen)
            {
                card.HoldText = string.Empty;
                return;
            }

            HoldGradeDefinition g = state.Def(h.Grade);
            if (g != null) t.Begin().Add(g.Name);
            else t.Begin().AddUpperInvariant(h.Grade.ToString());
            card.HoldText = StrategicState.AddPercent(t.Add(' '), h.Factor).Text(card.HoldText);
        }

        private void BindResupply(TextComposer t, GameManager game, MonitorCard card, FrontSector s, bool road, bool air)
        {
            card.CanRoad = road && !s.Fallen;
            card.CanAir = air && !s.Fallen;
            List<ResupplyLine> plan = _plan;
            if (card.CanRoad) UrgentResupply.Plan(game.Context, s.Sector, plan);
            else plan.Clear();
            card.RoadPallets = UrgentResupply.Pallets(plan);
            int ready = UrgentResupply.Available(plan);
            card.RoadText = card.RoadPallets == 0
                ? "CONVOY URGENTE · CUBIERTO"
                : UrgentResupply.AddPalletsText(t.Begin().Add("CONVOY URGENTE · "), card.RoadPallets).Text(card.RoadText);
            card.RoadPlan = card.RoadPallets == 0
                ? Covered
                : UrgentResupply.AddPlanText(t.Begin(), game.Context.Services.Get<ConvoyState>().Catalog, plan).Add(" · ").Add(ready).Add(" EN EL MUELLE").Text(card.RoadPlan);
            card.AirText = s.Sector.Landing != LandingZone.None ? "PUENTE AÉREO · TOMA" : "PUENTE AÉREO · LANZAMIENTO";
            EnduranceLine first = null;
            SectorEndurance e;
            EnduranceState endurance;
            if (game.Context.Services.TryGet(out endurance) && (e = endurance.Of(s)) != null)
            {
                double eta = double.PositiveInfinity;
                for (int i = 0; i < e.Lines.Length; i++)
                {
                    EnduranceLine l = e.Lines[i];
                    if (l.InboundLots == 0 || l.FirstEta < 0 || l.FirstEta >= eta) continue;
                    eta = l.FirstEta;
                    first = l;
                }
            }

            card.InboundText = first == null
                ? string.Empty
                : EnduranceState.AddDuration(EnduranceState.AddCarrierText(t.Begin().Add("EN CAMINO: "), first).Add(", "), first.FirstEta / 60).Text(card.InboundText);
        }

        /// <summary>"MUNICIÓN PARA 72 H DE GASTO CON LO QUE VA EN CAMINO": no cambia (0.0.87).</summary>
        private static readonly string Covered = "MUNICIÓN PARA " + UrgentResupply.TargetHours.ToString("0", CultureInfo.InvariantCulture) + " H DE GASTO CON LO QUE VA EN CAMINO";

        private void BindOrder(TextComposer t, MonitorCard card)
        {
            UrgentResupplyCommand cmd;
            if (!_orders.TryGetValue(card.Id, out cmd))
            {
                card.OrderText = string.Empty;
                return;
            }

            if (cmd.Result == ResupplyResult.Pending)
            {
                card.OrderText = t.Begin().Add("ORDEN CURSADA: ").Add(UrgentResupply.MeansText(cmd.Means)).Text(card.OrderText);
                return;
            }

            if (cmd.Result == ResupplyResult.Done)
            {
                t.Begin().Add("ÚLTIMA ORDEN: ").Add(cmd.Detail);
            }
            else
            {
                t.Begin().Add("ÚLTIMA ORDEN ").Add(UrgentResupply.MeansText(cmd.Means)).Add(": ").Add(UrgentResupply.Label(cmd.Result));
                if (cmd.Detail.Length > 0) t.Add(" · ").Add(cmd.Detail);
            }

            card.OrderText = t.Text(card.OrderText);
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

        private static TextComposer AddBandName(TextComposer into, ThreatState threat, ThreatBand band)
        {
            ThreatBandDefinition d = threat != null ? threat.Catalog.BandOf(band) : null;
            return d != null ? into.Add(d.Name) : into.AddUpperInvariant(band.ToString());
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
