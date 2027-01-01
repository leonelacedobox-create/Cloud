using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Integrity
{
    /// <summary>
    /// Integridad y estado de un sector del perímetro (0.0.46): factores del índice, índice, estado con
    /// histéresis, control del interior y, si cayó, el balance de la caída.
    /// </summary>
    public sealed class SectorIntegrity
    {
        internal SectorIntegrity(FrontSector front, int factors)
        {
            Front = front;
            Factors = new double[factors];
            Measured = new double[factors];
            int men = 0;
            foreach (GarrisonPostDefinition post in front.Definition.Garrison) men += post.Squad.Men;
            PlannedMen = men;
        }

        public FrontSector Front { get; }

        public SectorDefinition Sector => Front.Sector;

        public string Callsign => Front.Callsign;

        /// <summary>Hombres de la guarnición de plantilla del sector (perimeter.json).</summary>
        public int PlannedMen { get; }

        public SectorStatus Status { get; internal set; }

        public bool Fallen => Status == SectorStatus.Fallen;

        /// <summary>Índice de integridad, de 0 a 1: suma de cada factor por su peso.</summary>
        public double Index { get; internal set; }

        /// <summary>Valor de cada factor, de 0 a 1, en el orden de <see cref="IntegrityFactor"/>.</summary>
        internal double[] Factors { get; }

        /// <summary>Valor medido de cada factor: solidez, integridad, hombres en posición, munición, días de autonomía.</summary>
        internal double[] Measured { get; }

        public double FactorOf(IntegrityFactor f) => Factors[(int)f];

        public double MeasuredOf(IntegrityFactor f) => Measured[(int)f];

        /// <summary>Factor que más resta al índice (peso × lo que le falta).</summary>
        public IntegrityFactor Limiting { get; internal set; }

        /// <summary>Control del interior del sector, de 0 a 100. A 0, el sector cae.</summary>
        public double Control { get; internal set; } = SectorIntegrityState.FullControl;

        /// <summary>Minuto de la última infiltración (−1 sin ninguna).</summary>
        public long LastBreach { get; internal set; } = -1;

        /// <summary>Minuto del último cambio de estado.</summary>
        public long Since { get; internal set; }

        /// <summary>Minuto de la caída (−1 si no ha caído).</summary>
        public long FallenAt { get; internal set; } = -1;

        public int Changes { get; internal set; }

        public int Breaches { get; internal set; }

        public long BreachedInfected { get; internal set; }

        public double ControlLost { get; internal set; }

        /// <summary>Peor estado de cada una de las últimas 24 horas (anillo por hora del enlace; 255 sin dato).</summary>
        internal byte[] Hours { get; } = NewHours();

        /// <summary>Balance de la caída para los paneles (vacío si no ha caído).</summary>
        public string FallText { get; internal set; } = string.Empty;

        /// <summary>Minuto de la última recaptura (−1 si nunca se ha recuperado; 0.0.47).</summary>
        public long RecoveredAt { get; internal set; } = -1;

        /// <summary>
        /// Cesión ordenada (0.0.54): la evacuación total del sector ha sacado a su retaguardia y el
        /// sector cae en el minuto siguiente, sin repliegue bajo presión y con las posiciones intactas.
        /// </summary>
        public bool CedePending { get; internal set; }

        /// <summary>El sector caído se cedió tras su evacuación (0.0.54); se borra al recuperarlo.</summary>
        public bool Ceded { get; internal set; }

        /// <summary>Veces que se ha recuperado el sector tras caer (0.0.47).</summary>
        public int Recoveries { get; internal set; }

        /// <summary>Balance de la última recaptura para los paneles (vacío si nunca se ha recuperado).</summary>
        public string RecoveryText { get; internal set; } = string.Empty;

        /// <summary>Contención tras la recaptura: parte del control que no cuesta cada infiltración (0.0.47).</summary>
        public double Shield { get; internal set; }

        /// <summary>Minuto en que termina la contención (−1 sin ella).</summary>
        public long ShieldUntil { get; internal set; } = -1;

        /// <summary>Puntos de control que la contención ha evitado perder.</summary>
        public double Shielded { get; internal set; }

        /// <summary>Contención en vigor en el minuto dado.</summary>
        public bool Shielding(long minute) => Shield > 0 && ShieldUntil > minute && !Fallen;

        /// <summary>Lo que acerca el sector a la caída si nada cambia (vacío sin riesgo).</summary>
        public string RiskText { get; internal set; } = string.Empty;

        /// <summary>Clave del riesgo vigente: minutos hasta la caída (negativa) o infiltraciones de tope (positiva).</summary>
        internal int RiskKey { get; set; }

        internal static byte[] NewHours()
        {
            var hours = new byte[SectorIntegrityState.Window];
            for (int i = 0; i < hours.Length; i++) hours[i] = byte.MaxValue;
            return hours;
        }

        /// <summary>Horas de las últimas 24 en cada estado (índice por <see cref="SectorStatus"/>).</summary>
        public int[] HoursByStatus()
        {
            var n = new int[4];
            for (int i = 0; i < Hours.Length; i++)
            {
                if (Hours[i] < n.Length) n[Hours[i]]++;
            }

            return n;
        }
    }

    /// <summary>
    /// Estado de integridad de los sectores (0.0.46). Cada minuto, con el enlace, el sistema mide los
    /// factores de cada sector (solidez, posiciones, dotación, munición y autonomía del puesto), fija el
    /// índice y el estado (verde, ámbar o rojo, con histéresis) y lleva el control del interior: cada
    /// infectado infiltrado lo rebaja según el estado; sin infiltraciones durante una hora se recupera;
    /// sin nadie en posición se pierde en horas. Con el control agotado el sector cae.
    /// </summary>
    public sealed class SectorIntegrityState : ISaveParticipant, IStateHashContributor, IIntegrityParticipant
    {
        public const string Callsign = "MANDO DEL PERÍMETRO";

        public const string RandomStream = "cmb.integrity";

        /// <summary>Control del interior completo.</summary>
        public const double FullControl = 100;

        /// <summary>Minutos sin infiltraciones antes de que el control empiece a recuperarse.</summary>
        public const int QuietMinutes = 60;

        /// <summary>Horas de historia de estados por sector.</summary>
        public const int Window = 24;

        /// <summary>Control por debajo del cual el sector da parte de riesgo de caída.</summary>
        public const double DangerControl = 40;

        private readonly List<SectorIntegrity> _sectors = new List<SectorIntegrity>();

        public SectorIntegrityState(GameCatalog catalog, PerimeterState perimeter)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            int factors = Enum.GetValues(typeof(IntegrityFactor)).Length;
            if (perimeter != null)
            {
                for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorIntegrity(perimeter.Sectors[i], factors));
            }
        }

        public GameCatalog Catalog { get; }

        /// <summary>Factores por <see cref="IntegrityFactor"/>, fijados por el sistema al iniciarse.</summary>
        internal IntegrityFactorDefinition[] Factors { get; set; }

        /// <summary>Abastecimiento de los puestos (autonomía), fijado por el sistema al iniciarse.</summary>
        internal ISectorSupply Supply { get; set; }

        public PerimeterState Perimeter { get; }

        public IReadOnlyList<SectorIntegrity> Sectors => _sectors;

        public string IntegrityKey => "cbt.integrity";

        /// <summary>Inspección (0.0.89): índice y control de cada sector en su escala, escudo y pérdidas acumuladas no negativos.</summary>
        public void Inspect(IntegrityInspection inspection)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorIntegrity s = _sectors[i];
                inspection.Within(new IntegrityLabel(s.Callsign, "ÍNDICE"), s.Index, 0, 100);
                inspection.Within(new IntegrityLabel(s.Callsign, "CONTROL"), s.Control, 0, FullControl);
                inspection.NonNegative(new IntegrityLabel(s.Callsign, "ESCUDO"), s.Shield);
                inspection.NonNegative(new IntegrityLabel(s.Callsign, "CONTROL PERDIDO"), s.ControlLost);
            }

            inspection.NonNegative("CONTROL PERDIDO", TotalControlLost);
            inspection.NonNegative("DEPÓSITO PERDIDO", TotalDepotLost);
        }

        /// <summary>El catálogo trae los factores y los estados: el sistema puede funcionar.</summary>
        public bool Configured => Catalog != null && Catalog.IntegrityFactors.Count > 0 && Catalog.StatusOf(SectorStatus.Fallen) != null;

        public bool Active { get; internal set; }

        public long Minute { get; internal set; }

        public int TotalChanges { get; internal set; }

        public int TotalFalls { get; internal set; }

        public int TotalBreaches { get; internal set; }

        public double TotalControlLost { get; internal set; }

        /// <summary>Hombres caídos o evacuados en los repliegues bajo presión.</summary>
        public int TotalRoutLosses { get; internal set; }

        /// <summary>Unidades perdidas con los depósitos de los puestos caídos.</summary>
        public double TotalDepotLost { get; internal set; }

        /// <summary>Sectores recuperados tras caer (0.0.47).</summary>
        public int TotalRecoveries { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public SectorIntegrity Of(FrontSector s) => s != null && s.Index >= 0 && s.Index < _sectors.Count ? _sectors[s.Index] : null;

        public SectorIntegrity Of(SectorDefinition sector)
        {
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Sector == sector) return _sectors[i];
            return null;
        }

        public int CountOf(SectorStatus status)
        {
            int n = 0;
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Status == status) n++;
            return n;
        }

        /// <summary>Sector de menor índice que no ha caído (null si no hay).</summary>
        public SectorIntegrity Worst
        {
            get
            {
                SectorIntegrity worst = null;
                for (int i = 0; i < _sectors.Count; i++)
                {
                    SectorIntegrity s = _sectors[i];
                    if (s.Fallen) continue;
                    if (worst == null || s.Status > worst.Status || (s.Status == worst.Status && s.Index < worst.Index - 1e-12)) worst = s;
                }

                return worst;
            }
        }

        /// <summary>Definición del estado (catálogo).</summary>
        public SectorStatusDefinition Definition(SectorStatus status) => Catalog.StatusOf(status);

        public string Label(SectorStatus status)
        {
            SectorStatusDefinition d = Catalog != null ? Catalog.StatusOf(status) : null;
            return d != null ? d.Name : status.ToString().ToUpperInvariant();
        }

        public static string Percent(double v) => Math.Round(Math.Max(0, v) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>Índice truncado ("69 %" con 0.699): nunca muestra el suelo de un estado que aún no se alcanza.</summary>
        public static string IndexPercent(double v) => Math.Floor(Math.Max(0, Math.Min(1, v)) * 100 + 1e-9).ToString("0", CultureInfo.InvariantCulture) + " %";

        public static string Points(double v) => Math.Round(Math.Max(0, v)).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddPercent(TextComposer into, double v) => into.Add(Math.Round(Math.Max(0, v) * 100), "0").Add(" %");

        /// <summary>El mismo texto que <see cref="Points"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddPoints(TextComposer into, double v) => into.Add(Math.Round(Math.Max(0, v)), "0").Add(" %");

        /// <summary>El mismo texto que <see cref="IndexPercent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddIndexPercent(TextComposer into, double v) => into.Add(Math.Floor(Math.Max(0, Math.Min(1, v)) * 100 + 1e-9), "0").Add(" %");

        // ---------------------------------------------------------------- Índice

        /// <summary>
        /// Estado que corresponde a un índice partiendo de <paramref name="current"/>: se baja al cruzar
        /// el suelo del estado; se sube al pasar el suelo del estado mejor más su margen.
        /// </summary>
        public SectorStatus StatusFor(double index, SectorStatus current)
        {
            SectorStatusDefinition green = Catalog.StatusOf(SectorStatus.Green), amber = Catalog.StatusOf(SectorStatus.Amber);
            if (current == SectorStatus.Fallen) return current;
            SectorStatus next = current;
            // Bajada: por debajo del suelo.
            if (next == SectorStatus.Green && index < green.Floor) next = SectorStatus.Amber;
            if (next == SectorStatus.Amber && index < amber.Floor) next = SectorStatus.Red;
            // Subida: sobre el suelo más el margen del estado al que se vuelve.
            if (next == SectorStatus.Red && index >= amber.Floor + amber.Margin) next = SectorStatus.Amber;
            if (next == SectorStatus.Amber && index >= green.Floor + green.Margin) next = SectorStatus.Green;
            return next;
        }

        /// <summary>Estado de un índice sin historia (al establecer el enlace).</summary>
        public SectorStatus StatusOf(double index)
        {
            SectorStatusDefinition green = Catalog.StatusOf(SectorStatus.Green), amber = Catalog.StatusOf(SectorStatus.Amber);
            return index >= green.Floor ? SectorStatus.Green : index >= amber.Floor ? SectorStatus.Amber : SectorStatus.Red;
        }

        /// <summary>
        /// Peor estado del sector hace <paramref name="ago"/> horas (0 la hora en curso, hasta 23); −1 sin
        /// dato (antes del enlace).
        /// </summary>
        public int HourStatus(SectorIntegrity s, int ago)
        {
            if (s == null || ago < 0 || ago >= Window) return -1;
            int slot = (int)(((Minute / 60 - ago) % Window + Window) % Window);
            byte v = s.Hours[slot];
            return v == byte.MaxValue ? -1 : v;
        }

        /// <summary>Anota la peor situación de la hora en curso del anillo de 24 h.</summary>
        internal void Mark(SectorIntegrity s)
        {
            int slot = (int)(Minute / 60 % Window);
            bool fresh = Minute % 60 == 0 || s.Hours[slot] == byte.MaxValue;
            byte v = (byte)s.Status;
            s.Hours[slot] = fresh ? v : Math.Max(s.Hours[slot], v);
        }

        // ---------------------------------------------------------------- Infiltraciones

        /// <summary>
        /// Un grupo se infiltra en el sector: el control del interior baja la pérdida por infectado del
        /// estado vigente. Devuelve los puntos perdidos.
        /// </summary>
        public double Breach(FrontSector front, int size)
        {
            SectorIntegrity s = Of(front);
            if (!Active || s == null || s.Fallen || size <= 0) return 0;
            SectorStatusDefinition d = Catalog.StatusOf(s.Status);
            double loss = d != null ? Math.Min(d.BreachCap, size * d.BreachLoss) : 0;
            if (s.Shielding(Minute))
            {
                // La fuerza de recaptura barre el interior: contiene parte de la infiltración.
                double saved = Math.Min(s.Control, loss * s.Shield);
                s.Shielded += saved;
                loss -= saved;
            }

            loss = Math.Min(s.Control, loss);
            s.Control -= loss;
            s.LastBreach = Minute;
            s.Breaches++;
            s.BreachedInfected += size;
            s.ControlLost += loss;
            TotalBreaches++;
            TotalControlLost += loss;
            Touch();
            return loss;
        }

        // ---------------------------------------------------------------- Recaptura

        /// <summary>
        /// Recaptura de un sector caído (0.0.47): vuelve en rojo con el control del interior
        /// <paramref name="control"/>. Quien recupera el sector lo mide de nuevo (<see cref="Remeasure"/>)
        /// cuando su guarnición y sus flancos ya están evaluados.
        /// </summary>
        internal void Recover(SectorIntegrity s, double control, string text, double shield = 0, long shieldUntil = -1)
        {
            if (s == null || !s.Fallen) return;
            s.Status = SectorStatus.Red;
            s.Front.Status = SectorStatus.Red;
            s.Control = Math.Max(0, Math.Min(FullControl, control));
            s.Since = Minute;
            s.RecoveredAt = Minute;
            s.Recoveries++;
            s.Ceded = false;
            s.CedePending = false;
            s.Changes++;
            s.RiskText = string.Empty;
            s.RiskKey = 0;
            s.RecoveryText = text ?? string.Empty;
            s.Shield = shieldUntil > Minute ? Math.Max(0, Math.Min(0.9, shield)) : 0;
            s.ShieldUntil = s.Shield > 0 ? shieldUntil : -1;
            TotalChanges++;
            TotalRecoveries++;
            Mark(s);
            Touch();
        }

        /// <summary>Mide de nuevo los factores y el índice del sector (0.0.47).</summary>
        internal void Remeasure(SectorIntegrity s)
        {
            if (s == null || s.Fallen || Factors == null) return;
            SectorIntegritySystem.Measure(s, Factors, Supply);
            Touch();
        }

        // ---------------------------------------------------------------- Partes

        /// <summary>"PN VERDE 86 % · ZI ROJO 31 %, CONTROL 44 % · AD CAÍDO".</summary>
        public string SitrepClause()
        {
            var sb = new StringBuilder("ESTADO DE LOS SECTORES: ");
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorIntegrity s = _sectors[i];
                if (i > 0) sb.Append(" · ");
                sb.Append(s.Callsign).Append(' ').Append(Label(s.Status));
                if (s.Fallen) continue;
                sb.Append(' ').Append(IndexPercent(s.Index));
                if (s.Control < FullControl - 0.5) sb.Append(", CONTROL ").Append(Points(s.Control));
            }

            return sb.ToString();
        }

        /// <summary>"4 VERDE · 1 ÁMBAR · 1 ROJO · 0 CAÍDOS".</summary>
        /// <summary>El mismo texto que <see cref="CountsText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public TextComposer AddCountsText(TextComposer into)
        {
            int fallen = CountOf(SectorStatus.Fallen);
            into.Add(CountOf(SectorStatus.Green)).Add(' ').Add(Label(SectorStatus.Green)).Add(" · ").Add(CountOf(SectorStatus.Amber)).Add(' ').Add(Label(SectorStatus.Amber)).Add(" · ")
                .Add(CountOf(SectorStatus.Red)).Add(' ').Add(Label(SectorStatus.Red)).Add(" · ").Add(fallen).Add(' ').Add(Label(SectorStatus.Fallen));
            return fallen == 1 ? into : into.Add('S');
        }

        public string CountsText()
        {
            int fallen = CountOf(SectorStatus.Fallen);
            return CountOf(SectorStatus.Green) + " " + Label(SectorStatus.Green) + " · " + CountOf(SectorStatus.Amber) + " " + Label(SectorStatus.Amber) + " · "
                + CountOf(SectorStatus.Red) + " " + Label(SectorStatus.Red) + " · " + fallen + " " + (fallen == 1 ? Label(SectorStatus.Fallen) : Label(SectorStatus.Fallen) + "S");
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.integrity";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active);
            root.Set("minute", Minute);
            root.Set("changes", TotalChanges);
            root.Set("falls", TotalFalls);
            root.Set("breaches", TotalBreaches);
            root.Set("lost", TotalControlLost);
            root.Set("rout", TotalRoutLosses);
            root.Set("depot", TotalDepotLost);
            if (TotalRecoveries > 0) root.Set("recoveries", TotalRecoveries);
            var list = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorIntegrity s = _sectors[i];
                var hours = new char[s.Hours.Length];
                for (int k = 0; k < hours.Length; k++) hours[k] = s.Hours[k] == byte.MaxValue ? '-' : (char)('0' + s.Hours[k]);
                var o = new JsonObject().Set("sector", s.Sector.Id).Set("status", (int)s.Status).Set("control", s.Control).Set("since", s.Since).Set("hours", new string(hours));
                // Solo lo que se aparta del estado inicial: el archivo crece una línea por campo.
                if (s.LastBreach >= 0) o.Set("breach", s.LastBreach);
                if (s.FallenAt >= 0) o.Set("fallenAt", s.FallenAt);
                if (s.Changes > 0) o.Set("changes", s.Changes);
                if (s.Breaches > 0) o.Set("breaches", s.Breaches).Set("infected", s.BreachedInfected);
                // El control perdido también crece sin infiltraciones (sector sin nadie en posición): se guarda aparte.
                if (s.ControlLost > 0) o.Set("lost", s.ControlLost);
                if (s.FallText.Length > 0) o.Set("fall", s.FallText);
                if (s.CedePending) o.Set("cede", true);
                if (s.Ceded) o.Set("ceded", true);
                if (s.Recoveries > 0) o.Set("recovered", s.RecoveredAt).Set("recoveries", s.Recoveries).Set("recovery", s.RecoveryText);
                if (s.ShieldUntil >= 0) o.Set("shield", s.Shield).Set("shieldUntil", s.ShieldUntil);
                if (s.Shielded > 0) o.Set("shielded", s.Shielded);
                list.Add(o);
            }

            root.Set("sectors", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            TotalChanges = Math.Max(0, state.GetInt("changes", 0));
            TotalFalls = Math.Max(0, state.GetInt("falls", 0));
            TotalBreaches = Math.Max(0, state.GetInt("breaches", 0));
            TotalControlLost = Math.Max(0, state.GetDouble("lost", 0));
            TotalRoutLosses = Math.Max(0, state.GetInt("rout", 0));
            TotalDepotLost = Math.Max(0, state.GetDouble("depot", 0));
            TotalRecoveries = Math.Max(0, state.GetInt("recoveries", 0));
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorIntegrity s = _sectors[i];
                s.Status = SectorStatus.Green;
                s.Control = FullControl;
                s.LastBreach = -1;
                s.Since = 0;
                s.FallenAt = -1;
                s.Changes = s.Breaches = 0;
                s.BreachedInfected = 0;
                s.ControlLost = 0;
                s.FallText = string.Empty;
                s.RecoveredAt = -1;
                s.Recoveries = 0;
                s.RecoveryText = string.Empty;
                s.CedePending = s.Ceded = false;
                s.Shield = 0;
                s.ShieldUntil = -1;
                s.Shielded = 0;
                s.RiskText = string.Empty;
                s.RiskKey = 0;
                s.Index = 0;
                Array.Clear(s.Factors, 0, s.Factors.Length);
                Array.Clear(s.Measured, 0, s.Measured.Length);
                for (int k = 0; k < s.Hours.Length; k++) s.Hours[k] = byte.MaxValue;
                s.Front.Status = SectorStatus.Green;
            }

            JsonArray list = state.GetArray("sectors", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                SectorDefinition sector;
                if (Catalog == null || !Catalog.Sectors.TryGet(o.GetString("sector", string.Empty), out sector)) continue;
                SectorIntegrity s = Of(sector);
                if (s == null)
                {
                    context?.Warn("SECTOR DESCARTADO AL CARGAR LA INTEGRIDAD: " + sector.Id);
                    continue;
                }

                int status = o.GetInt("status", 0);
                s.Status = (SectorStatus)Math.Max(0, Math.Min((int)SectorStatus.Fallen, status));
                s.Front.Status = s.Status;
                s.Control = Math.Max(0, Math.Min(FullControl, o.GetDouble("control", FullControl)));
                s.Since = Math.Max(0, o.GetLong("since", 0));
                s.LastBreach = Math.Max(-1, o.GetLong("breach", -1));
                s.FallenAt = Math.Max(-1, o.GetLong("fallenAt", -1));
                s.Changes = Math.Max(0, o.GetInt("changes", 0));
                s.Breaches = Math.Max(0, o.GetInt("breaches", 0));
                s.BreachedInfected = Math.Max(0, o.GetLong("infected", 0));
                s.ControlLost = Math.Max(0, o.GetDouble("lost", 0));
                s.FallText = o.GetString("fall", string.Empty);
                s.CedePending = o.GetBool("cede", false) && s.Status != SectorStatus.Fallen;
                s.Ceded = o.GetBool("ceded", false) && s.Status == SectorStatus.Fallen;
                s.RecoveredAt = Math.Max(-1, o.GetLong("recovered", -1));
                s.Recoveries = Math.Max(0, o.GetInt("recoveries", 0));
                s.RecoveryText = o.GetString("recovery", string.Empty);
                s.ShieldUntil = Math.Max(-1, o.GetLong("shieldUntil", -1));
                s.Shield = s.ShieldUntil >= 0 ? Math.Max(0, Math.Min(0.9, o.GetDouble("shield", 0))) : 0;
                s.Shielded = Math.Max(0, o.GetDouble("shielded", 0));
                string hours = o.GetString("hours", string.Empty);
                for (int k = 0; k < hours.Length && k < s.Hours.Length; k++)
                {
                    int v = hours[k] - '0';
                    s.Hours[k] = v >= 0 && v <= (int)SectorStatus.Fallen ? (byte)v : byte.MaxValue;
                }
            }

            Perimeter?.EvaluateFlanks();
            // El índice y sus factores no se guardan: se miden de nuevo con la guarnición, la munición y
            // los puestos ya restaurados, para que el panel no muestre un índice nulo hasta el primer minuto.
            if (Active && Factors != null)
            {
                for (int i = 0; i < _sectors.Count; i++)
                {
                    if (!_sectors[i].Fallen) SectorIntegritySystem.Measure(_sectors[i], Factors, Supply);
                }
            }

            Touch();
        }

        /// <summary>
        /// Huella: estados, control e historia. El índice y sus factores no entran: se miden de nuevo
        /// cada minuto antes de usarse.
        /// </summary>
        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Minute).Add(TotalChanges).Add(TotalFalls).Add(TotalBreaches).Add(TotalControlLost).Add(TotalRoutLosses).Add(TotalDepotLost).Add(TotalRecoveries).Add(_sectors.Count);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorIntegrity s = _sectors[i];
                hasher.Add(s.Sector.Id).Add((int)s.Status).Add(s.Control).Add(s.Since).Add(s.LastBreach).Add(s.FallenAt).Add(s.Changes).Add(s.Breaches).Add(s.BreachedInfected).Add(s.ControlLost)
                    .Add(s.FallText).Add(s.RecoveredAt).Add(s.Recoveries).Add(s.RecoveryText).Add(s.Shield).Add(s.ShieldUntil).Add(s.Shielded).Add(s.CedePending).Add(s.Ceded);
                for (int k = 0; k < s.Hours.Length; k++) hasher.Add(s.Hours[k]);
            }
        }
    }
}
