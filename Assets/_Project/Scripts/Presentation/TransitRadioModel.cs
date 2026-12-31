using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de unidad en tránsito del panel RED DE TRÁNSITO: lo que sabe el mando por sus partes.</summary>
    public sealed class TransitUnitRow
    {
        public string Key { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        public TransitUnitKind Kind { get; internal set; }

        public TransitContact Contact { get; internal set; }

        /// <summary>"EN CONTACTO · SEÑAL 74 %" / "SIN CONTACTO DESDE LAS 0814 (22 MIN) · 3 PARTES RETENIDOS".</summary>
        public string ContactText { get; internal set; } = string.Empty;

        /// <summary>"ÚLTIMO PARTE 0814 (HACE 12 MIN): PASO POR DIN. ETA 0832".</summary>
        public string LastText { get; internal set; } = string.Empty;

        /// <summary>"POSICIÓN CONOCIDA: NACIONAL N-1 (SIN NOVEDAD) · DESTINO PN".</summary>
        public string KnownText { get; internal set; } = string.Empty;

        /// <summary>"ETA 0832 · +20 MIN SOBRE LO PREVISTO".</summary>
        public string EtaText { get; internal set; } = string.Empty;

        /// <summary>Minutos desde el último parte cursado.</summary>
        public long Age { get; internal set; }

        public bool Delayed { get; internal set; }

        /// <summary>Alarma por falta de noticias: 0 ninguna, 1 prioritaria, 2 inmediata.</summary>
        public int NoNews { get; internal set; }

        public bool Warned { get; internal set; }

        public bool CanRequest { get; internal set; }

        public string RequestBlock { get; internal set; } = string.Empty;
    }

    /// <summary>Línea del tráfico de la red: "0814 ← CONVOY-3 · PASO: PASO POR DIN. ETA 0832".</summary>
    public sealed class TransitTrafficRow
    {
        public int Number { get; internal set; }

        public string Text { get; internal set; } = string.Empty;

        public Precedence Precedence { get; internal set; }

        public bool Outbound { get; internal set; }

        public bool Deferred { get; internal set; }

        public TransitReportKind Kind { get; internal set; }
    }

    /// <summary>Fila de repetidor de campaña del panel RED DE TRÁNSITO.</summary>
    public sealed class TransitRelayRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"EN SERVICIO · 1 CAÍDA" / "INSTALACIÓN EN CURSO · RESTAN 4 H 20 MIN" / "SIN INSTALAR".</summary>
        public string StateText { get; internal set; } = string.Empty;

        /// <summary>"ALCANCE 20 KM · CUBRE ACCESO AL AERÓDROMO, CAMINO DE LAS SALINAS".</summary>
        public string RangeText { get; internal set; } = string.Empty;

        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"COBERTURA CON EL REPETIDOR 91 % (+6 %) · INSTALACIÓN 8 H · REPARACIÓN 4 H".</summary>
        public string GainText { get; internal set; } = string.Empty;

        public double Gain { get; internal set; }

        public double Progress { get; internal set; }

        public bool Installed { get; internal set; }

        public bool Down { get; internal set; }

        public bool Working { get; internal set; }

        public bool CanInstall { get; internal set; }

        public string InstallBlock { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel RED DE TRÁNSITO de la pestaña LOGÍSTICA (0.0.39): estado del enlace con cada convoy y
    /// equipo de recuperación en ruta, lo último que se sabe de ellos, retrasos y alarmas por falta
    /// de noticias, tráfico de la red, cola y operadores, cobertura y huecos, cadencia de los partes
    /// de posición y repetidores de campaña con su ganancia de cobertura.
    /// </summary>
    public sealed class TransitRadioModel
    {
        /// <summary>Líneas de tráfico que muestra el panel.</summary>
        public const int TrafficLines = 14;

        private readonly List<TransitUnitRow> _units = new List<TransitUnitRow>();
        private readonly List<TransitTrafficRow> _traffic = new List<TransitTrafficRow>();
        private readonly List<TransitRelayRow> _relays = new List<TransitRelayRow>();
        private readonly Dictionary<string, double> _gain = new Dictionary<string, double>();
        private readonly Dictionary<string, double> _with = new Dictionary<string, double>();
        private string _gainKey = string.Empty;
        private string _shape = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        public bool Alert { get; private set; }

        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"OPERADORES 1 · COLA 3 PARTES (5 MIN DE EMISIÓN) · LATENCIA MEDIA 1.4 MIN · 11 DE 13 EMPLAZAMIENTOS OPERATIVOS".</summary>
        public string NetText { get; private set; } = string.Empty;

        /// <summary>"COBERTURA DE LA RED 84 % · ALCANCE +20 %".</summary>
        public string CoverageText { get; private set; } = string.Empty;

        public double Coverage { get; private set; }

        public string GapsText { get; private set; } = string.Empty;

        public int Cadence { get; private set; }

        /// <summary>"PARTE DE POSICIÓN CADA 30 MIN".</summary>
        public string CadenceText { get; private set; } = string.Empty;

        public string WarningText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<TransitUnitRow> Units => _units;

        public IReadOnlyList<TransitTrafficRow> Traffic => _traffic;

        public IReadOnlyList<TransitRelayRow> Relays => _relays;

        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            TransitRadioState state;
            RouteNetworkState network;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out network) || !state.HasCatalog || !network.HasNetwork)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = TransitRadio.IsUnlocked(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.81): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            long now = state.Minute;
            int contact = 0, weak = 0, lost = 0;
            for (int i = 0; i < state.Tracks.Count; i++)
            {
                switch (state.Tracks[i].Contact)
                {
                    case TransitContact.Contact: contact++; break;
                    case TransitContact.Weak: weak++; break;
                    default: lost++; break;
                }
            }

            int noNews = state.NoNewsCount;
            int down = state.RelaysDown;
            var sb = new StringBuilder("RED DE TRÁNSITO: ");
            if (state.Tracks.Count == 0) sb.Append("SIN UNIDADES EN RUTA");
            else
            {
                sb.Append(state.Tracks.Count).Append(state.Tracks.Count == 1 ? " UNIDAD EN RUTA" : " UNIDADES EN RUTA").Append(" · EN CONTACTO ").Append(contact);
                if (weak > 0) sb.Append(" · SEÑAL DÉBIL ").Append(weak);
                if (lost > 0) sb.Append(" · SIN CONTACTO ").Append(lost);
            }

            if (noNews > 0) sb.Append(" · ").Append(noNews).Append(noNews == 1 ? " SIN NOTICIAS" : " SIN NOTICIAS");
            if (down > 0) sb.Append(" · ").Append(down).Append(down == 1 ? " REPETIDOR CAÍDO" : " REPETIDORES CAÍDOS");
            StatusText = sb.ToString();
            Alert = noNews > 0 || down > 0;

            int operators = TransitRadio.Operators(context);
            int sites = state.Sites.Count;
            int relays = 0;
            for (int i = 0; i < sites; i++) if (state.Sites[i].Definition.Relay) relays++;
            int installable = sites - relays + state.RelaysInstalled;
            NetText = "OPERADORES " + operators + " · COLA " + state.Queue.Count + (state.Queue.Count == 1 ? " PARTE (" : " PARTES (") + Minutes(state.QueuedAirtime)
                + " DE EMISIÓN) · LATENCIA MEDIA " + state.MeanLatency.ToString("0.0", CultureInfo.InvariantCulture) + " MIN · " + state.OperationalSites + " DE "
                + installable + " EMPLAZAMIENTOS OPERATIVOS · SECCIONES DE TRANSMISIONES " + TransitRadio.Crews(context);

            double range = TransitRadio.RangeFactor(context);
            Coverage = state.Coverage;
            CoverageText = "COBERTURA DE LA RED " + TransitRadio.Percent(state.Coverage)
                + (Math.Abs(range - 1) > 1e-9 ? " · ALCANCE " + (range > 1 ? "+" : "−") + TransitRadio.Percent(Math.Abs(range - 1)) : string.Empty)
                + " · " + state.RelaysInstalled + " DE " + relays + " REPETIDORES INSTALADOS";
            GapsText = TransitRadio.GapsText(TransitRadio.Gaps(network, state.Sites, range), 4);
            Cadence = state.Cadence;
            CadenceText = "PARTE DE POSICIÓN CADA " + state.Cadence + " MIN";
            WarningText = "AVISO DE AMENAZA: LA UNIDAD AVISADA REDUCE UN " + TransitRadio.Percent(state.WarningReduction) + " LA PROBABILIDAD DE CONTACTO EN LA RUTA AVISADA";

            SummaryText = "EN CAMPAÑA: " + state.TotalReports + " PARTES · " + state.TotalDeferred + " DIFERIDOS · " + state.TotalWarnings
                + (state.TotalWarnings == 1 ? " AVISO DE AMENAZA · " : " AVISOS DE AMENAZA · ") + state.TotalNoNews + (state.TotalNoNews == 1 ? " ALARMA SIN NOTICIAS · " : " ALARMAS SIN NOTICIAS · ")
                + state.TotalRequests + (state.TotalRequests == 1 ? " PETICIÓN DE POSICIÓN · " : " PETICIONES DE POSICIÓN · ") + state.TotalDropped + " DESCARTADOS POR SATURACIÓN · "
                + state.TotalOutages + (state.TotalOutages == 1 ? " CAÍDA DE REPETIDOR" : " CAÍDAS DE REPETIDOR");

            BindUnits(context, state, network, now);
            BindTraffic(context, state);
            BindRelays(context, state, network, range);

            string shape = Shape(state);
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private static string Shape(TransitRadioState state)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < state.Tracks.Count; i++) sb.Append(state.Tracks[i].Key).Append(',');
            sb.Append('|').Append(Math.Min(TrafficLines, state.Traffic.Count)).Append('|').Append(state.Sites.Count);
            return sb.ToString();
        }

        private void BindUnits(SimulationContext context, TransitRadioState state, RouteNetworkState network, long now)
        {
            while (_units.Count < state.Tracks.Count) _units.Add(new TransitUnitRow());
            while (_units.Count > state.Tracks.Count) _units.RemoveAt(_units.Count - 1);
            for (int i = 0; i < state.Tracks.Count; i++)
            {
                TransitTrack t = state.Tracks[i];
                TransitUnitRow row = _units[i];
                row.Key = t.Key;
                row.Callsign = t.Callsign;
                row.Kind = t.Kind;
                row.Contact = t.Contact;
                row.NoNews = t.NoNews;
                row.Warned = t.Warned.Count > 0;
                row.Age = t.KnownMinute >= 0 ? Math.Max(0, now - t.KnownMinute) : 0;
                if (t.Contact == TransitContact.Lost)
                {
                    long since = t.LostSince >= 0 ? now - t.LostSince : 0;
                    row.ContactText = "SIN CONTACTO" + (t.LostSince >= 0 ? " DESDE LAS " + TransitRadio.Clock(context, t.LostSince) + " (" + since + " MIN)" : string.Empty)
                        + (t.Pending.Count > 0 ? " · " + t.Pending.Count + (t.Pending.Count == 1 ? " PARTE RETENIDO" : " PARTES RETENIDOS") : string.Empty);
                }
                else
                {
                    row.ContactText = TransitContacts.Label(t.Contact) + " · SEÑAL " + TransitRadio.Percent(t.Signal)
                        + (t.Warned.Count > 0 ? " · AVISADO DE AMENAZA EN RUTA" : string.Empty);
                }

                row.LastText = t.KnownMinute >= 0
                    ? "ÚLTIMO PARTE " + TransitRadio.Clock(context, t.KnownMinute) + " (HACE " + row.Age + " MIN)" + (t.KnownText.Length > 0 ? ": " + t.KnownText : string.Empty)
                    : "SIN PARTES";
                string where;
                if (!t.KnownPosition) where = "DESCONOCIDA";
                else
                {
                    RouteEdgeState e = t.KnownRoute.Length > 0 ? network.Edge(t.KnownRoute) : null;
                    where = e != null ? e.Definition.Name : "EN " + TransitRadio.NearestNode(state.Catalog, new Logistics.Map.MapPoint(t.KnownX, t.KnownY));
                }

                row.KnownText = "POSICIÓN CONOCIDA: " + where + (t.KnownStatus.Length > 0 ? " (" + t.KnownStatus + ")" : string.Empty)
                    + (t.Destination.Length > 0 ? " · DESTINO " + t.Destination : string.Empty);
                long late = t.EtaReported >= 0 && t.EtaPlanned >= 0 ? t.EtaReported - t.EtaPlanned : 0;
                row.Delayed = late >= TransitRadioState.DelayMinutes;
                row.EtaText = t.KnownEta >= 0
                    ? "ETA " + TransitRadio.Clock(context, t.KnownEta) + (late > 0 ? " · +" + late + " MIN SOBRE LO PREVISTO" : string.Empty)
                    : string.Empty;
                string block = string.Empty;
                if (t.Requested) block = "PETICIÓN EN CURSO";
                row.RequestBlock = block;
                row.CanRequest = block.Length == 0;
            }
        }

        private void BindTraffic(SimulationContext context, TransitRadioState state)
        {
            int n = Math.Min(TrafficLines, state.Traffic.Count);
            while (_traffic.Count < n) _traffic.Add(new TransitTrafficRow());
            while (_traffic.Count > n) _traffic.RemoveAt(_traffic.Count - 1);
            for (int i = 0; i < n; i++)
            {
                TransitMessage m = state.Traffic[state.Traffic.Count - 1 - i];
                TransitTrafficRow row = _traffic[i];
                row.Number = m.Number;
                row.Precedence = m.Precedence;
                row.Outbound = m.Outbound;
                row.Deferred = m.Deferred;
                row.Kind = m.Kind;
                row.Text = TrafficLine(context, m);
            }
        }

        /// <summary>"0814 ← CONVOY-3 · PASO: PASO POR DIN. ETA 0832" (← parte recibido; → mensaje de RETAGUARDIA).</summary>
        public static string TrafficLine(SimulationContext context, TransitMessage m)
        {
            var sb = new StringBuilder(TransitRadio.Clock(context, m.Delivered >= 0 ? m.Delivered : m.Created)).Append(m.Outbound ? " → " : " ← ").Append(m.Unit)
                .Append(" · ").Append(TransitReportKinds.Label(m.Kind));
            if (m.Precedence >= Precedence.Immediate) sb.Append(" (INMEDIATO)");
            else if (m.Precedence == Precedence.Priority) sb.Append(" (PRIORITARIO)");
            sb.Append(": ").Append(m.Text);
            if (m.Deferred) sb.Append(" [REDACTADO A LAS ").Append(TransitRadio.Clock(context, m.Created)).Append(']');
            return sb.ToString();
        }

        private void BindRelays(SimulationContext context, TransitRadioState state, RouteNetworkState network, double range)
        {
            EconomyState economy;
            context.Services.TryGet(out economy);
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            UpdateGains(state, network, range);
            int count = 0;
            for (int i = 0; i < state.Sites.Count; i++) if (state.Sites[i].Definition.Relay) count++;
            while (_relays.Count < count) _relays.Add(new TransitRelayRow());
            while (_relays.Count > count) _relays.RemoveAt(_relays.Count - 1);
            int k = 0;
            for (int i = 0; i < state.Sites.Count; i++)
            {
                RadioSiteState s = state.Sites[i];
                if (!s.Definition.Relay) continue;
                TransitRelayRow row = _relays[k++];
                row.Id = s.Definition.Id;
                row.Name = s.Definition.Name;
                row.Installed = s.Installed;
                row.Down = s.Down;
                row.Working = s.Work != RelayWork.None;
                row.Progress = s.WorkFraction;
                string work = s.Work == RelayWork.Install ? "INSTALACIÓN" : "REPARACIÓN";
                if (s.Work != RelayWork.None)
                {
                    row.StateText = (s.Queue > 0 && !First(state, s) ? work + " EN COLA" : work + " EN CURSO") + " · RESTAN " + RouteNetworkSystem.Hours(Math.Max(0, s.WorkLeft) * 60)
                        + (s.Down ? " · FUERA DE SERVICIO" : string.Empty);
                }
                else if (s.Installed) row.StateText = "EN SERVICIO" + (s.Outages > 0 ? " · " + s.Outages + (s.Outages == 1 ? " CAÍDA" : " CAÍDAS") : string.Empty);
                else row.StateText = "SIN INSTALAR";

                List<RouteEdgeState> covered = TransitRadio.Covered(network, s.Definition, range);
                var names = new StringBuilder();
                for (int j = 0; j < covered.Count && j < 3; j++)
                {
                    if (j > 0) names.Append(", ");
                    names.Append(covered[j].Definition.Name);
                }

                if (covered.Count > 3) names.Append(" Y ").Append(covered.Count - 3).Append(covered.Count - 3 == 1 ? " RUTA MÁS" : " RUTAS MÁS");
                row.RangeText = "ALCANCE " + TransitRadio.Km(TransitRadio.Range(s.Definition, range, null)) + " KM" + (names.Length > 0 ? " · CUBRE " + names : string.Empty);
                row.CostText = economy != null ? s.Definition.Cost.Describe(economy.Catalog) : string.Empty;
                double with, gain;
                _with.TryGetValue(s.Definition.Id, out with);
                _gain.TryGetValue(s.Definition.Id, out gain);
                row.Gain = gain;
                row.GainText = (s.Operational ? "COBERTURA QUE APORTA +" + TransitRadio.Percent(gain) : "COBERTURA CON EL REPETIDOR " + TransitRadio.Percent(with) + " (+" + TransitRadio.Percent(gain) + ")")
                    + " · INSTALACIÓN " + RouteNetworkSystem.Hours(s.Definition.InstallHours * 60) + " · REPARACIÓN " + RouteNetworkSystem.Hours(s.Definition.RepairHours * 60);

                string block = string.Empty;
                if (s.Installed) block = "INSTALADO";
                else if (s.Work != RelayWork.None) block = "EN LA COLA DE TRABAJOS";
                else if (s.Definition.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(s.Definition.Unlock))) block = "EXIGE AUTORIZACIÓN";
                else if (economy == null) block = "SIN ECONOMÍA";
                else if (!economy.Base.CanAfford(s.Definition.Cost)) block = "FALTAN " + BuildDepotCommand.Missing(economy, s.Definition.Cost);
                row.InstallBlock = block;
                row.CanInstall = block.Length == 0;
            }
        }

        private static bool First(TransitRadioState state, RadioSiteState site)
        {
            for (int i = 0; i < state.Sites.Count; i++)
            {
                RadioSiteState s = state.Sites[i];
                if (s != site && s.Work != RelayWork.None && s.Queue < site.Queue) return false;
            }

            return true;
        }

        /// <summary>Cobertura con cada repetidor (sin él si está instalado): se recalcula solo si cambia la red.</summary>
        private void UpdateGains(TransitRadioState state, RouteNetworkState network, double range)
        {
            var key = new StringBuilder(range.ToString("R", CultureInfo.InvariantCulture));
            for (int i = 0; i < state.Sites.Count; i++) key.Append(state.Sites[i].Operational ? '1' : '0');
            for (int i = 0; i < network.Edges.Count; i++) key.Append(network.Edges[i].Opened ? '1' : '0');
            string k = key.ToString();
            if (k == _gainKey) return;
            _gainKey = k;
            _gain.Clear();
            _with.Clear();
            double current = TransitRadio.NetworkCoverage(network, state.Sites, range);
            for (int i = 0; i < state.Sites.Count; i++)
            {
                RadioSiteState s = state.Sites[i];
                if (!s.Definition.Relay) continue;
                if (s.Operational)
                {
                    // Aporte del repetidor en servicio: cobertura actual frente a la de sin él.
                    _with[s.Definition.Id] = current;
                    _gain[s.Definition.Id] = Math.Max(0, current - TransitRadio.CoverageWithout(network, state.Sites, range, s));
                }
                else
                {
                    double with = TransitRadio.CoverageWith(network, state.Sites, range, s);
                    _with[s.Definition.Id] = with;
                    _gain[s.Definition.Id] = Math.Max(0, with - current);
                }
            }
        }

        private static string Minutes(double minutes) => Math.Round(Math.Max(0, minutes)).ToString("0", CultureInfo.InvariantCulture) + " MIN";

        /// <summary>PEDIR POSICIÓN a la unidad de la fila.</summary>
        public static RequestPositionCommand Request(GameManager game, TransitUnitRow row)
        {
            if (game == null || row == null || !row.CanRequest || game.State != GameState.Running) return null;
            var cmd = new RequestPositionCommand(row.Key);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>INSTALAR el repetidor de la fila.</summary>
        public static InstallRelayCommand Install(GameManager game, TransitRelayRow row)
        {
            if (game == null || row == null || !row.CanInstall || game.State != GameState.Running) return null;
            var cmd = new InstallRelayCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa a la cadencia siguiente (15 → 30 → 60 → 15 MIN).</summary>
        public static SetTransitCadenceCommand CycleCadence(GameManager game, TransitRadioModel model)
        {
            if (game == null || model == null || !model.Visible || game.State != GameState.Running) return null;
            var cmd = new SetTransitCadenceCommand(SetTransitCadenceCommand.Next(model.Cadence));
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
