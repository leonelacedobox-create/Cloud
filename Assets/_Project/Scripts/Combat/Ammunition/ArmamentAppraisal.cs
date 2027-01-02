using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Costing;

namespace Retaguardia.Combat.Ammunition
{
    /// <summary>Situación de combate de referencia para tasar el armamento (0.0.91).</summary>
    public enum EngagementClass : byte
    {
        Groups = 0,
        Runners = 1,
        Masses = 2,
        Waves = 3,
        Armored = 4,
    }

    /// <summary>Tamaño de grupo de una clase de contacto, con su peso y la parte que llega sin detectar a corta distancia.</summary>
    public struct EngagementPoint
    {
        public EngagementPoint(int size, double weight, double closeShare)
        {
            Size = size;
            Weight = weight;
            CloseShare = closeShare;
        }

        public int Size { get; }

        /// <summary>Parte de los contactos de la clase con este tamaño (suman 1).</summary>
        public double Weight { get; }

        public double CloseShare { get; }
    }

    /// <summary>
    /// Contactos de referencia de una clase (0.0.91): la misma distribución de tamaños del motor de amenaza (3 a 12
    /// por el nivel de amenaza medio de los sectores y el tamaño de la clase, ×1,5 de noche) con sus pesos de día y
    /// de noche y la vigilancia de referencia de cada uno; las oleadas, del tamaño medio de una oleada de horda.
    /// </summary>
    public sealed class EngagementProfile
    {
        private readonly List<EngagementPoint> _points = new List<EngagementPoint>();

        public EngagementClass Class { get; internal set; }

        /// <summary>"GRUPOS", "OLEADAS".</summary>
        public string Name { get; internal set; } = string.Empty;

        public InfectedDefinition Infected { get; internal set; }

        public IReadOnlyList<EngagementPoint> Points => _points;

        /// <summary>Tamaño medio de los grupos, redondeado.</summary>
        public int Size { get; private set; }

        /// <summary>Parte media de los contactos que llegan sin detectar a corta distancia.</summary>
        public double CloseShare { get; private set; }

        /// <summary>Parte de los contactos que cuentan como masa (grupos de 15 o más, o clase compacta).</summary>
        public double MassShare { get; private set; }

        internal void Add(EngagementPoint p) => _points.Add(p);

        internal void Close()
        {
            double weight = 0, size = 0, close = 0, mass = 0;
            for (int i = 0; i < _points.Count; i++) weight += _points[i].Weight;
            for (int i = 0; i < _points.Count; i++)
            {
                EngagementPoint p = _points[i];
                var q = new EngagementPoint(p.Size, p.Weight / weight, p.CloseShare);
                _points[i] = q;
                size += q.Weight * q.Size;
                close += q.Weight * q.CloseShare;
                if (PerimeterSystem.IsMass(Infected, q.Size)) mass += q.Weight;
            }

            Size = Math.Max(1, (int)Math.Round(size, MidpointRounding.AwayFromZero));
            CloseShare = close;
            MassShare = mass;
        }
    }

    /// <summary>Tasación de un arma frente a una clase de contacto.</summary>
    public sealed class ArmamentCell
    {
        /// <summary>
        /// Fuego que añade a un acceso guarnecido por una escuadra de fusileros (0–1), ponderado por el tamaño de los
        /// grupos: el desgaste de un contacto crece con el número de infectados.
        /// </summary>
        public double Gain { get; internal set; }

        /// <summary>Disparos del arma principal por contacto (media de tamaños, de corta distancia y a distancia).</summary>
        public double MainRounds { get; internal set; }

        /// <summary>Disparos del arma personal por contacto.</summary>
        public double SideRounds { get; internal set; }

        /// <summary>Minutos de máquina que cuesta fabricar la munición de un contacto.</summary>
        public double Minutes { get; internal set; }

        /// <summary>Rendimiento: fuego añadido por infectado por cada 100 minutos de máquina (medias de la clase).</summary>
        public double Efficiency { get; internal set; }

        /// <summary>Fuego añadido por contacto del sector: el mortero cubre todos los accesos; el resto, el suyo.</summary>
        public double PerSlot { get; internal set; }

        /// <summary>Aporta fuego suficiente a la clase (<see cref="ArmamentAppraisal.MinGain"/>) para contar como empleo.</summary>
        public bool Eligible { get; internal set; }

        /// <summary>Mejor rendimiento de la clase.</summary>
        public bool LeadsEfficiency { get; internal set; }

