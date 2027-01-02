using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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

        /// <summary>"ÚLTIMO PARTE 0814 (HACE 12 MIN): PASO POR DIN. LLEGADA 0832".</summary>
        public string LastText { get; internal set; } = string.Empty;

        /// <summary>"POSICIÓN CONOCIDA: NACIONAL N-1 (SIN NOVEDAD) · DESTINO PN".</summary>
        public string KnownText { get; internal set; } = string.Empty;

        /// <summary>"LLEGADA 0832 · +20 MIN SOBRE LO PREVISTO".</summary>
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

    /// <summary>Línea del tráfico de la red: "0814 ← CONVOY-3 · PASO: PASO POR DIN. LLEGADA 0832".</summary>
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
        private readonly Dictionary<string, string> _rangeText = new Dictionary<string, string>();

        // Lo que decide la cobertura (0.0.95): el alcance y qué emplazamientos y rutas están en servicio, sin cadena de clave.
        private long _gainRange;
        private bool[] _gainSites = Array.Empty<bool>();
        private bool[] _gainEdges = Array.Empty<bool>();
        private bool _gainSet;
        private string _gapsText = string.Empty;
        private string _shape = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);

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

        /// <summary>Veces que el panel ha recompuesto sus textos tras pasar la puerta (0.0.95).</summary>
        public int Compositions { get; private set; }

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

            // Puerta de refresco (0.0.95): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            Compositions++;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.95).
            TextComposer b = _text;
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
            b.Begin().Add("RED DE TRÁNSITO: ");
            if (state.Tracks.Count == 0) b.Add("SIN UNIDADES EN RUTA");
            else
            {
                b.Add(state.Tracks.Count).Add(state.Tracks.Count == 1 ? " UNIDAD EN RUTA" : " UNIDADES EN RUTA").Add(" · EN CONTACTO ").Add(contact);
                if (weak > 0) b.Add(" · SEÑAL DÉBIL ").Add(weak);
                if (lost > 0) b.Add(" · SIN CONTACTO ").Add(lost);
            }

            if (noNews > 0) b.Add(" · ").Add(noNews).Add(" SIN NOTICIAS");
            if (down > 0) b.Add(" · ").Add(down).Add(down == 1 ? " REPETIDOR CAÍDO" : " REPETIDORES CAÍDOS");
            StatusText = b.Text(StatusText);
            Alert = noNews > 0 || down > 0;

            int operators = TransitRadio.Operators(context);
            int sites = state.Sites.Count;
            int relays = 0;
            for (int i = 0; i < sites; i++) if (state.Sites[i].Definition.Relay) relays++;
            int installable = sites - relays + state.RelaysInstalled;
            b.Begin().Add("OPERADORES ").Add(operators).Add(" · COLA ").Add(state.Queue.Count).Add(state.Queue.Count == 1 ? " PARTE (" : " PARTES (");
            AddMinutes(b, state.QueuedAirtime).Add(" DE EMISIÓN) · LATENCIA MEDIA ").Add(state.MeanLatency, "0.0").Add(" MIN · ").Add(state.OperationalSites).Add(" DE ")
                .Add(installable).Add(" EMPLAZAMIENTOS OPERATIVOS · SECCIONES DE TRANSMISIONES ").Add(TransitRadio.Crews(context));
            NetText = b.Text(NetText);

            double range = TransitRadio.RangeFactor(context);
            Coverage = state.Coverage;
            TransitRadio.AddPercent(b.Begin().Add("COBERTURA DE LA RED "), state.Coverage);
            if (Math.Abs(range - 1) > 1e-9) TransitRadio.AddPercent(b.Add(" · ALCANCE ").Add(range > 1 ? "+" : "−"), Math.Abs(range - 1));
            CoverageText = b.Add(" · ").Add(state.RelaysInstalled).Add(" DE ").Add(relays).Add(" REPETIDORES INSTALADOS").Text(CoverageText);
            UpdateGains(state, network, range);
            GapsText = _gapsText;
            Cadence = state.Cadence;
            CadenceText = b.Begin().Add("PARTE DE POSICIÓN CADA ").Add(state.Cadence).Add(" MIN").Text(CadenceText);
            WarningText = TransitRadio.AddPercent(b.Begin().Add("AVISO DE AMENAZA: LA UNIDAD AVISADA REDUCE UN "), state.WarningReduction)
                .Add(" LA PROBABILIDAD DE CONTACTO EN LA RUTA AVISADA").Text(WarningText);

            b.Begin().Add("EN CAMPAÑA: ").Add(state.TotalReports).Add(" PARTES · ").Add(state.TotalDeferred).Add(" DIFERIDOS · ").Add(state.TotalWarnings)
                .Add(state.TotalWarnings == 1 ? " AVISO DE AMENAZA · " : " AVISOS DE AMENAZA · ").Add(state.TotalNoNews).Add(state.TotalNoNews == 1 ? " ALARMA SIN NOTICIAS · " : " ALARMAS SIN NOTICIAS · ")
                .Add(state.TotalRequests).Add(state.TotalRequests == 1 ? " PETICIÓN DE POSICIÓN · " : " PETICIONES DE POSICIÓN · ").Add(state.TotalDropped).Add(" DESCARTADOS POR SATURACIÓN · ")
                .Add(state.TotalOutages).Add(state.TotalOutages == 1 ? " CAÍDA DE REPETIDOR" : " CAÍDAS DE REPETIDOR");
            SummaryText = b.Text(SummaryText);

            BindUnits(context, state, network, now, b);
            BindTraffic(context, state, b);
            BindRelays(context, state, b);

            // La forma se compone en el búfer y solo crea su cadena si cambia (0.0.95).
            b.Begin();
            for (int i = 0; i < state.Tracks.Count; i++) b.Add(state.Tracks[i].Key).Add(',');
            b.Add('|').Add(Math.Min(TrafficLines, state.Traffic.Count)).Add('|').Add(state.Sites.Count);
            if (b.Matches(_shape)) return;
            _shape = b.ToString();
            StructureRevision++;
        }

        private void BindUnits(SimulationContext context, TransitRadioState state, RouteNetworkState network, long now, TextComposer b)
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
                    b.Begin().Add("SIN CONTACTO");
                    if (t.LostSince >= 0) TransitRadio.AddClock(b.Add(" DESDE LAS "), context, t.LostSince).Add(" (").Add(now - t.LostSince).Add(" MIN)");
                    if (t.Pending.Count > 0) b.Add(" · ").Add(t.Pending.Count).Add(t.Pending.Count == 1 ? " PARTE RETENIDO" : " PARTES RETENIDOS");
                }
                else
                {
                    TransitRadio.AddPercent(b.Begin().Add(TransitContacts.Label(t.Contact)).Add(" · SEÑAL "), t.Signal);
                    if (t.Warned.Count > 0) b.Add(" · AVISADO DE AMENAZA EN RUTA");
                }

                row.ContactText = b.Text(row.ContactText);
                if (t.KnownMinute >= 0)
                {
                    TransitRadio.AddClock(b.Begin().Add("ÚLTIMO PARTE "), context, t.KnownMinute).Add(" (HACE ").Add(row.Age).Add(" MIN)");
                    if (t.KnownText.Length > 0) b.Add(": ").Add(t.KnownText);
                    row.LastText = b.Text(row.LastText);
                }
                else
                {
                    row.LastText = "SIN PARTES";
                }

                b.Begin().Add("POSICIÓN CONOCIDA: ");
                if (!t.KnownPosition) b.Add("DESCONOCIDA");
                else
                {
                    RouteEdgeState e = t.KnownRoute.Length > 0 ? network.Edge(t.KnownRoute) : null;
                    if (e != null) b.Add(e.Definition.Name);
                    else b.Add("EN ").Add(TransitRadio.NearestNode(state.Catalog, new Logistics.Map.MapPoint(t.KnownX, t.KnownY)));
                }

                if (t.KnownStatus.Length > 0) b.Add(" (").Add(t.KnownStatus).Add(')');
                if (t.Destination.Length > 0) b.Add(" · DESTINO ").Add(t.Destination);
                row.KnownText = b.Text(row.KnownText);
                long late = t.EtaReported >= 0 && t.EtaPlanned >= 0 ? t.EtaReported - t.EtaPlanned : 0;
                row.Delayed = late >= TransitRadioState.DelayMinutes;
                if (t.KnownEta >= 0)
                {
                    TransitRadio.AddClock(b.Begin().Add("LLEGADA "), context, t.KnownEta);
                    if (late > 0) b.Add(" · +").Add(late).Add(" MIN SOBRE LO PREVISTO");
                    row.EtaText = b.Text(row.EtaText);
                }
                else
                {
                    row.EtaText = string.Empty;
                }

                string block = string.Empty;
                if (t.Requested) block = "PETICIÓN EN CURSO";
                row.RequestBlock = block;
                row.CanRequest = block.Length == 0;
            }
        }

        private void BindTraffic(SimulationContext context, TransitRadioState state, TextComposer b)
        {
            int n = Math.Min(TrafficLines, state.Traffic.Count);
            while (_traffic.Count < n) _traffic.Add(new TransitTrafficRow());
            while (_traffic.Count > n) _traffic.RemoveAt(_traffic.Count - 1);

            // De abajo arriba (0.0.95): el tráfico nuevo entra por arriba y empuja las líneas hacia abajo, así que la línea
            // que ocupa una fila estaba antes en esa fila o en una de encima, que todavía no se ha reescrito; si dice lo mismo,
            // conserva su cadena.
            for (int i = n - 1; i >= 0; i--)
            {
                TransitMessage m = state.Traffic[state.Traffic.Count - 1 - i];
                TransitTrafficRow row = _traffic[i];
                AddTrafficLine(b.Begin(), context, m);
                string text = null;
                for (int j = i; j >= 0 && text == null; j--)
                {
                    TransitTrafficRow was = _traffic[j];
                    if (was.Number == m.Number && b.Matches(was.Text)) text = was.Text;
                }

                row.Number = m.Number;
                row.Precedence = m.Precedence;
                row.Outbound = m.Outbound;
                row.Deferred = m.Deferred;
                row.Kind = m.Kind;
                row.Text = text ?? b.ToString();
            }
        }

        /// <summary>"0814 ← CONVOY-3 · PASO: PASO POR DIN. LLEGADA 0832" (← parte recibido; → mensaje de RETAGUARDIA).</summary>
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

        /// <summary>El mismo texto que <see cref="TrafficLine"/>, compuesto en <paramref name="into"/> (0.0.95).</summary>
        public static TextComposer AddTrafficLine(TextComposer into, SimulationContext context, TransitMessage m)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            TransitRadio.AddClock(into, context, m.Delivered >= 0 ? m.Delivered : m.Created).Add(m.Outbound ? " → " : " ← ").Add(m.Unit).Add(" · ").Add(TransitReportKinds.Label(m.Kind));
            if (m.Precedence >= Precedence.Immediate) into.Add(" (INMEDIATO)");
            else if (m.Precedence == Precedence.Priority) into.Add(" (PRIORITARIO)");
            into.Add(": ").Add(m.Text);
            if (m.Deferred) TransitRadio.AddClock(into.Add(" [REDACTADO A LAS "), context, m.Created).Add(']');
            return into;
        }

        private void BindRelays(SimulationContext context, TransitRadioState state, TextComposer b)
        {
            EconomyState economy;
            context.Services.TryGet(out economy);
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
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
                    RouteNetworkSystem.AddHours(b.Begin().Add(work).Add(s.Queue > 0 && !First(state, s) ? " EN COLA" : " EN CURSO").Add(" · RESTAN "), Math.Max(0, s.WorkLeft) * 60);
                    if (s.Down) b.Add(" · FUERA DE SERVICIO");
                    row.StateText = b.Text(row.StateText);
                }
                else if (s.Installed)
                {
                    b.Begin().Add("EN SERVICIO");
                    if (s.Outages > 0) b.Add(" · ").Add(s.Outages).Add(s.Outages == 1 ? " CAÍDA" : " CAÍDAS");
                    row.StateText = b.Text(row.StateText);
                }
                else
                {
                    row.StateText = "SIN INSTALAR";
                }

                string rangeText;
                _rangeText.TryGetValue(s.Definition.Id, out rangeText);
                row.RangeText = rangeText ?? string.Empty;
                row.CostText = economy != null ? s.Definition.Cost.AddDescribe(b.Begin(), economy.Catalog).Text(row.CostText) : string.Empty;
                double with, gain;
                _with.TryGetValue(s.Definition.Id, out with);
                _gain.TryGetValue(s.Definition.Id, out gain);
                row.Gain = gain;
                if (s.Operational) TransitRadio.AddPercent(b.Begin().Add("COBERTURA QUE APORTA +"), gain);
                else TransitRadio.AddPercent(TransitRadio.AddPercent(b.Begin().Add("COBERTURA CON EL REPETIDOR "), with).Add(" (+"), gain).Add(')');
                RouteNetworkSystem.AddHours(RouteNetworkSystem.AddHours(b.Add(" · INSTALACIÓN "), s.Definition.InstallHours * 60).Add(" · REPARACIÓN "), s.Definition.RepairHours * 60);
                row.GainText = b.Text(row.GainText);

                if (s.Installed) row.InstallBlock = "INSTALADO";
                else if (s.Work != RelayWork.None) row.InstallBlock = "EN LA COLA DE TRABAJOS";
                else if (s.Definition.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(s.Definition.Unlock))) row.InstallBlock = "EXIGE AUTORIZACIÓN";
                else if (economy == null) row.InstallBlock = "SIN ECONOMÍA";
                else if (!economy.Base.CanAfford(s.Definition.Cost)) row.InstallBlock = BuildDepotCommand.AddMissing(b.Begin().Add("FALTAN "), economy, s.Definition.Cost).Text(row.InstallBlock);
                else row.InstallBlock = string.Empty;
                row.CanInstall = row.InstallBlock.Length == 0;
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

        /// <summary>
        /// Cobertura con cada repetidor (sin él si está instalado), huecos de cobertura y alcance de cada repetidor: se
        /// recalculan solo si cambia la red. Desde la 0.0.95 la red se compara sin componer una cadena de clave, y los huecos y
        /// el alcance, que solo dependen de ella, dejan de calcularse en cada recomposición.
        /// </summary>
        private void UpdateGains(TransitRadioState state, RouteNetworkState network, double range)
        {
            if (!NetworkChanged(state, network, range)) return;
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

                List<RouteEdgeState> covered = TransitRadio.Covered(network, s.Definition, range);
                var names = new StringBuilder();
                for (int j = 0; j < covered.Count && j < 3; j++)
                {
                    if (j > 0) names.Append(", ");
                    names.Append(covered[j].Definition.Name);
                }

                if (covered.Count > 3) names.Append(" Y ").Append(covered.Count - 3).Append(covered.Count - 3 == 1 ? " RUTA MÁS" : " RUTAS MÁS");
                string text = "ALCANCE " + TransitRadio.Km(TransitRadio.Range(s.Definition, range, null)) + " KM" + (names.Length > 0 ? " · CUBRE " + names : string.Empty);
                string was;
                if (!_rangeText.TryGetValue(s.Definition.Id, out was) || was != text) _rangeText[s.Definition.Id] = text;
            }

            // Lo que dice lo mismo conserva su cadena también cuando cambia la red.
            string gaps = TransitRadio.GapsText(TransitRadio.Gaps(network, state.Sites, range), 4);
            if (gaps != _gapsText) _gapsText = gaps;
        }

        /// <summary>El alcance o qué emplazamientos y rutas están en servicio han cambiado desde la última vez.</summary>
        private bool NetworkChanged(TransitRadioState state, RouteNetworkState network, double range)
        {
            long bits = BitConverter.DoubleToInt64Bits(range);
            bool changed = !_gainSet || bits != _gainRange || _gainSites.Length != state.Sites.Count || _gainEdges.Length != network.Edges.Count;
            for (int i = 0; i < state.Sites.Count && !changed; i++) changed = _gainSites[i] != state.Sites[i].Operational;
            for (int i = 0; i < network.Edges.Count && !changed; i++) changed = _gainEdges[i] != network.Edges[i].Opened;
            if (!changed) return false;
            _gainSet = true;
            _gainRange = bits;
            if (_gainSites.Length != state.Sites.Count) _gainSites = new bool[state.Sites.Count];
            if (_gainEdges.Length != network.Edges.Count) _gainEdges = new bool[network.Edges.Count];
            for (int i = 0; i < state.Sites.Count; i++) _gainSites[i] = state.Sites[i].Operational;
            for (int i = 0; i < network.Edges.Count; i++) _gainEdges[i] = network.Edges[i].Opened;
            return true;
        }

        private static TextComposer AddMinutes(TextComposer into, double minutes) => into.Add(Math.Round(Math.Max(0, minutes)), "0").Add(" MIN");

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
