using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Perimeter
{
    /// <summary>
    /// Mando del perímetro (0.0.41, fase Frontline, orden 10). Con el enlace establecido, cada minuto
    /// de campaña: desgaste de las posiciones por la intemperie; trabajo de los zapadores de cada
    /// sector (traslado del material, construcción y reparación); mantenimiento automático cada 30
    /// min; contactos con grupos hostiles en los accesos (más de noche, en sectores de más amenaza y
    /// con un flanco expuesto), detectados a distancia o a corta distancia según la vigilancia del
    /// acceso; parte de situación del perímetro a las 06:00 y a las 18:00. Sin asignaciones en el
    /// ciclo salvo los partes.
    /// </summary>
    public sealed class PerimeterSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.perimeter";

        private PerimeterState _state;
        private GarrisonState _garrison;
        private ThreatState _threat;
        private AmmunitionState _ammo;
        private SectorIntegrityState _integrity;
        private Recovery.RecoveryState _recovery;
        private Endurance.EnduranceState _endurance;
        private FireSupport.FireSupportState _fires;
        private Fatigue.FatigueState _fatigue;
        private Strategic.StrategicState _strategic;
        private Alerts.FrontAlertState _frontAlerts;
        private Evacuation.EvacuationState _evacuation;
        private Operations.FrontOperationsState _operations;
        private EconomyState _economy;
        private readonly StringBuilder _losses = new StringBuilder(128);
        private readonly StringBuilder _alerts = new StringBuilder(128);
        private long _now;

        public override string Id => SystemId;

        public override string DisplayName => "MANDO DEL PERÍMETRO";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 10;

        protected override string Callsign => PerimeterState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<PerimeterState>();
            Context.Services.TryGet(out _garrison);
            Context.Services.TryGet(out _threat);
            Context.Services.TryGet(out _ammo);
            Context.Services.TryGet(out _integrity);
            Context.Services.TryGet(out _recovery);
            Context.Services.TryGet(out _endurance);
            Context.Services.TryGet(out _fires);
            Context.Services.TryGet(out _fatigue);
            Context.Services.TryGet(out _strategic);
            Context.Services.TryGet(out _frontAlerts);
            Context.Services.TryGet(out _evacuation);
            Context.Services.TryGet(out _operations);
            Context.Services.TryGet(out _economy);
        }

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(PerimeterState.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.Sectors.Count == 0) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Active)
            {
                if (!IsUnlocked(Context)) return;
                Activate();
            }

            _state.Minute++;
            _now = tick.CampaignTime.TotalSeconds;
            DayPhase phase = tick.DayPhase;
            Weather();
            Works(phase);
            if (_state.Minute % 30 == 0) Maintain();
            _state.Evaluate();
            Weakness();
            Contacts(phase);
            CampaignTime t = tick.CampaignTime;
            if (t.Minute == 0 && t.Second == 0 && (t.Hour == PerimeterState.SitrepMorning || t.Hour == PerimeterState.SitrepEvening)) Sitrep(t);
        }

        // ---------------------------------------------------------------- Enlace

        private void Activate()
        {
            _state.Active = true;
            _state.Minute = 0;
            _state.Evaluate();
            _state.Touch();
            int approaches = 0;
            for (int i = 0; i < _state.Sectors.Count; i++) approaches += _state.Sectors[i].Approaches.Count;
            FrontSector weakest = _state.Weakest;
            Report(LogChannel.Combat, Precedence.Routine, "ENLACE ESTABLECIDO CON LAS GUARNICIONES DEL PERÍMETRO: " + _state.Sectors.Count + " SECTORES, "
                + Number(_state.FrontageM) + " M DE FRENTE, " + approaches + " ACCESOS, " + _state.BuiltCount + " DE " + _state.PositionCount + " POSICIONES CONSTRUIDAS. SECTOR MÁS DÉBIL: "
                + weakest.Callsign + " (SOLIDEZ " + PerimeterState.Percent(weakest.Solidity) + ", " + weakest.Weakest.Name + " " + PerimeterState.Percent(weakest.Weakest.Strength)
                + "). LOS ZAPADORES DE CADA SECTOR REPARAN LAS POSICIONES POR DEBAJO DEL " + PerimeterState.Percent(PerimeterState.AutoRepairBelow));
        }

        // ---------------------------------------------------------------- Desgaste

        /// <summary>Pérdida diaria de integridad por intemperie y uso, por clase de posición.</summary>
        public static double DecayPerDay(FieldPositionKind kind)
        {
            switch (kind)
            {
                case FieldPositionKind.Trench: return 0.006;
                case FieldPositionKind.Sandbags: return 0.008;
                case FieldPositionKind.Bunker: return 0.001;
                case FieldPositionKind.Wire: return 0.005;
                case FieldPositionKind.Barricade: return 0.003;
                case FieldPositionKind.Wall: return 0.0005;
                case FieldPositionKind.Tower: return 0.003;
                default: return 0.004;
            }
        }

        private void Weather()
        {
            // 0.0.81: el tiempo del teatro (lluvia, temporal, helada) multiplica el desgaste por intemperie.
            double decay = Math.Max(0, Context.Modifiers.Factor(StatKeys.FortificationDecay));
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                for (int k = 0; k < s.Positions.Count; k++)
                {
                    FieldPosition p = s.Positions[k];
                    if (!p.Built || p.Integrity <= 0) continue;
                    Damage(p, p.MaxIntegrity * DecayPerDay(p.Definition.Kind) * decay / 1440.0);
                }
            }
        }

        /// <summary>Quita integridad a una posición y avisa al cruzar la mitad o al quedar inutilizada.</summary>
        private double Damage(FieldPosition p, double amount)
        {
            if (!p.Built || amount <= 0 || p.Integrity <= 0) return 0;
            double before = p.Condition;
            double lost = Math.Min(p.Integrity, amount);
            p.Integrity -= lost;
            if (p.Integrity < 1e-9) p.Integrity = 0;
            p.TotalWear += lost;
            _state.TotalWear += lost;
            Context.Counters.Add(CombatCounters.Wear, lost);
            if (p.Integrity <= 0 && before > 0)
            {
                _state.TotalDisabled++;
                Context.Counters.Increment(CombatCounters.PositionsDisabled);
                p.Warned = true;
                Report(LogChannel.Combat, Precedence.Priority, p.Sector.Callsign + ": POSICIÓN INUTILIZADA: " + p.Name + ". " + p.Approach.Name + " PIERDE "
                    + RoleText(p.Role) + (p.Sector.AutoRepair ? ". LOS ZAPADORES LA REPARAN EN CUANTO QUEDEN LIBRES" : ". MANTENIMIENTO AUTOMÁTICO SUSPENDIDO: ORDENE SU REPARACIÓN"));
            }
            else if (!p.Warned && p.Condition < 0.5)
            {
                p.Warned = true;
                Report(LogChannel.Combat, Precedence.Priority, p.Sector.Callsign + ": " + p.Name + ", POR DEBAJO DE LA MITAD DE SU INTEGRIDAD (" + PerimeterState.Percent(p.Condition) + ")");
            }

            return lost;
        }

        private static string RoleText(FieldPositionRole role)
        {
            switch (role)
            {
                case FieldPositionRole.Obstacle: return "SU OBSTÁCULO";
                case FieldPositionRole.Watch: return "SU VIGILANCIA";
                default: return "UNA POSICIÓN DE TIRO";
            }
        }

        // ---------------------------------------------------------------- Obras

        private void Works(DayPhase phase)
        {
            double baseSpeed = Math.Max(0.1, Context.Modifiers.Factor(StatKeys.FortificationRepair)) * (phase == DayPhase.Night ? 0.6 : 1);
            int extra = _state.ExtraCrews;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                int crews = s.Definition.Engineers + extra;
                double speed = baseSpeed * PerimeterState.WorksFactor(s.Posture);
                for (int k = 0; k < s.JobList.Count; k++)
                {
                    FortificationJob job = s.JobList[k];
                    job.Working = false;
                    if (job.InTransit)
                    {
                        job.TransitMinutes = Math.Max(0, job.TransitMinutes - 1);
                        if (!job.InTransit) Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": MATERIAL PARA " + job.Position.Name + " RECIBIDO EN EL SECTOR");
                        continue;
                    }

                    if (crews <= 0) continue;
                    crews--;
                    job.Working = true;
                    if (job.Kind == FortificationJobKind.Build)
                    {
                        job.Progress = Math.Min(job.Total, job.Progress + speed);
                    }
                    else
                    {
                        FieldPosition p = job.Position;
                        double restore = Math.Min(PerimeterState.RepairPerHour / 60.0 * speed, Math.Max(0, p.MaxIntegrity - p.Integrity));
                        p.Integrity += restore;
                        job.Progress += restore;
                        job.Total = job.Progress + Math.Max(0, p.MaxIntegrity - p.Integrity);
                        _state.TotalRepaired += restore;
                        Context.Counters.Add(CombatCounters.Repaired, restore);
                        if (p.Warned && p.Condition >= 0.75) p.Warned = false;
                    }
                }

                for (int k = s.JobList.Count - 1; k >= 0; k--)
                {
                    FortificationJob job = s.JobList[k];
                    if (job.InTransit) continue;
                    if (job.Kind == FortificationJobKind.Build && job.Progress >= job.Total - 1e-9) Complete(s, k, job);
                    else if (job.Kind == FortificationJobKind.Repair && job.Position.Integrity >= job.Position.MaxIntegrity - 1e-9) Repaired(s, k, job);
                }
            }
        }

        private void Complete(FrontSector s, int index, FortificationJob job)
        {
            FieldPosition p = job.Position;
            FrontApproach a = p.Approach;
            double approachBefore = a.Strength;
            double sectorBefore = s.Solidity;
            s.JobList.RemoveAt(index);
            p.Job = null;
            p.Built = true;
            p.Integrity = p.MaxIntegrity;
            p.Warned = false;
            _state.TotalBuilt++;
            Context.Counters.Increment(CombatCounters.PositionsBuilt);
            _state.Evaluate();
            _state.Touch();
            string gain = p.Role == FieldPositionRole.Watch
                ? "VIGILANCIA DE " + a.Name + " " + PerimeterState.Percent(a.Watch) + " DE DÍA Y " + PerimeterState.Percent(a.NightWatch) + " DE NOCHE"
                : "SOLIDEZ DE " + a.Name + " " + PerimeterState.Percent(approachBefore) + " › " + PerimeterState.Percent(a.Strength) + "; DEL SECTOR "
                  + PerimeterState.Percent(sectorBefore) + " › " + PerimeterState.Percent(s.Solidity);
            Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": POSICIÓN CONSTRUIDA: " + p.Name + ". " + gain);
        }

        private void Repaired(FrontSector s, int index, FortificationJob job)
        {
            FieldPosition p = job.Position;
            s.JobList.RemoveAt(index);
            p.Job = null;
            p.Integrity = p.MaxIntegrity;
            p.Warned = false;
            _state.Touch();
            if (!job.Auto || job.Progress >= p.MaxIntegrity * 0.5)
            {
                Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": POSICIÓN REPARADA: " + p.Name + " (" + Number(job.Progress) + " PUNTOS DE INTEGRIDAD)");
            }
        }

        private void Maintain()
        {
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                if (!s.AutoRepair || s.Fallen) continue;
                // Primero las inutilizadas, después el resto por debajo del umbral, en el orden del catálogo.
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int k = 0; k < s.Positions.Count; k++)
                    {
                        FieldPosition p = s.Positions[k];
                        if (!p.Built || p.Job != null || p.Condition >= PerimeterState.AutoRepairBelow) continue;
                        if (pass == 0 && !p.Disabled) continue;
                        var job = new FortificationJob(_state.NextJobId++, FortificationJobKind.Repair, p, true)
                        {
                            Total = Math.Max(1, p.MaxIntegrity - p.Integrity),
                        };
                        p.Job = job;
                        s.JobList.Add(job);
                        _state.Touch();
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Flancos

        /// <summary>Un sector que cae por debajo de la solidez mínima deja expuestos los flancos de sus vecinos.</summary>
        private void Weakness()
        {
            bool changed = false;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                // Un sector caído (0.0.46) sigue débil hasta su recuperación.
                if (s.Fallen) continue;
                if (!s.Weak && s.Solidity < PerimeterState.WeakSolidity)
                {
                    s.Weak = true;
                    changed = true;
                    Report(LogChannel.Combat, Precedence.Priority, s.Callsign + ": SOLIDEZ " + PerimeterState.Percent(s.Solidity) + ", POR DEBAJO DEL MÍNIMO. EXPUESTOS EL FLANCO DERECHO DE "
                        + s.Left.Callsign + " Y EL IZQUIERDO DE " + s.Right.Callsign + ": MÁS PRESIÓN SOBRE LOS ACCESOS DE ESE LADO. ACCESO MÁS DÉBIL: " + s.Weakest.Name + " ("
                        + PerimeterState.Percent(s.Weakest.Strength) + ")");
                }
                else if (s.Weak && s.Solidity >= PerimeterState.WeakRecovery)
                {
                    s.Weak = false;
                    changed = true;
                    Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": SOLIDEZ RECUPERADA (" + PerimeterState.Percent(s.Solidity) + "). FLANCOS DE " + s.Left.Callsign + " Y "
                        + s.Right.Callsign + " CUBIERTOS");
                }
            }

            if (changed)
            {
                _state.EvaluateFlanks();
                _state.Touch();
            }
        }

        // ---------------------------------------------------------------- Contactos

        /// <summary>Factor de presión por la fase del día.</summary>
        public static double PhaseFactor(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Night: return 1.8;
                case DayPhase.Dawn:
                case DayPhase.Dusk: return 1.3;
                default: return 1;
            }
        }

        /// <summary>Probabilidad por minuto de un contacto en el sector.</summary>
        public static double ContactChance(FrontSector s, DayPhase phase, double threat)
        {
            if (s.Fallen) return 0;
            return PerimeterState.ContactsPerHour / 60.0 * s.Sector.ThreatLevel * threat * PhaseFactor(phase) * (s.FlankExposed ? 1.15 : 1) * s.Pressure * s.Attraction;
        }

        private void Contacts(DayPhase phase)
        {
            double threat = Math.Max(0, Context.Modifiers.Factor(StatKeys.CombatThreat));
            DeterministicRandom rng = Context.GetRandomStream(PerimeterState.RandomStream);
            if (_threat != null && _threat.Pending.Count > 0)
            {
                // Oleada de horda: todos sus grupos llegan en el mismo minuto y saturan el fuego de los accesos que alcanzan.
                for (int i = 0; i < _state.Sectors.Count; i++)
                {
                    FrontSector s = _state.Sectors[i];
                    for (int k = 0; k < s.Approaches.Count; k++) s.Approaches[k].WaveHits = 0;
                }

                for (int i = 0; i < _threat.Pending.Count; i++)
                {
                    Assault a = _threat.Pending[i];
                    FrontSector target = _state.Sectors[a.Sector];
                    // La oleada que iba a un sector caído (0.0.46) carga sobre el vecino más expuesto.
                    if (target.Fallen) target = Spill(target, rng);
                    if (target == null) continue;
                    Contact(target, phase, rng, _state.Catalog.Infected[a.Infected], a.Size, a.Wave);
                }

                _threat.ClearPending();
            }

            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                double factor = _threat != null ? _threat.SectorFactor(s) : 1;
                // Hostigamiento de la central de fuegos (0.0.49): dispersa parte de los grupos antes de que alcancen los accesos.
                if (_fires != null) factor *= _fires.ContactFactor(s);
                if (rng.NextDouble() >= ContactChance(s, phase, threat) * factor) continue;
                InfectedDefinition kind = _threat != null ? _threat.Pick(rng) : null;
                double scale = kind != null ? kind.Size : 1;
                int size = Math.Max(kind != null && kind.Kind == InfectedKind.Armored ? 1 : 2,
                    (int)Math.Round(rng.Range(3, 12) * s.Sector.ThreatLevel * (phase == DayPhase.Night ? 1.5 : 1) * scale));
                if (_fires != null) size = _fires.Attrit(s, kind, size);
                Contact(s, phase, rng, kind, size, 0);
            }
        }

        /// <summary>Vecino que recibe lo que iba a un sector caído: el de menor solidez entre los que siguen en pie (null si ninguno).</summary>
        private static FrontSector Spill(FrontSector fallen, DeterministicRandom rng)
        {
            FrontSector left = fallen.Left != null && !fallen.Left.Fallen ? fallen.Left : null;
            FrontSector right = fallen.Right != null && !fallen.Right.Fallen ? fallen.Right : null;
            if (left == null || right == null) return left ?? right;
            if (Math.Abs(left.Solidity - right.Solidity) < 1e-9) return rng.NextDouble() < 0.5 ? left : right;
            return left.Solidity < right.Solidity ? left : right;
        }

        /// <summary>Fuego efectivo de un acceso contra un grupo: masas, evasión, blindaje y saturación de la oleada.</summary>
        public static double FireAgainst(FrontApproach a, InfectedDefinition kind, int size, int waveHits = 0)
        {
            return FireAgainst(a.Fire, a.MassFire, a.ArmorFire, kind, size) / (1 + ThreatState.Saturation * waveHits);
        }

        /// <summary>
        /// Fuego del acceso contra un contacto (0.0.91): a un grupo disperso que llega sin detectar a corta distancia
        /// los morteros no le tiran (<see cref="AmmunitionState.Bursts"/>), y recibe solo el fuego directo.
        /// </summary>
        public static double FireAgainst(FrontApproach a, InfectedDefinition kind, int size, bool close, int waveHits)
        {
            if (!close || IsMass(kind, size)) return FireAgainst(a, kind, size, waveHits);
            return FireAgainst(a.DirectFire, a.DirectFire, a.DirectArmorFire, kind, size) / (1 + ThreatState.Saturation * waveHits);
        }

        /// <summary>
        /// Fuego contra un grupo a partir del fuego contra grupos, contra masas y contra acorazados (0.0.91: la
        /// misma regla la usa la tasación de armamento): una masa recibe el fuego contra masas, la evasión lo
        /// recorta y el blindaje lo sustituye por el fuego contra acorazados.
        /// </summary>
        public static double FireAgainst(double fire, double massFire, double armorFire, InfectedDefinition kind, int size)
        {
            double f = IsMass(kind, size) ? massFire : fire;
            if (kind != null) f = f * kind.Evasion * (1 - kind.Armor) + armorFire * kind.Armor;
            return f;
        }

        /// <summary>El grupo cuenta como masa: quince infectados o más, o una clase compacta.</summary>
        public static bool IsMass(InfectedDefinition kind, int size) => size >= MassSize || (kind != null && kind.Compact);

        /// <summary>"GRUPO DE 6 CORREDORES", "MASA DE 30 INFECTADOS".</summary>
        public static string GroupText(InfectedDefinition kind, int size)
        {
            bool mass = size >= MassSize || (kind != null && kind.Compact);
            return (mass ? "MASA DE " : "GRUPO DE ") + size + " " + (kind != null ? kind.Noun : "INFECTADOS");
        }

        private void Contact(FrontSector s, DayPhase phase, DeterministicRandom rng, InfectedDefinition kind, int size, int wave)
        {
            double total = 0;
            for (int k = 0; k < s.Approaches.Count; k++) total += Weight(s.Approaches[k], wave > 0);
            double pick = rng.NextDouble() * total;
            FrontApproach a = s.Approaches[s.Approaches.Count - 1];
            for (int k = 0; k < s.Approaches.Count; k++)
            {
                pick -= Weight(s.Approaches[k], wave > 0);
                if (pick > 0) continue;
                a = s.Approaches[k];
                break;
            }

            double detection = PerimeterState.WatchAt(a, phase) * (kind != null ? kind.Detection : 1);
            bool close = !rng.Chance(Math.Max(0.02, Math.Min(0.97, detection)));
            // Protección final (0.0.49): la cortina de los morteros bate parte del grupo que llega a corta distancia y ahorra desgaste.
            double shield = 1;
            if (close && _fires != null)
            {
                bool shifted;
                _alerts.Length = 0;
                size = _fires.FinalFire(s, kind, size, wave > 0, _alerts, out shield, out shifted);
                if (shifted) _state.Evaluate();
                if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, _alerts.ToString() + ".");
            }

            double fire = FireAgainst(a, kind, size, close, wave > 0 ? a.WaveHits : 0);
            // Eficacia del fuego (0.0.65): investigación, doctrina y órdenes del mando mueven el fuego efectivo del acceso.
            double efficacy = Math.Max(0.25, Math.Min(2, Context.Modifiers.Factor(StatKeys.CombatDamage)));
            if (efficacy != 1) fire = Math.Min(1.25, fire * efficacy);
            if (wave > 0) a.WaveHits++;
            double wear = size * (close ? 6.0 : 0.8) * (1 - fire * 0.6) * PerimeterState.WearFactor(s.Posture) * (kind != null ? kind.Wear : 1) * shield;

            s.Contacts++;
            s.ShiftContacts++;
            s.Infected += size;
            s.ShiftInfected += size;
            s.LastContact = _state.Minute;
            a.Contacts++;
            _state.TotalContacts++;
            _state.TotalInfected += size;
            Context.Counters.Increment(CombatCounters.Contacts);
            Context.Counters.Add(CombatCounters.Infected, size);
            if (close)
            {
                s.CloseContacts++;
                s.ShiftClose++;
                a.CloseContacts++;
                _state.TotalClose++;
                Context.Counters.Increment(CombatCounters.CloseContacts);
            }

            bool unmanned = a.Fire < Unmanned;
            bool breach = (unmanned || !Alive(a, FieldPositionRole.Fire)) && !Alive(a, FieldPositionRole.Obstacle);
            var damage = new StringBuilder();
            if (breach)
            {
                // Acceso sin posiciones en servicio: el grupo llega al interior y lo detienen las posiciones de tiro del resto del sector.
                double inner = wear * 1.5;
                double weight = 0;
                for (int k = 0; k < s.Positions.Count; k++)
                {
                    FieldPosition p = s.Positions[k];
                    if (p.Role == FieldPositionRole.Fire && p.Built && p.Integrity > 0) weight += p.MaxIntegrity;
                }

                for (int k = 0; k < s.Positions.Count && weight > 0; k++)
                {
                    FieldPosition p = s.Positions[k];
                    if (p.Role != FieldPositionRole.Fire || !p.Built || p.Integrity <= 0) continue;
                    if (Damage(p, inner * p.MaxIntegrity / weight) > 0.5) Describe(damage, p);
                }
            }
            else
            {
                bool obstacles = Alive(a, FieldPositionRole.Obstacle);
                bool firing = Alive(a, FieldPositionRole.Fire);
                double obstacleShare = obstacles ? (firing ? Math.Min(0.7, a.Obstacle + 0.2) : 1) : 0;
                double watchShare = close && Alive(a, FieldPositionRole.Watch) ? 0.1 : 0;
                Spread(a, FieldPositionRole.Obstacle, wear * obstacleShare, damage);
                Spread(a, FieldPositionRole.Fire, wear * (1 - obstacleShare) * (1 - watchShare), damage);
                Spread(a, FieldPositionRole.Watch, wear * (1 - obstacleShare) * watchShare, damage);
            }

            string damageText = damage.Length > 0 ? damage.ToString() : "SIN DAÑOS";
            _losses.Length = 0;
            _alerts.Length = 0;
            // Gasto de munición del contacto (0.0.45): si alguna escuadra se queda corta, el siguiente grupo encuentra menos fuego.
            if (_ammo != null && _ammo.Engage(s, a, kind, size, close || breach, _alerts)) _state.Evaluate();
            // Fatiga (0.0.50): el contacto carga a las escuadras que lo reciben; su nivel lo revisa la jefatura de personal.
            _fatigue?.Contact(s, a, size, close, breach, size >= MassSize || (kind != null && kind.Compact));
            int killed = 0, casualties = 0;
            if (_garrison != null)
            {
                int wounded = _garrison.TotalWounded, evacuated = _garrison.TotalEvacuated, successions = _garrison.TotalSuccessions;
                casualties = _garrison.Inflict(s, a, size, close, breach, fire, rng, _state.Minute, _losses, _alerts, out killed, _now, kind != null ? kind.Lethality : 1);
                if (casualties == 0 && _garrison.VeterancyChanged)
                {
                    _garrison.VeterancyChanged = false;
                    _state.Evaluate();
                }

                if (casualties > 0)
                {
                    _garrison.VeterancyChanged = false;
                    Context.Counters.Add(CombatCounters.Killed, killed);
                    Context.Counters.Add(CombatCounters.Wounded, _garrison.TotalWounded - wounded);
                    Context.Counters.Add(CombatCounters.Evacuated, _garrison.TotalEvacuated - evacuated);
                    if (_garrison.TotalSuccessions > successions) Context.Counters.Add(CombatCounters.Successions, _garrison.TotalSuccessions - successions);
                    _state.Evaluate();
                }
            }

            // Infiltración (0.0.46): el control del interior baja según el estado del sector.
            string controlClause = string.Empty;
            if (breach && _integrity != null && _integrity.Active)
            {
                SectorIntegrity si = _integrity.Of(s);
                double before = si != null ? si.Control : 0;
                double lost = _integrity.Breach(s, size);
                if (lost > 0)
                {
                    Context.Counters.Add(CombatCounters.ControlLost, lost);
                    controlClause = ". CONTROL DEL INTERIOR " + SectorIntegrityState.Points(si.Control) + " (−" + SectorIntegrityState.Points(lost)
                        + (si.Shielding(_integrity.Minute) ? ", CONTENIDA EN PARTE POR LA FUERZA DE RECAPTURA" : string.Empty) + ")";
                    if (si.Control <= 1e-9) controlClause += ": EL SECTOR NO SOSTIENE EL INTERIOR";
                    else if (si.Control < SectorIntegrityState.DangerControl && before >= SectorIntegrityState.DangerControl) controlClause += ": RIESGO DE CAÍDA DEL SECTOR";
                }
            }

            string lossText = casualties > 0 ? _losses.ToString() : string.Empty;
            string what = GroupText(kind, size);
            _state.Record(new PerimeterContact(_state.Minute, s.Callsign, a.Name, size, close || breach, damageText, lossText, what, wave));
            _threat?.Resolved(s, kind, size, wave, casualties, killed, breach);
            string lossClause = casualties > 0 ? ". BAJAS: " + lossText : string.Empty;
            string head = s.Callsign + (wave > 0 ? ": HORDA, OLEADA " + wave + ". " : ": ");
            if (breach)
            {
                Report(LogChannel.Combat, Precedence.Priority, head + "INFILTRACIÓN POR " + a.Name + (unmanned ? ", ACCESO SIN GUARNECER. " : ", ACCESO SIN POSICIONES EN SERVICIO. ")
                    + what + " ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: " + damageText + lossClause + controlClause);
            }
            else if (close || casualties > 0 || wave > 0)
            {
                Report(LogChannel.Combat, killed > 0 ? Precedence.Priority : Precedence.Routine, head + (close ? "CONTACTO A CORTA DISTANCIA EN " : "CONTACTO EN ") + a.Name + ". "
                    + what + " ABATIDO. DAÑOS: " + damageText + lossClause);
            }

            if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, s.Callsign + ": " + _alerts);
        }

        /// <summary>Infectados a partir de los cuales un grupo es una masa: cuenta el fuego contra masas (0.0.42).</summary>
        public const int MassSize = 15;

        /// <summary>Fuego efectivo por debajo del cual un acceso se considera sin guarnecer.</summary>
        public const double Unmanned = 0.02;

        /// <summary>Peso de un acceso en el reparto de los contactos. La horda carga sobre los accesos más débiles.</summary>
        private static double Weight(FrontApproach a, bool horde = false)
        {
            double w = a.Definition.Exposure * a.FlankFactor;
            return horde ? w * Math.Max(0.1, 1.6 - a.Strength) : w;
        }

        private static bool Alive(FrontApproach a, FieldPositionRole role)
        {
            for (int k = 0; k < a.Positions.Count; k++)
            {
                FieldPosition p = a.Positions[k];
                if (p.Role == role && p.Built && p.Integrity > 0) return true;
            }

            return false;
        }

        private void Spread(FrontApproach a, FieldPositionRole role, double amount, StringBuilder damage)
        {
            if (amount <= 0) return;
            double weight = 0;
            for (int k = 0; k < a.Positions.Count; k++)
            {
                FieldPosition p = a.Positions[k];
                if (p.Role == role && p.Built && p.Integrity > 0) weight += p.MaxIntegrity;
            }

            if (weight <= 0) return;
            for (int k = 0; k < a.Positions.Count; k++)
            {
                FieldPosition p = a.Positions[k];
                if (p.Role != role || !p.Built || p.Integrity <= 0) continue;
                if (Damage(p, amount * p.MaxIntegrity / weight) > 0.5) Describe(damage, p);
            }
        }

        private static void Describe(StringBuilder damage, FieldPosition p)
        {
            if (damage.Length > 0) damage.Append(", ");
            damage.Append(p.Name).Append(' ').Append(p.Disabled ? "FUERA DE SERVICIO" : PerimeterState.Percent(p.Condition));
        }

        // ---------------------------------------------------------------- Parte de situación

        private void Sitrep(CampaignTime t)
        {
            var sb = new StringBuilder("PARTE DE SITUACIÓN DEL PERÍMETRO: ");
            int contacts = 0, close = 0, disabled = 0;
            long infected = 0;
            FrontApproach weakest = null;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                if (i > 0) sb.Append(" · ");
                sb.Append(s.Callsign).Append(' ').Append(PerimeterState.Percent(s.Solidity));
                if (s.Posture != SectorPosture.Normal) sb.Append(s.Posture == SectorPosture.Maximum ? " (MÁXIMA)" : " (REFORZADA)");
                contacts += s.ShiftContacts;
                close += s.ShiftClose;
                infected += s.ShiftInfected;
                s.ShiftContacts = 0;
                s.ShiftClose = 0;
                s.ShiftInfected = 0;
                for (int k = 0; k < s.Positions.Count; k++) if (s.Positions[k].Disabled) disabled++;
                for (int k = 0; k < s.Approaches.Count; k++)
                {
                    if (weakest == null || s.Approaches[k].Strength < weakest.Strength - 1e-12) weakest = s.Approaches[k];
                }
            }

            sb.Append(". EN 12 H: ").Append(contacts).Append(contacts == 1 ? " CONTACTO" : " CONTACTOS");
            if (contacts > 0) sb.Append(", ").Append(close).Append(" A CORTA DISTANCIA, ").Append(infected).Append(" INFECTADOS ABATIDOS");
            if (weakest != null) sb.Append(". ACCESO MÁS DÉBIL: ").Append(weakest.Sector.Callsign).Append(" · ").Append(weakest.Name).Append(" (").Append(PerimeterState.Percent(weakest.Strength)).Append(')');
            sb.Append(". POSICIONES: ").Append(_state.BuiltCount).Append(" DE ").Append(_state.PositionCount).Append(" CONSTRUIDAS");
            if (disabled > 0) sb.Append(", ").Append(disabled).Append(disabled == 1 ? " INUTILIZADA" : " INUTILIZADAS");
            int jobs = _state.ActiveJobs;
            sb.Append("; ").Append(jobs).Append(jobs == 1 ? " OBRA EN CURSO" : " OBRAS EN CURSO");
            if (_garrison != null)
            {
                int manned = 0, establishment = 0, vacancies = 0;
                for (int i = 0; i < _state.Sectors.Count; i++)
                {
                    manned += _state.Sectors[i].Manned;
                    establishment += _state.Sectors[i].Establishment;
                    vacancies += GarrisonState.Vacancies(_state.Sectors[i]);
                }

                sb.Append(". GUARNICIÓN: ").Append(manned).Append(" DE ").Append(establishment).Append(" HOMBRES EN POSICIÓN, ").Append(vacancies)
                    .Append(vacancies == 1 ? " PLAZA SIN CUBRIR, " : " PLAZAS SIN CUBRIR, ").Append(_garrison.WoundedCount).Append(" EN EL PUESTO DE SOCORRO; RESERVA ")
                    .Append(_garrison.ReserveCount).Append(". BAJAS DESDE EL ENLACE: ").Append(_garrison.TotalKilled).Append(" MUERTOS, ")
                    .Append(_garrison.TotalWounded + _garrison.TotalEvacuated).Append(" HERIDOS");
            }
            if (_threat != null && _threat.Active) sb.Append(". AMENAZA: ").Append(_threat.SitrepClause());
            if (_ammo != null && _ammo.Active) sb.Append(". ").Append(_ammo.SitrepClause());
            if (_integrity != null && _integrity.Active) sb.Append(". ").Append(_integrity.SitrepClause());
            string recovery = _recovery != null ? _recovery.SitrepClause() : string.Empty;
            if (recovery.Length > 0) sb.Append(". ").Append(recovery);
            string endurance = _endurance != null ? _endurance.SitrepClause() : string.Empty;
            if (endurance.Length > 0) sb.Append(". ").Append(endurance);
            string fires = _fires != null ? _fires.SitrepClause() : string.Empty;
            if (fires.Length > 0) sb.Append(". ").Append(fires);
            string fatigue = _fatigue != null ? _fatigue.SitrepClause() : string.Empty;
            if (fatigue.Length > 0) sb.Append(". ").Append(fatigue);
            string held = _strategic != null ? _strategic.SitrepClause() : string.Empty;
            if (held.Length > 0) sb.Append(". ").Append(held);
            string alerts = _frontAlerts != null ? _frontAlerts.SitrepClause() : string.Empty;
            if (alerts.Length > 0) sb.Append(". ").Append(alerts);
            string evacuation = _evacuation != null ? _evacuation.SitrepClause() : string.Empty;
            if (evacuation.Length > 0) sb.Append(". ").Append(evacuation);
            string operations = _operations != null ? _operations.SitrepClause() : string.Empty;
            if (operations.Length > 0) sb.Append(". ").Append(operations);
            string text = sb.ToString();
            _state.LastSitrep = text;
            _state.TotalSitreps++;
            _state.Touch();
            Context.Counters.Increment(CombatCounters.Sitreps);
            Report(LogChannel.Combat, Precedence.Routine, text);
        }

        public static string Number(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);
    }
}
