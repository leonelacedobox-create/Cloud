using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Industry.Recycling
{
    /// <summary>
    /// Programa de recuperación de vainas (0.0.18): reloj de remesas del frente, orden de
    /// aceptación y balance acumulado. Las cifras de la siguiente remesa se derivan del catálogo,
    /// del número de remesas recibidas y de las obras de enlace; no se guardan.
    /// </summary>
    public sealed class RecyclingState : ISaveParticipant, IStateHashContributor
    {
        /// <summary>Autorización del Alto Mando que abre el programa.</summary>
        public const string Unlock = "unl.recycling";

        /// <summary>Intervalo entre remesas (8 h de campaña).</summary>
        public const double RemesaIntervalSeconds = 480;

        /// <summary>Aumento de la recogida por remesa recibida (la intendencia del frente se organiza).</summary>
        public const double IntensityStep = 0.025;

        /// <summary>Remesas tras las que la recogida deja de crecer.</summary>
        public const int IntensityCap = 20;

        private readonly ItemId[] _spent;
        private readonly double[] _base;
        private readonly double[] _lastReceived;
        private readonly double[] _lastLost;

        public RecyclingState(GameCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var items = new List<ItemId>();
            var amounts = new List<double>();
            foreach (CaliberDefinition c in catalog.Calibers)
            {
                if (!c.HasSpent) continue;
                int at = items.FindIndex(x => x.Index == c.SpentItem.Index);
                if (at < 0)
                {
                    items.Add(c.SpentItem);
                    amounts.Add(0);
                    at = items.Count - 1;
                }

                amounts[at] += c.Remesa;
            }

            _spent = items.ToArray();
            _base = amounts.ToArray();
            _lastReceived = new double[_spent.Length];
            _lastLost = new double[_spent.Length];
            Accepting = true;
        }

        /// <summary>Tipos de vaina servida que llegan en remesa, en orden de calibre.</summary>
        public int SpentCount => _spent.Length;

        public ItemId SpentItem(int index) => _spent[index];

        /// <summary>Vainas de un tipo por remesa antes de intensidad y obras.</summary>
        public double BaseAmount(int index) => _base[index];

        public double LastReceived(int index) => _lastReceived[index];

        public double LastLost(int index) => _lastLost[index];

        /// <summary>Base Central acepta remesas; si no, el frente las retiene (y las pierde).</summary>
        public bool Accepting { get; internal set; }

        /// <summary>Segundos acumulados hacia la siguiente remesa.</summary>
        public double RemesaSeconds { get; internal set; }

        /// <summary>Remesas recibidas.</summary>
        public int Remesas { get; internal set; }

        /// <summary>Remesas retenidas en el frente por orden de Base Central.</summary>
        public int Withheld { get; internal set; }

        /// <summary>Vainas servidas que entraron en almacén (remesas y rechazos de banco).</summary>
        public double Received { get; internal set; }

        /// <summary>Vainas servidas perdidas por falta de espacio.</summary>
        public double Lost { get; internal set; }

        /// <summary>Segundos hasta la siguiente remesa.</summary>
        public double NextRemesaIn => Math.Max(0, RemesaIntervalSeconds - RemesaSeconds);

        /// <summary>Factor de recogida por madurez de la intendencia del frente (1 → 1.5).</summary>
        public double Intensity => IntensityOf(Remesas);

        public static double IntensityOf(int remesas) => 1 + IntensityStep * Math.Min(IntensityCap, Math.Max(0, remesas));

        /// <summary>Vainas de un tipo en la siguiente remesa con el factor de obras dado.</summary>
        public double Planned(int index, double returnFactor) => Math.Floor(_base[index] * Intensity * Math.Max(0, returnFactor) + 1e-9);

        /// <summary>Índice del tipo de vaina servida, o -1.</summary>
        public int IndexOf(ItemId item)
        {
            for (int i = 0; i < _spent.Length; i++)
            {
                if (_spent[i].Index == item.Index) return i;
            }

            return -1;
        }

        internal void Record(int index, double accepted, double lost)
        {
            _lastReceived[index] = accepted;
            _lastLost[index] = lost;
            Received += accepted;
            Lost += lost;
        }

        internal void Account(double accepted, double lost)
        {
            Received += accepted;
            Lost += lost;
        }

        public string SaveKey => "ind.recycling";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("accepting", Accepting);
            root.Set("timer", RemesaSeconds);
            root.Set("remesas", Remesas);
            root.Set("withheld", Withheld);
            root.Set("received", Received);
            root.Set("lost", Lost);
            var last = new JsonArray();
            for (int i = 0; i < _spent.Length; i++)
            {
                var o = new JsonObject();
                o.Set("index", i);
                o.Set("received", _lastReceived[i]);
                o.Set("lost", _lastLost[i]);
                last.Add(o);
            }

            root.Set("last", last);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Accepting = state.GetBool("accepting", true);
            RemesaSeconds = Math.Max(0, Math.Min(RemesaIntervalSeconds, state.GetDouble("timer", 0)));
            Remesas = Math.Max(0, state.GetInt("remesas", 0));
            Withheld = Math.Max(0, state.GetInt("withheld", 0));
            Received = Math.Max(0, state.GetDouble("received", 0));
            Lost = Math.Max(0, state.GetDouble("lost", 0));
            Array.Clear(_lastReceived, 0, _lastReceived.Length);
            Array.Clear(_lastLost, 0, _lastLost.Length);
            JsonArray last = state.GetArray("last", true);
            for (int i = 0; i < last.Count; i++)
            {
                JsonObject o = last[i].AsObject();
                int index = o.GetInt("index", -1);
                if (index < 0 || index >= _spent.Length) continue;
                _lastReceived[index] = Math.Max(0, o.GetDouble("received", 0));
                _lastLost[index] = Math.Max(0, o.GetDouble("lost", 0));
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Accepting).Add(RemesaSeconds).Add(Remesas).Add(Withheld).Add(Received).Add(Lost);
            for (int i = 0; i < _spent.Length; i++)
            {
                hasher.Add(_lastReceived[i]).Add(_lastLost[i]);
            }
        }
    }
}
