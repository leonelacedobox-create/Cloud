using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Items;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Diagnóstico automático de cuellos de botella (0.0.24). Cada ciclo de simulación anota en
    /// qué se va la capacidad de cada línea (trabajo útil o uno de sus frenos, y qué entrada
    /// falta); cada minuto de campaña lo pliega en una media móvil de una hora y el análisis
    /// (<see cref="DiagnosisEngine"/>) deduce el freno dominante de cada línea, su causa raíz
    /// aguas arriba o aguas abajo, la recomendación y la clasificación de recursos que más
    /// capacidad cuestan. La OFICINA TÉCNICA da parte por radio de un cuello de botella que se
    /// sostiene media hora y de su resolución.
    /// Se guardan las medias, los acumuladores del minuto en curso y el estado de las alertas;
    /// el análisis es derivado y se rehace al cargar.
    /// </summary>
    public sealed class DiagnosticsState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "OFICINA TÉCNICA";

        /// <summary>Minutos de campaña que cubre la media móvil.</summary>
        public const int WindowMinutes = 60;

        /// <summary>Fracción mínima de capacidad para considerar un freno.</summary>
        public const double MinShare = 0.05;

        /// <summary>Freno de una línea proveedora que se toma como causa (por debajo, se juzga capacidad).</summary>
        public const double SupplierShare = 0.15;

        /// <summary>Fracción de capacidad perdida que convierte un freno en aviso.</summary>
        public const double WarningShare = 0.10;

        /// <summary>Fracción de capacidad perdida que convierte un freno en crítico.</summary>
        public const double CriticalShare = 0.35;

        /// <summary>Líneas equivalentes perdidas para nombrar un cuello de botella principal.</summary>
        public const double PrimaryLost = 0.25;

        /// <summary>Líneas equivalentes perdidas para dar parte por radio.</summary>
        public const double AlertLost = 0.5;

        /// <summary>Minutos que debe sostenerse un cuello de botella para dar parte (y para darlo por resuelto).</summary>
        public const int AlertMinutes = 30;

        /// <summary>Por debajo de estas líneas equivalentes perdidas, el cuello de botella notificado se cuenta como resuelto.</summary>
        public const double ClearLost = 0.2;

        private readonly List<LineDiagnosis> _records = new List<LineDiagnosis>();
        internal readonly List<ResourceBrake> RankingList = new List<ResourceBrake>();
        internal readonly List<ResourceBrake> RankingPool = new List<ResourceBrake>();

        public IReadOnlyList<LineDiagnosis> Lines => _records;

        /// <summary>Recursos que frenan líneas, de más a menos capacidad perdida (sin topes ni paradas ordenadas).</summary>
        public IReadOnlyList<ResourceBrake> Ranking => RankingList;

        /// <summary>Cuello de botella principal: el primer recurso de la clasificación si cuesta al menos <see cref="PrimaryLost"/> líneas.</summary>
        public ResourceBrake Primary => RankingList.Count > 0 && RankingList[0].Lost + 1e-9 >= PrimaryLost ? RankingList[0] : null;

        /// <summary>Se incrementa con cada análisis: firma de refresco de los paneles.</summary>
        public long Revision { get; internal set; }

        /// <summary>Minutos de campaña plegados desde el inicio.</summary>
        public long MinutesObserved { get; internal set; }

        /// <summary>Utilización media de las líneas en servicio (sin las paradas por orden), 0–1.</summary>
        public double Utilization { get; internal set; }

        /// <summary>Líneas con freno de aviso o crítico.</summary>
        public int Braked { get; internal set; }

        /// <summary>Partes de cuello de botella emitidos.</summary>
        public int Alerts { get; internal set; }

        /// <summary>Cuellos de botella notificados y resueltos.</summary>
        public int Resolved { get; internal set; }

        /// <summary>Recomendaciones ejecutadas por orden del mando.</summary>
        public int Remedies { get; internal set; }

        /// <summary>Recurso del cuello de botella notificado por radio (−1 ninguno).</summary>
        public int ReportedKey { get; internal set; } = -1;

        /// <summary>Minutos que lleva notificado el cuello de botella vigente.</summary>
        public int ReportedMinutes { get; internal set; }

        internal int CandidateKey = -1;
        internal int CandidateMinutes;

        /// <summary>Minutos seguidos que el recurso lleva como cuello de botella principal (0 si no lo es).</summary>
        public int SustainedMinutes(ResourceBrake resource) => resource != null && resource.Key == CandidateKey ? CandidateMinutes : 0;
        internal int ClearMinutes;

        // Balance por artículo del último análisis (por hora de campaña, capacidad nominal).
        internal double[] SupplyRate = Array.Empty<double>();
        internal double[] DemandRate = Array.Empty<double>();
        internal double[] ShortRate = Array.Empty<double>();
        internal double[] ExcessRate = Array.Empty<double>();
        internal int[] Visit = Array.Empty<int>();
        internal int Stamp;

        /// <summary>Capacidad nominal por hora de las líneas en servicio que fabrican el artículo.</summary>
        public double Supply(ItemId item) => Rate(SupplyRate, item);

        /// <summary>Consumo nominal por hora de las líneas en servicio que lo usan.</summary>
        public double Demand(ItemId item) => Rate(DemandRate, item);

        /// <summary>Material por hora que les falta a las líneas frenadas por el artículo.</summary>
        public double Shortfall(ItemId item) => Rate(ShortRate, item);

        /// <summary>Producción por hora perdida por falta de hueco para el artículo.</summary>
        public double Excess(ItemId item) => Rate(ExcessRate, item);

        public LineDiagnosis Find(string lineKey)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                if (_records[i].Line.Key == lineKey) return _records[i];
            }

            return null;
        }

        /// <summary>Ficha de la línea (por referencia).</summary>
        public LineDiagnosis Of(ProductionLine line)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                if (ReferenceEquals(_records[i].Line, line)) return _records[i];
            }

            return null;
        }

        /// <summary>Recurso de la clasificación por identidad, o null.</summary>
        public ResourceBrake FindResource(int key)
        {
            for (int i = 0; i < RankingList.Count; i++)
            {
                if (RankingList[i].Key == key) return RankingList[i];
            }

            return null;
        }

        /// <summary>Da de alta las líneas construidas desde la última llamada (las fichas siguen el orden de <see cref="LineState.Lines"/>).</summary>
        internal void Sync(LineState lines)
        {
            IReadOnlyList<ProductionLine> list = lines.Lines;
            if (list.Count == _records.Count) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (i < _records.Count && ReferenceEquals(_records[i].Line, list[i])) continue;
                LineDiagnosis found = null;
                for (int k = i; k < _records.Count; k++)
                {
                    if (_records[k].Line.Key == list[i].Key)
                    {
                        found = _records[k];
                        _records.RemoveAt(k);
                        break;
                    }
                }

                if (found == null) found = new LineDiagnosis(list[i]);
                found.Line = list[i];
                _records.Insert(i, found);
            }

            if (_records.Count > list.Count) _records.RemoveRange(list.Count, _records.Count - list.Count);
        }

        /// <summary>Anota un ciclo de simulación de cada línea en los acumuladores del minuto.</summary>
        internal void Sample()
        {
            for (int i = 0; i < _records.Count; i++) Sample(_records[i]);
        }

        internal static void Sample(LineDiagnosis d)
        {
            ProductionLine line = d.Line;
            if (!ReferenceEquals(d.Recipe, line.Recipe))
            {
                Array.Clear(d.InputShares, 0, LineDiagnosis.MaxInputs);
                Array.Clear(d.AccInputs, 0, LineDiagnosis.MaxInputs);
                d.Recipe = line.Recipe;
            }

            d.AccTicks++;
            double[] acc = d.Acc;
            switch (line.Status)
            {
                case LineStatus.Running:
                case LineStatus.Partial:
                {
                    double f = line.Machines > 0 ? Math.Min(1.0, (double)line.ActiveMachines / line.Machines) : 0;
                    double heat = line.HeatFactor;
                    double wear = line.WearFactor;
                    acc[(int)LineBrake.None] += f * heat * wear;
                    acc[(int)LineBrake.Heat] += f * (1 - heat);
                    acc[(int)LineBrake.Wear] += f * heat * (1 - wear);
                    if (f < 1)
                    {
                        LineBrake limit = line.LoadLimit == LineBrake.None ? LineBrake.Material : line.LoadLimit;
                        acc[(int)limit] += 1 - f;
                        if (limit == LineBrake.Material) AddInput(d, line.LimitInput, 1 - f);
                    }

                    break;
                }

                case LineStatus.Starved:
                    acc[(int)LineBrake.Material] += 1;
                    AddInput(d, line.LimitInput, 1);
                    break;
                case LineStatus.OutputBlocked:
                    acc[(int)LineBrake.Storage] += 1;
                    break;
                case LineStatus.AtTarget:
                    acc[(int)LineBrake.Target] += 1;
                    break;
                case LineStatus.Retooling:
                    acc[(int)LineBrake.Retool] += 1;
                    break;
                case LineStatus.Off:
                    acc[(int)LineBrake.Off] += 1;
                    break;
                case LineStatus.Locked:
                    acc[(int)LineBrake.Locked] += 1;
                    break;
                case LineStatus.SafetyHold:
                    acc[(int)LineBrake.Safety] += 1;
                    break;
                case LineStatus.NoPower:
                    acc[(int)LineBrake.Power] += 1;
                    if (line.Cut != PowerCut.None) d.LastCut = line.Cut;
                    break;
                case LineStatus.Maintenance:
                    acc[(int)LineBrake.Maintenance] += 1;
                    break;
                case LineStatus.Broken:
                    acc[(int)(line.InService ? LineBrake.Repair : LineBrake.Parts)] += 1;
                    break;
                case LineStatus.Refit:
                    acc[(int)LineBrake.Refit] += 1;
                    break;
                default:
                    acc[(int)LineBrake.Material] += 1;
                    break;
            }
        }

        private static void AddInput(LineDiagnosis d, int input, double amount)
        {
            if (input >= 0 && input < LineDiagnosis.MaxInputs && input < d.Line.Recipe.Inputs.Count) d.AccInputs[input] += amount;
        }

        /// <summary>Pliega el minuto en la media móvil de cada línea.</summary>
        internal void Fold()
        {
            for (int i = 0; i < _records.Count; i++) Fold(_records[i]);
            MinutesObserved++;
        }

        internal static void Fold(LineDiagnosis d)
        {
            int ticks = d.AccTicks;
            if (ticks <= 0) return;
            double alpha = 1.0 / Math.Min(d.Minutes + 1, WindowMinutes);
            double inv = 1.0 / ticks;
            for (int c = 0; c < LineDiagnosis.BrakeCount; c++)
            {
                d.Shares[c] += alpha * (d.Acc[c] * inv - d.Shares[c]);
                d.Acc[c] = 0;
            }

            for (int k = 0; k < LineDiagnosis.MaxInputs; k++)
            {
                d.InputShares[k] += alpha * (d.AccInputs[k] * inv - d.InputShares[k]);
                d.AccInputs[k] = 0;
            }

            d.AccTicks = 0;
            d.Minutes++;
        }

        internal void EnsureItems(int count)
        {
            if (SupplyRate.Length == count) return;
            SupplyRate = new double[count];
            DemandRate = new double[count];
            ShortRate = new double[count];
            ExcessRate = new double[count];
            Visit = new int[count];
        }

        private static double Rate(double[] rates, ItemId item) => item.IsValid && item.Index < rates.Length ? rates[item.Index] : 0;

        public string SaveKey => "ind.diagnostics";

        public JsonObject CaptureState()
        {
            var records = new JsonArray();
            for (int i = 0; i < _records.Count; i++)
            {
                LineDiagnosis d = _records[i];
                records.Add(new JsonObject()
                    .Set("key", d.Line.Key)
                    .Set("recipe", d.Recipe != null ? d.Recipe.Id : string.Empty)
                    .Set("minutes", d.Minutes)
                    .Set("cut", (int)d.LastCut)
                    .Set("ticks", d.AccTicks)
                    .Set("shares", Numbers(d.Shares))
                    .Set("inputs", Numbers(d.InputShares))
                    .Set("acc", Numbers(d.Acc))
                    .Set("accInputs", Numbers(d.AccInputs)));
            }

            return new JsonObject()
                .Set("observed", MinutesObserved)
                .Set("alerts", Alerts)
                .Set("resolved", Resolved)
                .Set("remedies", Remedies)
                .Set("reported", ReportedKey)
                .Set("reportedMinutes", ReportedMinutes)
                .Set("candidate", CandidateKey)
                .Set("candidateMinutes", CandidateMinutes)
                .Set("clear", ClearMinutes)
                .Set("records", records);
        }

        /// <summary>
        /// Restaura las medias por clave de línea. Las fichas se vuelven a enlazar con las líneas
        /// restauradas al sincronizar (el sistema lo hace al terminar la carga).
        /// </summary>
        public void RestoreState(JsonObject state, RestoreContext context)
        {
            MinutesObserved = Math.Max(0, state.GetLong("observed", 0));
            Alerts = Math.Max(0, state.GetInt("alerts", 0));
            Resolved = Math.Max(0, state.GetInt("resolved", 0));
            Remedies = Math.Max(0, state.GetInt("remedies", 0));
            ReportedKey = Math.Max(-1, state.GetInt("reported", -1));
            ReportedMinutes = Math.Max(0, state.GetInt("reportedMinutes", 0));
            CandidateKey = Math.Max(-1, state.GetInt("candidate", -1));
            CandidateMinutes = Math.Max(0, state.GetInt("candidateMinutes", 0));
            ClearMinutes = Math.Max(0, state.GetInt("clear", 0));
            _pending.Clear();
            foreach (JsonValue v in state.GetArray("records", true).Items)
            {
                _pending.Add(v.AsObject());
            }

            _records.Clear();
            RankingList.Clear();
            Revision++;
        }

        private readonly List<JsonObject> _pending = new List<JsonObject>();

        /// <summary>Enlaza las fichas guardadas con las líneas restauradas (llamado al terminar la carga).</summary>
        internal void Relink(LineState lines, RestoreContext context)
        {
            _records.Clear();
            Sync(lines);
            for (int p = 0; p < _pending.Count; p++)
            {
                JsonObject o = _pending[p];
                string key = o.GetString("key", string.Empty);
                LineDiagnosis d = Find(key);
                if (d == null)
                {
                    if (context != null) context.Warn("FICHA DE DIAGNÓSTICO SIN LÍNEA: " + key);
                    continue;
                }

                d.ResetHistory();
                d.Minutes = Math.Max(0, o.GetInt("minutes", 0));
                int cut = o.GetInt("cut", 0);
                d.LastCut = cut >= (int)PowerCut.None && cut <= (int)PowerCut.Rationed ? (PowerCut)cut : PowerCut.None;
                d.AccTicks = Math.Max(0, o.GetInt("ticks", 0));
                Read(o.GetArray("shares", true), d.Shares);
                Read(o.GetArray("acc", true), d.Acc);
                // Las fracciones por entrada solo valen para la receta con la que se tomaron.
                if (o.GetString("recipe", string.Empty) == d.Line.Recipe.Id)
                {
                    Read(o.GetArray("inputs", true), d.InputShares);
                    Read(o.GetArray("accInputs", true), d.AccInputs);
                }
            }

            _pending.Clear();
        }

        internal bool HasPending => _pending.Count > 0;

        private static JsonArray Numbers(double[] values)
        {
            var a = new JsonArray();
            for (int i = 0; i < values.Length; i++) a.Add(values[i]);
            return a;
        }

        private static void Read(JsonArray a, double[] target)
        {
            for (int i = 0; i < target.Length; i++)
            {
                double v = i < a.Count ? a[i].AsDouble() : 0;
                target[i] = double.IsNaN(v) || double.IsInfinity(v) ? 0 : Math.Max(0, v);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(MinutesObserved).Add(Alerts).Add(Resolved).Add(Remedies).Add(ReportedKey).Add(ReportedMinutes)
                .Add(CandidateKey).Add(CandidateMinutes).Add(ClearMinutes).Add(_records.Count);
            for (int i = 0; i < _records.Count; i++)
            {
                LineDiagnosis d = _records[i];
                hasher.Add(d.Line.Key).Add(d.Minutes).Add((int)d.LastCut).Add(d.AccTicks);
                for (int c = 0; c < LineDiagnosis.BrakeCount; c++) hasher.Add(d.Shares[c]).Add(d.Acc[c]);
                for (int k = 0; k < LineDiagnosis.MaxInputs; k++) hasher.Add(d.InputShares[k]).Add(d.AccInputs[k]);
            }
        }
    }
}
