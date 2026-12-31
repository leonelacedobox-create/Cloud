using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de la ficha técnica: rótulo, valor y nivel frente a su umbral.</summary>
    public sealed class InspectionRow
    {
        public string Label { get; internal set; } = string.Empty;

        public string Value { get; internal set; } = string.Empty;

        public InspectionLevel Level { get; internal set; }
    }

    /// <summary>Apartado de la ficha técnica con sus filas y el peor nivel de ellas.</summary>
    public sealed class InspectionSection
    {
        private readonly List<InspectionRow> _rows = new List<InspectionRow>();

        public string Title { get; internal set; } = string.Empty;

        public IReadOnlyList<InspectionRow> Rows => _rows;

        public InspectionLevel Level { get; internal set; }

        internal void Add(string label, string value, InspectionLevel level)
        {
            _rows.Add(new InspectionRow { Label = label, Value = value ?? string.Empty, Level = level });
            if (level > Level) Level = level;
        }
    }

    /// <summary>Parte del diario de operaciones que nombra la unidad inspeccionada.</summary>
    public sealed class InspectionNote
    {
        public long Sequence { get; internal set; }

        public string Stamp { get; internal set; } = string.Empty;

        public Precedence Precedence { get; internal set; }

        public string Origin { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// FICHA TÉCNICA (0.0.85): panel detallado de una línea automática, un convoy o un sector, abierto desde su tarjeta,
    /// desde el mapa, desde la paleta o con su atajo. Cada magnitud con umbral en inspection.json lleva su nivel (normal,
    /// aviso, alarma); el historial son los últimos partes del diario que nombran la unidad por su indicativo. ANTERIOR y
    /// SIGUIENTE recorren las unidades de la misma clase. Si la unidad desaparece (convoy disuelto), la ficha conserva
    /// los últimos datos y lo indica. La revisión solo sube cuando cambia algo de lo que se muestra.
    /// </summary>
    public sealed class InspectionModel
    {
        public const string Title0 = "FICHA TÉCNICA";

        private readonly List<InspectionSection> _sections = new List<InspectionSection>();
        private readonly List<InspectionNote> _history = new List<InspectionNote>();
        private readonly List<string> _keys = new List<string>();
        private readonly List<string> _labels = new List<string>();
        private readonly FrontMonitorPanel _monitor = new FrontMonitorPanel();
        private readonly StringBuilder _sign = new StringBuilder(2048);
        private string _signature = string.Empty;
        private long _historyPosted = -1;
        private string _historyKey;
        private string[] _tokens = Array.Empty<string>();

        public bool Open { get; private set; }

        public InspectionTarget Target { get; private set; }

        /// <summary>Clave de la unidad: clave de la línea, número de convoy o identificador de sector.</summary>
        public string Key { get; private set; } = string.Empty;

        public string Title { get; private set; } = string.Empty;

        public string Subtitle { get; private set; } = string.Empty;

        /// <summary>"LÍNEA 2 DE 5".</summary>
        public string PositionText { get; private set; } = string.Empty;

        /// <summary>Resumen de una línea: estado y magnitudes fuera de umbral.</summary>
        public string Summary { get; private set; } = string.Empty;

        /// <summary>Peor nivel de toda la ficha.</summary>
        public InspectionLevel Worst { get; private set; }

        /// <summary>La unidad ya no figura en la relación: la ficha muestra sus últimos datos.</summary>
        public bool Gone { get; private set; }

        public IReadOnlyList<InspectionSection> Sections => _sections;

        public IReadOnlyList<InspectionNote> History => _history;

        public string HistoryTitle { get; private set; } = string.Empty;

        /// <summary>Claves de las unidades de la clase en curso, en el orden de la relación.</summary>
        public IReadOnlyList<string> Keys => _keys;

        public int Revision { get; private set; }

        /// <summary>Fichas abiertas desde el arranque (la instrucción y el escenario lo cuentan).</summary>
        public int Opens { get; private set; }

        /// <summary>Abre la ficha de una unidad. Si ya estaba abierta en otra, cambia a ella.</summary>
        public void Show(InspectionTarget target, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!Open || Target != target || !string.Equals(Key, key, StringComparison.Ordinal)) Opens++;
            Open = true;
            Target = target;
            Key = key;
            Gone = false;
            _historyPosted = -1;
            _signature = string.Empty;
            Revision++;
        }

        public void Close()
        {
            if (!Open) return;
            Open = false;
            Revision++;
        }

        /// <summary>Abre la primera unidad de la clase. Falso si no hay ninguna.</summary>
        public bool ShowFirst(GameManager game, InspectionTarget target)
        {
            CollectKeys(game, target, _keys, _labels);
            if (_keys.Count == 0) return false;
            Show(target, _keys[0]);
            Refresh(game);
            return true;
        }

        /// <summary>Pasa a la unidad anterior o siguiente de la misma clase, dando la vuelta. Falso si no hay otra.</summary>
        public bool Step(GameManager game, int delta)
        {
            if (!Open || delta == 0) return false;
            CollectKeys(game, Target, _keys, _labels);
            if (_keys.Count == 0) return false;
            int at = _keys.IndexOf(Key);
            int next = at < 0 ? (delta > 0 ? 0 : _keys.Count - 1) : ((at + delta) % _keys.Count + _keys.Count) % _keys.Count;
            if (at >= 0 && next == at) return false;
            Show(Target, _keys[next]);
            Refresh(game);
            return true;
        }

        /// <summary>
        /// Atajo y paleta: con la ficha abierta, la cierra; si no, abre la de la pestaña en curso. En FRENTE, el sector
        /// elegido; en MAPA, el convoy elegido; en LOGÍSTICA, el primer convoy; en el resto, la primera línea. Si la
        /// clase de la pestaña no tiene unidades, prueba con las otras. Falso si no queda nada que inspeccionar.
        /// </summary>
        public bool Toggle(GameManager game, CommandTab tab, string mapConvoy, string frontSector)
        {
            if (Open)
            {
                Close();
                return true;
            }

            InspectionTarget first;
            string key = null;
            switch (tab)
            {
                case CommandTab.Front:
                    first = InspectionTarget.Sector;
                    key = frontSector;
                    break;
                case CommandTab.Map:
                    first = InspectionTarget.Convoy;
                    key = mapConvoy;
                    break;
                case CommandTab.Logistics:
                    first = InspectionTarget.Convoy;
                    break;
                default:
                    first = InspectionTarget.Line;
                    break;
            }

            if (!string.IsNullOrEmpty(key))
            {
                CollectKeys(game, first, _keys, _labels);
                if (_keys.Contains(key))
                {
                    Show(first, key);
                    Refresh(game);
                    return true;
                }
            }

            if (ShowFirst(game, first)) return true;
            for (int t = 0; t < 3; t++)
            {
                if ((InspectionTarget)t != first && ShowFirst(game, (InspectionTarget)t)) return true;
            }

            return false;
        }

        /// <summary>Clave de ficha de un convoy (su número).</summary>
        public static string KeyOf(Convoy convoy) => convoy.Number.ToString(CultureInfo.InvariantCulture);

        public void Refresh(GameManager game)
        {
            if (!Open || game == null) return;
            game.Context.Services.TryGet(out GameCatalog catalog);
            InspectionCatalog thresholds = catalog != null ? catalog.Inspection : InspectionCatalog.Empty;
            CollectKeys(game, Target, _keys, _labels);
            int at = _keys.IndexOf(Key);
            var sections = new List<InspectionSection>();
            string title = string.Empty, subtitle = string.Empty;
            string[] tokens = Array.Empty<string>();
            bool found;
            switch (Target)
            {
                case InspectionTarget.Line:
                    found = BuildLine(game, catalog, thresholds, sections, ref title, ref subtitle, ref tokens);
                    break;
                case InspectionTarget.Convoy:
                    found = BuildConvoy(game, catalog, thresholds, sections, ref title, ref subtitle, ref tokens);
                    break;
                default:
                    found = BuildSector(game, thresholds, sections, ref title, ref subtitle, ref tokens);
                    break;
            }

            InspectionDefinition sheet = thresholds.Sheet(Target);
            if (!found)
            {
                // Unidad dada de baja: se conservan los últimos datos y la búsqueda en el diario sigue con sus indicativos.
                if (!Gone)
                {
                    Gone = true;
                    Subtitle = "SIN DATOS EN VIVO: " + KindNoun(Target) + " YA NO FIGURA EN LA RELACIÓN. ÚLTIMOS DATOS CONOCIDOS.";
                    Revision++;
                }

                RefreshHistory(game, sheet);
                return;
            }

            Gone = false;
            InspectionLevel worst = InspectionLevel.Info;
            var flagged = new List<string>();
            foreach (InspectionSection s in sections)
            {
                if (s.Level > worst) worst = s.Level;
                foreach (InspectionRow r in s.Rows)
                {
                    if (r.Level >= InspectionLevel.Warning && flagged.Count < 4) flagged.Add(r.Label + " " + r.Value);
                }
            }

            string position = (sheet != null ? sheet.Abbreviation : KindNoun(Target)) + " " + (at + 1) + " DE " + _keys.Count;
            string summary = (worst == InspectionLevel.Critical ? "ALARMA" : worst == InspectionLevel.Warning ? "AVISO" : "SIN NOVEDAD")
                             + (flagged.Count > 0 ? ": " + string.Join(" · ", flagged) : string.Empty);

            _sign.Clear();
            _sign.Append(title).Append('\u0001').Append(subtitle).Append('\u0001').Append(position).Append('\u0001').Append(summary);
            foreach (InspectionSection s in sections)
            {
                _sign.Append('\u0002').Append(s.Title);
                foreach (InspectionRow r in s.Rows) _sign.Append('\u0003').Append(r.Label).Append('\u0004').Append(r.Value).Append((int)r.Level);
            }

            string signature = _sign.ToString();
            if (!string.Equals(signature, _signature, StringComparison.Ordinal))
            {
                _signature = signature;
                _sections.Clear();
                _sections.AddRange(sections);
                Title = (sheet != null ? sheet.Name : Title0) + " · " + title;
                Subtitle = subtitle;
                PositionText = position;
                Summary = summary;
                Worst = worst;
                Revision++;
            }

            _tokens = tokens;
            RefreshHistory(game, sheet);
        }

        // ---------------------------------------------------------------- Relación de unidades

        private static void CollectKeys(GameManager game, InspectionTarget target, List<string> keys, List<string> labels)
        {
            keys.Clear();
            labels.Clear();
            if (game == null) return;
            switch (target)
            {
                case InspectionTarget.Line:
                    if (game.Context.Services.TryGet(out LineState lines))
                    {
                        foreach (ProductionLine l in lines.Lines)
                        {
                            keys.Add(l.Key);
                            labels.Add(l.Callsign);
                        }
                    }

                    break;
                case InspectionTarget.Convoy:
                    if (game.Context.Services.TryGet(out ConvoyState convoys))
                    {
                        foreach (Convoy c in convoys.Convoys)
                        {
                            keys.Add(KeyOf(c));
                            labels.Add(c.Label);
                        }
                    }

                    break;
                default:
                    if (game.Context.Services.TryGet(out PerimeterState perimeter) && perimeter.Active)
                    {
                        foreach (FrontSector s in perimeter.Sectors)
                        {
                            keys.Add(s.Sector.Id);
                            labels.Add(s.Callsign);
                        }
                    }

                    break;
            }
        }

        // ---------------------------------------------------------------- Línea

        private bool BuildLine(GameManager game, GameCatalog catalog, InspectionCatalog t, List<InspectionSection> sections,
            ref string title, ref string subtitle, ref string[] tokens)
        {
            if (!game.Context.Services.TryGet(out LineState lines) || !lines.TryGet(Key, out ProductionLine line)) return false;
            LineDefinition def = line.Definition;
            title = line.Callsign + " · " + def.Name;
            string output = catalog != null && line.Recipe != null && line.Recipe.Outputs.Count > 0 ? catalog.Items[line.Recipe.Outputs[0].Item].Name : string.Empty;
            subtitle = (line.Recipe != null ? "UTILLAJE " + line.Recipe.Name : "SIN UTILLAJE") + (output.Length > 0 ? " · PRODUCE " + output : string.Empty);
            tokens = new[] { line.Callsign };

            var id = new InspectionSection { Title = "IDENTIFICACIÓN" };
            id.Add("INDICATIVO", line.Callsign, InspectionLevel.Info);
            id.Add("CLASE", def.Name, InspectionLevel.Info);
            id.Add("MÁQUINAS", line.ActiveMachines + " EN SERVICIO DE " + line.Machines + " INSTALADAS · MÁXIMO " + line.MaxMachines, InspectionLevel.Info);
            id.Add("TOPE DE EXISTENCIAS", line.HasTarget ? LineTargets.Format(line.TargetStock) + (line.DirectedTarget ? " (DIRECCIÓN DE PRODUCCIÓN)" : string.Empty) : "SIN TOPE", InspectionLevel.Info);
            sections.Add(id);

            var state = new InspectionSection { Title = "ESTADO" };
            state.Add("ESTADO", LinesModel.StatusText(line), StatusLevel(line.Status));
            if (line.StalledSeconds > 0) state.Add("SIN CARGAR CICLO", FleetSystem.Hours(line.StalledSeconds / 60.0), line.StalledSeconds >= ProductionLine.StallReportSeconds ? InspectionLevel.Warning : InspectionLevel.Normal);
            sections.Add(state);

            var rate = new InspectionSection { Title = "CADENCIA" };
            rate.Add("CICLO EFECTIVO", double.IsInfinity(line.EffectiveCycleSeconds) || double.IsNaN(line.EffectiveCycleSeconds) ? "SIN CADENCIA" : Seconds(line.EffectiveCycleSeconds), InspectionLevel.Info);
            rate.Add("PRODUCCIÓN NOMINAL", NumberFormatter.Format(line.NominalPerHour) + " POR HORA" + (output.Length > 0 ? " DE " + output : string.Empty), InspectionLevel.Info);
            rate.Add("FACTOR DE VELOCIDAD", Percent(line.SpeedFactor * line.WearFactor), line.SpeedFactor * line.WearFactor < 0.75 ? InspectionLevel.Warning : InspectionLevel.Normal);
            if (def.HasHeat) rate.Add("TEMPERATURA", LinesModel.HeatText(line), line.WarmingUp ? InspectionLevel.Warning : InspectionLevel.Normal);
            rate.Add("CICLOS CUMPLIDOS", line.CyclesCompleted.ToString(CultureInfo.InvariantCulture) + " · " + line.MachineCycles.ToString(CultureInfo.InvariantCulture) + " POR MÁQUINA", InspectionLevel.Info);
            sections.Add(rate);

            var quality = new InspectionSection { Title = "CALIDAD" };
            quality.Add("PRODUCIDO", NumberFormatter.Format(line.Produced), InspectionLevel.Info);
            quality.Add("RECHAZO EN BANCO", Percent(line.RejectFraction, 1), t.Level(InspectionMetric.LineReject, line.RejectFraction));
            quality.Add("RECHAZADO", NumberFormatter.Format(line.Rejected), InspectionLevel.Info);
            quality.Add("MERMA POR ALMACÉN LLENO", NumberFormatter.Format(line.Spilled), line.Spilled > 0 ? InspectionLevel.Warning : InspectionLevel.Normal);
            sections.Add(quality);

            if (def.HasWear)
            {
                var wear = new InspectionSection { Title = "MANTENIMIENTO" };
                wear.Add("DESGASTE", Percent(line.Wear), t.Level(InspectionMetric.LineWear, line.Wear));
                wear.Add("RIESGO DE AVERÍA", Percent(line.BreakdownRisk, 2) + " POR MÁQUINA Y CICLO", t.Level(InspectionMetric.LineBreakdown, line.BreakdownRisk));
                wear.Add("POLÍTICA", line.MaintenancePolicy > 0 ? "MANTENIMIENTO AL " + Percent(line.MaintenancePolicy) : "MANTENIMIENTO POR ORDEN", InspectionLevel.Info);
                if (line.InService) wear.Add("EN SERVICIO", Percent(line.ServiceProgress) + " · QUEDAN " + FleetSystem.Hours(line.ServiceRemaining), line.Broken ? InspectionLevel.Critical : InspectionLevel.Info);
                else if (line.MaintenanceOrdered) wear.Add("ORDEN", "MANTENIMIENTO ORDENADO" + (line.PartsShortReported ? " · FALTAN REPUESTOS" : string.Empty), line.PartsShortReported ? InspectionLevel.Warning : InspectionLevel.Info);
                wear.Add("AVERÍAS Y REVISIONES", line.Breakdowns + (line.Breakdowns == 1 ? " AVERÍA · " : " AVERÍAS · ") + line.Maintenances + (line.Maintenances == 1 ? " REVISIÓN" : " REVISIONES"), InspectionLevel.Info);
                wear.Add("REPUESTOS CONSUMIDOS", NumberFormatter.Format(line.PartsUsed) + " · " + line.PartsForService + " POR SERVICIO", InspectionLevel.Info);
                sections.Add(wear);
            }

            if (line.IncidentRisk > 0 || line.Incidents > 0 || def.SafetyHoldSeconds > 0)
            {
                var safety = new InspectionSection { Title = "SEGURIDAD" };
                safety.Add("RIESGO DE ACCIDENTE", Percent(line.IncidentRisk, 2) + " POR MÁQUINA Y CICLO", t.Level(InspectionMetric.LineAccident, line.IncidentRisk));
                safety.Add("FACTOR DE POLVORÍN", "×" + line.HazardFactor.ToString("0.0", CultureInfo.InvariantCulture), line.HazardFactor > 1.5 ? InspectionLevel.Warning : InspectionLevel.Normal);
                safety.Add("ACCIDENTES", line.Incidents == 0 ? "SIN ACCIDENTES" : line.Incidents + (line.Incidents == 1 ? " ACCIDENTE · " : " ACCIDENTES · ") + "PERDIDO " + NumberFormatter.Format(line.Lost),
                    line.Incidents > 0 ? InspectionLevel.Warning : InspectionLevel.Normal);
                sections.Add(safety);
            }

            var power = new InspectionSection { Title = "ENERGÍA" };
            power.Add("CARGA", PowerSystem.Kw(line.Powered ? line.LoadKw : 0) + " DE " + PowerSystem.Kw(line.Machines * line.KwPerMachine) + " INSTALADOS", InspectionLevel.Info);
            power.Add("PRIORIDAD", SetLinePriorityCommand.Label(line.Priority), InspectionLevel.Info);
            power.Add("SUMINISTRO", line.Powered ? "CONECTADA" : "CORTADA · " + CutText(line.Cut), line.Powered ? InspectionLevel.Normal : InspectionLevel.Critical);
            sections.Add(power);
            return true;
        }

        private static InspectionLevel StatusLevel(LineStatus status)
        {
            switch (status)
            {
                case LineStatus.Running:
                    return InspectionLevel.Normal;
                case LineStatus.NoPower:
                case LineStatus.Broken:
                    return InspectionLevel.Critical;
                case LineStatus.Partial:
                case LineStatus.Starved:
                case LineStatus.OutputBlocked:
                case LineStatus.SafetyHold:
                case LineStatus.Locked:
                    return InspectionLevel.Warning;
                default:
                    return InspectionLevel.Info;
            }
        }

        private static string CutText(PowerCut cut)
        {
            switch (cut)
            {
                case PowerCut.Blackout:
                    return "DISYUNTOR GENERAL ABIERTO";
                case PowerCut.Shed:
                    return "DESLASTRE AUTOMÁTICO";
                case PowerCut.None:
                    return "SIN CORTE REGISTRADO";
                default:
                    return "CAPACIDAD INSUFICIENTE";
            }
        }

        // ---------------------------------------------------------------- Convoy

        private bool BuildConvoy(GameManager game, GameCatalog catalog, InspectionCatalog t, List<InspectionSection> sections,
            ref string title, ref string subtitle, ref string[] tokens)
        {
            if (!game.Context.Services.TryGet(out ConvoyState state)) return false;
            Convoy c = null;
            foreach (Convoy x in state.Convoys)
            {
                if (string.Equals(KeyOf(x), Key, StringComparison.Ordinal))
                {
                    c = x;
                    break;
                }
            }

            if (c == null) return false;
            game.Context.Services.TryGet(out FleetState fleet);
            game.Context.Services.TryGet(out RouteNetworkState network);
            title = ConvoyModel.TitleOf(c);
            subtitle = network != null ? ConvoyModel.PhaseOf(network, c) : c.Phase.ToString().ToUpperInvariant();
            tokens = new[] { c.Label };

            var id = new InspectionSection { Title = "MISIÓN" };
            id.Add("INDICATIVO", c.Label, InspectionLevel.Info);
            id.Add("COMETIDO", c.Relocate ? "RELEVO DE UNIDADES" : c.Transfer ? "TRANSBORDO ENTRE DEPÓSITOS" : "ABASTECIMIENTO DE " + c.Sector.Name, InspectionLevel.Info);
            id.Add("ORIGEN", c.Origin.Callsign + " · " + c.Origin.Name, InspectionLevel.Info);
            id.Add("DESTINO", c.Target.Callsign + " · " + c.Target.Name, InspectionLevel.Info);
            id.Add("EN MARCHA DESDE", "HACE " + FleetSystem.Hours(Math.Max(0, state.Minute - c.Dispatched)), InspectionLevel.Info);
            sections.Add(id);

            var march = new InspectionSection { Title = "MARCHA" };
            march.Add("FASE", subtitle, c.Halt == ConvoyHalt.None ? InspectionLevel.Normal : c.Halt == ConvoyHalt.NoRoute || c.Halt == ConvoyHalt.LegBlocked ? InspectionLevel.Critical : InspectionLevel.Warning);
            march.Add("RECORRIDO", Km(c.Km) + " KM HECHOS · " + Km(c.RemainingKm) + " KM POR HACER", InspectionLevel.Info);
            march.Add("VELOCIDAD", Km(c.SpeedKmh) + " KM/H" + (c.Towing ? " · A REMOLQUE" : string.Empty), c.Towing ? InspectionLevel.Warning : InspectionLevel.Info);
            if (network != null && c.Phase != ConvoyPhase.Unloading) march.Add("LLEGADA ESTIMADA", "EN " + FleetSystem.Hours(ConvoySystem.EtaMinutes(network, c)), InspectionLevel.Info);
            march.Add("DETENCIONES", FleetSystem.Hours(c.HaltTotal) + " EN EL VIAJE", t.Level(InspectionMetric.ConvoyHalt, c.HaltTotal));
            sections.Add(march);

            var vehicles = new InspectionSection { Title = "VEHÍCULOS" };
            double minCondition = 1, minFuel = 1, minAmmo = double.NaN;
            if (fleet != null)
            {
                foreach (int serial in c.Serials)
                {
                    FleetUnit u = fleet.Unit(serial);
                    if (u == null) continue;
                    minCondition = Math.Min(minCondition, u.Condition);
                    minFuel = Math.Min(minFuel, u.FuelFraction);
                    InspectionLevel level = t.Level(InspectionMetric.ConvoyCondition, u.Condition);
                    InspectionLevel fuelLevel = t.Level(InspectionMetric.ConvoyFuel, u.FuelFraction);
                    if (fuelLevel > level) level = fuelLevel;
                    string escort = string.Empty;
                    if (u.Definition.Escort != null)
                    {
                        minAmmo = double.IsNaN(minAmmo) ? u.AmmoFraction : Math.Min(minAmmo, u.AmmoFraction);
                        escort = " · ESCOLTA " + ConvoyModel.AmmoOf(u);
                        InspectionLevel ammoLevel = t.Level(InspectionMetric.ConvoyEscortAmmo, u.AmmoFraction);
                        if (ammoLevel > level) level = ammoLevel;
                    }

                    vehicles.Add(u.Callsign + " · " + u.Definition.Name, "ESTADO " + Percent(u.Condition) + " · GASÓLEO " + Percent(u.FuelFraction)
                        + " · " + Km(u.Odometer) + " KM" + (u.ServiceOverdue ? " · REVISIÓN VENCIDA" : string.Empty) + escort, level);
                }
            }

            vehicles.Add("ESTADO MÍNIMO", Percent(minCondition), t.Level(InspectionMetric.ConvoyCondition, minCondition));
            vehicles.Add("COMBUSTIBLE MÍNIMO", Percent(minFuel), t.Level(InspectionMetric.ConvoyFuel, minFuel));
            if (!double.IsNaN(minAmmo)) vehicles.Add("MUNICIÓN DE ESCOLTA", Percent(minAmmo), t.Level(InspectionMetric.ConvoyEscortAmmo, minAmmo));
            else vehicles.Add("ESCOLTA", "SIN ESCOLTA ARMADA", InspectionLevel.Info);
            sections.Add(vehicles);

            var cargo = new InspectionSection { Title = c.Phase == ConvoyPhase.Return ? "CARGA DE RETORNO" : "CARGA" };
            List<ConvoyLoad> aboard = c.Aboard;
            if (aboard.Count == 0) cargo.Add("A BORDO", "SIN CARGA", InspectionLevel.Info);
            for (int i = 0; i < aboard.Count; i++)
            {
                string name = catalog != null ? catalog.Items[aboard[i].Item].Name : "CARGA";
                cargo.Add(name, catalog != null ? ConvoyPlanner.AmountText(catalog, aboard[i].Item, aboard[i].Amount) : NumberFormatter.Format(aboard[i].Amount), InspectionLevel.Info);
            }

            cargo.Add("MASA", Tons(c.MassKg) + " · " + c.Positions + " POSICIONES", InspectionLevel.Info);
            if (c.DeliveredPallets > 0 || c.DeliveredFuel > 0 || c.DeliveredBoxes > 0)
            {
                cargo.Add("ENTREGADO", NumberFormatter.Format(c.DeliveredPallets) + " PALÉS · " + FleetSystem.L(c.DeliveredFuel) + " L · " + NumberFormatter.Format(c.DeliveredBoxes) + " CAJAS", InspectionLevel.Info);
            }

            sections.Add(cargo);

            var incidents = new InspectionSection { Title = "INCIDENCIAS" };
            double lostShare = c.LostKg + c.MassKg > 0 ? c.LostKg / (c.LostKg + c.MassKg) : 0;
            incidents.Add("EMBOSCADAS", c.Ambushes.ToString(CultureInfo.InvariantCulture), c.Ambushes > 0 ? InspectionLevel.Warning : InspectionLevel.Normal);
            incidents.Add("AVERÍAS EN RUTA", c.Breakdowns.ToString(CultureInfo.InvariantCulture) + (c.PartsUsed > 0 ? " · " + NumberFormatter.Format(c.PartsUsed) + " REPUESTOS" : string.Empty), c.Breakdowns > 0 ? InspectionLevel.Warning : InspectionLevel.Normal);
            incidents.Add("CARGA PERDIDA", Tons(c.LostKg) + " · " + Percent(lostShare, 1), t.Level(InspectionMetric.ConvoyLosses, lostShare));
            if (c.EscortBoxes > 0) incidents.Add("MUNICIÓN DE ESCOLTA GASTADA", NumberFormatter.Format(c.EscortBoxes) + " CAJAS", InspectionLevel.Info);
            sections.Add(incidents);
            return true;
        }

        // ---------------------------------------------------------------- Sector

        private bool BuildSector(GameManager game, InspectionCatalog t, List<InspectionSection> sections, ref string title, ref string subtitle, ref string[] tokens)
        {
            if (!game.Context.Services.TryGet(out PerimeterState perimeter) || !perimeter.Active) return false;
            FrontSector s = perimeter.Find(Key);
            if (s == null) return false;
            _monitor.Refresh(game, Key);
            MonitorCard card = null;
            foreach (MonitorCard m in _monitor.Cards)
            {
                if (string.Equals(m.Id, Key, StringComparison.Ordinal))
                {
                    card = m;
                    break;
                }
            }

            game.Context.Services.TryGet(out EnduranceState endurance);
            SectorEndurance e = endurance != null ? endurance.Of(s) : null;
            title = s.Callsign + " · " + s.Sector.Name;
            subtitle = card != null ? card.StatusLabel + (card.ThreatLabel.Length > 0 ? " · AMENAZA " + card.ThreatLabel : string.Empty) : s.Status.ToString().ToUpperInvariant();
            tokens = new[] { s.Callsign, s.Sector.Name };

            var state = new InspectionSection { Title = "ESTADO" };
            state.Add("ESTADO", card != null ? card.StatusLabel : s.Status.ToString().ToUpperInvariant(), SectorLevel(s.Status));
            state.Add("INTEGRIDAD", Percent(s.Integrity), t.Level(InspectionMetric.SectorIntegrity, s.Integrity));
            state.Add("SOLIDEZ DEL FRENTE", Percent(s.Solidity), InspectionLevel.Info);
            state.Add("POSTURA", PostureText(s.Posture), s.Posture == SectorPosture.Maximum ? InspectionLevel.Warning : InspectionLevel.Info);
            state.Add("FLANCOS", s.FlankExposed ? "EXPUESTO POR UN SECTOR VECINO" : "CUBIERTOS", s.FlankExposed ? InspectionLevel.Warning : InspectionLevel.Normal);
            sections.Add(state);

            var works = new InspectionSection { Title = "FORTIFICACIÓN" };
            works.Add("POSICIONES", s.BuiltCount + " CONSTRUIDAS DE " + s.Positions.Count, s.BuiltCount < s.Positions.Count ? InspectionLevel.Warning : InspectionLevel.Normal);
            works.Add("ACCESO MÁS DÉBIL", s.Weakest != null ? s.Weakest.Definition.Name : "SIN ACCESOS", InspectionLevel.Info);
            works.Add("OBRAS EN CURSO", s.Jobs.Count == 0 ? "NINGUNA" : s.Jobs.Count + (s.Jobs.Count == 1 ? " OBRA" : " OBRAS") + " · " + s.Engineers + " ZAPADORES", InspectionLevel.Info);
            sections.Add(works);

            var threat = new InspectionSection { Title = "AMENAZA" };
            if (card != null && card.ThreatText.Length > 0) threat.Add("NIVEL", card.ThreatLabel + " · " + card.ThreatText, InspectionLevel.Info);
            threat.Add("PRESIÓN ENEMIGA", "×" + s.Pressure.ToString("0.00", CultureInfo.InvariantCulture), t.Level(InspectionMetric.SectorPressure, s.Pressure));
            threat.Add("CONTACTOS EN EL TURNO", s.ShiftContacts + " · " + s.ShiftClose + " A CORTA DISTANCIA", s.ShiftClose > 0 ? InspectionLevel.Warning : InspectionLevel.Normal);
            threat.Add("INFECTADOS ABATIDOS", PerimeterModel.Thousands(s.Infected), InspectionLevel.Info);
            threat.Add("ÚLTIMO CONTACTO", s.LastContact < 0 ? "SIN CONTACTOS" : PerimeterModel.Ago(Math.Max(0, perimeter.Minute - s.LastContact)), InspectionLevel.Info);
            sections.Add(threat);

            var garrison = new InspectionSection { Title = "GUARNICIÓN" };
            double manning = s.Establishment > 0 ? s.Manned / (double)s.Establishment : 1;
            garrison.Add("PLANTILLA EN POSICIÓN", s.Manned + " DE " + s.Establishment + " · " + Percent(manning), t.Level(InspectionMetric.SectorManning, manning));
            if (card != null)
            {
                foreach (MonitorSquadChip q in card.Squads)
                {
                    garrison.Add(q.Callsign, q.Text + (q.Detail.Length > 0 ? " · " + q.Detail : string.Empty), q.Alert ? InspectionLevel.Warning : InspectionLevel.Normal);
                }

                if (card.MoraleText.Length > 0) garrison.Add("MORAL", card.MoraleText, card.MoraleLevel <= 0 ? InspectionLevel.Critical : card.MoraleLevel == 1 ? InspectionLevel.Warning : InspectionLevel.Normal);
            }

            sections.Add(garrison);

            var ammo = new InspectionSection { Title = "MUNICIÓN" };
            double hours = e != null && e.Tracked ? e.Hours : double.NaN;
            ammo.Add("TIEMPO DE FUEGO", double.IsNaN(hours) ? "SIN CONSUMO MEDIDO" : double.IsInfinity(hours) ? "SIN CONSUMO" : FleetSystem.Hours(hours * 60), double.IsInfinity(hours) ? InspectionLevel.Normal : t.Level(InspectionMetric.SectorEndurance, hours));
            if (card != null)
            {
                foreach (MonitorCaliberBar b in card.Calibers)
                {
                    ammo.Add(b.Name + (b.Limiting ? " · LIMITA" : string.Empty), b.HoursText + " · " + b.StockText + (b.InboundText.Length > 0 ? " · " + b.InboundText : string.Empty), EnduranceLevelOf(b.Level));
                }

                if (card.InboundText.Length > 0) ammo.Add("EN CAMINO", card.InboundText, InspectionLevel.Info);
                if (card.OrderText.Length > 0) ammo.Add("ORDEN PERMANENTE", card.OrderText, InspectionLevel.Info);
            }

            sections.Add(ammo);
            if (card != null && card.EvacuationText.Length > 0)
            {
                var evacuation = new InspectionSection { Title = "EVACUACIÓN" };
                evacuation.Add("EN CURSO", card.EvacuationText, InspectionLevel.Warning);
                sections.Add(evacuation);
            }

            return true;
        }

        private static InspectionLevel SectorLevel(SectorStatus status)
        {
            switch (status)
            {
                case SectorStatus.Green:
                    return InspectionLevel.Normal;
                case SectorStatus.Amber:
                    return InspectionLevel.Warning;
                default:
                    return InspectionLevel.Critical;
            }
        }

        private static InspectionLevel EnduranceLevelOf(EnduranceLevel level)
        {
            switch (level)
            {
                case EnduranceLevel.Sustained:
                    return InspectionLevel.Normal;
                case EnduranceLevel.Tight:
                case EnduranceLevel.Low:
                    return InspectionLevel.Warning;
                default:
                    return InspectionLevel.Critical;
            }
        }

        private static string PostureText(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced:
                    return "REFORZADA";
                case SectorPosture.Maximum:
                    return "MÁXIMA ALERTA";
                default:
                    return "ORDINARIA";
            }
        }

        // ---------------------------------------------------------------- Historial

        private void RefreshHistory(GameManager game, InspectionDefinition sheet)
        {
            MilitaryLog log = game.Log;
            int want = sheet != null ? sheet.History : 8;
            int scan = sheet != null ? sheet.Scan : 4000;
            HistoryTitle = "ÚLTIMOS PARTES QUE LA NOMBRAN" + (_tokens.Length > 0 ? " (" + string.Join(", ", _tokens) + ")" : string.Empty);
            if (log == null || _tokens.Length == 0) return;
            if (log.TotalPosted == _historyPosted && string.Equals(_historyKey, Key, StringComparison.Ordinal)) return;
            _historyPosted = log.TotalPosted;
            _historyKey = Key;
            var found = new List<InspectionNote>();
            for (int i = log.Count - 1, seen = 0; i >= 0 && seen < scan && found.Count < want; i--, seen++)
            {
                LogEntry entry = log[i];
                if (!Mentions(entry.Message, _tokens) && !Mentions(entry.Origin, _tokens)) continue;
                found.Add(new InspectionNote
                {
                    Sequence = entry.Sequence,
                    Stamp = entry.Time.ToString(),
                    Precedence = entry.Precedence,
                    Origin = entry.Origin ?? string.Empty,
                    Text = entry.Message ?? string.Empty,
                });
            }

            bool same = found.Count == _history.Count;
            for (int i = 0; same && i < found.Count; i++) same = found[i].Sequence == _history[i].Sequence;
            if (same) return;
            _history.Clear();
            _history.AddRange(found);
            Revision++;
        }

        /// <summary>El texto nombra alguno de los indicativos como palabra entera ("CONVOY 1" no casa con "CONVOY 12").</summary>
        public static bool Mentions(string text, string[] tokens)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int t = 0; t < tokens.Length; t++)
            {
                string token = tokens[t];
                if (string.IsNullOrEmpty(token)) continue;
                int at = 0;
                while ((at = text.IndexOf(token, at, StringComparison.Ordinal)) >= 0)
                {
                    int end = at + token.Length;
                    bool before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                    bool after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                    if (before && after) return true;
                    at = end;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- Formato

        private static string KindNoun(InspectionTarget target) =>
            target == InspectionTarget.Line ? "LA LÍNEA" : target == InspectionTarget.Convoy ? "EL CONVOY" : "EL SECTOR";

        private static string Percent(double fraction, int decimals = 0) =>
            NumberFormatter.FormatPercent(double.IsNaN(fraction) || double.IsInfinity(fraction) ? 0 : Math.Max(0, fraction), decimals);

        private static string Km(double km) => Math.Max(0, Math.Round(km)).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");

        private static string Tons(double kg) => (Math.Max(0, kg) / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " T";

        private static string Seconds(double s) => Math.Max(0, s).ToString(s < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " S";
    }
}
