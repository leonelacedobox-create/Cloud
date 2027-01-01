using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Logistics.Chain;
using Retaguardia.Logistics.Outposts;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de artículo del panel CADENA DE SUMINISTRO: caudal de cada eslabón y existencias en la cadena.</summary>
    public sealed class ChainItemRow
    {
        public string Label { get; internal set; } = string.Empty;

        /// <summary>"DEMANDA 108/DÍA" / "A CARGO DEL ALTO MANDO".</summary>
        public string DemandText { get; internal set; } = string.Empty;

        /// <summary>"FÁBRICA 120/DÍA · MUELLE 96/DÍA · ENTREGA 110/DÍA · CONSUMO 108/DÍA".</summary>
        public string FlowText { get; internal set; } = string.Empty;

        /// <summary>"EN CADENA 1032 (9.6 DÍAS): BASE 186 · DEPÓSITOS 0 · EN RUTA 0 · PUESTOS 846".</summary>
        public string StockText { get; internal set; } = string.Empty;

        /// <summary>"ESLABÓN DÉBIL: MUELLE AL 72 %" / "SIN ESLABÓN DÉBIL".</summary>
        public string WeakText { get; internal set; } = string.Empty;

        /// <summary>Cobertura de cada eslabón frente a la demanda (fábrica, muelle, convoy, sector), de 0 a 1.</summary>
        public double[] Coverage { get; } = new double[4];

        public bool Palletized { get; internal set; }

        /// <summary>Corre a cargo de Base Central (el combustible no, hasta el gasóleo propio).</summary>
        public bool Charged { get; internal set; }

        public bool Critical { get; internal set; }

        /// <summary>Algún eslabón por debajo del 90 % de la demanda.</summary>
        public bool Weak { get; internal set; }
    }

    /// <summary>Parte logístico archivado (diario o inmediato).</summary>
    public sealed class ChainReportRow
    {
        public int Day { get; internal set; }

        public bool Immediate { get; internal set; }

        public LogisticsReadiness Readiness { get; internal set; }

        /// <summary>"PARTE N.º 3 · ROJO · VERDE 22 % DEL DÍA" / "PARTE INMEDIATO · DÍA 4 EN CURSO · ÁMBAR".</summary>
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Competencia de la Jefatura de Logística y su estado de delegación.</summary>
    public sealed class StaffDelegationRow
    {
        public StaffDelegation Delegation { get; internal set; }

        public string Label { get; internal set; } = string.Empty;

        public string Scope { get; internal set; } = string.Empty;

        public bool Delegated { get; internal set; }

        public bool CanToggle { get; internal set; }

        /// <summary>"DELEGAR" / "RETIRAR".</summary>
        public string ActionText { get; internal set; } = string.Empty;
    }

    /// <summary>Anotación del diario de la Jefatura: "HACE 2 H · ALTA · ORDEN 7 (BC › ZI · PALÉS) ...".</summary>
    public sealed class StaffDiaryRow
    {
        public StaffEntryKind Kind { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel CADENA DE SUMINISTRO de la pestaña LOGÍSTICA (0.0.40): estado logístico de conjunto,
    /// caudal de cada artículo por la cadena Base → Fábrica → Paletización → Convoy → Sector, partes
    /// logísticos y Jefatura de Logística con sus delegaciones y su diario. Solo lectura del estado;
    /// las órdenes van como comandos a la cola de la simulación.
    /// </summary>
    public sealed class SupplyChainModel
    {
        public const int ReportLines = 4;

        public const int DiaryLines = 8;

        private readonly List<ChainItemRow> _items = new List<ChainItemRow>();
        private readonly List<ChainReportRow> _reports = new List<ChainReportRow>();
        private readonly List<StaffDelegationRow> _delegations = new List<StaffDelegationRow>();
        private readonly List<StaffDiaryRow> _diary = new List<StaffDiaryRow>();
        private string _shape = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);
        private readonly Dictionary<string, string> _vetoLabels = new Dictionary<string, string>();
        private GameCatalog _vetoCatalog;

        public bool Visible { get; private set; }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.91): la cadena que dice lo mismo ya no lo delata.</summary>
        public int Compositions { get; private set; }

        public LogisticsReadiness Readiness { get; private set; }

        /// <summary>"ESTADO LOGÍSTICO ÁMBAR: HC CON 1 DÍA DE AUTONOMÍA".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"EN CAMPAÑA: VERDE 64 % · ÁMBAR 24 % · ROJO 12 % · 12 PARTES".</summary>
        public string ShareText { get; private set; } = string.Empty;

        /// <summary>"PUESTO MÁS COMPROMETIDO: CE (1.2 DÍAS) · 1 PUESTO AISLADO".</summary>
        public string WorstText { get; private set; } = string.Empty;

        /// <summary>"ESLABÓN CRÍTICO: CONVOY (CAJAS 7.62MM AL 64 %)" / "SIN ESLABÓN CRÍTICO".</summary>
        public string CriticalText { get; private set; } = string.Empty;

        public bool Alert { get; private set; }

        public bool CanRequestReport { get; private set; }

        public string RequestBlock { get; private set; } = string.Empty;

        public bool StaffVisible { get; private set; }

        /// <summary>"JEFATURA DE LOGÍSTICA: 2 DE 3 COMPETENCIAS DELEGADAS · 6 ÓRDENES PROPIAS".</summary>
        public string StaffText { get; private set; } = string.Empty;

        /// <summary>"EN CAMPAÑA: 12 ALTAS · 28 AJUSTES · 1 POLÍTICA · 0 ALTAS DE VEHÍCULO · 4 NEGATIVAS".</summary>
        public string StaffTotalsText { get; private set; } = string.Empty;

        /// <summary>"VETOS DEL MANDO: CE · PALÉS" / "SIN VETOS".</summary>
        public string VetoText { get; private set; } = string.Empty;

        public IReadOnlyList<ChainItemRow> Items => _items;

        public IReadOnlyList<ChainReportRow> Reports => _reports;

        public IReadOnlyList<StaffDelegationRow> Delegations => _delegations;

        public IReadOnlyList<StaffDiaryRow> Diary => _diary;

        /// <summary>Cambia cuando cambian las filas (número de artículos, partes, diario o Jefatura).</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            SupplyChainState chain;
            if (game == null || !game.Context.Services.TryGet(out chain) || chain.Items.Count == 0)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = SupplyChainSystem.IsActive(context) && chain.Started;
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.91): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.91).
            TextComposer t = _text;
            Readiness = chain.Readiness;
            t.Begin().Add("ESTADO LOGÍSTICO ").Add(SupplyChainState.Label(chain.Readiness));
            if (chain.ReadinessText.Length > 0) t.Add(": ").Add(chain.ReadinessText);
            StatusText = t.Text(StatusText);
            long total = chain.GreenMinutes + chain.AmberMinutes + chain.RedMinutes;
            if (total > 0)
            {
                AddShare(t.Begin().Add("EN CAMPAÑA: VERDE "), chain.GreenMinutes, total).Add(" · ÁMBAR ");
                AddShare(t, chain.AmberMinutes, total).Add(" · ROJO ");
                AddShare(t, chain.RedMinutes, total).Add(" · ").Add(chain.TotalReports).Add(chain.TotalReports == 1 ? " PARTE" : " PARTES");
                ShareText = t.Text(ShareText);
            }
            else
            {
                ShareText = "EN CAMPAÑA: CADENA EN SERVICIO DESDE ESTE MINUTO";
            }

            t.Begin();
            if (chain.WorstOutpost.Length > 0) OutpostSystem.AddDays(t.Add("PUESTO MÁS COMPROMETIDO: ").Add(chain.WorstOutpost).Add(" ("), chain.WorstDays).Add(')');
            else t.Add("SIN PUESTOS EN SOSTENIMIENTO");
            if (chain.Isolated > 0) t.Add(" · ").Add(chain.Isolated).Add(chain.Isolated == 1 ? " PUESTO AISLADO" : " PUESTOS AISLADOS");
            WorstText = t.Text(WorstText);
            ChainItem critical = chain.CriticalItem;
            CriticalText = critical != null ? SupplyChainSystem.AddWeakText(t.Begin().Add("ESLABÓN CRÍTICO: "), critical).Text(CriticalText) : "SIN ESLABÓN CRÍTICO";
            Alert = chain.Readiness != LogisticsReadiness.Green;
            CanRequestReport = !chain.ReportRequested;
            RequestBlock = chain.ReportRequested ? "PARTE INMEDIATO EN REDACCIÓN" : string.Empty;

            BindItems(chain);
            BindReports(chain);
            BindStaff(context);

            // La forma se compone y solo crea su cadena si cambia.
            t.Begin().Add(_items.Count).Add('|').Add(_reports.Count).Add('|').Add(StaffVisible ? 1 : 0).Add('|').Add(_diary.Count).Add('|').Add(chain.TotalReports);
            if (t.Matches(_shape)) return;
            _shape = t.ToString();
            StructureRevision++;
        }

        private void BindItems(SupplyChainState chain)
        {
            TextComposer t = _text;
            while (_items.Count < chain.Items.Count) _items.Add(new ChainItemRow());
            while (_items.Count > chain.Items.Count) _items.RemoveAt(_items.Count - 1);
            for (int i = 0; i < chain.Items.Count; i++)
            {
                ChainItem c = chain.Items[i];
                ChainItemRow row = _items[i];
                row.Label = c.Label;
                row.Charged = c.Charged;
                row.Palletized = c.Palletized;
                row.Critical = c.Critical;
                for (int s = 0; s < row.Coverage.Length; s++) row.Coverage[s] = Math.Max(0, Math.Min(1, c.Coverage((ChainStage)s)));
                row.Weak = c.Charged && c.Coverage(c.Weakest) < SupplyChainState.WeakCoverage;
                if (!c.Charged)
                {
                    row.DemandText = "A CARGO DEL ALTO MANDO";
                    row.FlowText = AddPerDay(t.Begin().Add("FÁBRICA "), c, c.MadePerDay).Add(" · SIN REPOSICIÓN DESDE BASE CENTRAL").Text(row.FlowText);
                    row.WeakText = "SIN ESLABÓN DÉBIL: LO REPONE EL ALTO MANDO";
                }
                else
                {
                    row.DemandText = AddPerDay(t.Begin().Add("DEMANDA "), c, c.Demand).Text(row.DemandText);
                    AddPerDay(t.Begin().Add("FÁBRICA "), c, c.MadePerDay);
                    if (c.Palletized) AddPerDay(t.Add(" · MUELLE "), c, c.PalletizedPerDay);
                    AddPerDay(AddPerDay(t.Add(" · ENTREGA "), c, c.DeliveredPerDay).Add(" · CONSUMO "), c, c.ConsumedPerDay);
                    if (c.UnmetPerDay > 1e-9) AddPerDay(t.Add(" · DESATENDIDO "), c, c.UnmetPerDay);
                    row.FlowText = t.Text(row.FlowText);
                    if (row.Weak || c.Critical)
                    {
                        SupplyChainSystem.AddWeakText(t.Begin().Add("ESLABÓN DÉBIL: "), c);
                        if (c.Critical) t.Add(" · CRÍTICO");
                        row.WeakText = t.Text(row.WeakText);
                    }
                    else
                    {
                        row.WeakText = "SIN ESLABÓN DÉBIL";
                    }
                }

                SupplyChainSystem.AddAmount(t.Begin().Add("EN CADENA "), c, c.Inventory);
                if (c.Charged && c.Demand > 1e-9) AddDays(t.Add(" ("), c.PipelineDays).Add(')');
                SupplyChainSystem.AddAmount(t.Add(": BASE "), c, c.AtBase);
                SupplyChainSystem.AddAmount(t.Add(" · DEPÓSITOS "), c, c.AtDepots);
                SupplyChainSystem.AddAmount(t.Add(" · EN RUTA "), c, c.InTransit);
                SupplyChainSystem.AddAmount(t.Add(" · PUESTOS "), c, c.AtOutposts);
                row.StockText = t.Text(row.StockText);
            }
        }

        private void BindReports(SupplyChainState chain)
        {
            TextComposer t = _text;
            int n = Math.Min(ReportLines, chain.Reports.Count);
            while (_reports.Count < n) _reports.Add(new ChainReportRow());
            while (_reports.Count > n) _reports.RemoveAt(_reports.Count - 1);

            // Los partes nuevos entran arriba: de abajo arriba, el título de una fila estaba antes en esa fila o en una de encima,
            // que todavía no se ha reescrito, y si dice lo mismo conserva su cadena.
            for (int i = n - 1; i >= 0; i--)
            {
                DailyLogisticsReport r = chain.Reports[i];
                ChainReportRow row = _reports[i];
                row.Day = r.Day;
                row.Immediate = r.Immediate;
                row.Readiness = r.Readiness;
                if (r.Immediate) t.Begin().Add("PARTE INMEDIATO · DÍA ").Add(r.Day).Add(" EN CURSO · ").Add(SupplyChainState.Label(r.Readiness));
                else SupplyChainSystem.AddPercent(t.Begin().Add("PARTE N.º ").Add(r.Day).Add(" · ").Add(SupplyChainState.Label(r.Readiness)).Add(" · VERDE "), r.GreenShare).Add(" DEL DÍA");
                string title = null;
                for (int j = i; j >= 0 && title == null; j--)
                {
                    if (t.Matches(_reports[j].Title)) title = _reports[j].Title;
                }

                row.Title = title ?? t.ToString();
                row.Text = r.Text;
            }
        }

        private void BindStaff(SimulationContext context)
        {
            LogisticsStaffState staff;
            StaffVisible = context.Services.TryGet(out staff) && LogisticsStaffSystem.IsUnlocked(context);
            if (!StaffVisible)
            {
                _delegations.Clear();
                _diary.Clear();
                StaffText = string.Empty;
                StaffTotalsText = string.Empty;
                VetoText = string.Empty;
                return;
            }

            int count = (int)StaffDelegation.Means + 1;
            while (_delegations.Count < count) _delegations.Add(new StaffDelegationRow());
            for (int i = 0; i < count; i++)
            {
                var d = (StaffDelegation)i;
                StaffDelegationRow row = _delegations[i];
                row.Delegation = d;
                row.Label = LogisticsStaffState.Label(d);
                row.Scope = LogisticsStaffState.Scope(d);
                row.Delegated = staff.Delegated(d);
                row.CanToggle = true;
                row.ActionText = row.Delegated ? "RETIRAR" : "DELEGAR";
            }

            TextComposer t = _text;
            StaffText = t.Begin().Add(LogisticsStaffState.Callsign).Add(": ").Add(staff.DelegatedCount).Add(" DE ").Add(count).Add(" COMPETENCIAS DELEGADAS · ").Add(staff.Owned.Count)
                .Add(staff.Owned.Count == 1 ? " ORDEN PROPIA" : " ÓRDENES PROPIAS").Text(StaffText);
            StaffTotalsText = t.Begin().Add("EN CAMPAÑA: ").Add(staff.TotalOrders).Add(staff.TotalOrders == 1 ? " ALTA DE ORDEN · " : " ALTAS DE ORDEN · ").Add(staff.TotalAdjustments)
                .Add(staff.TotalAdjustments == 1 ? " AJUSTE · " : " AJUSTES · ").Add(staff.TotalPolicies).Add(staff.TotalPolicies == 1 ? " POLÍTICA · " : " POLÍTICAS · ")
                .Add(staff.TotalVehicles).Add(staff.TotalVehicles == 1 ? " ALTA DE VEHÍCULO · " : " ALTAS DE VEHÍCULO · ").Add(staff.TotalRefused)
                .Add(staff.TotalRefused == 1 ? " NEGATIVA" : " NEGATIVAS").Text(StaffTotalsText);
            if (staff.Vetoed.Count == 0)
            {
                VetoText = "SIN VETOS DEL MANDO";
            }
            else
            {
                t.Begin().Add("VETOS DEL MANDO: ");
                for (int i = 0; i < staff.Vetoed.Count; i++)
                {
                    if (i > 0) t.Add(", ");
                    t.Add(VetoLabel(staff, staff.Vetoed[i]));
                }

                VetoText = t.Text(VetoText);
            }

            // Las anotaciones nuevas entran arriba: de abajo arriba, como los partes.
            int n = Math.Min(DiaryLines, staff.Diary.Count);
            while (_diary.Count < n) _diary.Add(new StaffDiaryRow());
            while (_diary.Count > n) _diary.RemoveAt(_diary.Count - 1);
            for (int i = n - 1; i >= 0; i--)
            {
                StaffEntry e = staff.Diary[i];
                StaffDiaryRow row = _diary[i];
                row.Kind = e.Kind;
                AddAge(t.Begin(), staff.Minute - e.Minute).Add(" · ").Add(KindLabel(e.Kind)).Add(" · ").Add(e.Text);
                string text = null;
                for (int j = i; j >= 0 && text == null; j--)
                {
                    if (t.Matches(_diary[j].Text)) text = _diary[j].Text;
                }

                row.Text = text ?? t.ToString();
            }
        }

        /// <summary>"CE · PALÉS" de una clave vetada, compuesto la primera vez que se ve (0.0.91).</summary>
        private string VetoLabel(LogisticsStaffState staff, string key)
        {
            if (!ReferenceEquals(_vetoCatalog, staff.Catalog))
            {
                _vetoLabels.Clear();
                _vetoCatalog = staff.Catalog;
            }

            string label;
            if (_vetoLabels.TryGetValue(key, out label)) return label;
            int bar = key.LastIndexOf('|');
            string target = bar > 0 ? key.Substring(0, bar) : key;
            bool fuel = bar > 0 && key.Substring(bar + 1) == "F";
            string callsign = target;
            Data.Definitions.RouteNodeDefinition node;
            if (staff.Catalog.RouteNodes.TryGet(target, out node)) callsign = node.Callsign;
            label = callsign + (fuel ? " · GASÓLEO" : " · PALÉS");
            _vetoLabels[key] = label;
            return label;
        }

        public static string KindLabel(StaffEntryKind kind)
        {
            switch (kind)
            {
                case StaffEntryKind.Order: return "ALTA";
                case StaffEntryKind.Adjust: return "AJUSTE";
                case StaffEntryKind.Policy: return "POLÍTICA";
                case StaffEntryKind.Vehicle: return "VEHÍCULO";
                case StaffEntryKind.Refused: return "NEGATIVA";
                case StaffEntryKind.Delegation: return "MANDO";
                default: return "VETO";
            }
        }

        /// <summary>"AHORA" / "HACE 25 MIN" / "HACE 3 H".</summary>
        public static string Age(long minutes)
        {
            if (minutes <= 0) return "AHORA";
            if (minutes < 60) return "HACE " + minutes + " MIN";
            return "HACE " + (minutes / 60) + " H";
        }

        /// <summary>El mismo texto que <see cref="Age"/>, compuesto en <paramref name="into"/> (0.0.91).</summary>
        public static TextComposer AddAge(TextComposer into, long minutes)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (minutes <= 0) return into.Add("AHORA");
            if (minutes < 60) return into.Add("HACE ").Add(minutes).Add(" MIN");
            return into.Add("HACE ").Add(minutes / 60).Add(" H");
        }

        /// <summary>"9.6 DÍAS", "1 DÍA", "12 DÍAS": la cadena en días de demanda, compuesta en <paramref name="into"/> (0.0.91).</summary>
        public static TextComposer AddDays(TextComposer into, double days)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(days, days >= 10 ? "0" : "0.#").Add(Math.Abs(days - 1) < 1e-9 ? " DÍA" : " DÍAS");
        }

        private static TextComposer AddPerDay(TextComposer into, ChainItem c, double perDay) => SupplyChainSystem.AddAmount(into, c, perDay).Add("/DÍA");

        private static TextComposer AddShare(TextComposer into, long part, long total) => SupplyChainSystem.AddPercent(into, total > 0 ? (double)part / total : 0);

        /// <summary>Delega o retira la competencia de la fila.</summary>
        public static SetStaffDelegationCommand ToggleDelegation(GameManager game, StaffDelegationRow row)
        {
            if (game == null || row == null || !row.CanToggle || game.State != GameState.Running) return null;
            var cmd = new SetStaffDelegationCommand(row.Delegation, !row.Delegated);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pide el parte logístico inmediato del día en curso.</summary>
        public static RequestLogisticsReportCommand RequestReport(GameManager game, SupplyChainModel model)
        {
            if (game == null || model == null || !model.Visible || !model.CanRequestReport || game.State != GameState.Running) return null;
            var cmd = new RequestLogisticsReportCommand();
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
