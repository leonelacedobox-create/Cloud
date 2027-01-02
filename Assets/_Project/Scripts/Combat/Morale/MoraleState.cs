using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Combat.Morale
{
    /// <summary>Un factor del objetivo de moral con sus puntos (para partes y pantalla).</summary>
    public struct MoraleFactor
    {
        public MoraleFactor(string name, double points)
        {
            Name = name;
            Points = points;
        }

        public string Name { get; }

        public double Points { get; }
    }

    /// <summary>Orden de rancho caliente de un sector y su último servicio (0.0.58).</summary>
    public sealed class SectorMess
    {
        internal SectorMess(FrontSector front)
        {
            Front = front;
        }

        public FrontSector Front { get; }

        public string Callsign => Front.Callsign;

        /// <summary>La cocina central envía el rancho caliente al sector cada día.</summary>
        public bool Ordered { get; internal set; }

        /// <summary>Minuto del último rancho servido (−1 ninguno).</summary>
        public long LastServed { get; internal set; } = -1;

        /// <summary>Hombres servidos en el último rancho.</summary>
        public int LastMen { get; internal set; }

        /// <summary>Raciones del último rancho.</summary>
        public double LastRations { get; internal set; }

        /// <summary>Parte servida del último rancho (0–1).</summary>
        public double LastShare { get; internal set; }

        public int TotalServed { get; internal set; }

        public double TotalRations { get; internal set; }
    }

    /// <summary>Cambio de nivel de moral de una escuadra o de la retaguardia.</summary>
    public sealed class MoraleChange
    {
        public long Minute { get; internal set; }

        /// <summary>Indicativo de la escuadra, o vacío para la retaguardia.</summary>
        public string Unit { get; internal set; } = string.Empty;

        public MoraleLevel From { get; internal set; }

        public MoraleLevel To { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Parte diario de moral (0600).</summary>
    public sealed class MoraleReport
    {
        public long Day { get; internal set; }

        public long Minute { get; internal set; }

        public double Rear { get; internal set; }

        public MoraleLevel RearLevel { get; internal set; }

        /// <summary>Moral media de las escuadras, por sus hombres presentes.</summary>
        public double Front { get; internal set; }

        /// <summary>Escuadras por nivel de moral (quebrantada … excelente).</summary>
        public int[] Levels { get; internal set; } = new int[5];

        /// <summary>Raciones del rancho caliente al frente en las 24 h del parte.</summary>
        public double Rations { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// MORAL OPERATIVA (0.0.58, servicio, guardado <c>cmb.morale</c>). La moral de cada escuadra se guarda con
    /// la guarnición. Aquí se lleva:
    /// <list type="bullet">
    /// <item>la moral de la retaguardia, que pasa a la jefatura de personal por <see cref="IRearMorale"/>;</item>
    /// <item>las noticias ya contadas: muertos del frente, sectores caídos y recapturados, hordas rechazadas
    /// y accidentes de servicio;</item>
    /// <item>las órdenes de rancho caliente por sector y sus servicios;</item>
    /// <item>los cambios de nivel y los partes diarios.</item>
    /// </list>
    /// Calcula el objetivo de moral de cada escuadra y de la retaguardia con sus factores.
    /// </summary>
    public sealed class MoraleState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "SECCIÓN DE PERSONAL";

        public const int MaxReports = 7;

        public const int MaxChanges = 16;

        private readonly ModifierRegistry _modifiers;
        private readonly List<SectorMess> _mess = new List<SectorMess>();
        private readonly List<MoraleReport> _reports = new List<MoraleReport>();
        private readonly List<MoraleChange> _changes = new List<MoraleChange>();
        private readonly bool[] _leaderSlot;

        public MoraleState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, ThreatState threat, ModifierRegistry modifiers)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Threat = threat;
            _modifiers = modifiers;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _mess.Add(new SectorMess(perimeter.Sectors[i]));
            _leaderSlot = new bool[catalog.Squads.Count];
            for (int i = 0; i < catalog.Squads.Count; i++)
            {
                SquadDefinition d = catalog.Squads[i];
                for (int k = 0; k < d.Slots.Count; k++) if (d.Slots[k].Role == CrewRole.Leader) _leaderSlot[i] = true;
            }

            if (catalog.RearMorale != null)
            {
                RearMorale = catalog.RearMorale.Start;
                RearTarget = RearMorale;
                RearLevel = catalog.MoraleLevelFor(RearMorale, MoraleLevel.Steady);
            }
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public ThreatState Threat { get; }

        /// <summary>Abastecimiento de los puestos de los sectores (lo pone el sistema; null sin logística).</summary>
        public ISectorSupply Supply { get; internal set; }

        /// <summary>Jefatura de personal de retaguardia (lo pone el sistema; null sin ella).</summary>
        public RearPersonnelState Rear { get; internal set; }

        public bool Configured => Catalog.HasMorale;

        /// <summary>Las noticias ya contadas tienen su punto de partida (primer ciclo).</summary>
        public bool Started { get; internal set; }

        /// <summary>Minuto de campaña del último ciclo.</summary>
        public long Now { get; internal set; } = -1;

        /// <summary>Moral que dan los condecorados (0.0.64, Junta de Recompensas); null sin junta.</summary>
        public IMoraleHonours Honours { get; internal set; }

        // ---------------------------------------------------------------- Retaguardia

        public double RearMorale { get; internal set; } = Squad.DefaultMorale;

        public MoraleLevel RearLevel { get; internal set; } = MoraleLevel.Steady;

        public double RearTarget { get; internal set; } = Squad.DefaultMorale;

        public double RearShock { get; internal set; }

        public double RearLift { get; internal set; }

        // ---------------------------------------------------------------- Noticias ya contadas

        public double SeenKilled { get; internal set; }

        public double SeenFalls { get; internal set; }

        public double SeenRecaptures { get; internal set; }

        public int SeenHordes { get; internal set; }

        public int SeenAccidents { get; internal set; }

        public int SeenEvacuated { get; internal set; }

        // ---------------------------------------------------------------- Totales

        public int TotalMeals { get; internal set; }

        /// <summary>Raciones del rancho caliente al frente desde el último parte de moral.</summary>
        public double DayRations { get; internal set; }

        public double TotalRations { get; internal set; }

        /// <summary>Cambios de nivel de moral (escuadras y retaguardia).</summary>
        public int TotalChanges { get; internal set; }

        /// <summary>Caídas de una escuadra o de la retaguardia a moral baja o quebrantada.</summary>
        public int TotalDrops { get; internal set; }

        /// <summary>Horas-escuadra con moral baja o peor (medida del desgaste moral del frente).</summary>
        public long LowHours { get; internal set; }

        public IReadOnlyList<SectorMess> Mess => _mess;

        /// <summary>Partes diarios de moral, el más reciente primero.</summary>
        public IReadOnlyList<MoraleReport> Reports => _reports;

        /// <summary>Cambios de nivel, el más reciente primero.</summary>
        public IReadOnlyList<MoraleChange> Changes => _changes;

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public SectorMess MessOf(FrontSector s)
        {
            for (int i = 0; i < _mess.Count; i++) if (_mess[i].Front == s) return _mess[i];
            return null;
        }

        public SectorMess FindMess(string sectorId)
        {
            for (int i = 0; i < _mess.Count; i++)
            {
                SectorMess m = _mess[i];
                if (m.Front.Sector.Id == sectorId || m.Callsign == sectorId) return m;
            }

            return null;
        }

        /// <summary>Puntos que suman los modificadores de moral (doctrina, mejoras; base 0).</summary>
        public double Bonus => _modifiers != null ? _modifiers.Apply(StatKeys.Morale, 0) : 0;

        /// <summary>Puntos que suman las disposiciones del mando solo al frente (0.0.65; base 0).</summary>
        public double FrontOrders => _modifiers != null ? _modifiers.Apply(StatKeys.MoraleFront, 0) : 0;

        /// <summary>Puntos que suman las disposiciones del mando solo a la retaguardia (0.0.65; base 0).</summary>
        public double RearOrders => _modifiers != null ? _modifiers.Apply(StatKeys.MoraleRear, 0) : 0;

        /// <summary>Término de las órdenes ejecutivas y de sus secuelas en el objetivo de moral.</summary>
        public const string OrdersTerm = "ÓRDENES DEL MANDO";

        // ---------------------------------------------------------------- Objetivos

        /// <summary>
        /// Objetivo de moral de una escuadra: base, fatiga, munición, mando, autonomía del puesto del sector,
        /// rancho caliente, golpes y alivios. Con <paramref name="parts"/> anota los factores que pesan.
        /// </summary>
        public double FrontTarget(Squad q, long now, List<MoraleFactor> parts = null)
        {
            MoraleDefinition f = Catalog.FrontMorale;
            if (f == null || q == null) return Squad.DefaultMorale;
            double t = f.Base + Bonus;
            if (parts != null && Bonus != 0) parts.Add(new MoraleFactor("DOCTRINA Y MEJORAS", Bonus));
            double orders = FrontOrders;
            if (orders != 0) t += Part(parts, OrdersTerm, orders);
            int fl = (int)q.FatigueLevel;
            if (fl < f.Fatigue.Count)
            {
                double v = f.Fatigue[fl];
                t += v;
                if (parts != null && v != 0) parts.Add(new MoraleFactor(FatigueTerm(q.FatigueLevel), v));
            }

            int ammo = (int)q.Ammo;
            if (ammo < f.Ammo.Count) t += Part(parts, ammo == 2 ? "SIN MUNICIÓN" : "MUNICIÓN ESCASA", f.Ammo[ammo]);
            int di = Catalog.Squads.IndexOf(q.Definition.Id);
            if (di >= 0 && di < _leaderSlot.Length && _leaderSlot[di] && q.Present > 0)
            {
                if (q.Commander == null) t += Part(parts, "SIN MANDO", f.Leaderless);
                else if (q.ActingCommand) t += Part(parts, "MANDO ACCIDENTAL", f.Acting);
            }

            if (Supply != null && Supply.SupplyActive && !q.Sector.Fallen)
            {
                double days = Supply.AutonomyOf(q.Sector.Sector);
                if (days < f.CriticalDays) t += Part(parts, "PUESTO SIN ABASTECIMIENTO", f.Critical);
                else if (days < f.SupplyDays) t += Part(parts, "ABASTECIMIENTO CORTO", f.Supply);
            }

            MoraleDefinition mess = Catalog.Mess;
            if (mess != null && q.MealUntil > now && q.MealShare > 0) t += Part(parts, "RANCHO CALIENTE", mess.Bonus * q.MealShare);
            if (q.Shock > 1e-9) t += Part(parts, "BAJAS", -q.Shock);
            if (q.Lift > 1e-9) t += Part(parts, "HORDAS RECHAZADAS", q.Lift);
            if (Honours != null)
            {
                double h = Honours.SquadHonour(q);
                if (h > 1e-9) t += Part(parts, "CONDECORADOS EN LA ESCUADRA", h);
            }

            return Math.Max(0, Math.Min(100, t));
        }

        /// <summary>
        /// Objetivo de moral de la retaguardia: base, estado de ración de los oficios (por cabezas), orden de
        /// racionamiento, plantilla incompleta, golpes y alivios.
        /// </summary>
        public double RearTargetNow(List<MoraleFactor> parts = null)
        {
            MoraleDefinition f = Catalog.RearMorale;
            if (f == null) return Squad.DefaultMorale;
            double t = f.Base + Bonus;
            if (parts != null && Bonus != 0) parts.Add(new MoraleFactor("DOCTRINA Y MEJORAS", Bonus));
            double orders = RearOrders;
            if (orders != 0) t += Part(parts, OrdersTerm, orders);
            if (Rear != null && Rear.Configured)
            {
                double ration = 0;
                int heads = 0, missing = 0;
                IReadOnlyList<TradeRoster> rosters = Rear.Rosters;
                for (int i = 0; i < rosters.Count; i++)
                {
                    TradeRoster r = rosters[i];
                    if (r.State < f.Ration.Count) ration += r.Present * f.Ration[r.State];
                    heads += r.Present;
                    missing += Math.Max(0, r.Definition.Establishment - r.Present);
                }

                if (heads > 0) t += Part(parts, "ESTADO DE RACIÓN", ration / heads);
                int order = Rear.RationOrder;
                if (order >= 0 && order < f.Orders.Count)
                {
                    double v = f.Orders[order];
                    t += v;
                    if (parts != null && v != 0) parts.Add(new MoraleFactor(Rear.OrderName(order), v));
                }

                if (missing > 0)
                {
                    double v = Math.Max(f.UnderstaffedCap, missing * f.Understaffed);
                    t += v;
                    if (parts != null && v != 0) parts.Add(new MoraleFactor("PLANTILLAS INCOMPLETAS (" + missing + ")", v));
                }
            }

            if (RearShock > 1e-9) t += Part(parts, "ACCIDENTES Y NOTICIAS DEL FRENTE", -RearShock);
            if (RearLift > 1e-9) t += Part(parts, "RECAPTURAS", RearLift);
            if (Honours != null)
            {
                double h = Honours.RearHonour();
                if (h > 1e-9) t += Part(parts, "CONDECORADOS DE RETAGUARDIA", h);
            }

            return Math.Max(0, Math.Min(100, t));
        }

        private static double Part(List<MoraleFactor> parts, string name, double points)
        {
            if (parts != null && Math.Abs(points) > 1e-9) parts.Add(new MoraleFactor(name, points));
            return points;
        }

        /// <summary>Un paso horario de la moral hacia el objetivo, a los ritmos de su clase.</summary>
        public static double Step(double value, double target, MoraleDefinition d)
        {
            if (d == null) return value;
            double delta = target - value;
            if (delta > 0) delta = Math.Min(delta, d.Rise);
            else delta = Math.Max(delta, -d.Fall);
            return Math.Max(0, Math.Min(100, value + delta));
        }

        /// <summary>Factor horario de pérdida de peso de golpes y alivios: la mitad en la vida media.</summary>
        public static double Decay(MoraleDefinition d) => d != null && d.HalfLife > 0 ? Math.Pow(0.5, 1.0 / d.HalfLife) : 1;

        /// <summary>Hombres de las escuadras del sector que comerían el rancho: en su puesto o en descanso en el sector.</summary>
        public int MessMen(FrontSector s)
        {
            int men = 0;
            IReadOnlyList<Squad> squads = s.Squads;
            for (int i = 0; i < squads.Count; i++) if (squads[i].InSector) men += squads[i].Present;
            return men;
        }

        /// <summary>Raciones diarias del rancho caliente del sector con los hombres de ahora.</summary>
        public double MessCost(FrontSector s) => Catalog.Mess != null ? MessMen(s) * Catalog.Mess.Share : 0;

        /// <summary>Raciones diarias de los ranchos ordenados.</summary>
        public double MessDaily
        {
            get
            {
                double n = 0;
                for (int i = 0; i < _mess.Count; i++) if (_mess[i].Ordered && !_mess[i].Front.Fallen) n += MessCost(_mess[i].Front);
                return n;
            }
        }

        public int MessOrdered
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _mess.Count; i++) if (_mess[i].Ordered) n++;
                return n;
            }
        }

        /// <summary>Escuadras que cuentan para la moral del frente: todas salvo las que se repliegan para su disolución.</summary>
        public static bool Counts(Squad q) => q.Status != SquadStatus.Withdrawing;

        /// <summary>Moral media de las escuadras del sector, por sus hombres presentes (−1 sin escuadras).</summary>
        public double SectorMorale(FrontSector s)
        {
            double sum = 0;
            int men = 0, n = 0;
            double plain = 0;
            IReadOnlyList<Squad> squads = s.Squads;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                if (!Counts(q)) continue;
                sum += q.Morale * q.Present;
                men += q.Present;
                plain += q.Morale;
                n++;
            }

            if (n == 0) return -1;
            return men > 0 ? sum / men : plain / n;
        }

        /// <summary>Escuadra del sector con la moral más baja (null sin escuadras).</summary>
        public Squad Lowest(FrontSector s)
        {
            Squad low = null;
            IReadOnlyList<Squad> squads = s.Squads;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                if (!Counts(q)) continue;
                if (low == null || q.Morale < low.Morale - 1e-9 || (Math.Abs(q.Morale - low.Morale) <= 1e-9 && q.Id < low.Id)) low = q;
            }

            return low;
        }

        /// <summary>Moral media de todas las escuadras, por sus hombres presentes (−1 sin escuadras).</summary>
        public double FrontMorale
        {
            get
            {
                double sum = 0, plain = 0;
                int men = 0, n = 0;
                IReadOnlyList<Squad> squads = Garrison.Squads;
                for (int i = 0; i < squads.Count; i++)
                {
                    Squad q = squads[i];
                    if (!Counts(q)) continue;
                    sum += q.Morale * q.Present;
                    men += q.Present;
                    plain += q.Morale;
                    n++;
                }

                if (n == 0) return -1;
                return men > 0 ? sum / men : plain / n;
            }
        }

        /// <summary>Escuadras por nivel de moral.</summary>
        public void CountLevels(int[] into)
        {
            for (int i = 0; i < into.Length; i++) into[i] = 0;
            IReadOnlyList<Squad> squads = Garrison.Squads;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                if (!Counts(q)) continue;
                int l = (int)q.MoraleLevel;
                if (l < into.Length) into[l]++;
            }
        }

        internal void AddReport(MoraleReport r)
        {
            _reports.Insert(0, r);
            while (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
        }

        internal void AddChange(MoraleChange c)
        {
            _changes.Insert(0, c);
            while (_changes.Count > MaxChanges) _changes.RemoveAt(_changes.Count - 1);
            TotalChanges++;
            if (c.To < c.From && c.To <= MoraleLevel.Low) TotalDrops++;
        }

        // ---------------------------------------------------------------- Textos

        public string LevelName(MoraleLevel level)
        {
            MoraleDefinition d = Catalog.MoraleOf(level);
            return d != null ? d.Name : level.ToString().ToUpperInvariant();
        }

        public string LevelAbbr(MoraleLevel level)
        {
            MoraleDefinition d = Catalog.MoraleOf(level);
            return d != null ? d.Abbr : level.ToString().ToUpperInvariant();
        }

        public string FatigueName(FatigueLevel level)
        {
            FatigueLevelDefinition d = Catalog.FatigueOf(level);
            return d != null ? d.Name : level.ToString().ToUpperInvariant();
        }

        // 0.0.94: el factor de fatiga de cada nivel se compone una vez, no en cada objetivo que pide sus partes.
        private readonly string[] _fatigueTerms = new string[(int)FatigueLevel.Spent + 1];

        /// <summary>
        /// "FATIGA CANSADA": el factor de fatiga del nivel, <c>"FATIGA " + FatigueName(level)</c>, compuesto una vez por
        /// nivel (0.0.94); un valor fuera de los niveles se compone cada vez.
        /// </summary>
        public string FatigueTerm(FatigueLevel level)
        {
            int i = (int)level;
            if (i >= _fatigueTerms.Length) return "FATIGA " + FatigueName(level);
            return _fatigueTerms[i] ?? (_fatigueTerms[i] = "FATIGA " + FatigueName(level));
        }

        public static string Points(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Points"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddPoints(TextComposer into, double value) => into.Add(Math.Round(value), "0");

        /// <summary>Puntos con signo: "+12", "−8".</summary>
        public static string Signed(double value)
        {
            double r = Math.Round(value);
            if (r == 0) return "0";
            return (r > 0 ? "+" : "−") + Math.Abs(r).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Signed"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddSigned(TextComposer into, double value)
        {
            double r = Math.Round(value);
            if (r == 0) return into.Add('0');
            return into.Add(r > 0 ? "+" : "−").Add(Math.Abs(r), "0");
        }

        /// <summary>De más a menos peso, como ordena <see cref="FactorsText"/>.</summary>
        private static readonly Comparison<MoraleFactor> ByWeight = (a, b) => Math.Abs(b.Points).CompareTo(Math.Abs(a.Points));

        /// <summary>
        /// El mismo texto que <see cref="FactorsText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94); ordena
        /// las partes igual que él.
        /// </summary>
        public static TextComposer AddFactorsText(TextComposer into, List<MoraleFactor> parts, int max = 4)
        {
            if (parts == null || parts.Count == 0) return into.Add("SIN FACTORES");
            parts.Sort(ByWeight);
            for (int i = 0; i < parts.Count && i < max; i++)
            {
                if (i > 0) into.Add(" · ");
                AddSigned(into.Add(parts[i].Name).Add(' '), parts[i].Points);
            }

            return into;
        }

        /// <summary>Factores en una línea: "FATIGA CANSADA −8 · BAJAS −15".</summary>
        public static string FactorsText(List<MoraleFactor> parts, int max = 4)
        {
            if (parts == null || parts.Count == 0) return "SIN FACTORES";
            parts.Sort(ByWeight);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < parts.Count && i < max; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append(parts[i].Name).Append(' ').Append(Signed(parts[i].Points));
            }

            return sb.ToString();
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "cmb.morale";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("rear", RearMorale).Set("rl", (int)RearLevel).Set("rt", RearTarget).Set("rs", RearShock).Set("rlift", RearLift)
                .Set("kia", SeenKilled).Set("falls", SeenFalls).Set("recap", SeenRecaptures).Set("hordes", SeenHordes).Set("acc", SeenAccidents).Set("evac", SeenEvacuated)
                .Set("meals", TotalMeals).Set("dr", DayRations).Set("rations", TotalRations).Set("changes", TotalChanges).Set("drops", TotalDrops).Set("low", LowHours);
            var mess = new JsonArray();
            for (int i = 0; i < _mess.Count; i++)
            {
                SectorMess m = _mess[i];
                mess.Add(new JsonObject().Set("s", m.Front.Sector.Id).Set("on", m.Ordered).Set("at", m.LastServed).Set("men", m.LastMen).Set("r", m.LastRations)
                    .Set("sh", m.LastShare).Set("n", m.TotalServed).Set("tr", m.TotalRations));
            }

            root.Set("mess", mess);
            var changes = new JsonArray();
            for (int i = 0; i < _changes.Count; i++)
            {
                MoraleChange c = _changes[i];
                changes.Add(new JsonObject().Set("m", c.Minute).Set("u", c.Unit).Set("f", (int)c.From).Set("t", (int)c.To).Set("x", c.Text));
            }

            root.Set("log", changes);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                MoraleReport r = _reports[i];
                var levels = new JsonArray();
                for (int k = 0; k < r.Levels.Length; k++) levels.Add(r.Levels[k]);
                reports.Add(new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("r", r.Rear).Set("rl", (int)r.RearLevel).Set("f", r.Front).Set("l", levels)
                    .Set("ra", r.Rations).Set("x", r.Text));
            }

            root.Set("reports", reports);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _mess.Count; i++)
            {
                SectorMess m = _mess[i];
                m.Ordered = false;
                m.LastServed = -1;
                m.LastMen = 0;
                m.LastRations = 0;
                m.LastShare = 0;
                m.TotalServed = 0;
                m.TotalRations = 0;
            }

            _changes.Clear();
            _reports.Clear();
            MoraleDefinition rear = Catalog.RearMorale;
            double start = rear != null ? rear.Start : Squad.DefaultMorale;
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            RearMorale = Math.Max(0, Math.Min(100, state.GetDouble("rear", start)));
            RearLevel = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, state.GetInt("rl", (int)Catalog.MoraleLevelFor(RearMorale, MoraleLevel.Steady))));
            RearTarget = Math.Max(0, Math.Min(100, state.GetDouble("rt", RearMorale)));
            RearShock = Math.Max(0, state.GetDouble("rs", 0));
            RearLift = Math.Max(0, state.GetDouble("rlift", 0));
            SeenKilled = Math.Max(0, state.GetDouble("kia", 0));
            SeenFalls = Math.Max(0, state.GetDouble("falls", 0));
            SeenRecaptures = Math.Max(0, state.GetDouble("recap", 0));
            SeenHordes = Math.Max(0, state.GetInt("hordes", 0));
            SeenAccidents = Math.Max(0, state.GetInt("acc", 0));
            SeenEvacuated = Math.Max(0, state.GetInt("evac", 0));
            TotalMeals = Math.Max(0, state.GetInt("meals", 0));
            TotalRations = Math.Max(0, state.GetDouble("rations", 0));
            DayRations = Math.Max(0, state.GetDouble("dr", 0));
            TotalChanges = Math.Max(0, state.GetInt("changes", 0));
            TotalDrops = Math.Max(0, state.GetInt("drops", 0));
            LowHours = Math.Max(0, state.GetLong("low", 0));
            JsonArray mess = state.GetArray("mess", true);
            for (int i = 0; mess != null && i < mess.Count; i++)
            {
                JsonObject o = mess[i].AsObject();
                SectorMess m = FindMess(o.GetString("s", string.Empty));
                if (m == null) continue;
                m.Ordered = o.GetBool("on", false);
                m.LastServed = Math.Max(-1, o.GetLong("at", -1));
                m.LastMen = Math.Max(0, o.GetInt("men", 0));
                m.LastRations = Math.Max(0, o.GetDouble("r", 0));
                m.LastShare = Math.Max(0, Math.Min(1, o.GetDouble("sh", 0)));
                m.TotalServed = Math.Max(0, o.GetInt("n", 0));
                m.TotalRations = Math.Max(0, o.GetDouble("tr", 0));
            }

            JsonArray changes = state.GetArray("log", true);
            for (int i = 0; changes != null && i < changes.Count && i < MaxChanges; i++)
            {
                JsonObject o = changes[i].AsObject();
                _changes.Add(new MoraleChange
                {
                    Minute = o.GetLong("m", 0), Unit = o.GetString("u", string.Empty), Text = o.GetString("x", string.Empty),
                    From = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, o.GetInt("f", 2))),
                    To = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, o.GetInt("t", 2))),
                });
            }

            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; reports != null && i < reports.Count && i < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                var levels = new int[5];
                JsonArray l = o.GetArray("l", true);
                for (int k = 0; l != null && k < l.Count && k < levels.Length; k++) levels[k] = Math.Max(0, l[k].AsInt());
                _reports.Add(new MoraleReport
                {
                    Day = o.GetLong("d", 0), Minute = o.GetLong("m", 0), Rear = o.GetDouble("r", 0), Front = o.GetDouble("f", -1), Levels = levels,
                    RearLevel = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, o.GetInt("rl", 2))),
                    Rations = o.GetDouble("ra", 0), Text = o.GetString("x", string.Empty),
                });
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Now).Add(RearMorale).Add((int)RearLevel).Add(RearTarget).Add(RearShock).Add(RearLift).Add(SeenKilled).Add(SeenFalls).Add(SeenRecaptures)
                .Add(SeenHordes).Add(SeenAccidents).Add(SeenEvacuated).Add(TotalMeals).Add(DayRations).Add(TotalRations).Add(TotalChanges).Add(TotalDrops).Add(LowHours);
            for (int i = 0; i < _mess.Count; i++)
            {
                SectorMess m = _mess[i];
                hasher.Add(m.Ordered).Add(m.LastServed).Add(m.LastMen).Add(m.LastRations).Add(m.LastShare).Add(m.TotalServed).Add(m.TotalRations);
            }
        }
    }
}
