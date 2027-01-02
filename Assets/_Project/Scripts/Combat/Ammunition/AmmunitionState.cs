using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Ammunition
{
    /// <summary>Calibre de las armas de la guarnición con su gasto (0.0.45).</summary>
    public sealed class AmmoCaliber
    {
        internal AmmoCaliber(CaliberDefinition definition, int index, int sectors)
        {
            Definition = definition;
            Index = index;
            Hourly = new double[sectors * AmmunitionState.Window];
            DepotShort = new bool[sectors];
            FiredBySector = new long[sectors];
        }

        public CaliberDefinition Definition { get; }

        public int Index { get; }

        /// <summary>"7.62", "AT".</summary>
        public string Short => Definition.ShortName;

        /// <summary>Disparos por hora de cada sector en las últimas 24 h (ventana circular).</summary>
        internal double[] Hourly { get; }

        /// <summary>Aviso de depósito sin cajas emitido por sector.</summary>
        internal bool[] DepotShort { get; }

        /// <summary>Disparos hechos en campaña por sector.</summary>
        internal long[] FiredBySector { get; }

        /// <summary>Disparos hechos en campaña.</summary>
        public long Fired { get; internal set; }

        /// <summary>Cajas retiradas de los depósitos de los puestos.</summary>
        public long Drawn { get; internal set; }

        /// <summary>Cajas repuestas por el Alto Mando sin sostenimiento de los puestos.</summary>
        public long HighCommand { get; internal set; }

        /// <summary>Cajas que las escuadras pidieron y el depósito no tenía.</summary>
        public long Unserved { get; internal set; }

        public long FiredIn(FrontSector s) => FiredBySector[s.Index];
    }

    /// <summary>
    /// Munición de las guarniciones (0.0.45). Cada escuadra lleva a mano una dotación de su arma
    /// principal y, las dotaciones de arma, de su arma personal. Gasta ráfagas en cada contacto y en el
    /// fuego de posición, se repone por cajas enteras del depósito del puesto de su sector y, sin ella,
    /// raciona el fuego o se queda con las armas cortas. Publica el gasto medido para el sostenimiento
    /// de los puestos por <see cref="ISectorExpenditure"/>.
    /// </summary>
    public sealed class AmmunitionState : ISaveParticipant, IStateHashContributor, ISectorExpenditure
    {
        public const string Callsign = "MUNICIONAMIENTO";

        /// <summary>Horas de la ventana del gasto medido.</summary>
        public const int Window = 24;

        /// <summary>Minutos entre reposiciones de las escuadras desde el depósito del puesto.</summary>
        public const int ResupplyMinutes = 20;

        /// <summary>Fuego de posición de noche (barrido, iluminación, hostigamiento).</summary>
        public const double NightWatch = 1.5;

        /// <summary>Fuego de posición con munición escasa: la escuadra lo raciona a la mitad (0.0.48: constante compartida con el tiempo de combate).</summary>
        public const double ScarceWatch = 0.5;

        /// <summary>Parte del fuego de posición que hace una escuadra según su munición: entero, racionado o ninguno.</summary>
        public static double WatchShare(AmmoStatus ammo) => ammo == AmmoStatus.Dry ? 0 : ammo == AmmoStatus.Scarce ? ScarceWatch : 1;

        /// <summary>Fuego de posición medio de un día (diez horas de noche).</summary>
        public const double PlanWatch = 1 + (NightWatch - 1) * 10.0 / 24.0;

        /// <summary>Ráfagas a corta distancia.</summary>
        public const double CloseBursts = 1.5;

        /// <summary>Ráfagas por punto de blindaje: ×(1 + 2·blindaje).</summary>
        public const double ArmorBursts = 2;

        private readonly ModifierRegistry _modifiers;

        /// <summary>
        /// Factor de gasto en contacto (0.0.65): <see cref="StatKeys.CombatAmmoUse"/>, entre 0,25 y 3. Las órdenes de
        /// fuego libre o de economía de munición lo mueven; multiplica las ráfagas de cada escuadra y de los morteros.
        /// </summary>
        public double AmmoUse => _modifiers != null ? Math.Max(0.25, Math.Min(3, _modifiers.Factor(StatKeys.CombatAmmoUse))) : 1;


        private readonly List<AmmoCaliber> _calibers = new List<AmmoCaliber>();
        private readonly AmmoCaliber[] _byItem;

        public AmmunitionState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, ModifierRegistry modifiers = null)
        {
            _modifiers = modifiers;
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            Garrison = garrison ?? throw new ArgumentNullException(nameof(garrison));
            int sectors = perimeter.Sectors.Count;
            for (int i = 0; i < catalog.Calibers.Count; i++)
            {
                CaliberDefinition c = catalog.Calibers[i];
                bool used = false;
                for (int k = 0; k < catalog.Squads.Count && !used; k++) used = catalog.Squads[k].Caliber == c || catalog.Squads[k].Sidearm == c;
                if (used) _calibers.Add(new AmmoCaliber(c, _calibers.Count, sectors));
            }

            _byItem = new AmmoCaliber[catalog.Items.Count];
            for (int i = 0; i < _calibers.Count; i++) _byItem[_calibers[i].Definition.BoxItem.Index] = _calibers[i];
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        /// <summary>Calibres de las armas de la guarnición, en orden de catálogo.</summary>
        public IReadOnlyList<AmmoCaliber> Calibers => _calibers;

        public AmmoCaliber Of(CaliberDefinition caliber)
        {
            if (caliber == null) return null;
            AmmoCaliber c = _byItem[caliber.BoxItem.Index];
            return c != null && c.Definition == caliber ? c : null;
        }

        public AmmoCaliber OfItem(ItemId item) => item.Index >= 0 && item.Index < _byItem.Length ? _byItem[item.Index] : null;

        /// <summary>El municionamiento está en marcha (enlace con el frente).</summary>
        public bool Active { get; internal set; }

        /// <summary>Minutos de municionamiento corridos.</summary>
        public long Minute { get; internal set; }

        /// <summary>Horas corridas (para la ventana del gasto medido).</summary>
        public long Hours { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public long TotalResupplies { get; internal set; }

        /// <summary>Escuadras que pasaron a munición escasa.</summary>
        public int TotalScarce { get; internal set; }

        /// <summary>Escuadras que se quedaron sin munición del arma principal.</summary>
        public int TotalDry { get; internal set; }

        /// <summary>Escuadras silenciadas por falta de munición (sin arma personal o sin munición para ella).</summary>
        public int TotalSilenced { get; internal set; }

        // ---------------------------------------------------------------- Contrato del sostenimiento

        public bool ExpenditureActive => Active;

        public double PerDayOf(SectorDefinition sector, ItemId item)
        {
            AmmoCaliber c = OfItem(item);
            FrontSector s = sector != null ? Perimeter.Find(sector.Id) : null;
            if (c == null || s == null) return 0;
            return Math.Max(PlannedPerDay(s, c), MeasuredPerDay(s, c)) / c.Definition.RoundsPerBox;
        }

        /// <summary>Dotación del arma principal que se prevé gastar al día en contactos, como mínimo.</summary>
        public const double PlanLoad = 0.5;

        /// <summary>Dotación del arma personal que se prevé gastar al día.</summary>
        public const double PlanSide = 0.25;

        /// <summary>
        /// Disparos por día previstos del calibre en el sector: el fuego de posición de sus escuadras en
        /// su postura y, como mínimo, media dotación al día en contactos (las armas personales, un cuarto).
        /// </summary>
        public double PlannedPerDay(FrontSector s, AmmoCaliber c)
        {
            double rounds = 0;
            double posture = PerimeterState.UpkeepFactor(s.Posture);
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.Status != SquadStatus.Posted) continue;
                SquadDefinition def = q.Definition;
                if (def.Caliber == c.Definition) rounds += Math.Max(def.WatchRounds * 24 * PlanWatch, def.AmmoLoad * PlanLoad) * posture;
                if (def.Sidearm == c.Definition) rounds += def.SideLoad * PlanSide * posture;
            }

            return rounds;
        }

        /// <summary>Disparos del calibre en el sector en las últimas 24 h (extrapolados en las primeras horas).</summary>
        public double MeasuredPerDay(FrontSector s, AmmoCaliber c)
        {
            double sum = FiredLastDay(s, c);
            long hours = Math.Min(Window, Hours + 1);
            return hours >= Window ? sum : sum * Window / Math.Max(6, hours);
        }

        /// <summary>Disparos del calibre en el sector en las últimas 24 h.</summary>
        public double FiredLastDay(FrontSector s, AmmoCaliber c)
        {
            double sum = 0;
            int b = s.Index * Window;
            for (int h = 0; h < Window; h++) sum += c.Hourly[b + h];
            return sum;
        }

        /// <summary>Disparos de todos los sectores del calibre en las últimas 24 h.</summary>
        public double FiredLastDay(AmmoCaliber c)
        {
            double sum = 0;
            for (int i = 0; i < c.Hourly.Length; i++) sum += c.Hourly[i];
            return sum;
        }

        /// <summary>Días de fuego de la dotación a mano de la escuadra a su gasto previsto (infinito sin fuego de posición).</summary>
        public double DaysOnHand(Squad q)
        {
            double perDay = q.Definition.WatchRounds * 24 * PlanWatch * PerimeterState.UpkeepFactor(q.Sector.Posture);
            return perDay > 1e-9 ? q.Rounds / perDay : double.PositiveInfinity;
        }

        /// <summary>Escuadras del sector (en posición) por estado de munición.</summary>
        public int CountIn(FrontSector s, AmmoStatus status)
        {
            int n = 0;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.Status == SquadStatus.Posted && q.Ammo == status) n++;
            }

            return n;
        }

        public int Count(AmmoStatus status)
        {
            int n = 0;
            for (int i = 0; i < Perimeter.Sectors.Count; i++) n += CountIn(Perimeter.Sectors[i], status);
            return n;
        }

        // ---------------------------------------------------------------- Gasto

        internal void AdvanceHour()
        {
            Hours++;
            int slot = (int)(Hours % Window);
            for (int i = 0; i < _calibers.Count; i++)
            {
                AmmoCaliber c = _calibers[i];
                for (int s = 0; s < Perimeter.Sectors.Count; s++) c.Hourly[s * Window + slot] = 0;
            }
        }

        private void Record(FrontSector s, CaliberDefinition caliber, int rounds)
        {
            AmmoCaliber c = Of(caliber);
            if (c == null || rounds <= 0) return;
            c.Hourly[s.Index * Window + (int)(Hours % Window)] += rounds;
            c.Fired += rounds;
            c.FiredBySector[s.Index] += rounds;
        }

        /// <summary>Gasta las ráfagas del arma principal y, lo que falte, con el arma personal. Devuelve los disparos del arma principal.</summary>
        internal int Shoot(Squad q, int bursts, int sideBursts = 0)
        {
            SquadDefinition def = q.Definition;
            int main = 0;
            if (bursts > 0)
            {
                main = Math.Min(bursts * def.Burst, q.Rounds);
                q.Rounds -= main;
                Record(q.Sector, def.Caliber, main);
                sideBursts += bursts - (main + def.Burst - 1) / def.Burst;
            }

            if (sideBursts > 0 && def.Sidearm != null)
            {
                int side = Math.Min(sideBursts * def.SideBurst, q.SideRounds);
                q.SideRounds -= side;
                Record(q.Sector, def.Sidearm, side);
            }

            return main;
        }

        /// <summary>Fuego de posición de un minuto; racionado con munición escasa y nulo sin ella.</summary>
        internal void Watch(Squad q, bool night)
        {
            SquadDefinition def = q.Definition;
            AmmoStatus ammo = q.Ammo;
            if (def.WatchRounds <= 0 || ammo == AmmoStatus.Dry || q.Manning <= 0) return;
            double rate = def.WatchRounds / 60.0 * (night ? NightWatch : 1) * PerimeterState.UpkeepFactor(q.Sector.Posture) * q.Manning * q.FatigueAmmo;
            rate *= WatchShare(ammo);
            double debt = q.WatchDebt + rate;
            int whole = (int)Math.Floor(debt + 1e-9);
            q.WatchDebt = Math.Max(0, Math.Min(1, debt - whole));
            if (whole <= 0) return;
            int fired = Math.Min(whole, q.Rounds);
            q.Rounds -= fired;
            Record(q.Sector, def.Caliber, fired);
        }

        /// <summary>
        /// Gasto de un contacto por <see cref="Bursts"/>: cada escuadra del acceso hace fuego sobre el grupo
        /// (una ráfaga por infectado, ×1,5 a corta distancia, ×(1+2·blindaje) contra acorazados; contra una masa,
        /// una por cada área del calibre); el contracarro solo tira cohetes contra masas y acorazados; los
        /// morteros del sector baten los grupos detectados a distancia y las masas. Anota en <paramref name="alerts"/> las
        /// escuadras que pasan a munición escasa o se quedan sin ella. Devuelve si cambió el fuego de alguna.
        /// </summary>
        public bool Engage(FrontSector s, FrontApproach a, InfectedDefinition kind, int size, bool close, StringBuilder alerts)
        {
            if (!Active || size <= 0) return false;
            bool mass = PerimeterSystem.IsMass(kind, size);
            bool changed = false;
            double use = AmmoUse;
            for (int i = 0; i < a.SquadList.Count; i++)
            {
                Squad q = a.SquadList[i];
                if (q.Status != SquadStatus.Posted || q.Manning <= 0) continue;
                // La fatiga (0.0.50) hace gastar más ráfagas por el mismo efecto.
                int side;
                int main = Bursts(q.Definition, kind, size, close, q.Manning, q.FatigueAmmo, use, out side);
                Shoot(q, main, side);
                changed |= Settle(q, alerts);
                changed |= q.AmmoStale;
            }

            if (close && !mass) return changed;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (!q.Definition.Indirect || q.Status != SquadStatus.Posted || q.Manning <= 0) continue;
                int side;
                Shoot(q, Bursts(q.Definition, kind, size, close, q.Manning, q.FatigueAmmo, use, out side), side);
                changed |= Settle(q, alerts);
                changed |= q.AmmoStale;
            }

            return changed;
        }

        /// <summary>
        /// Infectados que bate cada ráfaga, cohete o granada del arma contra una masa (0.0.91): el área del
        /// calibre (<see cref="CaliberDefinition.AreaFactor"/>), al menos uno.
        /// </summary>
        public static double Area(SquadDefinition def) => def.Caliber != null ? Math.Max(1, def.Caliber.AreaFactor) : 1;

        /// <summary>Tiros del arma contra una masa: uno por cada <see cref="Area"/> infectados.</summary>
        public static int Groups(SquadDefinition def, int size) => Math.Max(1, (int)Math.Ceiling(size / Area(def) - 1e-9));

        /// <summary>
        /// Ráfagas del arma principal de una escuadra contra un grupo y, en <paramref name="sideBursts"/>, las
        /// de su arma personal (0.0.91: una sola regla para el gasto de la partida y la tasación de armamento).
        /// <list type="bullet">
        /// <item>Armas de acceso: una ráfaga por infectado, ×1,5 a corta distancia y ×(1+2·blindaje); contra una
        /// masa, una por cada área del calibre. Por la eficacia de sus hombres, la fatiga y el gasto ordenado.</item>
        /// <item>Contracarro: un cohete por acorazado; contra una masa, uno por cada área; contra grupos
        /// dispersos, solo el arma personal.</item>
        /// <item>Mortero: una granada por cada área del calibre, salvo a grupos dispersos a corta distancia.</item>
        /// </list>
        /// </summary>
        public static int Bursts(SquadDefinition def, InfectedDefinition kind, int size, bool close, double manning, double fatigue, double use, out int sideBursts)
        {
            sideBursts = 0;
            bool mass = PerimeterSystem.IsMass(kind, size);
            if (def.Indirect)
            {
                if (close && !mass) return 0;
                return Math.Max(1, (int)Math.Ceiling(Groups(def, size) * fatigue * use - 1e-9));
            }

            if (def.HeavyOnly)
            {
                bool armored = kind != null && kind.Kind == InfectedKind.Armored;
                if (armored) return Math.Max(1, (int)Math.Ceiling(size * fatigue * use - 1e-9));
                if (mass) return Math.Max(1, (int)Math.Ceiling(Groups(def, size) * fatigue * use - 1e-9));
                sideBursts = Math.Max(1, (int)Math.Ceiling(size * 0.5 * manning * fatigue * use));
                return 0;
            }

            double armor = kind != null ? kind.Armor : 0;
            double per = mass ? Area(def) : 1;
            return Math.Max(1, (int)Math.Ceiling(size * (close ? CloseBursts : 1) * (1 + ArmorBursts * armor) * manning * fatigue * use / per - 1e-9));
        }

        /// <summary>Compara el estado de munición con el último parte; anota el paso a escasa o sin munición. Devuelve si cambió.</summary>
        internal bool Settle(Squad q, StringBuilder alerts)
        {
            AmmoStatus now = q.Ammo;
            if (now == q.AmmoReported) return false;
            AmmoStatus before = q.AmmoReported;
            q.AmmoReported = now;
            Touch();
            if (now == AmmoStatus.Normal || now < before) return true;
            if (alerts != null && alerts.Length > 0) alerts.Append(". ");
            SquadDefinition def = q.Definition;
            if (now == AmmoStatus.Scarce)
            {
                TotalScarce++;
                alerts?.Append(q.Callsign).Append(" CON ").Append(q.Rounds).Append(def.HeavyOnly || def.Indirect ? " DISPAROS DE " : " CARTUCHOS DE ").Append(def.Caliber.ShortName)
                    .Append(": MUNICIÓN ESCASA, FUEGO RACIONADO");
                return true;
            }

            TotalDry++;
            alerts?.Append(q.Callsign).Append(" SIN MUNICIÓN DE ").Append(def.Caliber.ShortName).Append(": ").Append(DryText(q));
            if (!q.SidearmOnly) TotalSilenced++;
            return true;
        }

        /// <summary>"A FUEGO DE ARMAS CORTAS (20 %)", "SIN FUEGO CONTRA MASAS NI ACORAZADOS", "SILENCIADA".</summary>
        public static string DryText(Squad q)
        {
            SquadDefinition def = q.Definition;
            if (def.HeavyOnly) return "SIN FUEGO CONTRA MASAS NI ACORAZADOS";
            if (q.SidearmOnly) return "A FUEGO DE ARMAS CORTAS (" + PerimeterState.Percent(def.DryFire) + ")";
            return def.WeaponTeam ? "PIEZA SILENCIADA" : "ESCUADRA SIN FUEGO";
        }

        /// <summary>"7.62 840/1200", "AT 2/6": munición del arma principal a mano y dotación.</summary>
        public static string LoadText(Squad q)
        {
            SquadDefinition def = q.Definition;
            return def.Caliber.ShortName + " " + Num(q.Rounds) + "/" + Num(def.AmmoLoad);
        }

        public static string Label(AmmoStatus status)
        {
            switch (status)
            {
                case AmmoStatus.Scarce: return "MUNICIÓN ESCASA";
                case AmmoStatus.Dry: return "SIN MUNICIÓN";
                default: return "MUNICIÓN NORMAL";
            }
        }

        public static string Num(double value) => Math.Round(value).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");

        /// <summary>El mismo texto que <see cref="Num"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddNum(TextComposer into, double value)
        {
            int start = into.Length;
            return into.Add(Math.Round(value), "#,0").Replace(start, ',', ' ');
        }

        /// <summary>El mismo texto que <see cref="LoadText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddLoadText(TextComposer into, Squad q)
        {
            SquadDefinition def = q.Definition;
            AddNum(into.Add(def.Caliber.ShortName).Add(' '), q.Rounds).Add('/');
            return AddNum(into, def.AmmoLoad);
        }

        /// <summary>El mismo texto que <see cref="DryText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddDryText(TextComposer into, Squad q)
        {
            SquadDefinition def = q.Definition;
            if (def.HeavyOnly) return into.Add("SIN FUEGO CONTRA MASAS NI ACORAZADOS");
            if (q.SidearmOnly) return PerimeterState.AddPercent(into.Add("A FUEGO DE ARMAS CORTAS ("), def.DryFire).Add(')');
            return into.Add(def.WeaponTeam ? "PIEZA SILENCIADA" : "ESCUADRA SIN FUEGO");
        }

        /// <summary>Cláusula del parte de situación: escuadras cortas de munición y gasto de 24 h.</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            var sb = new StringBuilder("MUNICIÓN: ");
            int scarce = Count(AmmoStatus.Scarce), dry = Count(AmmoStatus.Dry);
            if (scarce + dry == 0) sb.Append("TODAS LAS ESCUADRAS CON MUNICIÓN NORMAL");
            else
            {
                if (scarce > 0) sb.Append(scarce).Append(scarce == 1 ? " ESCUADRA CON MUNICIÓN ESCASA" : " ESCUADRAS CON MUNICIÓN ESCASA");
                if (dry > 0) sb.Append(scarce > 0 ? ", " : string.Empty).Append(dry).Append(dry == 1 ? " SIN MUNICIÓN" : " SIN MUNICIÓN");
            }

            sb.Append("; GASTO 24 H: ");
            bool first = true;
            for (int i = 0; i < _calibers.Count; i++)
            {
                double fired = FiredLastDay(_calibers[i]);
                if (fired < 0.5) continue;
                sb.Append(first ? string.Empty : ", ").Append(_calibers[i].Short).Append(' ').Append(Num(fired));
                first = false;
            }

            if (first) sb.Append("SIN FUEGO");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.ammo";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active);
            root.Set("minute", Minute);
            root.Set("hours", Hours);
            root.Set("resupplies", TotalResupplies);
            root.Set("scarce", TotalScarce);
            root.Set("dry", TotalDry);
            root.Set("silenced", TotalSilenced);
            var list = new JsonArray();
            for (int i = 0; i < _calibers.Count; i++)
            {
                AmmoCaliber c = _calibers[i];
                var bySector = new double[c.FiredBySector.Length];
                var flags = new char[c.DepotShort.Length];
                for (int k = 0; k < c.FiredBySector.Length; k++)
                {
                    bySector[k] = c.FiredBySector[k];
                    flags[k] = c.DepotShort[k] ? '1' : '0';
                }

                // Series compactas en texto (0.0.45): la ventana horaria ocupa una línea del archivo, no una por casilla.
                list.Add(new JsonObject().Set("caliber", c.Definition.Id).Set("fired", c.Fired).Set("drawn", c.Drawn).Set("hc", c.HighCommand).Set("short", c.Unserved)
                    .Set("hourly", Pack(c.Hourly)).Set("sectors", Pack(bySector)).Set("depotShort", new string(flags)));
            }

            root.Set("calibers", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Hours = Math.Max(0, state.GetLong("hours", 0));
            TotalResupplies = Math.Max(0, state.GetLong("resupplies", 0));
            TotalScarce = Math.Max(0, state.GetInt("scarce", 0));
            TotalDry = Math.Max(0, state.GetInt("dry", 0));
            TotalSilenced = Math.Max(0, state.GetInt("silenced", 0));
            for (int i = 0; i < _calibers.Count; i++)
            {
                AmmoCaliber c = _calibers[i];
                Array.Clear(c.Hourly, 0, c.Hourly.Length);
                Array.Clear(c.FiredBySector, 0, c.FiredBySector.Length);
                Array.Clear(c.DepotShort, 0, c.DepotShort.Length);
                c.Fired = c.Drawn = c.HighCommand = c.Unserved = 0;
            }

            JsonArray list = state.GetArray("calibers", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                string id = o.GetString("caliber", string.Empty);
                AmmoCaliber c = _calibers.Find(x => x.Definition.Id == id);
                if (c == null)
                {
                    context?.Warn("CALIBRE DESCARTADO AL CARGAR: " + id);
                    continue;
                }

                c.Fired = Math.Max(0, o.GetLong("fired", 0));
                c.Drawn = Math.Max(0, o.GetLong("drawn", 0));
                c.HighCommand = Math.Max(0, o.GetLong("hc", 0));
                c.Unserved = Math.Max(0, o.GetLong("short", 0));
                Unpack(o.GetString("hourly", string.Empty), c.Hourly);
                var bySector = new double[c.FiredBySector.Length];
                Unpack(o.GetString("sectors", string.Empty), bySector);
                for (int k = 0; k < bySector.Length; k++) c.FiredBySector[k] = (long)bySector[k];
                string flags = o.GetString("depotShort", string.Empty);
                for (int k = 0; k < flags.Length && k < c.DepotShort.Length; k++) c.DepotShort[k] = flags[k] == '1';
            }

            Touch();
        }

        /// <summary>Serie de enteros no negativos en texto: "12,0,5"; las rachas de ceros, "z24".</summary>
        internal static string Pack(double[] values)
        {
            var sb = new StringBuilder();
            int zeros = 0;
            for (int i = 0; i <= values.Length; i++)
            {
                long v = i < values.Length ? (long)Math.Round(values[i]) : -1;
                if (v == 0)
                {
                    zeros++;
                    continue;
                }

                if (zeros > 0)
                {
                    if (sb.Length > 0) sb.Append(',');
                    sb.Append(zeros == 1 ? "0" : "z" + zeros.ToString(CultureInfo.InvariantCulture));
                    zeros = 0;
                }

                if (v < 0) break;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(v.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>Lee una serie de <see cref="Pack"/>; lo que no se entiende queda a cero.</summary>
        internal static void Unpack(string text, double[] into)
        {
            Array.Clear(into, 0, into.Length);
            if (string.IsNullOrEmpty(text)) return;
            int at = 0;
            string[] parts = text.Split(',');
            for (int i = 0; i < parts.Length && at < into.Length; i++)
            {
                string p = parts[i];
                long n;
                if (p.Length > 1 && p[0] == 'z' && long.TryParse(p.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    at += (int)Math.Min(into.Length, Math.Max(0, n));
                    continue;
                }

                if (long.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) into[at] = Math.Max(0, n);
                at++;
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Minute).Add(Hours).Add(TotalResupplies).Add(TotalScarce).Add(TotalDry).Add(TotalSilenced).Add(_calibers.Count);
            for (int i = 0; i < _calibers.Count; i++)
            {
                AmmoCaliber c = _calibers[i];
                hasher.Add(c.Definition.Id).Add(c.Fired).Add(c.Drawn).Add(c.HighCommand).Add(c.Unserved);
                for (int k = 0; k < c.Hourly.Length; k++) hasher.Add(c.Hourly[k]);
                for (int k = 0; k < c.FiredBySector.Length; k++) hasher.Add(c.FiredBySector[k]).Add(c.DepotShort[k]);
            }
        }
    }
}
