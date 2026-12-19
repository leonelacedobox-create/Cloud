using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Progression.Unlocks
{
    /// <summary>
    /// Autorizaciones concedidas. La evaluación (<see cref="Sweep"/>) es determinista y la
    /// ejecutan el subsistema de autorizaciones cada segundo y las órdenes que dependen de
    /// una autorización antes de validarse.
    /// </summary>
    public sealed class UnlockState : ISaveParticipant, IStateHashContributor, IUnlockQuery
    {
        public const string Callsign = "ALTO MANDO";

        private readonly SortedSet<string> _granted = new SortedSet<string>(StringComparer.Ordinal);

        public UnlockState(DefinitionTable<UnlockDefinition> definitions)
        {
            Definitions = Guard.NotNull(definitions, nameof(definitions));
        }

        public DefinitionTable<UnlockDefinition> Definitions { get; }

        public int GrantedCount => _granted.Count;

        public IEnumerable<string> Granted => _granted;

        public bool IsUnlocked(string unlockId) => unlockId == null || _granted.Contains(unlockId);

        /// <summary>Concede sin condiciones ni partes (autorizaciones iniciales, doctrina).</summary>
        public bool GrantSilently(string unlockId)
        {
            if (!Definitions.Contains(unlockId)) throw new KeyNotFoundException("Autorización no catalogada: " + unlockId);
            return _granted.Add(unlockId);
        }

        public bool ConditionsMet(UnlockDefinition def, SimulationContext context)
        {
            for (int i = 0; i < def.Conditions.Count; i++)
            {
                if (Progress(def.Conditions[i], context) < 1) return false;
            }

            return true;
        }

        /// <summary>Avance hacia una condición en [0, 1] (para la UI).</summary>
        public double Progress(Condition c, SimulationContext context)
        {
            double value;
            switch (c.Kind)
            {
                case ConditionKind.Amount:
                case ConditionKind.Received:
                {
                    EconomyState eco = context.Services.Get<EconomyState>();
                    ItemId item;
                    if (!eco.Catalog.TryGet(c.Key, out item)) return 0;
                    value = c.Kind == ConditionKind.Amount ? eco.Base.Get(item) : eco.Base.LifetimeIn(item);
                    break;
                }

                case ConditionKind.Counter:
                    value = context.Counters.Get(c.Key);
                    break;
                case ConditionKind.Day:
                    value = context.Clock.CurrentTime.Day;
                    break;
                case ConditionKind.UpgradeLevel:
                {
                    UpgradeState upgrades;
                    value = context.Services.TryGet(out upgrades) ? upgrades.GetLevel(c.Key) : 0;
                    break;
                }

                default:
                    value = IsUnlocked(c.Key) ? 1 : 0;
                    break;
            }

            if (c.AtLeast <= 0) return 1;
            return Math.Min(1, Math.Max(0, value / c.AtLeast));
        }

        /// <summary>Evalúa todas las autorizaciones pendientes y concede las cumplidas. Devuelve cuántas.</summary>
        public int Sweep(SimulationContext context)
        {
            int granted = 0;
            bool changed = true;
            // Varias pasadas: una concesión puede satisfacer la condición de otra.
            while (changed)
            {
                changed = false;
                for (int i = 0; i < Definitions.Count; i++)
                {
                    UnlockDefinition def = Definitions[i];
                    if (_granted.Contains(def.Id) || !ConditionsMet(def, context)) continue;
                    _granted.Add(def.Id);
                    granted++;
                    changed = true;
                    context.Counters.Increment("prog.unlocks");
                    if (!string.IsNullOrEmpty(def.Message))
                    {
                        context.Log.Priority(LogChannel.Command, Callsign, "AUTORIZACIÓN CONCEDIDA: " + def.Name + ". " + def.Message);
                    }

                    context.Events.Publish(new UnlockGranted(def.Id, def.Name, def.Kind.ToString()));
                }
            }

            return granted;
        }

        public string SaveKey => "prog.unlocks";

        public JsonObject CaptureState()
        {
            var list = new JsonArray();
            foreach (string id in _granted) list.Add(id);
            return new JsonObject().Set("granted", list);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _granted.Clear();
            foreach (JsonValue v in state.GetArray("granted").Items)
            {
                string id = v.AsString();
                if (Definitions.Contains(id)) _granted.Add(id);
                else context.Warn("AUTORIZACIÓN RETIRADA DEL CATÁLOGO: " + id);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_granted.Count);
            foreach (string id in _granted) hasher.Add(id);
        }
    }

    /// <summary>Subsistema que evalúa autorizaciones una vez por segundo de simulación.</summary>
    public sealed class UnlockSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.unlocks";

        private UnlockState _state;

        public override string Id => SystemId;

        public override string DisplayName => "AUTORIZACIONES DEL ALTO MANDO";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => -10;

        protected override string Callsign => UnlockState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<UnlockState>();
            for (int i = 0; i < _state.Definitions.Count; i++)
            {
                if (_state.Definitions[i].Conditions.Count == 0) _state.GrantSilently(_state.Definitions[i].Id);
            }
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond == 0)
            {
                _state.Sweep(Context);
            }
        }
    }
}