        /// <summary>Más fuego por puesto de guarnición de la clase, con rendimiento aceptable.</summary>
        public bool LeadsSlot { get; internal set; }
    }

    /// <summary>Tasación de un tipo de escuadra pesada y su calibre.</summary>
    public sealed class ArmamentRow
    {
        public SquadDefinition Squad { get; internal set; }

        public CaliberDefinition Caliber => Squad.Caliber;

        /// <summary>Minutos de máquina por disparo del arma principal.</summary>
        public double MinutesPerRound { get; internal set; }

        /// <summary>Minutos de máquina de una caja del calibre.</summary>
        public double MinutesPerBox { get; internal set; }

        /// <summary>Materias primas por disparo, en orden de catálogo.</summary>
        public ItemBundle RawPerRound { get; internal set; } = ItemBundle.Empty;

        /// <summary>Minutos de máquina del material de formación de la escuadra.</summary>
        public double FormMinutes { get; internal set; }

        /// <summary>Tasación por clase, en el orden de <see cref="ArmamentAppraisal.Classes"/>.</summary>
        public IReadOnlyList<ArmamentCell> Cells { get; internal set; }

        /// <summary>Clases en que es la opción de mejor rendimiento.</summary>
        public IReadOnlyList<EngagementClass> EfficiencyRoles { get; internal set; }

        /// <summary>Clases en que da más fuego por puesto de guarnición.</summary>
        public IReadOnlyList<EngagementClass> SlotRoles { get; internal set; }

        /// <summary>Tiene al menos un empleo preferente.</summary>
        public bool Useful => EfficiencyRoles.Count > 0 || SlotRoles.Count > 0;

        /// <summary>Escuadra que la supera o la iguala en todo (fuego, fuego por puesto, gasto y formación); null si ninguna.</summary>
        public SquadDefinition DominatedBy { get; internal set; }

        /// <summary>"EMPLEO: MEJOR RENDIMIENTO CONTRA MASAS Y OLEADAS · MÁS FUEGO POR PUESTO CONTRA GRUPOS".</summary>
        public string RoleText { get; internal set; } = string.Empty;

        public ArmamentCell Cell(EngagementClass c) => Cells[(int)c];
    }

    /// <summary>
    /// Tasación de armamento (0.0.91): cuánto fuego añade cada escuadra pesada a un acceso guarnecido por
    /// fusileros frente a cada clase de contacto, cuánta munición gasta en él (<see cref="AmmunitionState.Bursts"/>,
    /// la misma regla de la partida) y cuánto cuesta fabricarla (<see cref="ProductionCost"/>). Cada clase tiene
    /// un arma de mejor rendimiento (fuego por infectado por cada 100 minutos de máquina, entre las que añaden al
    /// menos un 15 % de fuego) y un arma de más fuego por puesto de guarnición (el mortero cubre todos los accesos
    /// del sector desde un solo puesto), siempre que su rendimiento llegue a la mitad del mejor. Un arma sin empleo
    /// preferente, o superada en todo por otra, no compensa su puesto. C# puro, del catálogo: no depende de la partida.
    /// </summary>
    public sealed class ArmamentAppraisal
    {
        /// <summary>Vigilancia de referencia de un acceso de día: la parte de los grupos que se detecta a distancia.</summary>
        public const double ReferenceWatch = 0.6;

        /// <summary>Vigilancia de referencia de noche, con alumbrado parcial.</summary>
        public const double ReferenceNightWatch = 0.35;

        /// <summary>Peso de los contactos de día: horas de luz, amanecer y ocaso (12 + 2 × 1,3).</summary>
        public const double DayWeight = 14.6;

        /// <summary>Peso de los contactos de noche: 10 horas por el factor de actividad nocturna (1,8).</summary>
        public const double NightWeight = 18;

        /// <summary>Tramos de la tirada de tamaño del motor de amenaza (3 a 12).</summary>
        public const int SizeSteps = 9;

        /// <summary>Fuego mínimo que debe añadir un arma a una clase para contar como empleo.</summary>
        public const double MinGain = 0.15;

        /// <summary>Rendimiento mínimo, respecto al mejor de la clase, para contar por fuego por puesto.</summary>
        public const double SlotFloor = 0.5;


        private static readonly string[] ClassNames = { "GRUPOS", "CORREDORES", "MASAS", "OLEADAS", "ACORAZADOS" };

        private readonly List<EngagementProfile> _classes = new List<EngagementProfile>();
        private readonly List<ArmamentRow> _rows = new List<ArmamentRow>();

