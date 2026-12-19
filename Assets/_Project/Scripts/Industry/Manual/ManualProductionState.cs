using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Manual
{
    /// <summary>Estado de los puestos manuales de Base Central (uno por receta manual del catálogo).</summary>
    public sealed class ManualProductionState : ISaveParticipant, IStateHashContributor
    {
        public const int BaseQueueLimit = 10;
        public const int MaxQueueLimit = 999;

        private readonly List<ManualStation> _stations = new List<ManualStation>();
        private readonly Dictionary<string, ManualStation> _byId = new Dictionary<string, ManualStation>(StringComparer.Ordinal);

        public ManualProductionState(DefinitionTable<RecipeDefinition> recipes)
        {
            foreach (RecipeDefinition recipe in recipes)
            {
                if (recipe.Station != RecipeStation.Manual) continue;
                var station = new ManualStation(recipe);
                _stations.Add(station);
                _byId.Add(recipe.Id, station);
            }
        }

        public IReadOnlyList<ManualStation> Stations => _stations;

        public bool TryGet(string recipeId, out ManualStation station)
        {
            station = null;
            return recipeId != null && _byId.TryGetValue(recipeId, out station);
        }

        /// <summary>Ciclos que admite la cola de cada puesto (incluido el que está en curso).</summary>
        public static int QueueLimit(ModifierRegistry modifiers)
        {
            double limit = modifiers != null ? modifiers.Apply(StatKeys.ManualQueue, BaseQueueLimit) : BaseQueueLimit;
            return (int)Math.Max(1, Math.Min(MaxQueueLimit, Math.Floor(limit + 1e-9)));
        }

        public string SaveKey => "ind.manual";

        public JsonObject CaptureState()
        {
            var stations = new JsonObject();
            foreach (ManualStation s in _stations)
            {
                if (s.Queued == 0 && !s.Running && s.CyclesCompleted == 0) continue;
                var output = new JsonArray();
                for (int i = 0; i < s.BatchOutput.Length; i++) output.Add(s.BatchOutput[i]);
                var o = new JsonObject();
                o.Set("queued", s.Queued);
                o.Set("running", s.Running);
                o.Set("progress", s.ProgressSeconds);
                o.Set("cycles", s.CyclesCompleted);
                o.Set("batch", s.BatchCycles);
                o.Set("batchOutput", output);
                stations.Set(s.Id, o);
            }

            var root = new JsonObject();
            root.Set("stations", stations);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            foreach (ManualStation s in _stations)
            {
                s.Queued = 0;
                s.Running = false;
                s.ProgressSeconds = 0;
                s.CyclesCompleted = 0;
                s.BatchCycles = 0;
                s.Block = BlockReason.None;
                s.BlockKey = string.Empty;
                Array.Clear(s.BatchOutput, 0, s.BatchOutput.Length);
            }

            JsonObject stations = state.GetObject("stations");
            foreach (string key in stations.Keys)
            {
                ManualStation s;
                if (!_byId.TryGetValue(key, out s))
                {
                    context.Warn("PUESTO MANUAL RETIRADO DEL CATÁLOGO: " + key + ". COLA DESCARTADA");
                    continue;
                }

                JsonObject o = stations.GetObject(key);
                s.Queued = Math.Max(0, Math.Min(MaxQueueLimit, o.GetInt("queued", 0)));
                s.Running = o.GetBool("running", false);
                s.ProgressSeconds = Math.Max(0, Math.Min(s.Recipe.Seconds, o.GetDouble("progress", 0)));
                s.CyclesCompleted = Math.Max(0, o.GetLong("cycles", 0));
                s.BatchCycles = Math.Max(0, o.GetInt("batch", 0));
                JsonArray output = o.GetArray("batchOutput", true);
                for (int i = 0; i < s.BatchOutput.Length && i < output.Count; i++) s.BatchOutput[i] = Math.Max(0, output[i].AsDouble());
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            foreach (ManualStation s in _stations)
            {
                hasher.Add(s.Id).Add(s.Queued).Add(s.Running).Add(s.ProgressSeconds).Add(s.CyclesCompleted).Add(s.BatchCycles);
            }
        }
    }
}
