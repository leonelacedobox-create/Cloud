using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Prestige;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>Qué propone el cuadro de mando.</summary>
    public enum BoardRecommendationKind : byte
    {
        /// <summary>Nada que mejore los indicadores está al alcance.</summary>
        None = 0,

        /// <summary>Redactar un expediente de doctrina con sus pruebas reunidas.</summary>
        Document = 1,

        /// <summary>Adoptar el siguiente rango de una norma del árbol permanente.</summary>
        Node = 2,
    }

    /// <summary>Resultado de atender la recomendación del cuadro.</summary>
    public enum BoardResult : byte
    {
        Ok = 0,
        NotReady = 1,
        Closed = 2,
        NoRecommendation = 3,
        Stale = 4,
        Refused = 5,
    }

    /// <summary>Área doctrinal del cuadro con su índice (0 a 100).</summary>
    public sealed class BoardArea
    {
        internal BoardArea(DoctrineBoardDefinition definition, int index)
        {
            Definition = definition;
            Index = index;
        }

        public DoctrineBoardDefinition Definition { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        internal readonly List<BoardIndicator> IndicatorList = new List<BoardIndicator>();

        public IReadOnlyList<BoardIndicator> Indicators => IndicatorList;

        public double WeightSum { get; internal set; }

        /// <summary>Índice del área: nota media ponderada de sus indicadores por su ganancia permanente.</summary>
        public double Score { get; internal set; }
    }

    /// <summary>Origen de modificadores con las fuentes que tenía en el último corte.</summary>
    public sealed class BoardOrigin
    {
        internal BoardOrigin(DoctrineBoardDefinition definition, int index)
        {
            Definition = definition;
            Index = index;
        }

        public DoctrineBoardDefinition Definition { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Abbr => Definition.Abbr;

        public BoardTier Tier => Definition.Tier;

        public int Sources { get; internal set; }
    }

    /// <summary>Indicador del cuadro: ganancia total y desglose por origen en el sentido en que mejora.</summary>
    public sealed class BoardIndicator
    {
        internal BoardIndicator(DoctrineBoardDefinition definition, BoardArea area, int index, int origins)
        {
            Definition = definition;
            Area = area;
            Index = index;
            ByOriginValues = new double[origins];
        }

        public DoctrineBoardDefinition Definition { get; }

        public BoardArea Area { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        internal readonly double[] ByOriginValues;

        /// <summary>Ganancia de cada origen (en el orden de <see cref="DoctrineBoardState.Origins"/>).</summary>
        public IReadOnlyList<double> ByOrigin => ByOriginValues;

        /// <summary>Ganancia total de la magnitud en el sentido en que mejora (0.08 = 8 %; aditivos en su unidad).</summary>
        public double Total { get; internal set; }

        public double Permanent { get; internal set; }

        public double Campaign { get; internal set; }

        public double Transient { get; internal set; }

        /// <summary>Nota del indicador: ganancia permanente sobre su objetivo, de 0 a 1.</summary>
        public double Score => DoctrineBoardState.ScoreOf(Definition, Permanent);
    }

    /// <summary>Asiento diario de la serie del índice.</summary>
    public sealed class BoardDay
    {
        public int Day { get; internal set; }

        public long Minute { get; internal set; }

        public double Index { get; internal set; }

        public double Dependence { get; internal set; }

        public double[] Areas { get; internal set; }
    }

    /// <summary>Cambio anotado en un indicador, con su causa.</summary>
    public sealed class BoardChange
    {
        public long Minute { get; internal set; }

        public string Indicator { get; internal set; }

        public double Before { get; internal set; }

        public double After { get; internal set; }

        public string Text { get; internal set; }
    }

    /// <summary>Índice doctrinal al cierre de una campaña (pasa con el repliegue).</summary>
    public sealed class BoardClose
    {
        public int Campaign { get; internal set; }

        public double Index { get; internal set; }
    }

    /// <summary>
    /// Estado del Cuadro de Mando Doctrinal (0.0.68). Cada hora en punto corta los modificadores en vigor: agrupa cada
    /// fuente por el origen de prefijo más largo que la recoge y mide, por indicador, la ganancia de cada origen en el
    /// sentido en que mejora, sumada por permanencia. El índice de un área es la nota media ponderada de sus indicadores
    /// por su ganancia permanente; el índice doctrinal, la media de las áreas. La dependencia es la parte de la ganancia
    /// positiva que solo da lo transitorio. Una variación de un indicador mayor que la parte fijada de su objetivo se
    /// anota como cambio con el origen que la causó. La recomendación busca, empezando por el área más débil, el
    /// expediente con pruebas (con la mesa libre) o el rango de norma pagable que más sube su índice.
    /// </summary>
    public sealed class DoctrineBoardState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "CUADRO DE MANDO DOCTRINAL";

        public const int MaxCloses = 8;

        private readonly ModifierRegistry _modifiers;
        private readonly DoctrineState _doctrine;
        private readonly DoctrineTreeState _tree;
        private readonly PrestigeState _prestige;
        private readonly List<BoardArea> _areas = new List<BoardArea>();
        private readonly List<BoardOrigin> _origins = new List<BoardOrigin>();
        private readonly List<BoardIndicator> _indicators = new List<BoardIndicator>();
        private readonly Dictionary<string, int> _byStat = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _originOf = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<string> _sources = new List<string>();
        private readonly List<BoardDay> _series = new List<BoardDay>();
        private readonly List<BoardChange> _changes = new List<BoardChange>();
        private readonly List<BoardClose> _closes = new List<BoardClose>();
        private readonly double[] _add, _pct, _mul, _fresh, _delta;
        private readonly int[] _count;
        private readonly int _catchAll;

        public DoctrineBoardState(GameCatalog catalog, ModifierRegistry modifiers, DoctrineState doctrine, DoctrineTreeState tree, PrestigeState prestige)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            _modifiers = modifiers;
            _doctrine = doctrine;
            _tree = tree;
            _prestige = prestige;
            Configured = catalog.HasBoard && modifiers != null && doctrine != null && doctrine.Configured;
            _add = _pct = _mul = _fresh = _delta = new double[0];
            _count = new int[0];
            if (!Configured) return;
            Board = catalog.BoardDefinition;
            var areaIndex = new Dictionary<string, BoardArea>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.BoardAreas.Count; i++)
            {
                var a = new BoardArea(catalog.BoardAreas[i], i);
                _areas.Add(a);
                areaIndex[a.Id] = a;
            }

            for (int i = 0; i < catalog.BoardOrigins.Count; i++)
            {
                var o = new BoardOrigin(catalog.BoardOrigins[i], i);
                _origins.Add(o);
                if (o.Definition.Prefix.Length == 0) _catchAll = i;
            }

            for (int i = 0; i < catalog.BoardIndicators.Count; i++)
            {
                DoctrineBoardDefinition d = catalog.BoardIndicators[i];
                BoardArea area;
                if (!areaIndex.TryGetValue(d.Area, out area)) continue;
                var ind = new BoardIndicator(d, area, _indicators.Count, _origins.Count);
                _indicators.Add(ind);
                area.IndicatorList.Add(ind);
                area.WeightSum += d.Weight;
                _byStat[d.Stat] = ind.Index;
            }

            int cells = _indicators.Count * _origins.Count;
            _add = new double[cells];
            _pct = new double[cells];
            _mul = new double[cells];
            _fresh = new double[cells];
            _delta = new double[_areas.Count];
            _count = new int[_origins.Count];
        }

        public GameCatalog Catalog { get; }

        public bool Configured { get; }

        public DoctrineBoardDefinition Board { get; }

        public IReadOnlyList<BoardArea> Areas => _areas;

        public IReadOnlyList<BoardOrigin> Origins => _origins;

        public IReadOnlyList<BoardIndicator> Indicators => _indicators;

        public IReadOnlyList<BoardDay> Series => _series;

        /// <summary>Cambios anotados, el más reciente primero.</summary>
        public IReadOnlyList<BoardChange> Changes => _changes;

        public IReadOnlyList<BoardClose> Closes => _closes;

        public long Revision { get; private set; }

        /// <summary>En servicio en esta campaña (la Oficina de Doctrina se constituyó y el cuadro hizo su primer corte).</summary>
        public bool Started { get; internal set; }

        public long CutMinute { get; internal set; } = -1;

        public int LastReportDay { get; internal set; } = -1;

        /// <summary>Expedientes codificados más rangos adoptados en el último corte: si cambia, el cuadro corta en ese minuto.</summary>
        public int Measures { get; private set; } = -1;

        /// <summary>Índice doctrinal: media de las áreas, de 0 a 100.</summary>
        public double Index { get; private set; }

        /// <summary>Partes de la ganancia positiva (ponderada por objetivo) que dan lo permanente, la campaña y lo transitorio.</summary>
        public double PermanentShare { get; private set; }

        public double CampaignShare { get; private set; }

        /// <summary>Dependencia de lo transitorio: parte de la ganancia positiva que solo dan medidas de horas o días.</summary>
        public double Dependence { get; private set; }

        /// <summary>Indicadores con ganancia total negativa en el último corte.</summary>
        public int Burdened { get; private set; }

        /// <summary>Fuentes de modificadores en el último corte.</summary>
        public int SourceTotal { get; private set; }

        public BoardRecommendationKind RecommendationKind { get; internal set; }

        public string RecommendationId { get; internal set; } = string.Empty;

        /// <summary>Área que la recomendación corrige (índice en <see cref="Areas"/>; -1 sin recomendación).</summary>
        public int RecommendationArea { get; internal set; } = -1;

        /// <summary>Puntos que la recomendación sube el índice de su área.</summary>
        public double RecommendationGain { get; internal set; }

        /// <summary>Puntos que la recomendación sube el índice doctrinal.</summary>
        public double RecommendationOverall { get; internal set; }

        public int Adopted { get; internal set; }

        public int Reports { get; internal set; }

        public int TotalChanges { get; internal set; }

        public int DayChanges { get; internal set; }

        public string LastReport { get; internal set; } = string.Empty;

        public int Campaign => _prestige != null && _prestige.Configured ? _prestige.Campaign : 1;

        /// <summary>El cuadro sirve a la Oficina de Doctrina: en servicio cuando está abierta y constituida.</summary>
        public bool Open => Configured && _doctrine.Open && _doctrine.Constituted;

        public DoctrineState Doctrine => _doctrine;

        public DoctrineTreeState Tree => _tree;

        /// <summary>Medidas doctrinales en vigor: expedientes codificados en esta campaña más rangos adoptados del árbol.</summary>
        public int MeasureCount() => _doctrine.CodifiedCount() + _tree.RanksAdopted();

        public void Touch() => Revision++;

        public BoardArea FindArea(string id)
        {
            for (int i = 0; i < _areas.Count; i++)
            {
                if (_areas[i].Id == id) return _areas[i];
            }

            return null;
        }

        public BoardIndicator FindIndicator(string idOrStat)
        {
            int k;
            if (idOrStat != null && _byStat.TryGetValue(idOrStat, out k)) return _indicators[k];
            for (int i = 0; i < _indicators.Count; i++)
            {
                if (_indicators[i].Id == idOrStat) return _indicators[i];
            }

            return null;
        }

        public BoardOrigin FindOrigin(string id)
        {
            for (int i = 0; i < _origins.Count; i++)
            {
                if (_origins[i].Id == id) return _origins[i];
            }

            return null;
        }

        /// <summary>Origen de una fuente de modificadores: el de prefijo más largo que la recoge; si ninguno, el de prefijo vacío.</summary>
        public BoardOrigin OriginOf(string sourceId) => Configured ? _origins[OriginIndex(sourceId)] : null;

        private int OriginIndex(string sourceId)
        {
            int o;
            if (_originOf.TryGetValue(sourceId, out o)) return o;
            o = _catchAll;
            int best = -1;
            for (int i = 0; i < _origins.Count; i++)
            {
                string p = _origins[i].Definition.Prefix;
                if (p.Length > best && p.Length > 0 && sourceId.StartsWith(p, StringComparison.Ordinal))
                {
                    best = p.Length;
                    o = i;
                }
            }

            _originOf[sourceId] = o;
            return o;
        }

        /// <summary>El área de menor índice (la primera del catálogo a igualdad).</summary>
        public BoardArea Weakest()
        {
            BoardArea w = null;
            for (int i = 0; i < _areas.Count; i++)
            {
                if (w == null || _areas[i].Score < w.Score - 1e-9) w = _areas[i];
            }

            return w;
        }

        public static double ScoreOf(DoctrineBoardDefinition d, double permanent)
        {
            if (d.Target <= 0) return 0;
            return Math.Max(0, Math.Min(1, permanent / d.Target));
        }

        // ---------------------------------------------------------------- Corte

        /// <summary>
        /// Corta los modificadores en vigor. Con <paramref name="record"/>, cada indicador que varía más de la parte fijada
        /// de su objetivo deja un cambio con su causa. Devuelve los cambios anotados.
        /// </summary>
        public int Cut(long now, bool record)
        {
            if (!Configured) return 0;
            _modifiers.CopySourcesTo(_sources);
            Array.Clear(_add, 0, _add.Length);
            Array.Clear(_pct, 0, _pct.Length);
            for (int i = 0; i < _mul.Length; i++) _mul[i] = 1;
            Array.Clear(_count, 0, _count.Length);
            int origins = _origins.Count;
            for (int s = 0; s < _sources.Count; s++)
            {
                int o = OriginIndex(_sources[s]);
                _count[o]++;
                IReadOnlyList<StatModifier> mods = _modifiers.GetSource(_sources[s]);
                for (int j = 0; mods != null && j < mods.Count; j++)
                {
                    StatModifier m = mods[j];
                    int k;
                    if (!_byStat.TryGetValue(m.Stat, out k)) continue;
                    int at = k * origins + o;
                    switch (m.Kind)
                    {
                        case ModifierKind.Add:
                            _add[at] += m.Value;
                            break;
                        case ModifierKind.Percent:
                            _pct[at] += m.Value;
                            break;
                        default:
                            _mul[at] *= m.Value;
                            break;
                    }
                }
            }

            int changes = 0;
            for (int k = 0; k < _indicators.Count; k++)
            {
                BoardIndicator ind = _indicators[k];
                DoctrineBoardDefinition d = ind.Definition;
                bool higher = d.Better == BoardBetter.Higher;
                for (int o = 0; o < origins; o++)
                {
                    int at = k * origins + o;
                    double g;
                    if (d.Scale == BoardScale.Additive) g = higher ? _add[at] : -_add[at];
                    else
                    {
                        double f = (1 + _pct[at]) * _mul[at];
                        g = higher ? f - 1 : 1 - f;
                    }

                    _fresh[at] = g;
                }

                double total;
                if (d.Scale == BoardScale.Additive) total = higher ? _modifiers.AdditiveOf(d.Stat) : -_modifiers.AdditiveOf(d.Stat);
                else total = higher ? _modifiers.Factor(d.Stat) - 1 : 1 - _modifiers.Factor(d.Stat);
                if (record && Started && Math.Abs(total - ind.Total) >= Board.ChangeShare * d.Target - 1e-12)
                {
                    Record(now, ind, total, k * origins);
                    changes++;
                }

                for (int o = 0; o < origins; o++) ind.ByOriginValues[o] = _fresh[k * origins + o];
                ind.Total = total;
            }

            for (int o = 0; o < origins; o++) _origins[o].Sources = _count[o];
            SourceTotal = _sources.Count;
            CutMinute = now;
            Measures = MeasureCount();
            Summarize();
            Touch();
            return changes;
        }

        private void Record(long now, BoardIndicator ind, double total, int offset)
        {
            int first = -1, second = -1;
            double a = 0, b = 0;
            for (int o = 0; o < _origins.Count; o++)
            {
                double dlt = Math.Abs(_fresh[offset + o] - ind.ByOriginValues[o]);
                if (dlt <= 1e-12) continue;
                if (dlt > a)
                {
                    second = first;
                    b = a;
                    first = o;
                    a = dlt;
                }
                else if (dlt > b)
                {
                    second = o;
                    b = dlt;
                }
            }

            DoctrineBoardDefinition d = ind.Definition;
            var sb = new StringBuilder(120);
            sb.Append(ind.Name).Append(' ').Append(Gain(d, ind.Total)).Append(" → ").Append(Gain(d, total)).Append(": ");
            if (first < 0) sb.Append("SIN ORIGEN ATRIBUIBLE");
            else
            {
                sb.Append(_origins[first].Definition.Name).Append(' ').Append(Gain(d, _fresh[offset + first] - ind.ByOriginValues[first]));
                if (second >= 0 && b >= Board.ChangeShare * d.Target * 0.5)
                {
                    sb.Append(", ").Append(_origins[second].Definition.Name).Append(' ').Append(Gain(d, _fresh[offset + second] - ind.ByOriginValues[second]));
                }
            }

            _changes.Insert(0, new BoardChange { Minute = now, Indicator = ind.Id, Before = ind.Total, After = total, Text = sb.ToString() });
            while (_changes.Count > Board.Changes) _changes.RemoveAt(_changes.Count - 1);
            TotalChanges++;
            DayChanges++;
        }

        /// <summary>Recalcula tiers, notas de área, índice, partes y lastre desde el desglose por origen.</summary>
        private void Summarize()
        {
            double perm = 0, camp = 0, trans = 0;
            int burdened = 0;
            for (int k = 0; k < _indicators.Count; k++)
            {
                BoardIndicator ind = _indicators[k];
                double p = 0, c = 0, t = 0;
                for (int o = 0; o < _origins.Count; o++)
                {
                    double g = ind.ByOriginValues[o];
                    switch (_origins[o].Tier)
                    {
                        case BoardTier.Permanent:
                            p += g;
                            break;
                        case BoardTier.Campaign:
                            c += g;
                            break;
                        default:
                            t += g;
                            break;
                    }
                }

                ind.Permanent = p;
                ind.Campaign = c;
                ind.Transient = t;
                if (ind.Total < -1e-9) burdened++;
                double w = ind.Definition.Weight / ind.Definition.Target;
                perm += w * Math.Max(0, p);
                camp += w * Math.Max(0, c);
                trans += w * Math.Max(0, t);
            }

            double sum = 0;
            for (int a = 0; a < _areas.Count; a++)
            {
                BoardArea area = _areas[a];
                double s = 0;
                for (int i = 0; i < area.IndicatorList.Count; i++) s += area.IndicatorList[i].Definition.Weight * area.IndicatorList[i].Score;
                area.Score = area.WeightSum > 0 ? 100 * s / area.WeightSum : 0;
                sum += area.Score;
            }

            Index = _areas.Count > 0 ? sum / _areas.Count : 0;
            double all = perm + camp + trans;
            PermanentShare = all > 1e-12 ? perm / all : 0;
            CampaignShare = all > 1e-12 ? camp / all : 0;
            Dependence = all > 1e-12 ? trans / all : 0;
            Burdened = burdened;
        }

        // ---------------------------------------------------------------- Recomendación

        /// <summary>
        /// Recalcula la recomendación: por orden de áreas de menor a mayor índice, la medida al alcance que más sube el
        /// índice del área (a igualdad, la que más sube el índice doctrinal; después, expedientes antes que normas y el
        /// orden del catálogo). Expedientes: con la mesa de redacción libre, los que tienen sus pruebas reunidas o están
        /// suspendidos. Normas: el siguiente rango con sus requisitos y el archivo para pagarlo.
        /// </summary>
        public void Recommend()
        {
            BoardRecommendationKind kind = BoardRecommendationKind.None;
            string id = string.Empty;
            int areaAt = -1;
            double gain = 0, overall = 0;
            if (Open)
            {
                bool[] done = _areaDone ?? (_areaDone = new bool[_areas.Count]);
                Array.Clear(done, 0, done.Length);
                for (int pass = 0; pass < _areas.Count && kind == BoardRecommendationKind.None; pass++)
                {
                    int a = -1;
                    for (int i = 0; i < _areas.Count; i++)
                    {
                        if (done[i]) continue;
                        if (a < 0 || _areas[i].Score < _areas[a].Score - 1e-9) a = i;
                    }

                    done[a] = true;
                    if (_doctrine.Drafting == null)
                    {
                        for (int i = 0; i < _doctrine.Documents.Count; i++)
                        {
                            DoctrineDocument doc = _doctrine.Documents[i];
                            DoctrineStatus st = _doctrine.StatusOf(doc);
                            if (st != DoctrineStatus.Available && st != DoctrineStatus.Suspended) continue;
                            double all;
                            double g = Evaluate(doc.Definition.Effects, a, out all);
                            if (!Better(g, all, gain, overall, kind != BoardRecommendationKind.None)) continue;
                            kind = BoardRecommendationKind.Document;
                            id = doc.Id;
                            areaAt = a;
                            gain = g;
                            overall = all;
                        }
                    }

                    if (_tree != null && _tree.Configured && _tree.Open)
                    {
                        for (int i = 0; i < _tree.Nodes.Count; i++)
                        {
                            DoctrineTreeNode n = _tree.Nodes[i];
                            if (n.Maxed || _tree.Held + 1e-9 < n.NextCost || !_tree.RequirementsMet(n)) continue;
                            double all;
                            double g = Evaluate(n.Definition.Effects, a, out all);
                            if (!Better(g, all, gain, overall, kind != BoardRecommendationKind.None)) continue;
                            kind = BoardRecommendationKind.Node;
                            id = n.Id;
                            areaAt = a;
                            gain = g;
                            overall = all;
                        }
                    }
                }
            }

            if (kind == RecommendationKind && id == RecommendationId && areaAt == RecommendationArea && gain == RecommendationGain && overall == RecommendationOverall) return;
            RecommendationKind = kind;
            RecommendationId = id;
            RecommendationArea = areaAt;
            RecommendationGain = gain;
            RecommendationOverall = overall;
            Touch();
        }

        private bool[] _areaDone;

        private static bool Better(double g, double all, double bestGain, double bestAll, bool have)
        {
            if (g <= 1e-6) return false;
            if (!have) return true;
            if (g > bestGain + 1e-9) return true;
            return Math.Abs(g - bestGain) <= 1e-9 && all > bestAll + 1e-9;
        }

        /// <summary>Puntos que unos efectos suben el índice del área <paramref name="area"/>; en <paramref name="overall"/>, el índice doctrinal.</summary>
        public double Evaluate(IReadOnlyList<StatModifier> effects, int area, out double overall)
        {
            overall = 0;
            if (!Configured || effects == null) return 0;
            Array.Clear(_delta, 0, _delta.Length);
            for (int i = 0; i < effects.Count; i++)
            {
                StatModifier e = effects[i];
                int k;
                if (!_byStat.TryGetValue(e.Stat, out k)) continue;
                BoardIndicator ind = _indicators[k];
                double g = EffectGain(ind.Definition, e);
                if (Math.Abs(g) <= 1e-12 || ind.Area.WeightSum <= 0) continue;
                double before = ScoreOf(ind.Definition, ind.Permanent), after = ScoreOf(ind.Definition, ind.Permanent + g);
                _delta[ind.Area.Index] += 100 * ind.Definition.Weight * (after - before) / ind.Area.WeightSum;
            }

            for (int a = 0; a < _delta.Length; a++) overall += _delta[a];
            if (_delta.Length > 0) overall /= _delta.Length;
            return area >= 0 && area < _delta.Length ? _delta[area] : 0;
        }

        /// <summary>Ganancia que un modificador añade a un indicador en el sentido en que mejora.</summary>
        public static double EffectGain(DoctrineBoardDefinition d, StatModifier e)
        {
            bool higher = d.Better == BoardBetter.Higher;
            if (d.Scale == BoardScale.Additive) return e.Kind == ModifierKind.Add ? (higher ? e.Value : -e.Value) : 0;
            switch (e.Kind)
            {
                case ModifierKind.Percent: return higher ? e.Value : -e.Value;
                case ModifierKind.Add: return 0;
                default: return higher ? e.Value - 1 : 1 - e.Value;
            }
        }

        public DoctrineDocument RecommendedDocument => RecommendationKind == BoardRecommendationKind.Document ? _doctrine.Find(RecommendationId) : null;

        public DoctrineTreeNode RecommendedNode => RecommendationKind == BoardRecommendationKind.Node && _tree != null ? _tree.Find(RecommendationId) : null;

        /// <summary>"REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA" / "ADOPTAR TIRO DE PRECISIÓN R1 POR 40 EXD"; vacío sin recomendación.</summary>
        public string RecommendationTitle()
        {
            DoctrineDocument d = RecommendedDocument;
            if (d != null) return (_doctrine.StatusOf(d) == DoctrineStatus.Suspended ? "REANUDAR " : "REDACTAR ") + d.Title;
            DoctrineTreeNode n = RecommendedNode;
            if (n != null) return "ADOPTAR " + n.Name + " R" + (n.Rank + 1).ToString(CultureInfo.InvariantCulture) + " POR " + n.NextCost.ToString(CultureInfo.InvariantCulture) + " " + _tree.ItemAbbr;
            return string.Empty;
        }

        /// <summary>El mismo texto que <see cref="RecommendationTitle"/>, compuesto en <paramref name="into"/>; nada sin recomendación (0.0.94).</summary>
        public TextComposer AddRecommendationTitle(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            DoctrineDocument d = RecommendedDocument;
            if (d != null) return into.Add(_doctrine.StatusOf(d) == DoctrineStatus.Suspended ? "REANUDAR " : "REDACTAR ").Add(d.Definition.Code).Add(' ').Add(d.Definition.Name);
            DoctrineTreeNode n = RecommendedNode;
            if (n != null) return into.Add("ADOPTAR ").Add(n.Name).Add(" R").Add(n.Rank + 1).Add(" POR ").Add(n.NextCost).Add(' ').Add(_tree.ItemAbbr);
            return into;
        }

        /// <summary>Motivo: "FRENTE 32 → 41 (+9), ÍNDICE DOCTRINAL +2.3. VIGILANCIA +4 %; CODIFICACIÓN EN 26 H".</summary>
        public string RecommendationReason()
        {
            if (RecommendationKind == BoardRecommendationKind.None || RecommendationArea < 0 || RecommendationArea >= _areas.Count) return string.Empty;
            BoardArea a = _areas[RecommendationArea];
            string text = a.Name + " " + Points(a.Score) + " → " + Points(a.Score + RecommendationGain) + " (+" + Points(RecommendationGain) + "), ÍNDICE DOCTRINAL +"
                          + RecommendationOverall.ToString("0.0", CultureInfo.InvariantCulture);
            DoctrineDocument d = RecommendedDocument;
            if (d != null) return text + ". " + d.Definition.Measures + "; CODIFICACIÓN EN " + DoctrineState.Hours(_doctrine.HoursToCodify(d));
            DoctrineTreeNode n = RecommendedNode;
            if (n != null) return text + ". " + DoctrineTreeState.EffectText(n.Definition, 1) + "; EN VIGOR AL ADOPTARLA";
            return text;
        }

        /// <summary>El mismo texto que <see cref="RecommendationReason"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddRecommendationReason(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (RecommendationKind == BoardRecommendationKind.None || RecommendationArea < 0 || RecommendationArea >= _areas.Count) return into;
            BoardArea a = _areas[RecommendationArea];
            AddPoints(into.Add(a.Name).Add(' '), a.Score).Add(" → ");
            AddPoints(into, a.Score + RecommendationGain).Add(" (+");
            AddPoints(into, RecommendationGain).Add("), ÍNDICE DOCTRINAL +").Add(RecommendationOverall, "0.0");
            DoctrineDocument d = RecommendedDocument;
            if (d != null) return DoctrineState.AddHours(into.Add(". ").Add(d.Definition.Measures).Add("; CODIFICACIÓN EN "), _doctrine.HoursToCodify(d));
            DoctrineTreeNode n = RecommendedNode;
            if (n != null) return DoctrineTreeState.AddEffectText(into.Add(". "), n.Definition, 1).Add("; EN VIGOR AL ADOPTARLA");
            return into;
        }

        // ---------------------------------------------------------------- Parte diario y serie

        /// <summary>Añade el asiento del día a la serie.</summary>
        public BoardDay AddDay(long now)
        {
            var areas = new double[_areas.Count];
            for (int i = 0; i < _areas.Count; i++) areas[i] = _areas[i].Score;
            var day = new BoardDay { Day = (int)(now / 1440), Minute = now, Index = Index, Dependence = Dependence, Areas = areas };
            _series.Add(day);
            while (_series.Count > Board.SeriesDays) _series.RemoveAt(0);
            Touch();
            return day;
        }

        /// <summary>Índice del asiento anterior de la serie al último; -1 si no hay.</summary>
        public double PreviousIndex => _series.Count >= 2 ? _series[_series.Count - 2].Index : -1;

        // ---------------------------------------------------------------- Formatos

        public static string Points(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        public static string Percent(double share) => Math.Round(share * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>Ganancia con signo en la escala del indicador: "+5.0 %", "−4.0 %", "+2 PUNTOS".</summary>
        public static string Gain(DoctrineBoardDefinition d, double g)
        {
            string sign = g < -1e-12 ? "−" : "+";
            double v = Math.Abs(g);
            if (d.Scale == BoardScale.Additive)
            {
                return sign + (Math.Abs(v - Math.Round(v)) < 1e-9 ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.0", CultureInfo.InvariantCulture)) + " " + d.Unit;
            }

            return sign + (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>El mismo texto que <see cref="Points"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddPoints(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Math.Round(v), "0");
        }

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddPercent(TextComposer into, double share)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Math.Round(share * 100), "0").Add(" %");
        }

        /// <summary>El mismo texto que <see cref="Gain"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddGain(TextComposer into, DoctrineBoardDefinition d, double g)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Add(g < -1e-12 ? "−" : "+");
            double v = Math.Abs(g);
            if (d.Scale == BoardScale.Additive) return into.Add(v, Math.Abs(v - Math.Round(v)) < 1e-9 ? "0" : "0.0").Add(' ').Add(d.Unit);
            return into.Add(v * 100, "0.0").Add(" %");
        }

        /// <summary>"IND 40 · LOG 22 · FRE 51 · RET 18".</summary>
        public string AreasText()
        {
            var sb = new StringBuilder(64);
            for (int i = 0; i < _areas.Count; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append(_areas[i].Definition.Abbr).Append(' ').Append(Points(_areas[i].Score));
            }

            return sb.ToString();
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public string LegacyKey => "prog.board";

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var closes = new JsonArray();
            int start = Math.Max(0, _closes.Count - (MaxCloses - 1));
            for (int i = start; i < _closes.Count; i++) closes.Add(new JsonObject().Set("c", _closes[i].Campaign).Set("i", _closes[i].Index));
            if (Started) closes.Add(new JsonObject().Set("c", Campaign).Set("i", Index));
            return new JsonObject().Set("closes", closes);
        }

        /// <summary>Recibe los índices de cierre de las campañas anteriores; el cuadro vuelve a entrar en servicio con la oficina.</summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            _closes.Clear();
            JsonArray closes = legacy.GetArray("closes", true);
            for (int i = 0; closes != null && i < closes.Count && _closes.Count < MaxCloses; i++)
            {
                JsonObject o = closes[i].AsObject();
                _closes.Add(new BoardClose { Campaign = Math.Max(1, o.GetInt("c", 1)), Index = o.GetDouble("i", 0) });
            }

            Touch();
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "prog.board";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("cut", CutMinute).Set("day", LastReportDay).Set("adopted", Adopted).Set("reports", Reports).Set("changes", TotalChanges)
                .Set("dayChanges", DayChanges).Set("sources", SourceTotal).Set("measures", Measures).Set("report", LastReport)
                .Set("rk", (int)RecommendationKind).Set("rid", RecommendationId).Set("ra", RecommendationArea).Set("rg", RecommendationGain).Set("ro", RecommendationOverall);
            var inds = new JsonArray();
            for (int k = 0; k < _indicators.Count; k++)
            {
                BoardIndicator ind = _indicators[k];
                var g = new JsonArray();
                for (int o = 0; o < _origins.Count; o++)
                {
                    if (ind.ByOriginValues[o] != 0) g.Add(new JsonObject().Set("o", _origins[o].Id).Set("v", ind.ByOriginValues[o]));
                }

                inds.Add(new JsonObject().Set("id", ind.Id).Set("t", ind.Total).Set("g", g));
            }

            root.Set("indicators", inds);
            var origins = new JsonArray();
            for (int o = 0; o < _origins.Count; o++)
            {
                if (_origins[o].Sources > 0) origins.Add(new JsonObject().Set("id", _origins[o].Id).Set("n", _origins[o].Sources));
            }

            root.Set("origins", origins);
            var series = new JsonArray();
            for (int i = 0; i < _series.Count; i++)
            {
                BoardDay d = _series[i];
                var areas = new JsonArray();
                for (int a = 0; a < d.Areas.Length; a++) areas.Add(d.Areas[a]);
                series.Add(new JsonObject().Set("d", d.Day).Set("m", d.Minute).Set("i", d.Index).Set("dp", d.Dependence).Set("a", areas));
            }

            root.Set("series", series);
            var changes = new JsonArray();
            for (int i = 0; i < _changes.Count; i++)
            {
                BoardChange c = _changes[i];
                changes.Add(new JsonObject().Set("m", c.Minute).Set("k", c.Indicator).Set("b", c.Before).Set("a", c.After).Set("x", c.Text));
            }

            root.Set("log", changes);
            var closes = new JsonArray();
            for (int i = 0; i < _closes.Count; i++) closes.Add(new JsonObject().Set("c", _closes[i].Campaign).Set("i", _closes[i].Index));
            root.Set("closes", closes);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured) return;
            for (int k = 0; k < _indicators.Count; k++)
            {
                Array.Clear(_indicators[k].ByOriginValues, 0, _origins.Count);
                _indicators[k].Total = 0;
            }

            for (int o = 0; o < _origins.Count; o++) _origins[o].Sources = 0;
            _series.Clear();
            _changes.Clear();
            _closes.Clear();
            Started = state.GetBool("started", false);
            CutMinute = state.GetLong("cut", -1);
            LastReportDay = state.GetInt("day", -1);
            Measures = state.GetInt("measures", -1);
            Adopted = Math.Max(0, state.GetInt("adopted", 0));
            Reports = Math.Max(0, state.GetInt("reports", 0));
            TotalChanges = Math.Max(0, state.GetInt("changes", 0));
            DayChanges = Math.Max(0, state.GetInt("dayChanges", 0));
            SourceTotal = Math.Max(0, state.GetInt("sources", 0));
            LastReport = state.GetString("report", string.Empty);
            int rk = state.GetInt("rk", 0);
            RecommendationKind = rk == 1 ? BoardRecommendationKind.Document : rk == 2 ? BoardRecommendationKind.Node : BoardRecommendationKind.None;
            RecommendationId = state.GetString("rid", string.Empty);
            RecommendationArea = state.GetInt("ra", -1);
            RecommendationGain = state.GetDouble("rg", 0);
            RecommendationOverall = state.GetDouble("ro", 0);
            if (RecommendationArea >= _areas.Count) RecommendationArea = -1;
            JsonArray inds = state.GetArray("indicators", true);
            for (int i = 0; inds != null && i < inds.Count; i++)
            {
                JsonObject o = inds[i].AsObject();
                BoardIndicator ind = FindIndicator(o.GetString("id", string.Empty));
                if (ind == null)
                {
                    context?.Warn("CUADRO DE MANDO DOCTRINAL: INDICADOR RETIRADO DEL CATÁLOGO " + o.GetString("id", string.Empty) + ".");
                    continue;
                }

                ind.Total = o.GetDouble("t", 0);
                JsonArray g = o.GetArray("g", true);
                for (int j = 0; g != null && j < g.Count; j++)
                {
                    JsonObject e = g[j].AsObject();
                    BoardOrigin origin = FindOrigin(e.GetString("o", string.Empty));
                    if (origin != null) ind.ByOriginValues[origin.Index] = e.GetDouble("v", 0);
                }
            }

            JsonArray origins = state.GetArray("origins", true);
            for (int i = 0; origins != null && i < origins.Count; i++)
            {
                JsonObject o = origins[i].AsObject();
                BoardOrigin origin = FindOrigin(o.GetString("id", string.Empty));
                if (origin != null) origin.Sources = Math.Max(0, o.GetInt("n", 0));
            }

            JsonArray series = state.GetArray("series", true);
            for (int i = 0; series != null && i < series.Count && _series.Count < Board.SeriesDays; i++)
            {
                JsonObject o = series[i].AsObject();
                var areas = new double[_areas.Count];
                JsonArray a = o.GetArray("a", true);
                for (int j = 0; a != null && j < a.Count && j < areas.Length; j++) areas[j] = a[j].AsDouble();
                _series.Add(new BoardDay { Day = o.GetInt("d", 0), Minute = o.GetLong("m", 0), Index = o.GetDouble("i", 0), Dependence = o.GetDouble("dp", 0), Areas = areas });
            }

            JsonArray changes = state.GetArray("log", true);
            for (int i = 0; changes != null && i < changes.Count && _changes.Count < Board.Changes; i++)
            {
                JsonObject o = changes[i].AsObject();
                _changes.Add(new BoardChange
                {
                    Minute = o.GetLong("m", 0), Indicator = o.GetString("k", string.Empty), Before = o.GetDouble("b", 0), After = o.GetDouble("a", 0),
                    Text = o.GetString("x", string.Empty),
                });
            }

            JsonArray closes = state.GetArray("closes", true);
            for (int i = 0; closes != null && i < closes.Count && _closes.Count < MaxCloses; i++)
            {
                JsonObject o = closes[i].AsObject();
                _closes.Add(new BoardClose { Campaign = Math.Max(1, o.GetInt("c", 1)), Index = o.GetDouble("i", 0) });
            }

            Summarize();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(CutMinute).Add(LastReportDay).Add(Adopted).Add(Reports).Add(TotalChanges).Add(DayChanges).Add(SourceTotal).Add(Measures)
                .Add((int)RecommendationKind).Add(RecommendationId).Add(RecommendationArea).Add(RecommendationGain).Add(RecommendationOverall);
            for (int k = 0; k < _indicators.Count; k++)
            {
                BoardIndicator ind = _indicators[k];
                hasher.Add(ind.Total);
                for (int o = 0; o < _origins.Count; o++) hasher.Add(ind.ByOriginValues[o]);
            }

            hasher.Add(_series.Count);
            for (int i = 0; i < _series.Count; i++) hasher.Add(_series[i].Day).Add(_series[i].Index).Add(_series[i].Dependence);
            hasher.Add(_changes.Count);
            for (int i = 0; i < _changes.Count; i++) hasher.Add(_changes[i].Minute).Add(_changes[i].Indicator);
            hasher.Add(_closes.Count);
            for (int i = 0; i < _closes.Count; i++) hasher.Add(_closes[i].Campaign).Add(_closes[i].Index);
        }
    }
}
