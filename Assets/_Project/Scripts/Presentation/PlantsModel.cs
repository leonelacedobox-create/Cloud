using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Plants;

namespace Retaguardia.Presentation
{
    /// <summary>Situación de un hito en la pista de la planta.</summary>
    public enum MilestoneMark
    {
        /// <summary>Nivel aún no alcanzado.</summary>
        Pending = 0,

        /// <summary>Alcanzado, reforma sin ordenar.</summary>
        Reached = 1,

        /// <summary>Reforma en curso.</summary>
        Reforming = 2,

        /// <summary>Reforma concluida.</summary>
        Done = 3,
    }

    /// <summary>Hito de la pista de una planta.</summary>
    public sealed class MilestoneMarkView
    {
        public int Level { get; internal set; }

        /// <summary>"NV 25".</summary>
        public string LevelText { get; internal set; }

        public string Name { get; internal set; }

        public MilestoneMark Mark { get; internal set; }

        /// <summary>Posición en la pista (nivel / 100).</summary>
        public double Position { get; internal set; }
    }

    /// <summary>Tarjeta de una planta en INDUSTRIA.</summary>
    public sealed class PlantCard
    {
        private readonly List<MilestoneMarkView> _marks = new List<MilestoneMarkView>();

        internal long StatusKey = -1;
        internal int ReformKey = -1;
        internal int AppliedKey = -1;

        public string PlantId { get; internal set; }

        public string LineId { get; internal set; }

        /// <summary>Indicativo de las líneas de la planta ("PRN").</summary>
        public string Code { get; internal set; }

        public string Title { get; internal set; }

        public int Level { get; internal set; }

        /// <summary>"NIVEL 12".</summary>
        public string LevelText { get; internal set; }

        /// <summary>Avance dentro del nivel (0..1).</summary>
        public double Progress { get; internal set; }

        /// <summary>Avance hacia el nivel 100 (0..1) para la pista de hitos.</summary>
        public double TrackProgress { get; internal set; }

        /// <summary>"34.2 / 41.0 H-MÁQUINA AL NIVEL 13 · TOTAL 212 H · 3 LÍNEAS, 14 MÁQUINAS".</summary>
        public string ProgressText { get; internal set; }

        public IReadOnlyList<MilestoneMarkView> Marks => _marks;

        internal List<MilestoneMarkView> MarkList => _marks;

        /// <summary>"REFORMA NV 25 · ALIMENTADOR DE DOBLE CARRIL" (vacío con todo reformado).</summary>
        public string ReformTitle { get; internal set; } = string.Empty;

        /// <summary>Efectos y utillajes de la reforma pendiente.</summary>
        public string ReformEffects { get; internal set; } = string.Empty;

        public string ReformDescription { get; internal set; } = string.Empty;

        /// <summary>"COSTE 320 KG CHATARRA, ... · 60 MIN CON LAS LÍNEAS PRN PARADAS".</summary>
        public string ReformCost { get; internal set; } = string.Empty;

        /// <summary>"DISPONIBLE", "REQUIERE NIVEL 25 · FALTAN 34 H-MÁQUINA", "EN CURSO 45% · 12 MIN"...</summary>
        public string ReformStatus { get; internal set; } = string.Empty;

        public bool CanReform { get; internal set; }

        public bool InReform { get; internal set; }

        public double ReformProgress { get; internal set; }

        /// <summary>Hito alcanzado pendiente de reforma (aviso ámbar).</summary>
        public bool ReformDue { get; internal set; }

