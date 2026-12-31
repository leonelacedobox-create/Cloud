using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Integrity
{
    /// <summary>
    /// Integridad de los sectores (0.0.46, fase Frontline, orden 25: tras los contactos del perímetro,
    /// la munición y las guarniciones del minuto). Con el enlace, cada minuto de campaña y por sector:
    /// mide los cinco factores del índice, fija el estado (verde, ámbar, rojo) con histéresis y da parte
    /// de cada cambio; lleva el control del interior (recuperación sin infiltraciones en la última hora,
    /// pérdida en horas sin nadie en posición) y, con el control agotado, ejecuta la caída del sector:
    /// repliegue bajo presión de la guarnición, posiciones arrasadas, depósito del puesto perdido y
    /// flancos de los vecinos expuestos. Sin asignaciones en el ciclo salvo los partes.
    /// </summary>
    public sealed class SectorIntegritySystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.integrity";

        private SectorIntegrityState _state;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private ISectorSupply _supply;
        private EconomyState _economy;
        private IntegrityFactorDefinition[] _factors;

        public override string Id => SystemId;

        public override string DisplayName => "INTEGRIDAD DE LOS SECTORES";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 25;

        protected override string Callsign => SectorIntegrityState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<SectorIntegrityState>();
            _perimeter = _state.Perimeter;
            Context.Services.TryGet(out _garrison);
            Context.Services.TryGet(out _supply);
            Context.Services.TryGet(out _economy);
            int n = Enum.GetValues(typeof(IntegrityFactor)).Length;
            _factors = new IntegrityFactorDefinition[n];
            if (_state.Catalog == null) return;
            foreach (IntegrityFactorDefinition f in _state.Catalog.IntegrityFactors) _factors[(int)f.Factor] = f;
            _state.Factors = _factors;
            _state.Supply = _supply;
        }

        public override void Tick(in TickContext tick)
        {
            if (_perimeter == null || _state.Sectors.Count == 0 || !_state.Configured) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_perimeter.Active) return;
            CampaignTime now = tick.CampaignTime;
            if (!_state.Active)
            {
                Activate();
                return;
            }

            _state.Minute++;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorIntegrity s = _state.Sectors[i];
                if (s.Fallen)
                {
                    _state.Mark(s);
                    continue;
                }

                Measure(s);
                SectorStatus next = _state.StatusFor(s.Index, s.Status);
                if (next != s.Status) Change(s, next);
                Control(s);
                // Cesión ordenada tras la evacuación total (0.0.54): cae en el minuto siguiente a la salida de la retaguardia.
                if (s.Control <= 1e-9 || s.CedePending) Fall(s, now);
                else Risk(s);
                _state.Mark(s);
            }
        }

        // ---------------------------------------------------------------- Enlace

        private void Activate()
        {
            _state.Active = true;
            _state.Minute = 0;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorIntegrity s = _state.Sectors[i];
                Measure(s);
                s.Status = _state.StatusOf(s.Index);
                s.Front.Status = s.Status;
                s.Control = SectorIntegrityState.FullControl;
                s.Since = 0;
            }

            _state.Touch();
            SectorStatusDefinition green = _state.Definition(SectorStatus.Green), amber = _state.Definition(SectorStatus.Amber);
            Report(LogChannel.Combat, Precedence.Routine, "INTEGRIDAD DE LOS SECTORES EN SEGUIMIENTO: " + _state.SitrepClause().Substring("ESTADO DE LOS SECTORES: ".Length)
                + ". " + green.Name + " DESDE EL " + SectorIntegrityState.Percent(green.Floor) + " DEL ÍNDICE, " + amber.Name + " DESDE EL " + SectorIntegrityState.Percent(amber.Floor)
                + ". UN SECTOR CAE AL PERDER EL CONTROL DEL INTERIOR");
        }

        // ---------------------------------------------------------------- Índice

        private void Measure(SectorIntegrity s) => Measure(s, _factors, _supply);

        /// <summary>Mide los factores del sector, el índice y el factor que más resta.</summary>
        internal static void Measure(SectorIntegrity s, IntegrityFactorDefinition[] factors, ISectorSupply supply)
        {
            FrontSector f = s.Front;
            double index = 0, worst = -1;
            IntegrityFactor limiting = IntegrityFactor.Solidity;
            for (int k = 0; k < factors.Length; k++)
            {
                IntegrityFactorDefinition d = factors[k];
                if (d == null) continue;
                double measured, value;
                switch (d.Factor)
                {
                    case IntegrityFactor.Solidity:
                        measured = f.Solidity;
                        value = measured / d.Reference;
                        break;
                    case IntegrityFactor.Positions:
                        measured = f.Integrity;
                        value = measured / d.Reference;
                        break;
                    case IntegrityFactor.Manning:
                        measured = f.Manned;
                        value = s.PlannedMen > 0 ? measured / (s.PlannedMen * d.Reference) : 1;
                        break;
                    case IntegrityFactor.Ammunition:
                        measured = AmmunitionShare(f);
                        value = measured / d.Reference;
                        break;
                    default:
                        if (supply != null && supply.SupplyActive)
                        {
                            measured = supply.AutonomyOf(f.Sector);
                            value = measured / d.Reference;
                        }
                        else
                        {
                            measured = double.PositiveInfinity;
                            value = 1;
                        }

                        break;
                }

                value = Math.Max(0, Math.Min(1, value));
                s.Measured[k] = measured;
                s.Factors[k] = value;
                index += d.Weight * value;
                double gap = d.Weight * (1 - value);
                if (gap > worst + 1e-12)
                {
                    worst = gap;
                    limiting = d.Factor;
                }
            }

            s.Index = Math.Max(0, Math.Min(1, index));
            s.Limiting = limiting;
        }

        /// <summary>Munición media del arma principal de las escuadras en posición; una sin munición cuenta cero.</summary>
        public static double AmmunitionShare(FrontSector f)
        {
            double sum = 0;
            int n = 0;
            for (int k = 0; k < f.SquadList.Count; k++)
            {
                Squad q = f.SquadList[k];
                if (q.Status != SquadStatus.Posted) continue;
                n++;
                if (q.Definition.AmmoLoad <= 0)
                {
                    sum += 1;
                    continue;
                }

                sum += q.Ammo == AmmoStatus.Dry ? 0 : Math.Min(1, (double)q.Rounds / q.Definition.AmmoLoad);
            }

            return n > 0 ? sum / n : 0;
        }

        /// <summary>"MUNICIÓN A MANO 31 %", "AUTONOMÍA DEL PUESTO 0.4 DÍAS".</summary>
        public static string FactorText(IntegrityFactorDefinition d, SectorIntegrity s)
        {
            double m = s.MeasuredOf(d.Factor);
            switch (d.Factor)
            {
                case IntegrityFactor.Manning: return d.Name + " " + ((int)m).ToString(CultureInfo.InvariantCulture) + " DE " + s.PlannedMen + " HOMBRES";
                case IntegrityFactor.Supply:
                    return double.IsInfinity(m) ? d.Name + ": A CARGO DEL ALTO MANDO" : d.Name + " " + m.ToString(m < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " DÍAS";
                default: return d.Name + " " + SectorIntegrityState.Percent(m);
            }
        }

        /// <summary>El mismo texto que <see cref="FactorText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.82).</summary>
        public static TextComposer AddFactorText(TextComposer into, IntegrityFactorDefinition d, SectorIntegrity s)
        {
            into.Add(d.Name);
            into.Add(d.Factor == IntegrityFactor.Supply && double.IsInfinity(s.MeasuredOf(d.Factor)) ? ": " : " ");
            return AddMeasured(into, d, s);
        }

        /// <summary>
        /// Lo medido de <see cref="FactorText"/> sin el nombre del factor ni lo que lo separa: "16 %", "28 DE 31 HOMBRES", "A CARGO DEL ALTO MANDO"
        /// (0.0.82).
        /// </summary>
        public static TextComposer AddMeasured(TextComposer into, IntegrityFactorDefinition d, SectorIntegrity s)
        {
            double m = s.MeasuredOf(d.Factor);
            switch (d.Factor)
            {
                case IntegrityFactor.Manning: return into.Add((long)(int)m, "0").Add(" DE ").Add(s.PlannedMen).Add(" HOMBRES");
                case IntegrityFactor.Supply:
                    return double.IsInfinity(m) ? into.Add("A CARGO DEL ALTO MANDO") : into.Add(m, m < 10 ? "0.0" : "0").Add(" DÍAS");
                default: return SectorIntegrityState.AddPercent(into, m);
            }
        }

        private IntegrityFactorDefinition FactorDef(IntegrityFactor f) => _factors[(int)f];

        private void Change(SectorIntegrity s, SectorStatus next)
        {
            SectorStatus before = s.Status;
            s.Status = next;
            s.Front.Status = next;
            s.Since = _state.Minute;
            s.Changes++;
            _state.TotalChanges++;
            _state.Touch();
            _perimeter.Touch();
            Context.Counters.Increment(CombatCounters.StatusChanges);
            SectorStatusDefinition d = _state.Definition(next);
            bool worse = next > before;
            IntegrityFactorDefinition limiting = FactorDef(s.Limiting);
            var sb = new StringBuilder(s.Callsign).Append(": ESTADO ").Append(d.Name).Append(" (ANTES ").Append(_state.Label(before)).Append("). INTEGRIDAD ")
                .Append(SectorIntegrityState.IndexPercent(s.Index));
            if (worse && limiting != null) sb.Append(". LIMITA: ").Append(FactorText(limiting, s));
            if (worse && next == SectorStatus.Red)
            {
                sb.Append(". EL INTERIOR APENAS SE RECUPERA; CADA INFECTADO INFILTRADO CUESTA ").Append(Num(d.BreachLoss)).Append(" PUNTOS DE CONTROL (CONTROL ")
                    .Append(SectorIntegrityState.Points(s.Control)).Append(')');
            }

            Report(LogChannel.Combat, worse ? (Precedence)d.Precedence : Precedence.Routine, sb.ToString());
        }

        // ---------------------------------------------------------------- Control del interior

        private void Control(SectorIntegrity s)
        {
            SectorStatusDefinition fallen = _state.Definition(SectorStatus.Fallen);
            double before = s.Control;
            if (s.Front.Manned == 0)
            {
                // Sin nadie en posición el interior queda a merced de los grupos que entran.
                double loss = Math.Min(s.Control, fallen.AbandonPerHour / 60.0);
                s.Control -= loss;
                s.ControlLost += loss;
                _state.TotalControlLost += loss;
            }
            else if (s.LastBreach < 0 || _state.Minute - s.LastBreach >= SectorIntegrityState.QuietMinutes)
            {
                s.Control = Math.Min(SectorIntegrityState.FullControl, s.Control + _state.Definition(s.Status).ControlPerHour / 60.0);
            }

            if (Math.Abs(s.Control - before) > 1e-12 && (Math.Floor(s.Control) != Math.Floor(before) || s.Control >= SectorIntegrityState.FullControl)) _state.Touch();
        }

        /// <summary>Lo que acerca al sector a la caída, para paneles y partes.</summary>
        private void Risk(SectorIntegrity s)
        {
            // Clave numérica del riesgo: el texto solo se compone cuando cambia (sin asignaciones por minuto).
            int key = 0;
            double hours = 0;
            SectorStatusDefinition d = _state.Definition(s.Status);
            if (s.Front.Manned == 0)
            {
                hours = s.Control / Math.Max(1e-9, _state.Definition(SectorStatus.Fallen).AbandonPerHour);
                key = -1 - (int)Math.Ceiling(hours * 10 - 1e-9);
            }
            else if (s.Control < SectorIntegrityState.FullControl - 1e-9 && d.BreachCap > 0)
            {
                key = 1 + (int)Math.Ceiling(s.Control / d.BreachCap - 1e-9);
            }

            if (key == s.RiskKey) return;
            s.RiskKey = key;
            s.RiskText = key < 0 ? "SIN NADIE EN POSICIÓN: CAE EN " + Hours(hours)
                : key > 0 ? "PUEDE CAER CON " + (key - 1) + ((key - 1) == 1 ? " INFILTRACIÓN MÁS" : " INFILTRACIONES MÁS")
                : string.Empty;
            _state.Touch();
        }

        // ---------------------------------------------------------------- Caída

        private void Fall(SectorIntegrity s, CampaignTime now)
        {
            long when = now.TotalSeconds;
            FrontSector f = s.Front;
            SectorStatus before = s.Status;
            SectorStatusDefinition d = _state.Definition(SectorStatus.Fallen);
            bool ceded = s.CedePending;
            s.CedePending = false;
            s.Ceded = ceded;
            s.Status = SectorStatus.Fallen;
            f.Status = SectorStatus.Fallen;
            s.Control = 0;
            s.Since = _state.Minute;
            s.FallenAt = _state.Minute;
            s.Changes++;
            s.RiskText = string.Empty;
            s.RiskKey = 0;
            _state.TotalChanges++;
            _state.TotalFalls++;
            Context.Counters.Increment(CombatCounters.SectorFalls);
            DeterministicRandom rng = Context.GetRandomStream(SectorIntegrityState.RandomStream);

            int routed = 0, killed = 0, evacuated = 0, abandoned = 0;
            var names = new StringBuilder();
            if (_garrison != null)
            {
                routed = _garrison.Rout(f, d.RoutLoss, rng, _state.Minute, when, _economy != null ? _economy.Base : null, out killed, out evacuated, out abandoned, names);
                _state.TotalRoutLosses += killed + evacuated;
                if (killed > 0) Context.Counters.Add(CombatCounters.Killed, killed);
                if (evacuated > 0) Context.Counters.Add(CombatCounters.Evacuated, evacuated);
            }

            // Cedido: las posiciones quedan en pie para la recaptura; caído a la fuerza: arrasadas.
            int overrun = ceded ? 0 : _perimeter.Overrun(f);
            int intact = ceded ? _perimeter.Cede(f) : 0;
            ItemBundle lost = _supply != null ? _supply.Abandon(f.Sector) : ItemBundle.Empty;
            double units = 0;
            for (int k = 0; k < lost.Count; k++) units += lost[k].Amount;
            _state.TotalDepotLost += units;
            _perimeter.EvaluateFlanks();
            _perimeter.Evaluate();
            _perimeter.Touch();
            _state.Touch();

            var sb = new StringBuilder(s.Callsign);
            if (ceded) sb.Append(": SECTOR CEDIDO TRAS SU EVACUACIÓN (ANTES ").Append(_state.Label(before)).Append("). ");
            else
            {
                sb.Append(": SECTOR CAÍDO. CONTROL DEL INTERIOR PERDIDO (ANTES ").Append(_state.Label(before)).Append(", ")
                    .Append(s.Breaches).Append(s.Breaches == 1 ? " INFILTRACIÓN, " : " INFILTRACIONES, ").Append(s.BreachedInfected).Append(" INFECTADOS DENTRO). ");
            }

            var fall = new StringBuilder();
            if (ceded && routed == 0) fall.Append("GUARNICIÓN Y MATERIAL REPLEGADOS EN ORDEN");
            else if (routed > 0)
            {
                fall.Append(routed).Append(routed == 1 ? " ESCUADRA SE REPLIEGA" : " ESCUADRAS SE REPLIEGAN").Append(" A BASE CENTRAL BAJO PRESIÓN");
                if (killed + evacuated > 0) fall.Append(": ").Append(killed).Append(killed == 1 ? " MUERTO, " : " MUERTOS, ").Append(evacuated).Append(evacuated == 1 ? " EVACUADO" : " EVACUADOS");
                if (abandoned > 0) fall.Append("; ").Append(abandoned).Append(abandoned == 1 ? " ARMA DE DOTACIÓN ABANDONADA" : " ARMAS DE DOTACIÓN ABANDONADAS");
            }
            else fall.Append("SIN GUARNICIÓN QUE REPLEGAR");

            if (ceded) fall.Append(". POSICIONES INTACTAS PARA LA RECAPTURA: ").Append(intact);
            else fall.Append(". POSICIONES ARRASADAS: ").Append(overrun);
            fall.Append(ceded ? ". DEPÓSITO DEL PUESTO DEJADO ATRÁS: " : ". DEPÓSITO DEL PUESTO PERDIDO: ").Append(lost.IsEmpty ? "VACÍO" : LostText(lost));
            sb.Append(fall);
            if (f.Left != null && f.Right != null && !f.Left.Fallen && !f.Right.Fallen)
            {
                sb.Append(". EXPUESTOS EL FLANCO DERECHO DE ").Append(f.Left.Callsign).Append(" Y EL IZQUIERDO DE ").Append(f.Right.Callsign);
            }
            else
            {
                if (f.Left != null && !f.Left.Fallen) sb.Append(". EXPUESTO EL FLANCO DERECHO DE ").Append(f.Left.Callsign);
                if (f.Right != null && !f.Right.Fallen) sb.Append(". EXPUESTO EL FLANCO IZQUIERDO DE ").Append(f.Right.Callsign);
            }

            sb.Append(": LA PRESIÓN DEL SECTOR PASA A SUS VECINOS. CONVOYES Y VUELOS AL PUESTO VUELVEN CON LA CARGA");
            if (names.Length > 0) sb.Append(". BAJAS DEL REPLIEGUE: ").Append(names);
            s.FallText = (ceded ? "CEDIDO EL DÍA " : "CAÍDO EL DÍA ") + (now.Day + 1) + " A LAS " + now.Hour.ToString("00", CultureInfo.InvariantCulture) + ":" + now.Minute.ToString("00", CultureInfo.InvariantCulture) + ". " + fall;
            // La cesión es una orden del puesto de mando: sale como INMEDIATO, no como FLASH.
            Report(LogChannel.Combat, ceded ? Precedence.Immediate : (Precedence)d.Precedence, sb.ToString());
        }

        /// <summary>"212 CAJAS, 1.900 L DE COMBUSTIBLE, 10 LOTES DE REPUESTOS" (por artículo, lo más abundante primero).</summary>
        private string LostText(ItemBundle lost)
        {
            ItemCatalog items = _state.Catalog.Items;
            var sb = new StringBuilder();
            int shown = 0;
            for (int k = 0; k < lost.Count && shown < 6; k++)
            {
                if (lost[k].Amount < 0.5) continue;
                if (sb.Length > 0) sb.Append(", ");
                ItemDefinition item = items[lost[k].Item];
                sb.Append(Num(lost[k].Amount)).Append(' ');
                // "1.900 L DE COMBUSTIBLE"; los artículos por unidad o sin unidad, por su nombre.
                if (item.Unit == "L" || item.Unit == "kg") sb.Append(item.Unit).Append(" DE ");
                sb.Append(item.Name);
                shown++;
            }

            return sb.Length > 0 ? sb.ToString() : "VACÍO";
        }

        private static string Num(double v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".");

        private static string Hours(double hours)
        {
            if (hours < 1) return Math.Max(1, Math.Round(hours * 60)).ToString("0", CultureInfo.InvariantCulture) + " MIN";
            return hours.ToString(hours < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " H";
        }
    }
}