        public ArmamentAppraisal(GameCatalog catalog, ProductionCost cost = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Cost = cost ?? new ProductionCost(catalog);
            foreach (SquadDefinition d in catalog.Squads)
            {
                if (d.Kind == SquadKind.Rifle && Reference == null) Reference = d;
            }

            double exposure = 0;
            int perimeters = 0;
            foreach (PerimeterDefinition p in catalog.Perimeters)
            {
                double max = 0, sum = 0;
                for (int i = 0; i < p.Approaches.Count; i++)
                {
                    max = Math.Max(max, p.Approaches[i].Exposure);
                    sum += p.Approaches[i].Exposure;
                }

                if (sum <= 1e-12) continue;
                exposure += max / sum;
                perimeters++;
            }

            Coverage = perimeters > 0 ? exposure / perimeters : 1;
            BuildClasses();
            if (Reference == null) return;
            foreach (SquadDefinition d in catalog.Squads)
            {
                if (d != Reference && d.Caliber != null) _rows.Add(Appraise(d));
            }

            Rank();
        }

        public GameCatalog Catalog { get; }

        public ProductionCost Cost { get; }

        /// <summary>Escuadra de referencia del acceso: la primera de fusileros del catálogo.</summary>
        public SquadDefinition Reference { get; }

        /// <summary>Parte de los contactos de un sector que recibe el acceso más expuesto, donde va el arma pesada: la media de los sectores.</summary>
        public double Coverage { get; }

        public IReadOnlyList<EngagementProfile> Classes => _classes;

        /// <summary>Escuadras pesadas tasadas, en orden de catálogo.</summary>
        public IReadOnlyList<ArmamentRow> Rows => _rows;