        /// <summary>"VIGENTE: CADENCIA DE PRENSA +15% · UTILLAJE 9MM BM, 5.56 BM" o "SIN REFORMAS".</summary>
        public string AppliedText { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// PLANTAS DE PRODUCCIÓN (0.0.21) en INDUSTRIA: nivel por horas-máquina, pista de hitos
    /// 10/25/50/100 y ficha de la siguiente reforma con su coste, efectos y la orden de reforma.
    /// Los textos solo se recomponen cuando cambian sus cifras.
    /// </summary>
    public sealed class PlantsModel
    {
        private readonly List<PlantCard> _cards = new List<PlantCard>();
        private readonly StringBuilder _sb = new StringBuilder();

        // 0.0.94: el resumen y el progreso de cada planta se componen aquí; solo se crea la cadena del que dice otra cosa.
        private readonly TextComposer _text = new TextComposer();
        private int _summaryKey = -1;

        public bool Visible { get; private set; }

        /// <summary>"PLANTAS 4 · NIVEL MEDIO 14 · REFORMAS DISPONIBLES 2 · EN REFORMA 1 · CONCLUIDAS 3".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<PlantCard> Cards => _cards;

        /// <summary>Plantas con un hito alcanzado sin reformar.</summary>
        public int DueCount { get; private set; }

        public int ReformingCount { get; private set; }

        public void Refresh(GameManager game)
        {
            PlantState plants;
            LineState lines;
            EconomyState economy;
            if (!game.Context.Services.TryGet(out plants) || !game.Context.Services.TryGet(out lines) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _cards.Clear();
                return;
            }

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            ItemCatalog items = economy.Catalog;
            int n = 0, due = 0, reforming = 0, done = 0, levels = 0;
            for (int i = 0; i < plants.Plants.Count; i++)
            {
                PlantRecord p = plants.Plants[i];
                if (!Shown(p, lines, unlocks)) continue;
                if (n == _cards.Count) _cards.Add(new PlantCard());
                PlantCard c = _cards[n++];
                Bind(c, p, lines, economy, items, game.Context);
                levels += p.Level;
                if (c.ReformDue) due++;
                if (p.InReform) reforming++;
                done += p.Reforms;
            }

            if (_cards.Count > n) _cards.RemoveRange(n, _cards.Count - n);
            Visible = n > 0;
            DueCount = due;
            ReformingCount = reforming;
            int key = n == 0 ? 0 : (((n * 101 + levels) * 31 + due) * 31 + reforming) * 101 + done;
            if (key != _summaryKey)
            {
                _summaryKey = key;
                // 0.0.94: compuesto; si la clave cambia y el texto no (el nivel medio redondea), conserva su cadena.
                SummaryText = n == 0 ? string.Empty : AddSummary(_text.Begin(), n, levels, due, reforming, done).Text(SummaryText);
            }
        }

        /// <summary>
        /// <see cref="SummaryText"/> compuesto en <paramref name="into"/> desde el estado de las plantas, sin sus tarjetas (0.0.94): el
        /// cuadro de mando solo muestra esta línea, y antes guardaba un panel entero que componía cada tarjeta para ella. Sin plantas
        /// a la vista no añade nada.
        /// </summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            int n, levels, due, reforming, done;
            return Count(game, out n, out levels, out due, out reforming, out done) && n > 0 ? AddSummary(into, n, levels, due, reforming, done) : into;
        }

        /// <summary>Alguna planta a la vista tiene un hito alcanzado sin reformar (<see cref="DueCount"/>), sin componer el panel (0.0.94).</summary>
        public static bool DashboardAlert(GameManager game)
        {
            int n, levels, due, reforming, done;
            return Count(game, out n, out levels, out due, out reforming, out done) && due > 0;
        }

        /// <summary>Las cuentas del resumen, con las plantas que muestra el panel; false sin plantas, líneas o economía.</summary>
        private static bool Count(GameManager game, out int n, out int levels, out int due, out int reforming, out int done)
        {
            n = levels = due = reforming = done = 0;
            PlantState plants;
            LineState lines;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out plants) || !game.Context.Services.TryGet(out lines) || !game.Context.Services.TryGet(out economy))
            {
                return false;
            }

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            for (int i = 0; i < plants.Plants.Count; i++)
            {
                PlantRecord p = plants.Plants[i];
                if (!Shown(p, lines, unlocks)) continue;
                n++;
                levels += p.Level;
                if (p.ReformAvailable) due++;
                if (p.InReform) reforming++;
                done += p.Reforms;
            }

            return true;
        }

