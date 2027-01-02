using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Presentation
{
    /// <summary>Competencia delegable con su estado.</summary>
    public sealed class DelegationRow
    {
        public Delegation Delegation { get; internal set; }

        /// <summary>"ÓRDENES DEL DIAGNÓSTICO".</summary>
        public string Name { get; internal set; } = string.Empty;

        public bool On { get; internal set; }

        /// <summary>"DELEGADA" / "EN EL MANDO".</summary>
        public string StateText { get; internal set; } = string.Empty;

        /// <summary>"RETIRAR" / "DELEGAR".</summary>
        public string ActionText { get; internal set; } = string.Empty;

        /// <summary>Alcance de la competencia.</summary>
        public string Description { get; internal set; } = string.Empty;
    }

    /// <summary>Línea con tope de equilibrio.</summary>
    public sealed class BalanceRow
    {
        public string Key { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"LATÓN".</summary>
        public string ItemName { get; internal set; } = string.Empty;

        /// <summary>"TOPE 42 KG · 2,1 H DE CONSUMO".</summary>
        public string TargetText { get; internal set; } = string.Empty;

        /// <summary>"EXISTENCIAS 30 KG (71 % DEL TOPE)".</summary>
        public string StockText { get; internal set; } = string.Empty;

        /// <summary>"FABRICACIÓN 45/H · CONSUMO 20/H".</summary>
        public string FlowText { get; internal set; } = string.Empty;

        /// <summary>Existencias sobre el tope (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>Cobertura elevada sobre la base por frenar a un consumidor.</summary>
        public bool Raised { get; internal set; }
    }

    /// <summary>Anotación del diario.</summary>
    public sealed class JournalRow
    {
        /// <summary>"HACE 42 MIN".</summary>
        public string AgeText { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public DirectorateEntryKind Kind { get; internal set; }

        /// <summary>Clase visual: "order", "work", "acopio", "balance", "refused".</summary>
        public string Style { get; internal set; } = "order";
    }

    /// <summary>
    /// DIRECCIÓN DE PRODUCCIÓN (0.0.25) en la pestaña INDUSTRIA: competencias delegadas con su
    /// orden de delegar o retirar, cobertura de los topes de equilibrio, acopio en curso con lo
    /// reunido y las líneas paradas, estado de la próxima obra, líneas con tope de equilibrio y
    /// diario de órdenes. Los textos solo se recomponen cuando cambia lo que muestran.
    /// </summary>
    public sealed class DirectorateModel
    {
        /// <summary>Anotaciones del diario que se muestran.</summary>
        public const int MaxJournal = 8;

        private static readonly Delegation[] All = { Delegation.Orders, Delegation.Works, Delegation.Balance };

        private readonly DelegationRow[] _delegations = new DelegationRow[3];
        private readonly List<BalanceRow> _balance = new List<BalanceRow>();
        private readonly List<JournalRow> _journal = new List<JournalRow>();
        private readonly double[] _signature = new double[24];
        private readonly List<string> _old = new List<string>();
        private readonly TextComposer _text = new TextComposer(256);
        private int _slot;
        private bool _signed;
        private bool _changed;

        public DirectorateModel()
        {
            for (int i = 0; i < All.Length; i++) _delegations[i] = new DelegationRow { Delegation = All[i], Name = DelegationName(All[i]), Description = Describe(All[i]) };
        }

        /// <summary>La dirección está constituida (autorización del Alto Mando).</summary>
        public bool Visible { get; private set; }

        /// <summary>"DIRECCIÓN DE PRODUCCIÓN: 3 COMPETENCIAS DELEGADAS · 12 ÓRDENES · 4 OBRAS · 2 ACOPIOS · 9 TOPES".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<DelegationRow> Delegations => _delegations;

        public double CoverageHours { get; private set; }

        /// <summary>"COBERTURA DE EQUILIBRIO: 2 H DEL CONSUMO NOMINAL · 1 ARTÍCULO ELEVADO".</summary>
        public string CoverageText { get; private set; } = string.Empty;

        public bool AcopioActive { get; private set; }

        /// <summary>"ACOPIO PARA AMPLIAR FUN-1 EN 1 MÁQUINA: LAT 12/25 · CHA 200/200 · 34 DE 120 MIN".</summary>
        public string AcopioText { get; private set; } = string.Empty;

        /// <summary>"PARADAS HASTA REUNIRLO: PRN-1, PRN-2".</summary>
        public string PausedText { get; private set; } = string.Empty;

        /// <summary>Material reunido sobre el coste (0–1, la peor partida).</summary>
        public double AcopioProgress { get; private set; }

        /// <summary>"PRÓXIMA OBRA: AMPLIAR FUN-1 EN 1 MÁQUINA · CUELLO DE BOTELLA SOSTENIDO 22 DE 30 MIN".</summary>
        public string WorksText { get; private set; } = string.Empty;

        /// <summary>Hay un encargo de obra del mando pendiente.</summary>
        public bool CommissionActive { get; private set; }

        /// <summary>"ENCARGO DEL MANDO: CONSTRUIR … · RECIBIDO HACE 2 H · EN ACOPIO".</summary>
        public string CommissionText { get; private set; } = string.Empty;

        public IReadOnlyList<BalanceRow> Balance => _balance;

        public IReadOnlyList<JournalRow> Journal => _journal;

        /// <summary>"DIRECCIÓN: ÓRDENES · OBRAS · EQUILIBRIO · 12 ÓRDENES · 4 OBRAS · ACOPIO PARA AMPLIAR FUN-1 (61 %)" para el cuadro de mando.</summary>
        public string DashboardText { get; private set; } = string.Empty;

        /// <summary>Recomposiciones desde que se creó: la prueba de que lo que no cambia no recompone.</summary>
        public int Compositions { get; private set; }

        public void Refresh(GameManager game)
        {
            DirectorateState state;
            DiagnosticsState diag;
            EconomyState economy;
            LineState lines;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out diag)
                || !game.Context.Services.TryGet(out economy) || !game.Context.Services.TryGet(out lines) || !DirectorateState.IsActive(game.Context))
            {
                Visible = false;
                _signed = false;
                DashboardText = string.Empty;
                return;
            }

            Visible = true;
            Stockpile stock = economy.Base;
            ResourceBrake primary = diag.Primary;
            _changed = !_signed;
            _slot = 0;
            Sig(state.Revision);
            Sig(state.Minute / 5);
            Sig(lines.Revision);
            Sig(primary != null ? primary.Key : -1);
            Sig(primary != null && primary.Worst != null ? (int)primary.Worst.Remedy * 1000 + primary.Worst.Line.Serial : -1);
            Sig(Math.Min(DirectorateState.SustainMinutes, diag.SustainedMinutes(primary)));
            if (state.AcopioActive && state.AcopioCost != null)
            {
                for (int i = 0; i < state.AcopioCost.Count && _slot < _signature.Length - 1; i++) Sig(Math.Floor(stock.Get(state.AcopioCost[i].Item)));
            }

            for (int i = 0; i < lines.Lines.Count && _slot < _signature.Length - 1; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.DirectedTarget && l.HasTarget) Sig(Math.Floor(stock.Get(l.Recipe.Outputs[0].Item) / Math.Max(1e-9, l.TargetStock) * 20));
            }

            _signed = true;
            if (!_changed) return;
            Compose(state, diag, economy, lines, primary);
        }

        private void Compose(DirectorateState state, DiagnosticsState diag, EconomyState economy, LineState lines, ResourceBrake primary)
        {
            // Cada texto se compone en el búfer y conserva su cadena mientras dice lo mismo (0.0.96).
            Compositions++;
            TextComposer t = _text;
            ItemCatalog catalog = economy.Catalog;
            Stockpile stock = economy.Base;
            int delegated = 0;
            for (int i = 0; i < _delegations.Length; i++)
            {
                DelegationRow row = _delegations[i];
                row.On = state.IsDelegated(row.Delegation);
                row.StateText = row.On ? "DELEGADA" : "EN EL MANDO";
                row.ActionText = row.On ? "RETIRAR" : "DELEGAR";
                if (row.On) delegated++;
            }

            if (delegated == 0)
            {
                SummaryText = "DIRECCIÓN DE PRODUCCIÓN: SIN COMPETENCIAS DELEGADAS. EL MANDO DA TODAS LAS ÓRDENES";
            }
            else
            {
                AddCount(t.Begin().Add("DIRECCIÓN DE PRODUCCIÓN: "), delegated, "COMPETENCIA DELEGADA", "COMPETENCIAS DELEGADAS");
                AddCount(t.Add(" · "), state.OrdersApplied, "ORDEN", "ÓRDENES");
                AddCount(t.Add(" · "), state.WorksDone, "OBRA", "OBRAS");
                AddCount(t.Add(" · "), state.Acopios, "ACOPIO", "ACOPIOS");
                AddCount(t.Add(" · "), state.TargetsSet, "AJUSTE DE TOPE", "AJUSTES DE TOPE");
                if (state.WorksDeferred > 0) AddCount(t.Add(" · "), state.WorksDeferred, "OBRA APLAZADA", "OBRAS APLAZADAS");
                if (state.CommissionsBuilt > 0) AddCount(t.Add(" · "), state.CommissionsBuilt, "ENCARGO LEVANTADO", "ENCARGOS LEVANTADOS");
                SummaryText = t.Text(SummaryText);
            }

            CoverageHours = state.CoverageHours;
            int raised = state.RaisedCount;
            AddHours(t.Begin().Add("COBERTURA DE EQUILIBRIO: "), state.CoverageHours).Add(" DEL CONSUMO NOMINAL");
            if (raised > 0) AddCount(t.Add(" · "), raised, "ARTÍCULO ELEVADO", "ARTÍCULOS ELEVADOS").Add(" POR FRENAR A SUS CONSUMIDORES");
            CoverageText = t.Text(CoverageText);

            // Acopio en curso.
            AcopioActive = state.AcopioActive;
            AcopioProgress = 0;
            if (AcopioActive)
            {
                t.Begin().Add("ACOPIO PARA ").Add(state.AcopioText);
                if (state.AcopioCost != null)
                {
                    for (int i = 0; i < state.AcopioCost.Count; i++)
                    {
                        ItemAmount a = state.AcopioCost[i];
                        double have = stock.Get(a.Item);
                        t.Add(i == 0 ? ": " : " · ").Add(catalog[a.Item].Abbreviation).Add(' ');
                        AddNumber(AddNumber(t, Math.Min(have, a.Amount)).Add('/'), a.Amount);
                    }
                }

                AcopioProgress = Progress(state, stock);
                AcopioText = t.Add(" · ").Add(state.Minute - state.AcopioSince).Add(" DE ").Add(state.AcopioMinutesAllowed).Add(" MIN").Text(AcopioText);
                t.Begin();
                for (int i = 0; i < state.Paused.Count; i++)
                {
                    ProductionLine l;
                    if (!lines.TryGet(state.Paused[i], out l)) continue;
                    t.Add(t.Length == 0 ? "PARADAS HASTA REUNIRLO: " : ", ").Add(l.Callsign);
                }

                PausedText = t.Length > 0 ? t.Text(PausedText) : "SIN LÍNEAS PARADAS: SE ESPERA A LA FABRICACIÓN";
            }
            else
            {
                AcopioText = string.Empty;
                PausedText = string.Empty;
            }

            // Encargo del mando.
            CommissionActive = state.HasCommission;
            if (CommissionActive)
            {
                LineDefinition def;
                RecipeDefinition recipe = null;
                t.Begin().Add("ENCARGO DEL MANDO: ");
                if (lines.Definitions.TryGet(state.CommissionType, out def))
                {
                    if (state.CommissionRecipe != null) lines.Recipes.TryGet(state.CommissionRecipe, out recipe);
                    DirectorateState.AddCommissionText(t, def, recipe);
                }
                else
                {
                    t.Add(state.CommissionType);
                }

                string status = state.AcopioCommission ? "EN ACOPIO"
                    : state.AcopioActive ? "A LA ESPERA DEL ACOPIO EN CURSO"
                    : def != null && stock.CanAfford(def.BuildCost) ? "MATERIAL REUNIDO: SE LEVANTA EN LA PRÓXIMA OBRA"
                    : "SIN MATERIAL: ACOPIO EN LA PRÓXIMA OBRA";
                CommissionText = AddAge(t.Add(" · RECIBIDO "), state.Minute - state.CommissionSince).Add(" · ").Add(status).Text(CommissionText);
            }
            else
            {
                CommissionText = "SIN ENCARGOS DEL MANDO";
            }

            // Próxima obra.
            if (!state.IsDelegated(Delegation.Works))
            {
                WorksText = "OBRAS EN EL MANDO: LA DIRECCIÓN NO ORDENA AMPLIACIONES NI CONSTRUCCIONES";
            }
            else if (AcopioActive)
            {
                WorksText = "OBRAS: ACOPIO EN CURSO";
            }
            else if (CommissionActive)
            {
                WorksText = "PRÓXIMA OBRA: ENCARGO DEL MANDO · OBRAS PROPIAS EN ESPERA";
            }
            else if (primary == null || primary.Worst == null)
            {
                WorksText = "OBRAS: SIN CUELLO DE BOTELLA PRINCIPAL";
            }
            else if (!LineDiagnosis.IsWork(primary.Worst.Remedy))
            {
                WorksText = DiagnosisText.AddRemedy(t.Begin().Add("OBRAS: EL CUELLO DE BOTELLA PRINCIPAL NO SE RESUELVE CON OBRA ("), primary.Worst, catalog).Add(')').Text(WorksText);
            }
            else
            {
                int sustained = diag.SustainedMinutes(primary);
                long wait = DirectorateState.WorkIntervalMinutes - (state.Minute - state.LastWorkMinute);
                DiagnosisText.AddRemedy(t.Begin().Add("PRÓXIMA OBRA: "), primary.Worst, catalog);
                if (sustained < DirectorateState.SustainMinutes) t.Add(" · CUELLO DE BOTELLA SOSTENIDO ").Add(sustained).Add(" DE ").Add(DirectorateState.SustainMinutes).Add(" MIN");
                if (wait > 0) t.Add(" · INTERVALO ENTRE OBRAS: ").Add(wait).Add(" MIN");
                WorksText = t.Text(WorksText);
            }

            // Líneas con tope de equilibrio.
            int n = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.DirectedTarget || !l.HasTarget) continue;
                if (n == _balance.Count) _balance.Add(new BalanceRow());
                BalanceRow row = _balance[n++];
                ItemId item = l.Recipe.Outputs[0].Item;
                double demand = diag.Demand(item), have = stock.Get(item);
                row.Key = l.Key;
                row.Callsign = l.Callsign;
                row.ItemName = catalog[item].Name;
                row.Fill = Math.Min(1, have / Math.Max(1e-9, l.TargetStock));
                row.Raised = state.CoverageOf(item) > state.CoverageHours + 1e-9;
                AddUnit(AddNumber(t.Begin().Add("TOPE "), l.TargetStock), catalog, item);
                if (demand > 1e-9) t.Add(" · ").Add(l.TargetStock / demand, "0.0").Add(" H DE CONSUMO");
                if (row.Raised) AddHours(t.Add(" · COBERTURA ELEVADA A "), state.CoverageOf(item));
                row.TargetText = t.Text(row.TargetText);
                AddUnit(AddNumber(t.Begin().Add("EXISTENCIAS "), have), catalog, item).Add(" (").Add(Math.Round(row.Fill * 100), "0").Add(" % DEL TOPE)");
                row.StockText = t.Text(row.StockText);
                AddNumber(AddNumber(t.Begin().Add("FABRICACIÓN "), diag.Supply(item)).Add("/H · CONSUMO "), demand).Add("/H");
                row.FlowText = t.Text(row.FlowText);
            }

            if (_balance.Count > n) _balance.RemoveRange(n, _balance.Count - n);

            // Diario, de lo más reciente a lo más antiguo: la edad que ya decía otra fila conserva su cadena.
            IReadOnlyList<DirectorateEntry> entries = state.Journal;
            int shown = Math.Min(MaxJournal, entries.Count);
            _old.Clear();
            for (int i = 0; i < _journal.Count; i++) _old.Add(_journal[i].AgeText);
            for (int i = 0; i < shown; i++)
            {
                if (i == _journal.Count) _journal.Add(new JournalRow());
                DirectorateEntry e = entries[entries.Count - 1 - i];
                JournalRow row = _journal[i];
                row.Kind = e.Kind;
                if (!string.Equals(row.Text, e.Text, StringComparison.Ordinal)) row.Text = e.Text;
                long age = state.Minute - e.Minute;
                row.AgeText = age <= 0 ? "AHORA" : Kept(AddAge(t.Begin(), age), _old, i);
                row.Style = StyleOf(e.Kind);
            }

            _old.Clear();
            if (_journal.Count > shown) _journal.RemoveRange(shown, _journal.Count - shown);

            DashboardText = delegated == 0 ? "DIRECCIÓN: SIN COMPETENCIAS DELEGADAS" : AddDashboard(t.Begin(), state, stock).Text(DashboardText);
        }

        /// <summary>
        /// <see cref="DashboardText"/> compuesto en <paramref name="into"/> desde el estado de la dirección, sin su panel (0.0.96): el
        /// cuadro de mando solo muestra esta línea, y antes guardaba un panel entero que componía el diario, las competencias y el
        /// acopio para ella. Sin dirección de producción no añade nada.
        /// </summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            DirectorateState state;
            EconomyState economy;
            if (!Active(game, out state, out economy)) return into;
            for (int i = 0; i < All.Length; i++)
            {
                if (state.IsDelegated(All[i])) return AddDashboard(into, state, economy.Base);
            }

            return into.Add("DIRECCIÓN: SIN COMPETENCIAS DELEGADAS");
        }

        /// <summary>Hay un acopio en curso (<see cref="AcopioActive"/>), sin componer el panel (0.0.96).</summary>
        public static bool DashboardAlert(GameManager game)
        {
            DirectorateState state;
            EconomyState economy;
            return Active(game, out state, out economy) && state.AcopioActive;
        }

        /// <summary>El panel se muestra: dirección, diagnóstico, economía y líneas, y la dirección autorizada.</summary>
        private static bool Active(GameManager game, out DirectorateState state, out EconomyState economy)
        {
            DiagnosticsState diag;
            LineState lines;
            economy = null;
            state = null;
            return game != null && game.Context.Services.TryGet(out state) && game.Context.Services.TryGet(out diag)
                && game.Context.Services.TryGet(out economy) && game.Context.Services.TryGet(out lines) && DirectorateState.IsActive(game.Context);
        }

        /// <summary>"DIRECCIÓN: ÓRDENES · OBRAS · 3 ÓRDENES · 1 OBRA · ACOPIO PARA … (40 %)", con alguna competencia delegada.</summary>
        private static TextComposer AddDashboard(TextComposer into, DirectorateState state, Stockpile stock)
        {
            into.Add("DIRECCIÓN: ");
            int named = 0;
            for (int i = 0; i < All.Length; i++)
            {
                if (!state.IsDelegated(All[i])) continue;
                if (named++ > 0) into.Add(" · ");
                into.Add(ShortName(All[i]));
            }

            AddCount(into.Add(" · "), state.OrdersApplied, "ORDEN", "ÓRDENES");
            AddCount(into.Add(" · "), state.WorksDone, "OBRA", "OBRAS");
            if (state.AcopioActive) into.Add(" · ACOPIO PARA ").Add(state.AcopioText).Add(" (").Add(Math.Round(Progress(state, stock) * 100), "0").Add(" %)");
            return into;
        }

        /// <summary>
        /// Lo reunido del acopio en [0, 1]: la fracción del artículo más corto. Empieza en 1 y solo baja, así que un artículo de
        /// sobra no la sube (hasta la 0.0.96 cada fracción se topaba antes en 1, y sobraba).
        /// </summary>
        private static double Progress(DirectorateState state, Stockpile stock)
        {
            double worst = 1;
            if (state.AcopioCost == null) return worst;
            for (int i = 0; i < state.AcopioCost.Count; i++)
            {
                ItemAmount a = state.AcopioCost[i];
                worst = Math.Min(worst, a.Amount > 1e-9 ? stock.Get(a.Item) / a.Amount : 1);
            }

            return worst;
        }

        /// <summary>La cadena de <paramref name="old"/> que dice lo que hay en el búfer, antes la de la misma fila; o una nueva.</summary>
        private static string Kept(TextComposer t, List<string> old, int row)
        {
            if (row < old.Count && t.Matches(old[row])) return old[row];
            for (int i = 0; i < old.Count; i++)
            {
                if (t.Matches(old[i])) return old[i];
            }

            return t.ToString();
        }

        private void Sig(double value)
        {
            if (!_signature[_slot].Equals(value))
            {
                _signature[_slot] = value;
                _changed = true;
            }

            _slot++;
        }

        public static string DelegationName(Delegation d)
        {
            switch (d)
            {
                case Delegation.Orders: return "ÓRDENES DEL DIAGNÓSTICO";
                case Delegation.Works: return "OBRAS Y ACOPIOS";
                default: return "EQUILIBRIO DE EXISTENCIAS";
            }
        }

        /// <summary>"2 H", "1.5 H".</summary>
        public static string Hours(double hours) => hours.ToString("0.#", CultureInfo.InvariantCulture) + " H";

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(hours, "0.#").Add(" H");
        }

        private static string ShortName(Delegation d) => d == Delegation.Orders ? "ÓRDENES" : d == Delegation.Works ? "OBRAS" : "EQUILIBRIO";

        private static string Describe(Delegation d)
        {
            switch (d)
            {
                case Delegation.Orders:
                    return "UTILLAJE, MANTENIMIENTO, PRIORIDAD ELÉCTRICA Y DE LLENADO DE LOS RECURSOS QUE FRENAN UN CUARTO DE LÍNEA. NO PONE EN MARCHA LO QUE PARÓ EL MANDO NI TOCA SUS TOPES.";
                case Delegation.Works:
                    return "LA OBRA DEL CUELLO DE BOTELLA PRINCIPAL SOSTENIDO MEDIA HORA, UNA POR HORA COMO MUCHO. SI FALTA MATERIAL, ACOPIO: PARA HASTA 2 H LAS LÍNEAS QUE LO GASTAN SIN FABRICARLO.";
                default:
                    return "TOPE DE LAS LÍNEAS QUE TRANSFORMAN PRODUCTOS INTERMEDIOS: HORAS DE COBERTURA DEL CONSUMO NOMINAL, ENTRE DOS CICLOS Y EL 90 % DEL DEPÓSITO. LA MATERIA PRIMA SE ACOPIA HASTA LLENAR.";
            }
        }

        private static string StyleOf(DirectorateEntryKind kind)
        {
            switch (kind)
            {
                case DirectorateEntryKind.Work: return "work";
                case DirectorateEntryKind.Acopio: return "acopio";
                case DirectorateEntryKind.Balance:
                case DirectorateEntryKind.Coverage: return "balance";
                case DirectorateEntryKind.Refused: return "refused";
                case DirectorateEntryKind.Commission: return "work";
                default: return "order";
            }
        }

        /// <summary>"AHORA", "HACE 42 MIN", "HACE 2 H 05".</summary>
        public static string Age(long minutes)
        {
            if (minutes <= 0) return "AHORA";
            if (minutes < 60) return "HACE " + minutes + " MIN";
            return "HACE " + (minutes / 60) + " H " + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Age"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddAge(TextComposer into, long minutes)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (minutes <= 0) return into.Add("AHORA");
            if (minutes < 60) return into.Add("HACE ").Add(minutes).Add(" MIN");
            return into.Add("HACE ").Add(minutes / 60).Add(" H ").Add(minutes % 60, "00");
        }

        private static TextComposer AddUnit(TextComposer into, ItemCatalog catalog, ItemId item)
        {
            string unit = catalog[item].Unit;
            return string.IsNullOrEmpty(unit) ? into : into.Add(' ').Add(unit);
        }

        private static TextComposer AddCount(TextComposer into, int n, string one, string many) => into.Add((long)n, "0").Add(' ').Add(n == 1 ? one : many);

        /// <summary>"42", "2.5", "1 250": las cantidades del panel.</summary>
        public static string Number(double v)
        {
            if (Math.Abs(v) >= 100) return Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');
            return v.ToString(Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (Math.Abs(v) >= 100)
            {
                int start = into.Length;
                return into.Add(Math.Round(v), "#,0").Replace(start, ',', ' ');
            }

            return into.Add(v, Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.0");
        }

        // ---- Órdenes del mando ----

        public static SetDelegationCommand SetDelegation(GameManager game, Delegation delegation, bool enabled)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetDelegationCommand(delegation, enabled);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Siguiente cobertura de la escala 1 → 2 → 4 → 8 → 1 H.</summary>
        public static SetCoverageCommand CycleCoverage(GameManager game, double current)
        {
            if (game == null || game.State != GameState.Running) return null;
            double[] steps = DirectorateState.CoverageSteps;
            int i = Array.IndexOf(steps, current);
            var cmd = new SetCoverageCommand(steps[(i + 1) % steps.Length]);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Encarga a la dirección la línea del tipo con su utillaje de serie.</summary>
        public static CommissionBuildCommand Commission(GameManager game, string typeId)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(typeId)) return null;
            var cmd = new CommissionBuildCommand(typeId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelCommissionCommand CancelCommission(GameManager game)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new CancelCommissionCommand();
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelAcopioCommand CancelAcopio(GameManager game)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new CancelAcopioCommand();
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
