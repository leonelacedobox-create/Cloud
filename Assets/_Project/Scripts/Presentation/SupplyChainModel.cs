using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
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

        public bool Visible { get; private set; }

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

            // Puerta de refresco (0.0.75): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            Readiness = chain.Readiness;
            StatusText = "ESTADO LOGÍSTICO " + SupplyChainState.Label(chain.Readiness) + (chain.ReadinessText.Length > 0 ? ": " + chain.ReadinessText : string.Empty);
            long total = chain.GreenMinutes + chain.AmberMinutes + chain.RedMinutes;
            ShareText = total > 0
                ? "EN CAMPAÑA: VERDE " + Share(chain.GreenMinutes, total) + " · ÁMBAR " + Share(chain.AmberMinutes, total) + " · ROJO " + Share(chain.RedMinutes, total)
                    + " · " + chain.TotalReports + (chain.TotalReports == 1 ? " PARTE" : " PARTES")
                : "EN CAMPAÑA: CADENA EN SERVICIO DESDE ESTE MINUTO";
            WorstText = (chain.WorstOutpost.Length > 0 ? "PUESTO MÁS COMPROMETIDO: " + chain.WorstOutpost + " (" + OutpostSystem.Days(chain.WorstDays) + ")" : "SIN PUESTOS EN SOSTENIMIENTO")
                + (chain.Isolated > 0 ? " · " + chain.Isolated + (chain.Isolated == 1 ? " PUESTO AISLADO" : " PUESTOS AISLADOS") : string.Empty);
            ChainItem critical = chain.CriticalItem;
            CriticalText = critical != null ? "ESLABÓN CRÍTICO: " + SupplyChainSystem.WeakText(critical) : "SIN ESLABÓN CRÍTICO";
            Alert = chain.Readiness != LogisticsReadiness.Green;
            CanRequestReport = !chain.ReportRequested;
            RequestBlock = chain.ReportRequested ? "PARTE INMEDIATO EN REDACCIÓN" : string.Empty;

            BindItems(chain);
            BindReports(chain);
            BindStaff(context);

            string shape = _items.Count + "|" + _reports.Count + "|" + (StaffVisible ? 1 : 0) + "|" + _diary.Count + "|" + chain.TotalReports;
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private void BindItems(SupplyChainState chain)
        {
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
                    row.FlowText = "FÁBRICA " + PerDay(chain, c, c.MadePerDay) + " · SIN REPOSICIÓN DESDE BASE CENTRAL";
                    row.WeakText = "SIN ESLABÓN DÉBIL: LO REPONE EL ALTO MANDO";
                }
                else
                {
                    row.DemandText = "DEMANDA " + PerDay(chain, c, c.Demand);
                    var sb = new StringBuilder("FÁBRICA ").Append(PerDay(chain, c, c.MadePerDay));
                    if (c.Palletized) sb.Append(" · MUELLE ").Append(PerDay(chain, c, c.PalletizedPerDay));
                    sb.Append(" · ENTREGA ").Append(PerDay(chain, c, c.DeliveredPerDay)).Append(" · CONSUMO ").Append(PerDay(chain, c, c.ConsumedPerDay));
                    if (c.UnmetPerDay > 1e-9) sb.Append(" · DESATENDIDO ").Append(PerDay(chain, c, c.UnmetPerDay));
                    row.FlowText = sb.ToString();
                    row.WeakText = row.Weak || c.Critical ? "ESLABÓN DÉBIL: " + SupplyChainSystem.WeakText(c) + (c.Critical ? " · CRÍTICO" : string.Empty) : "SIN ESLABÓN DÉBIL";
                }

                row.StockText = "EN CADENA " + SupplyChainSystem.Amount(chain.Catalog, c, c.Inventory)
                    + (c.Charged && c.Demand > 1e-9 ? " (" + Days(c.PipelineDays) + ")" : string.Empty)
                    + ": BASE " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtBase) + " · DEPÓSITOS " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtDepots)
                    + " · EN RUTA " + SupplyChainSystem.Amount(chain.Catalog, c, c.InTransit) + " · PUESTOS " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtOutposts);
            }
        }

        private void BindReports(SupplyChainState chain)
        {
            int n = Math.Min(ReportLines, chain.Reports.Count);
            while (_reports.Count < n) _reports.Add(new ChainReportRow());
            while (_reports.Count > n) _reports.RemoveAt(_reports.Count - 1);
            for (int i = 0; i < n; i++)
            {
                DailyLogisticsReport r = chain.Reports[i];
                ChainReportRow row = _reports[i];
                row.Day = r.Day;
                row.Immediate = r.Immediate;
                row.Readiness = r.Readiness;
                row.Title = r.Immediate
                    ? "PARTE INMEDIATO · DÍA " + r.Day + " EN CURSO · " + SupplyChainState.Label(r.Readiness)
                    : "PARTE N.º " + r.Day + " · " + SupplyChainState.Label(r.Readiness) + " · VERDE " + SupplyChainSystem.Percent(r.GreenShare) + " DEL DÍA";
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

            StaffText = LogisticsStaffState.Callsign + ": " + staff.DelegatedCount + " DE " + count + " COMPETENCIAS DELEGADAS · " + staff.Owned.Count
                + (staff.Owned.Count == 1 ? " ORDEN PROPIA" : " ÓRDENES PROPIAS");
            StaffTotalsText = "EN CAMPAÑA: " + staff.TotalOrders + (staff.TotalOrders == 1 ? " ALTA DE ORDEN · " : " ALTAS DE ORDEN · ") + staff.TotalAdjustments
                + (staff.TotalAdjustments == 1 ? " AJUSTE · " : " AJUSTES · ") + staff.TotalPolicies + (staff.TotalPolicies == 1 ? " POLÍTICA · " : " POLÍTICAS · ")
                + staff.TotalVehicles + (staff.TotalVehicles == 1 ? " ALTA DE VEHÍCULO · " : " ALTAS DE VEHÍCULO · ") + staff.TotalRefused
                + (staff.TotalRefused == 1 ? " NEGATIVA" : " NEGATIVAS");
            VetoText = staff.Vetoed.Count == 0 ? "SIN VETOS DEL MANDO" : "VETOS DEL MANDO: " + VetoList(staff);

            int n = Math.Min(DiaryLines, staff.Diary.Count);
            while (_diary.Count < n) _diary.Add(new StaffDiaryRow());
            while (_diary.Count > n) _diary.RemoveAt(_diary.Count - 1);
            for (int i = 0; i < n; i++)
            {
                StaffEntry e = staff.Diary[i];
                StaffDiaryRow row = _diary[i];
                row.Kind = e.Kind;
                row.Text = Age(staff.Minute - e.Minute) + " · " + KindLabel(e.Kind) + " · " + e.Text;
            }
        }

        /// <summary>"CE · PALÉS, ZI · GASÓLEO".</summary>
        private static string VetoList(LogisticsStaffState staff)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < staff.Vetoed.Count; i++)
            {
                string key = staff.Vetoed[i];
                int bar = key.LastIndexOf('|');
                string target = bar > 0 ? key.Substring(0, bar) : key;
                bool fuel = bar > 0 && key.Substring(bar + 1) == "F";
                string callsign = target;
                Data.Definitions.RouteNodeDefinition node;
                if (staff.Catalog.RouteNodes.TryGet(target, out node)) callsign = node.Callsign;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(callsign).Append(fuel ? " · GASÓLEO" : " · PALÉS");
            }

            return sb.ToString();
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

        private static string PerDay(SupplyChainState chain, ChainItem c, double perDay) => SupplyChainSystem.Amount(chain.Catalog, c, perDay) + "/DÍA";

        private static string Share(long part, long total) => SupplyChainSystem.Percent(total > 0 ? (double)part / total : 0);

        private static string Days(double days) => days.ToString(days >= 10 ? "0" : "0.#", CultureInfo.InvariantCulture) + (Math.Abs(days - 1) < 1e-9 ? " DÍA" : " DÍAS");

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
