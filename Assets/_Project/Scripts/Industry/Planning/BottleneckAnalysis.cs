using System;
using System.Collections.Generic;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Industry.Planning
{
    /// <summary>Artículo que detiene puestos: por falta (material) o por exceso (sin hueco).</summary>
    public struct Bottleneck
    {
        public ItemId Item;

        /// <summary>true: falta material; false: no hay hueco para la salida.</summary>
        public bool Shortage;

        /// <summary>Puestos y líneas detenidos por este artículo.</summary>
        public int Stations;

        /// <summary>Cantidad que falta para arrancar todos esos puestos (0 si es por espacio).</summary>
        public double Missing;
    }

    /// <summary>
    /// Diagnóstico básico de cuellos de botella (0.0.10): agrega los puestos manuales y (0.0.11)
    /// las líneas automáticas detenidos por artículo. Ordena por puestos afectados y, a igualdad, por escalón más bajo (la causa
    /// raíz suele estar aguas arriba). El diagnóstico completo llega en la fase 2.
    /// </summary>
    public static class BottleneckAnalysis
    {
        public static void Analyze(ManualProductionState manual, Stockpile stock, RecipeGraph graph, List<Bottleneck> results)
        {
            Analyze(manual, null, stock, graph, results);
        }

        public static void Analyze(ManualProductionState manual, LineState lines, Stockpile stock, RecipeGraph graph, List<Bottleneck> results)
        {
            results.Clear();
            if (lines != null)
            {
                IReadOnlyList<ProductionLine> list = lines.Lines;
                for (int l = 0; l < list.Count; l++)
                {
                    ProductionLine line = list[l];
                    if (line.Status == LineStatus.Starved)
                    {
                        ItemBundle inputs = line.Recipe.Inputs;
                        for (int i = 0; i < inputs.Count; i++)
                        {
                            double missing = inputs[i].Amount - stock.Get(inputs[i].Item);
                            if (missing > 1e-9) Add(results, inputs[i].Item, true, missing);
                        }
                    }
                    else if (line.Status == LineStatus.OutputBlocked)
                    {
                        Add(results, line.Recipe.Outputs[0].Item, false, 0);
                    }
                }
            }


            IReadOnlyList<ManualStation> stations = manual.Stations;
            for (int s = 0; s < stations.Count; s++)
            {
                ManualStation st = stations[s];
                if (st.Status != StationStatus.Blocked) continue;
                if (st.Block == BlockReason.MissingInputs)
                {
                    ItemBundle inputs = st.Recipe.Inputs;
                    for (int i = 0; i < inputs.Count; i++)
                    {
                        double missing = inputs[i].Amount - stock.Get(inputs[i].Item);
                        if (missing > 1e-9) Add(results, inputs[i].Item, true, missing);
                    }
                }
                else if (st.Block == BlockReason.StorageFull)
                {
                    Add(results, st.Recipe.Outputs[0].Item, false, 0);
                }
            }

            if (results.Count > 1) Sort(results, graph);
        }

        // 0.0.94: la comparación es siempre la misma y lee el grafo de este hilo; así ordenar no crea una clausura en
        // cada llamada (el tablero analiza en cada refresco), y con uno o ningún artículo ni siquiera se ordena.
        [ThreadStatic] private static RecipeGraph _sortGraph;

        private static readonly Comparison<Bottleneck> ByStations = (a, b) =>
        {
            RecipeGraph graph = _sortGraph;
            if (a.Stations != b.Stations) return b.Stations.CompareTo(a.Stations);
            int ta = graph != null ? graph.TierOf(a.Item) : 0, tb = graph != null ? graph.TierOf(b.Item) : 0;
            if (ta != tb) return ta.CompareTo(tb);
            return a.Item.Index.CompareTo(b.Item.Index);
        };

        private static void Sort(List<Bottleneck> results, RecipeGraph graph)
        {
            RecipeGraph previous = _sortGraph;
            _sortGraph = graph;
            try
            {
                results.Sort(ByStations);
            }
            finally
            {
                _sortGraph = previous;
            }
        }

        private static void Add(List<Bottleneck> results, ItemId item, bool shortage, double missing)
        {
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i].Item.Index == item.Index && results[i].Shortage == shortage)
                {
                    Bottleneck b = results[i];
                    b.Stations++;
                    b.Missing += missing;
                    results[i] = b;
                    return;
                }
            }

            results.Add(new Bottleneck { Item = item, Shortage = shortage, Stations = 1, Missing = missing });
        }
    }
}
