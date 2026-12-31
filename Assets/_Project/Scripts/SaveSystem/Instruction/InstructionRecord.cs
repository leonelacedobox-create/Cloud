using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;
using Retaguardia.Data.Definitions;

namespace Retaguardia.SaveSystem.Instruction
{
    /// <summary>Estado de un paso en el registro de la instrucción.</summary>
    public enum InstructionStepState
    {
        Pending = 0,

        /// <summary>Objetivos cumplidos.</summary>
        Done = 1,

        /// <summary>Omitido por el mando.</summary>
        Skipped = 2,
    }

    /// <summary>
    /// Avance de la instrucción inicial (0.0.76): qué pasos están cumplidos u omitidos, cuándo, y si el mando dio la
    /// instrucción por terminada. Es del puesto de mando, no de la campaña: viaja aparte (<see cref="InstructionService"/>)
    /// y nunca entra en la partida guardada ni en la huella.
    /// </summary>
    public sealed class InstructionRecord
    {
        public const int Schema = 1;

        private readonly Dictionary<string, InstructionStepState> _states = new Dictionary<string, InstructionStepState>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _at = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();

        /// <summary>El mando terminó la instrucción antes de cumplirla.</summary>
        public bool Closed { get; private set; }

        /// <summary>Hay cambios sin archivar.</summary>
        public bool Dirty { get; private set; }

        /// <summary>Sube con cada cambio.</summary>
        public int Revision { get; private set; }

        /// <summary>Pasos anotados (cumplidos u omitidos), en el orden en que se anotaron.</summary>
        public IReadOnlyList<string> Marked => _order;

        public InstructionStepState StateOf(string stepId) =>
            stepId != null && _states.TryGetValue(stepId, out InstructionStepState s) ? s : InstructionStepState.Pending;

        /// <summary>Segundo de campaña en que se anotó el paso; −1 si sigue pendiente.</summary>
        public long At(string stepId) => stepId != null && _at.TryGetValue(stepId, out long t) ? t : -1;

        public int Count(InstructionStepState state)
        {
            int n = 0;
            foreach (InstructionStepState s in _states.Values)
            {
                if (s == state) n++;
            }

            return n;
        }

        /// <summary>Anota un paso como cumplido u omitido. Devuelve falso si ya lo estaba.</summary>
        public bool Mark(string stepId, InstructionStepState state, long campaignSeconds)
        {
            if (string.IsNullOrEmpty(stepId) || state == InstructionStepState.Pending) return false;
            if (_states.ContainsKey(stepId)) return false;
            _states[stepId] = state;
            _at[stepId] = Math.Max(0, campaignSeconds);
            _order.Add(stepId);
            Touch();
            return true;
        }

        public void Close()
        {
            if (Closed) return;
            Closed = true;
            Touch();
        }

        /// <summary>Instrucción desde el principio: sin pasos anotados y sin terminar.</summary>
        public void Reset()
        {
            if (_states.Count == 0 && !Closed) return;
            _states.Clear();
            _at.Clear();
            _order.Clear();
            Closed = false;
            Touch();
        }

        public void MarkSaved() => Dirty = false;

        public JsonObject Capture()
        {
            var steps = new JsonArray();
            foreach (string id in _order)
            {
                steps.Add(new JsonObject()
                    .Set("id", id)
                    .Set("state", _states[id] == InstructionStepState.Done ? "Done" : "Skipped")
                    .Set("at", _at[id]));
            }

            return new JsonObject().Set("schema", Schema).Set("closed", Closed).Set("steps", steps);
        }

        /// <summary>
        /// Repone el avance archivado. Devuelve un aviso por cada anotación que no se admite: paso retirado del catálogo,
        /// estado desconocido o paso repetido. Sin catálogo se admite todo paso.
        /// </summary>
        public List<string> Restore(JsonObject doc, InstructionCatalog catalog)
        {
            var warnings = new List<string>();
            _states.Clear();
            _at.Clear();
            _order.Clear();
            Closed = false;
            if (doc != null)
            {
                Closed = doc.GetBool("closed", false);
                JsonArray steps = doc.TryGet("steps", out JsonValue v) && v.Type == JsonType.Array ? v.AsArray() : null;
                for (int i = 0; steps != null && i < steps.Count; i++)
                {
                    if (steps[i].Type != JsonType.Object)
                    {
                        warnings.Add("ANOTACIÓN " + (i + 1) + " ILEGIBLE; DESCARTADA.");
                        continue;
                    }

                    JsonObject o = steps[i].AsObject();
                    string id = o.GetString("id", string.Empty);
                    string state = o.GetString("state", string.Empty);
                    if (catalog != null && !catalog.IsEmpty && !catalog.TryGet(id, out InstructionDefinition _))
                    {
                        warnings.Add("PASO RETIRADO " + id + " DESCARTADO.");
                        continue;
                    }

                    InstructionStepState s = state == "Done" ? InstructionStepState.Done : state == "Skipped" ? InstructionStepState.Skipped : InstructionStepState.Pending;
                    if (s == InstructionStepState.Pending)
                    {
                        warnings.Add("PASO " + id + ": ESTADO '" + state + "' DESCONOCIDO; QUEDA PENDIENTE.");
                        continue;
                    }

                    if (_states.ContainsKey(id))
                    {
                        warnings.Add("PASO " + id + " REPETIDO; SE QUEDA LA PRIMERA ANOTACIÓN.");
                        continue;
                    }

                    _states[id] = s;
                    _at[id] = Math.Max(0, o.GetLong("at", 0));
                    _order.Add(id);
                }
            }

            Revision++;
            Dirty = false;
            return warnings;
        }

        private void Touch()
        {
            Dirty = true;
            Revision++;
        }
    }
}