        /// <summary>El panel muestra las plantas autorizadas y las que ya tienen líneas u horas.</summary>
        private static bool Shown(PlantRecord p, LineState lines, IUnlockQuery unlocks)
        {
            LineDefinition line = p.Line;
            bool unlocked = line.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(line.RequiredUnlock));
            return unlocked || lines.CountOf(line.Id) > 0 || p.Hours > 0;
        }

        /// <summary>"PLANTAS 4 · NIVEL MEDIO 14 · REFORMAS DISPONIBLES 2 · EN REFORMA 1 · CONCLUIDAS 3".</summary>
        private static TextComposer AddSummary(TextComposer into, int n, int levels, int due, int reforming, int done)
        {
            return into.Add("PLANTAS ").Add(n).Add(" · NIVEL MEDIO ").Add(Math.Floor((double)levels / n), "0")
                .Add(" · REFORMAS DISPONIBLES ").Add(due).Add(" · EN REFORMA ").Add(reforming).Add(" · CONCLUIDAS ").Add(done);
        }

        private void Bind(PlantCard c, PlantRecord p, LineState lines, EconomyState economy, ItemCatalog items, SimulationContext context)
        {
            PlantDefinition def = p.Definition;
            if (c.PlantId != def.Id)
            {
                c.PlantId = def.Id;
                c.LineId = def.Line.Id;
                c.Code = def.Line.Abbreviation;
                c.Title = def.Name;
                c.StatusKey = -1;
                c.ReformKey = c.AppliedKey = -1;
                c.Level = 0;
            }

            if (c.Level != p.Level || c.LevelText == null)
            {
                c.Level = p.Level;
                c.LevelText = "NIVEL " + p.Level.ToString(CultureInfo.InvariantCulture);
            }

            c.Progress = p.LevelProgress;
            c.TrackProgress = (p.Level - 1 + (p.AtMaxLevel ? 0 : p.LevelProgress)) / (PlantDefinition.MaxLevel - 1);
            int count = 0, machines = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (lines.Lines[i].Definition != def.Line) continue;
                count++;
                machines += lines.Lines[i].Machines;
            }

            // Compuesto en cada refresco y guardado si dice lo mismo (0.0.94). Antes, hasta la 0.0.94, solo se recomponía al
            // cambiar las décimas enteras de horas, pero el texto las redondea: de x,x5 a la décima siguiente seguía atrasado.
            TextComposer t = _text.Begin();
            if (p.AtMaxLevel)
            {
                AddHours(t.Add("NIVEL MÁXIMO · TOTAL "), p.Hours).Add(" H-MÁQUINA · ");
            }
            else
            {
                AddHours(t, Math.Max(0, p.LevelDone)).Add(" / ");
                AddHours(t, p.LevelSpan).Add(" H-MÁQUINA AL NIVEL ").Add(p.Level + 1).Add(" · TOTAL ");
                AddHours(t, p.Hours).Add(" H · ");
            }

            if (count == 0) t.Add("SIN LÍNEAS");
            else t.Add(count).Add(count == 1 ? " LÍNEA, " : " LÍNEAS, ").Add(machines).Add(machines == 1 ? " MÁQUINA" : " MÁQUINAS");
            c.ProgressText = t.Text(c.ProgressText);

            BindMarks(c, p);
            BindReform(c, p, economy, items, context);
            BindApplied(c, p, items);
        }

        private static void BindMarks(PlantCard c, PlantRecord p)
        {
            IReadOnlyList<PlantMilestone> list = p.Definition.Milestones;
            List<MilestoneMarkView> marks = c.MarkList;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == marks.Count) marks.Add(new MilestoneMarkView());
                MilestoneMarkView v = marks[i];
                PlantMilestone m = list[i];
                if (v.Level != m.Level || v.LevelText == null)
                {
                    v.Level = m.Level;
                    v.LevelText = "NV " + m.Level.ToString(CultureInfo.InvariantCulture);
                    v.Position = (double)(m.Level - 1) / (PlantDefinition.MaxLevel - 1);
                }

                // El nombre es el del hito, sin más: antes de la 0.0.94 se guardaba con el nivel y, si la tarjeta pasaba a otra
                // planta con los mismos niveles de hito, seguía con los nombres de la anterior.
                v.Name = m.Name;

                v.Mark = p.ReformedLevel >= m.Level ? MilestoneMark.Done
                    : p.Reforming == m ? MilestoneMark.Reforming
                    : p.Level >= m.Level ? MilestoneMark.Reached
                    : MilestoneMark.Pending;
            }

            if (marks.Count > list.Count) marks.RemoveRange(list.Count, marks.Count - list.Count);
        }

        private void BindReform(PlantCard c, PlantRecord p, EconomyState economy, ItemCatalog items, SimulationContext context)
        {
            PlantMilestone m = p.Reforming ?? p.PendingMilestone;
            c.InReform = p.InReform;
            c.ReformProgress = p.ReformProgress;
            c.ReformDue = p.ReformAvailable;
            if (m == null)
            {
                c.ReformKey = 0;
                c.ReformTitle = "TODAS LAS REFORMAS CONCLUIDAS";
                c.ReformEffects = c.ReformDescription = c.ReformCost = c.ReformStatus = string.Empty;
                c.CanReform = false;
                return;
            }

            if (c.ReformKey != m.Level)
            {
                c.ReformKey = m.Level;
                c.StatusKey = -1;
                c.ReformTitle = "REFORMA NV " + m.Level.ToString(CultureInfo.InvariantCulture) + " · " + m.Name;
                c.ReformEffects = Effects(m, items);
                c.ReformDescription = m.Description;
                c.ReformCost = "COSTE " + m.Cost.Describe(items) + " · " + PlantState.Num(m.Minutes) + " MIN CON LAS LÍNEAS " + p.Line.Abbreviation + " PARADAS";
            }

            ReformOrderStatus status = PlantReformCommand.Check(context, p.Definition.Id, false);
            c.CanReform = status == ReformOrderStatus.Done;
            long key;
            switch (status)
            {
                case ReformOrderStatus.InProgress:
                    // Compuesto en cada refresco y guardado si dice lo mismo (0.0.94). Antes solo se recomponía al cambiar el
                    // minuto que falta, y el porcentaje avanza varias veces por minuto: decía «EN CURSO 0 %» hasta el minuto siguiente.
                    c.StatusKey = 1;
                    NumberFormatter.AddPercent(_text.Begin().Add("EN CURSO "), p.ReformProgress).Add(" · ").Add(Math.Ceiling(p.ReformRemaining), "0").Add(" MIN");
                    c.ReformStatus = _text.Text(c.ReformStatus);
                    break;
                case ReformOrderStatus.NotReached:
                    double left = Math.Max(0, p.Definition.HoursForLevel(m.Level) - p.Hours);
                    key = 2_000_000 + (long)Math.Ceiling(left);
                    if (key != c.StatusKey)
                    {
                        // 0.0.94: compuesto; asignaba la cadena, el número de horas y la lista de la concatenación cada
                        // vez que faltaba una hora menos. Si la hora cambia y el texto no (de mil horas arriba se
                        // escriben en miles), conserva su cadena.
                        c.StatusKey = key;
                        AddHours(_text.Begin().Add("REQUIERE NIVEL ").Add((long)m.Level, "0").Add(" · FALTAN "), Math.Ceiling(left)).Add(" H-MÁQUINA");
                        c.ReformStatus = _text.Text(c.ReformStatus);
                    }

                    break;
                case ReformOrderStatus.InsufficientResources:
                    key = 3_000_000 + ShortfallKey(economy, m.Cost);
                    if (key != c.StatusKey)
                    {
                        // 0.0.94: compuesto, sin el lote de lo que falta. Cada clave nueva es otra falta y dice otro texto:
                        // ninguna reforma pide mil unidades de nada, que se escribirían en miles.
                        c.StatusKey = key;
                        c.ReformStatus = AddShortfall(_text.Begin().Add("RECURSOS INSUFICIENTES · FALTAN "), economy, m.Cost, items).ToString();
                    }

                    break;
                case ReformOrderStatus.Locked:
                    if (c.StatusKey != 4) c.ReformStatus = "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO";
                    c.StatusKey = 4;
                    break;
                default:
                    if (c.StatusKey != 5) c.ReformStatus = "DISPONIBLE · ORDENAR REFORMA PARA LAS LÍNEAS " + p.Line.Abbreviation;
                    c.StatusKey = 5;
                    break;
            }
        }

        private void BindApplied(PlantCard c, PlantRecord p, ItemCatalog items)
        {
            if (c.AppliedKey == p.ReformedLevel) return;
            c.AppliedKey = p.ReformedLevel;
            _sb.Length = 0;
            IReadOnlyList<PlantMilestone> list = p.Definition.Milestones;
            for (int i = 0; i < list.Count && list[i].Level <= p.ReformedLevel; i++)
            {
                if (_sb.Length > 0) _sb.Append(" · ");
                _sb.Append(Effects(list[i], items));
            }

            c.AppliedText = _sb.Length == 0 ? "SIN REFORMAS" : "VIGENTE: " + _sb;
        }

        /// <summary>"CADENCIA DE PRENSA +15%" · "UTILLAJE 9MM BM, 5.56 BM".</summary>
        public static string Effects(PlantMilestone m, ItemCatalog items)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < m.Effects.Count; i++)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(StatLabels.DescribeEffect(m.Effects[i]));
            }

            for (int i = 0; i < m.Recipes.Count; i++)
            {
                sb.Append(i == 0 ? (sb.Length > 0 ? " · UTILLAJE " : "UTILLAJE ") : ", ");
                sb.Append(LinesModel.ShortLabel(m.Recipes[i], items));
            }

            return sb.ToString();
        }

        private static long ShortfallKey(EconomyState economy, ItemBundle cost)
        {
            // Con el mismo umbral que el texto (0.0.94): una falta de hasta 1e-9 no se escribe, pero Math.Ceiling la contaba como
            // una unidad; cuando faltaba una de verdad la clave no cambiaba y el texto seguía sin nombrar el artículo.
            long key = 0;
            for (int i = 0; i < cost.Count; i++)
            {
                double missing = cost[i].Amount - economy.Base.Get(cost[i].Item);
                key = key * 1009 + (missing > 1e-9 ? (long)Math.Ceiling(missing) : 0);
            }

            return key & 0xFFFFFFFFFFFL;
        }

        /// <summary>
        /// Lo que falta en Base Central para el coste, en unidades enteras: "3 U REPUESTOS, 12 KG LATÓN", o "NADA". Es el
        /// texto del lote de lo que falta (<c>new ItemBundle(faltas).Describe(items)</c>), compuesto en
        /// <paramref name="into"/> sin crear el lote ni cadenas (0.0.94); el coste ya viene sin repetidos y en el orden del lote.
        /// </summary>
        private static TextComposer AddShortfall(TextComposer into, EconomyState economy, ItemBundle cost, ItemCatalog items)
        {
            int written = 0;
            for (int i = 0; i < cost.Count; i++)
            {
                double missing = cost[i].Amount - economy.Base.Get(cost[i].Item);
                if (!(missing > 1e-9)) continue;
                if (written++ > 0) into.Add(", ");
                ItemBundle.AddDescribeSingle(into, items, cost[i].Item, Math.Ceiling(missing));
            }

            return written == 0 ? into.Add("NADA") : into;
        }

        /// <summary>"0.4", "12.6", "212", "1.2 k".</summary>
        public static string Hours(double hours)
        {
            if (hours < 100) return hours.ToString("0.0", CultureInfo.InvariantCulture);
            return NumberFormatter.Format(Math.Floor(hours));
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (hours < 100) return into.Add(hours, "0.0");
            return NumberFormatter.AddFormat(into, Math.Floor(hours));
        }

        /// <summary>Ordena la reforma del siguiente hito de la planta.</summary>
        public static PlantReformCommand Reform(GameManager game, string plantId)
        {
            var cmd = new PlantReformCommand(plantId);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