        public ArmamentRow Of(SquadDefinition squad)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Squad == squad) return _rows[i];
            }

            return null;
        }

        /// <summary>Fila con el calibre como arma principal (null si ninguna).</summary>
        public ArmamentRow OfCaliber(CaliberDefinition caliber)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Caliber == caliber) return _rows[i];
            }

            return null;
        }

        /// <summary>Arma de mejor rendimiento (<paramref name="slot"/> false) o de más fuego por puesto en la clase.</summary>
        public ArmamentRow Leader(EngagementClass c, bool slot)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                ArmamentCell cell = _rows[i].Cell(c);
                if (slot ? cell.LeadsSlot : cell.LeadsEfficiency) return _rows[i];
            }

            return null;
        }

        public static string NameOf(EngagementClass c) => ClassNames[(int)c];

        /// <summary>"12.4" con un decimal, o "—" sin valor.</summary>
        public static string Number(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? "—" : value.ToString(value >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture);

        private void BuildClasses()
        {
            double waveSum = 0;
            int waves = 0;
            foreach (ThreatStageDefinition stage in Catalog.ThreatStages)
            {
                if (stage.HordeEvery <= 0 || stage.HordeWaves <= 0) continue;
                waveSum += stage.HordeSize / stage.HordeWaves;
                waves++;
            }

            double level = 0;
            int sectors = 0;
            foreach (PerimeterDefinition p in Catalog.Perimeters)
            {
                if (p.Sector == null) continue;
                level += p.Sector.ThreatLevel;
                sectors++;
            }

            ThreatLevel = sectors > 0 ? level / sectors : 1;
            InfectedDefinition walker = Catalog.InfectedOf(InfectedKind.Walker);
            Groups(EngagementClass.Groups, walker);
            Groups(EngagementClass.Runners, Catalog.InfectedOf(InfectedKind.Runner));
            Groups(EngagementClass.Masses, Catalog.InfectedOf(InfectedKind.Mass));
            EngagementProfile wave = Start(EngagementClass.Waves, walker);
            int size = waves > 0 ? Math.Max(PerimeterSystem.MassSize, Round(waveSum / waves)) : 2 * PerimeterSystem.MassSize;
            wave.Add(new EngagementPoint(size, 1, Close(walker, ReferenceNightWatch)));
            wave.Close();
            Groups(EngagementClass.Armored, Catalog.InfectedOf(InfectedKind.Armored));
        }

        /// <summary>Nivel de amenaza medio de los sectores con perímetro.</summary>
        public double ThreatLevel { get; private set; } = 1;

        private static int Round(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);

        private EngagementProfile Start(EngagementClass c, InfectedDefinition kind)
        {
            var p = new EngagementProfile { Class = c, Name = ClassNames[(int)c], Infected = kind };
            _classes.Add(p);
            return p;
        }

        /// <summary>La tirada de tamaño del motor: 3 a 12 por el nivel de amenaza y el tamaño de la clase, ×1,5 de noche.</summary>
        private void Groups(EngagementClass c, InfectedDefinition kind)
        {
            EngagementProfile p = Start(c, kind);
            double scale = kind != null ? kind.Size : 1;
            int min = kind != null && kind.Kind == InfectedKind.Armored ? 1 : 2;
            for (int k = 0; k < SizeSteps; k++)
            {
                double u = 3 + 9 * (k + 0.5) / SizeSteps;
                p.Add(new EngagementPoint(Math.Max(min, Round(u * ThreatLevel * scale)), DayWeight / SizeSteps, Close(kind, ReferenceWatch)));
                p.Add(new EngagementPoint(Math.Max(min, Round(u * ThreatLevel * 1.5 * scale)), NightWeight / SizeSteps, Close(kind, ReferenceNightWatch)));
            }

            p.Close();
        }

        private static double Close(InfectedDefinition kind, double watch) => 1 - Math.Max(0.02, Math.Min(0.97, watch * (kind != null ? kind.Detection : 1)));

        private ArmamentRow Appraise(SquadDefinition d)
        {
            var row = new ArmamentRow
            {
                Squad = d,
                MinutesPerRound = Cost.MinutesPerRound(d.Caliber),
                MinutesPerBox = Cost.MinutesOf(d.Caliber.BoxItem),
                RawPerRound = Cost.RawOf(d.Caliber.BoxItem).Scale(1.0 / Math.Max(1, d.Caliber.RoundsPerBox)),
            };

            double form = 0;
            for (int i = 0; i < d.FormCost.Count; i++) form += d.FormCost[i].Amount * Cost.MinutesOf(d.FormCost[i].Item);
            row.FormMinutes = form;
            double side = Cost.MinutesPerRound(d.Sidearm);
            var cells = new ArmamentCell[_classes.Count];
            for (int c = 0; c < _classes.Count; c++)
            {
                EngagementProfile p = _classes[c];
                double weighted = 0, infected = 0, main = 0, sideRounds = 0;
                for (int n = 0; n < p.Points.Count; n++)
                {
                    EngagementPoint point = p.Points[n];
                    for (int k = 0; k < 2; k++)
                    {
                        bool close = k == 0;
                        double share = point.Weight * (close ? point.CloseShare : 1 - point.CloseShare);
                        weighted += share * point.Size * (FireWith(d, p.Infected, point.Size, close) - FireWith(null, p.Infected, point.Size, close));
                        infected += share * point.Size;
                        int sideBursts;
                        int bursts = AmmunitionState.Bursts(d, p.Infected, point.Size, close, 1, 1, 1, out sideBursts);
                        main += share * bursts * d.Burst;
                        sideRounds += share * sideBursts * d.SideBurst;
                    }
                }

                double gain = infected > 0 ? weighted / infected : 0;
                double minutes = main * row.MinutesPerRound + sideRounds * side;
                cells[c] = new ArmamentCell
                {
                    Gain = gain,
                    MainRounds = main,
                    SideRounds = sideRounds,
                    Minutes = minutes,
                    Efficiency = weighted / Math.Max(1, minutes) * 100,
                    PerSlot = gain * (d.Indirect ? 1 : Coverage),
                    Eligible = gain >= MinGain - 1e-12,
                };
            }

            row.Cells = cells;
            return row;
        }

        /// <summary>
        /// Fuego del acceso de referencia (una escuadra de fusileros) con la escuadra añadida, o sin ella. Los morteros
        /// no tiran a un grupo disperso a corta distancia: ahí no añaden fuego.
        /// </summary>
        private double FireWith(SquadDefinition added, InfectedDefinition kind, int size, bool close)
        {
            double gap = 1 - Reference.Firepower, massGap = 1 - Reference.MassFire, armorGap = 1 - Reference.ArmorFire;
            if (added != null && !(added.Indirect && close && !PerimeterSystem.IsMass(kind, size)))
            {
                double share = added.Indirect ? PerimeterState.IndirectShare : 1;
                gap *= 1 - added.Firepower * share;
                massGap *= 1 - added.MassFire * share;
                armorGap *= 1 - added.ArmorFire * share;
            }

            return PerimeterSystem.FireAgainst(1 - gap, 1 - massGap, 1 - armorGap, kind, size);
        }

        private void Rank()
        {
            for (int c = 0; c < _classes.Count; c++)
            {
                ArmamentRow best = null;
                for (int i = 0; i < _rows.Count; i++)
                {
                    ArmamentCell cell = _rows[i].Cells[c];
                    if (cell.Eligible && (best == null || cell.Efficiency > best.Cells[c].Efficiency + 1e-12)) best = _rows[i];
                }

                if (best != null) best.Cells[c].LeadsEfficiency = true;
                double floor = best != null ? best.Cells[c].Efficiency * SlotFloor : 0;
                ArmamentRow slot = null;
                for (int i = 0; i < _rows.Count; i++)
                {
                    ArmamentCell cell = _rows[i].Cells[c];
                    if (!cell.Eligible || cell.Efficiency < floor - 1e-12) continue;
                    if (slot == null || cell.PerSlot > slot.Cells[c].PerSlot + 1e-12) slot = _rows[i];
                }

                if (slot != null) slot.Cells[c].LeadsSlot = true;
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                ArmamentRow row = _rows[i];
                var efficiency = new List<EngagementClass>();
                var slots = new List<EngagementClass>();
                for (int c = 0; c < _classes.Count; c++)
                {
                    if (row.Cells[c].LeadsEfficiency) efficiency.Add(_classes[c].Class);
                    if (row.Cells[c].LeadsSlot) slots.Add(_classes[c].Class);
                }

                row.EfficiencyRoles = efficiency;
                row.SlotRoles = slots;
                for (int k = 0; k < _rows.Count && row.DominatedBy == null; k++)
                {
                    if (k != i && Dominates(_rows[k], row)) row.DominatedBy = _rows[k].Squad;
                }

                row.RoleText = RoleText(row);
            }
        }

        /// <summary><paramref name="a"/> iguala o supera a <paramref name="b"/> en todas las clases y en formación, y la supera en algo.</summary>
        private static bool Dominates(ArmamentRow a, ArmamentRow b)
        {
            bool strict = a.FormMinutes < b.FormMinutes - 1e-9;
            if (a.FormMinutes > b.FormMinutes + 1e-9) return false;
            for (int c = 0; c < a.Cells.Count; c++)
            {
                ArmamentCell x = a.Cells[c], y = b.Cells[c];
                if (x.Gain < y.Gain - 1e-9 || x.PerSlot < y.PerSlot - 1e-9 || x.Minutes > y.Minutes + 1e-9) return false;
                if (x.Gain > y.Gain + 1e-9 || x.PerSlot > y.PerSlot + 1e-9 || x.Minutes < y.Minutes - 1e-9) strict = true;
            }

            return strict;
        }

        private static string RoleText(ArmamentRow row)
        {
            var sb = new StringBuilder("EMPLEO: ");
            var both = new List<EngagementClass>();
            var onlyEfficiency = new List<EngagementClass>();
            var onlySlot = new List<EngagementClass>();
            for (int i = 0; i < row.EfficiencyRoles.Count; i++)
            {
                if (Contains(row.SlotRoles, row.EfficiencyRoles[i])) both.Add(row.EfficiencyRoles[i]);
                else onlyEfficiency.Add(row.EfficiencyRoles[i]);
            }

            for (int i = 0; i < row.SlotRoles.Count; i++)
            {
                if (!Contains(row.EfficiencyRoles, row.SlotRoles[i])) onlySlot.Add(row.SlotRoles[i]);
            }

            int parts = 0;
            parts += Clause(sb, both, "MEJOR RENDIMIENTO Y MÁS FUEGO POR PUESTO CONTRA ", parts);
            parts += Clause(sb, onlyEfficiency, "MEJOR RENDIMIENTO CONTRA ", parts);
            parts += Clause(sb, onlySlot, "MÁS FUEGO POR PUESTO CONTRA ", parts);
            if (parts == 0) sb.Append("SIN EMPLEO PREFERENTE");
            return sb.ToString();
        }

        private static bool Contains(IReadOnlyList<EngagementClass> list, EngagementClass c)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == c) return true;
            }

            return false;
        }

        private static int Clause(StringBuilder sb, List<EngagementClass> list, string head, int parts)
        {
            if (list.Count == 0) return 0;
            if (parts > 0) sb.Append(" · ");
            sb.Append(head);
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(i == list.Count - 1 ? " Y " : ", ");
                sb.Append(ClassNames[(int)list[i]]);
            }

            return 1;
        }
    }
}
