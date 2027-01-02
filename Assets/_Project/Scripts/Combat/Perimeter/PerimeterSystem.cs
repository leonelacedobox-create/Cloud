using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
    /// ciclo salvo los partes y lo que guarda cada contacto (0.0.96: cada parte se compone en el búfer
    /// del sistema y crea una sola cadena; el contacto guarda su texto de daños y el de sus bajas, y el
    /// de su grupo se crea una vez por clase y tamaño).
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
        private readonly TextComposer _damage = new TextComposer(128);
        private readonly TextComposer _group = new TextComposer(48);
        private readonly Dictionary<InfectedDefinition, string[]> _groups = new Dictionary<InfectedDefinition, string[]>();
        private string[] _plainGroups;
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
            TextComposer text = AddNumber(Draft().Add("ENLACE ESTABLECIDO CON LAS GUARNICIONES DEL PERÍMETRO: ").Add(_state.Sectors.Count).Add(" SECTORES, "), _state.FrontageM)
                .Add(" M DE FRENTE, ").Add(approaches).Add(" ACCESOS, ").Add(_state.BuiltCount).Add(" DE ").Add(_state.PositionCount).Add(" POSICIONES CONSTRUIDAS. SECTOR MÁS DÉBIL: ")
                .Add(weakest.Callsign).Add(" (SOLIDEZ ");
            PerimeterState.AddPercent(PerimeterState.AddPercent(text, weakest.Solidity).Add(", ").Add(weakest.Weakest.Name).Add(' '), weakest.Weakest.Strength)
                .Add("). LOS ZAPADORES DE CADA SECTOR REPARAN LAS POSICIONES POR DEBAJO DEL ");
            Report(LogChannel.Combat, Precedence.Routine, PerimeterState.AddPercent(text, PerimeterState.AutoRepairBelow));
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
                Report(LogChannel.Combat, Precedence.Priority, Draft().Add(p.Sector.Callsign).Add(": POSICIÓN INUTILIZADA: ").Add(p.Name).Add(". ").Add(p.Approach.Name).Add(" PIERDE ")
                    .Add(RoleText(p.Role)).Add(p.Sector.AutoRepair ? ". LOS ZAPADORES LA REPARAN EN CUANTO QUEDEN LIBRES" : ". MANTENIMIENTO AUTOMÁTICO SUSPENDIDO: ORDENE SU REPARACIÓN"));
            }
            else if (!p.Warned && p.Condition < 0.5)
            {
                p.Warned = true;
                Report(LogChannel.Combat, Precedence.Priority,
                    PerimeterState.AddPercent(Draft().Add(p.Sector.Callsign).Add(": ").Add(p.Name).Add(", POR DEBAJO DE LA MITAD DE SU INTEGRIDAD ("), p.Condition).Add(')'));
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
                        if (!job.InTransit) Report(LogChannel.Combat, Precedence.Routine, Draft().Add(s.Callsign).Add(": MATERIAL PARA ").Add(job.Position.Name).Add(" RECIBIDO EN EL SECTOR"));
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
            TextComposer text = Draft().Add(s.Callsign).Add(": POSICIÓN CONSTRUIDA: ").Add(p.Name).Add(". ");
            if (p.Role == FieldPositionRole.Watch)
            {
                PerimeterState.AddPercent(PerimeterState.AddPercent(text.Add("VIGILANCIA DE ").Add(a.Name).Add(' '), a.Watch).Add(" DE DÍA Y "), a.NightWatch).Add(" DE NOCHE");
            }
            else
            {
                PerimeterState.AddPercent(PerimeterState.AddPercent(text.Add("SOLIDEZ DE ").Add(a.Name).Add(' '), approachBefore).Add(" › "), a.Strength).Add("; DEL SECTOR ");
                PerimeterState.AddPercent(PerimeterState.AddPercent(text, sectorBefore).Add(" › "), s.Solidity);
            }

            Report(LogChannel.Combat, Precedence.Routine, text);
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
                Report(LogChannel.Combat, Precedence.Routine, AddNumber(Draft().Add(s.Callsign).Add(": POSICIÓN REPARADA: ").Add(p.Name).Add(" ("), job.Progress).Add(" PUNTOS DE INTEGRIDAD)"));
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
                    TextComposer text = PerimeterState.AddPercent(Draft().Add(s.Callsign).Add(": SOLIDEZ "), s.Solidity).Add(", POR DEBAJO DEL MÍNIMO. EXPUESTOS EL FLANCO DERECHO DE ")
                        .Add(s.Left.Callsign).Add(" Y EL IZQUIERDO DE ").Add(s.Right.Callsign).Add(": MÁS PRESIÓN SOBRE LOS ACCESOS DE ESE LADO. ACCESO MÁS DÉBIL: ").Add(s.Weakest.Name).Add(" (");
                    Report(LogChannel.Combat, Precedence.Priority, PerimeterState.AddPercent(text, s.Weakest.Strength).Add(')'));
                }
                else if (s.Weak && s.Solidity >= PerimeterState.WeakRecovery)
                {
                    s.Weak = false;
                    changed = true;
                    Report(LogChannel.Combat, Precedence.Routine, PerimeterState.AddPercent(Draft().Add(s.Callsign).Add(": SOLIDEZ RECUPERADA ("), s.Solidity).Add("). FLANCOS DE ")
                        .Add(s.Left.Callsign).Add(" Y ").Add(s.Right.Callsign).Add(" CUBIERTOS"));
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

        /// <summary>El mismo texto que <see cref="GroupText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddGroupText(TextComposer into, InfectedDefinition kind, int size)
            => into.Add(IsMass(kind, size) ? "MASA DE " : "GRUPO DE ").Add(size).Add(' ').Add(kind != null ? kind.Noun : "INFECTADOS");

        /// <summary>Tamaños de grupo cuyo texto se conserva por clase (0.0.96): los mayores se componen en cada contacto.</summary>
        private const int KeptGroups = 128;

        /// <summary>
        /// El texto del grupo (<see cref="GroupText"/>), creado una vez por clase y tamaño (0.0.96): se compone en cada
        /// contacto y se conserva la cadena de la vez anterior mientras diga lo mismo.
        /// </summary>
        private string Group(InfectedDefinition kind, int size)
        {
            TextComposer text = AddGroupText(_group.Begin(), kind, size);
            if ((uint)size >= KeptGroups) return text.ToString();
            string[] kept;
            if (kind == null) kept = _plainGroups ??= new string[KeptGroups];
            else if (!_groups.TryGetValue(kind, out kept)) _groups.Add(kind, kept = new string[KeptGroups]);
            return kept[size] = text.Text(kept[size]);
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
                if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, Draft().Add(_alerts).Add('.'));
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
            TextComposer damage = _damage.Begin();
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

            string damageText = damage.Length > 0 ? damage.ToString() : NoDamage;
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
            bool controlled = false, shielded = false;
            double control = 0, controlLost = 0;
            ControlOutcome outcome = ControlOutcome.Held;
            if (breach && _integrity != null && _integrity.Active)
            {
                SectorIntegrity si = _integrity.Of(s);
                double before = si != null ? si.Control : 0;
                double lost = _integrity.Breach(s, size);
                if (lost > 0)
                {
                    Context.Counters.Add(CombatCounters.ControlLost, lost);
                    controlled = true;
                    control = si.Control;
                    controlLost = lost;
                    shielded = si.Shielding(_integrity.Minute);
                    if (si.Control <= 1e-9) outcome = ControlOutcome.Lost;
                    else if (si.Control < SectorIntegrityState.DangerControl && before >= SectorIntegrityState.DangerControl) outcome = ControlOutcome.Danger;
                }
            }

            string lossText = casualties > 0 ? _losses.ToString() : string.Empty;
            string what = Group(kind, size);
            _state.Record(new PerimeterContact(_state.Minute, s.Callsign, a.Name, size, close || breach, damageText, lossText, what, wave));
            _threat?.Resolved(s, kind, size, wave, casualties, killed, breach);
            if (breach || close || casualties > 0 || wave > 0)
            {
                TextComposer text = Draft().Add(s.Callsign);
                if (wave > 0) text.Add(": HORDA, OLEADA ").Add(wave).Add(". ");
                else text.Add(": ");
                if (breach)
                {
                    text.Add("INFILTRACIÓN POR ").Add(a.Name).Add(unmanned ? ", ACCESO SIN GUARNECER. " : ", ACCESO SIN POSICIONES EN SERVICIO. ")
                        .Add(what).Add(" ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: ").Add(damageText);
                }
                else
                {
                    text.Add(close ? "CONTACTO A CORTA DISTANCIA EN " : "CONTACTO EN ").Add(a.Name).Add(". ").Add(what).Add(" ABATIDO. DAÑOS: ").Add(damageText);
                }

                if (casualties > 0) text.Add(". BAJAS: ").Add(lossText);
                if (controlled)
                {
                    SectorIntegrityState.AddPoints(SectorIntegrityState.AddPoints(text.Add(". CONTROL DEL INTERIOR "), control).Add(" (−"), controlLost)
                        .Add(shielded ? ", CONTENIDA EN PARTE POR LA FUERZA DE RECAPTURA" : string.Empty).Add(')');
                    if (outcome == ControlOutcome.Lost) text.Add(": EL SECTOR NO SOSTIENE EL INTERIOR");
                    else if (outcome == ControlOutcome.Danger) text.Add(": RIESGO DE CAÍDA DEL SECTOR");
                }

                Report(LogChannel.Combat, breach || killed > 0 ? Precedence.Priority : Precedence.Routine, text);
            }

            if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, Draft().Add(s.Callsign).Add(": ").Add(_alerts));
        }

        /// <summary>Daños de un contacto que no deja ninguna posición tocada.</summary>
        private const string NoDamage = "SIN DAÑOS";

        /// <summary>Lo que deja una infiltración en el control del interior del sector, para su parte.</summary>
        private enum ControlOutcome : byte
        {
            Held,
            Danger,
            Lost,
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

        private void Spread(FrontApproach a, FieldPositionRole role, double amount, TextComposer damage)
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

        private static void Describe(TextComposer damage, FieldPosition p)
        {
            if (damage.Length > 0) damage.Add(", ");
            damage.Add(p.Name).Add(' ');
            if (p.Disabled) damage.Add("FUERA DE SERVICIO");
            else PerimeterState.AddPercent(damage, p.Condition);
        }

        // ---------------------------------------------------------------- Parte de situación

        private void Sitrep(CampaignTime t)
        {
            TextComposer sb = Draft().Add("PARTE DE SITUACIÓN DEL PERÍMETRO: ");
            int contacts = 0, close = 0, disabled = 0;
            long infected = 0;
            FrontApproach weakest = null;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FrontSector s = _state.Sectors[i];
                if (i > 0) sb.Add(" · ");
                PerimeterState.AddPercent(sb.Add(s.Callsign).Add(' '), s.Solidity);
                if (s.Posture != SectorPosture.Normal) sb.Add(s.Posture == SectorPosture.Maximum ? " (MÁXIMA)" : " (REFORZADA)");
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

            sb.Add(". EN 12 H: ").Add(contacts).Add(contacts == 1 ? " CONTACTO" : " CONTACTOS");
            if (contacts > 0) sb.Add(", ").Add(close).Add(" A CORTA DISTANCIA, ").Add(infected).Add(" INFECTADOS ABATIDOS");
            if (weakest != null) PerimeterState.AddPercent(sb.Add(". ACCESO MÁS DÉBIL: ").Add(weakest.Sector.Callsign).Add(" · ").Add(weakest.Name).Add(" ("), weakest.Strength).Add(')');
            sb.Add(". POSICIONES: ").Add(_state.BuiltCount).Add(" DE ").Add(_state.PositionCount).Add(" CONSTRUIDAS");
            if (disabled > 0) sb.Add(", ").Add(disabled).Add(disabled == 1 ? " INUTILIZADA" : " INUTILIZADAS");
            int jobs = _state.ActiveJobs;
            sb.Add("; ").Add(jobs).Add(jobs == 1 ? " OBRA EN CURSO" : " OBRAS EN CURSO");
            if (_garrison != null)
            {
                int manned = 0, establishment = 0, vacancies = 0;
                for (int i = 0; i < _state.Sectors.Count; i++)
                {
                    manned += _state.Sectors[i].Manned;
                    establishment += _state.Sectors[i].Establishment;
                    vacancies += GarrisonState.Vacancies(_state.Sectors[i]);
                }

                sb.Add(". GUARNICIÓN: ").Add(manned).Add(" DE ").Add(establishment).Add(" HOMBRES EN POSICIÓN, ").Add(vacancies)
                    .Add(vacancies == 1 ? " PLAZA SIN CUBRIR, " : " PLAZAS SIN CUBRIR, ").Add(_garrison.WoundedCount).Add(" EN EL PUESTO DE SOCORRO; RESERVA ")
                    .Add(_garrison.ReserveCount).Add(". BAJAS DESDE EL ENLACE: ").Add(_garrison.TotalKilled).Add(" MUERTOS, ")
                    .Add(_garrison.TotalWounded + _garrison.TotalEvacuated).Add(" HERIDOS");
            }
            if (_threat != null && _threat.Active) sb.Add(". AMENAZA: ").Add(_threat.SitrepClause());
            if (_ammo != null && _ammo.Active) sb.Add(". ").Add(_ammo.SitrepClause());
            if (_integrity != null && _integrity.Active) sb.Add(". ").Add(_integrity.SitrepClause());
            string recovery = _recovery != null ? _recovery.SitrepClause() : string.Empty;
            if (recovery.Length > 0) sb.Add(". ").Add(recovery);
            string endurance = _endurance != null ? _endurance.SitrepClause() : string.Empty;
            if (endurance.Length > 0) sb.Add(". ").Add(endurance);
            string fires = _fires != null ? _fires.SitrepClause() : string.Empty;
            if (fires.Length > 0) sb.Add(". ").Add(fires);
            string fatigue = _fatigue != null ? _fatigue.SitrepClause() : string.Empty;
            if (fatigue.Length > 0) sb.Add(". ").Add(fatigue);
            string held = _strategic != null ? _strategic.SitrepClause() : string.Empty;
            if (held.Length > 0) sb.Add(". ").Add(held);
            string alerts = _frontAlerts != null ? _frontAlerts.SitrepClause() : string.Empty;
            if (alerts.Length > 0) sb.Add(". ").Add(alerts);
            string evacuation = _evacuation != null ? _evacuation.SitrepClause() : string.Empty;
            if (evacuation.Length > 0) sb.Add(". ").Add(evacuation);
            string operations = _operations != null ? _operations.SitrepClause() : string.Empty;
            if (operations.Length > 0) sb.Add(". ").Add(operations);
            string text = sb.ToString();
            _state.LastSitrep = text;
            _state.TotalSitreps++;
            _state.Touch();
            Context.Counters.Increment(CombatCounters.Sitreps);
            Report(LogChannel.Combat, Precedence.Routine, text);
        }

        public static string Number(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double value) => into.Add(Math.Round(value), "0");
    }
}
