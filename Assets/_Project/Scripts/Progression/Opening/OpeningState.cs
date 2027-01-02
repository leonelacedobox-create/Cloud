using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Determinism;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Opening
{
    /// <summary>
    /// PLAN DE APERTURA (0.0.86): entrega escalonada del sostenimiento del perímetro. Se pone en vigor solo cuando la
    /// autorización de enlace (<c>unl.routes</c>, centro de control de rutas) se concede en campaña, por sus condiciones; una concesión directa
    /// (pruebas, árbol de doctrina) o una partida anterior a 0.0.86 con el frente ya abierto no lo ponen en vigor. Mientras
    /// rige, la fase en curso aplica su apoyo como fuente <see cref="Source"/> del registro de modificadores; la última fase
    /// lo retira. Anota además el minuto de cada hito de apertura, se cumpla o no el plan.
    /// </summary>
    public sealed class OpeningState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "ALTO MANDO";

        /// <summary>Fuente del apoyo de la reserva en el registro de modificadores.</summary>
        public const string Source = "opn.support";

        public const int MaxJournal = 12;

        private readonly ModifierRegistry _modifiers;
        private readonly UnlockState _unlocks;
        private readonly long[] _reached;
        private readonly List<KeyValuePair<long, string>> _journal = new List<KeyValuePair<long, string>>();

        public OpeningState(GameCatalog catalog, ModifierRegistry modifiers, UnlockState unlocks)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            _modifiers = modifiers;
            _unlocks = unlocks;
            _reached = new long[Plan.Milestones.Count];
            for (int i = 0; i < _reached.Length; i++) _reached[i] = -1;
        }

        public GameCatalog Catalog { get; }

        public OpeningCatalog Plan => Catalog.Opening;

        public bool Configured => !Plan.IsEmpty;

        public string SaveKey => "prog.opening";

        public int Revision { get; private set; }

        /// <summary>Último minuto de campaña evaluado (-1: ninguno).</summary>
        public long Now { get; internal set; } = -1;

        /// <summary>Minuto de campaña del enlace con los sectores (-1: el plan no está en vigor).</summary>
        public long LinkedAt { get; internal set; } = -1;

        /// <summary>Índice de la fase en curso en <see cref="OpeningCatalog.Stages"/> (-1: ninguna todavía).</summary>
        public int Stage { get; internal set; } = -1;

        /// <summary>Minuto en que entró en vigor la fase en curso.</summary>
        public long StageSince { get; internal set; } = -1;

        /// <summary>Última fase de la que se dio el aviso previo (-1: ninguna).</summary>
        public int Noticed { get; internal set; } = -1;

        /// <summary>Última fase cuya espera por requisito se comunicó (-1: ninguna).</summary>
        public int Waiting { get; internal set; } = -1;

        public bool Linked => LinkedAt >= 0;

        /// <summary>La reserva sigue en el perímetro (fase en curso con apoyo).</summary>
        public bool InForce => Linked && Stage >= 0 && Stage < Plan.Stages.Count - 1;

        /// <summary>Plan concluido: responsabilidad plena de la retaguardia.</summary>
        public bool Concluded => Linked && Stage == Plan.Stages.Count - 1;

        public OpeningDefinition Current => Stage >= 0 && Stage < Plan.Stages.Count ? Plan.Stages[Stage] : null;

        public OpeningDefinition Next => Linked && Stage + 1 < Plan.Stages.Count ? Plan.Stages[Stage + 1] : null;

        public IReadOnlyList<KeyValuePair<long, string>> Journal => _journal;

        public int MilestonesReached
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _reached.Length; i++) if (_reached[i] >= 0) n++;
                return n;
            }
        }

        public void Touch() => Revision++;

        /// <summary>Minuto del hito (-1 sin alcanzar).</summary>
        public long ReachedAt(int index) => index >= 0 && index < _reached.Length ? _reached[index] : -1;

        public long ReachedAt(string id)
        {
            for (int i = 0; i < Plan.Milestones.Count; i++) if (Plan.Milestones[i].Id == id) return _reached[i];
            return -1;
        }

        /// <summary>Minuto de campaña en que la fase puede entrar en vigor (-1 sin enlace).</summary>
        public long DueAt(OpeningDefinition stage) => Linked && stage != null ? LinkedAt + stage.After : -1;

        /// <summary>
        /// Fracción del apoyo del catálogo que la reserva aporta de verdad (0.0.95: el escenario de campaña la recorta con
        /// <see cref="StatKeys.OpeningSupport"/>; 1 en el de referencia).
        /// </summary>
        public double SupportScale => _modifiers != null ? Math.Max(0, Math.Min(1, _modifiers.Factor(StatKeys.OpeningSupport))) : 1;

        /// <summary>Apoyo de la fase en curso sobre una estadística (fracción negativa, 0 sin apoyo), ya recortado por el escenario.</summary>
        public double SupportOn(string stat) => InForce ? OpeningCatalog.EffectOn(Current, stat) * SupportScale : 0;

        /// <summary>Apoyo de una fase sobre una estadística tal como lo aplicaría el escenario en curso.</summary>
        public double SupportOf(OpeningDefinition stage, string stat) => OpeningCatalog.EffectOn(stage, stat) * SupportScale;

        /// <summary>Avance hacia las condiciones de una fase en [0, 1] (la condición más atrasada).</summary>
        public double ConditionProgress(OpeningDefinition stage, SimulationContext context)
        {
            if (stage == null || stage.Conditions.Count == 0 || _unlocks == null) return 1;
            double min = 1;
            for (int i = 0; i < stage.Conditions.Count; i++) min = Math.Min(min, _unlocks.Progress(stage.Conditions[i], context));
            return min;
        }

        public bool ConditionsMet(OpeningDefinition stage, SimulationContext context) => ConditionProgress(stage, context) >= 1;

        internal bool Reach(int index, long now)
        {
            if (index < 0 || index >= _reached.Length || _reached[index] >= 0) return false;
            _reached[index] = now;
            Touch();
            return true;
        }

        internal void Enter(int stage, long now)
        {
            Stage = stage;
            StageSince = now;
            if (Noticed < stage) Noticed = stage;
            if (Waiting < stage) Waiting = stage;
            Apply();
            Touch();
        }

        /// <summary>Aplica o retira el apoyo de la fase en curso según el estado.</summary>
        public void Apply()
        {
            if (_modifiers == null) return;
            OpeningDefinition c = Current;
            if (!InForce || c.Effects.Count == 0)
            {
                _modifiers.ClearSource(Source);
                return;
            }

            double scale = SupportScale;
            if (Math.Abs(scale - 1) < 1e-12)
            {
                _modifiers.SetSource(Source, c.Effects);
                return;
            }

            var scaled = new StatModifier[c.Effects.Count];
            for (int i = 0; i < scaled.Length; i++) scaled[i] = c.Effects[i].Scaled(scale);
            _modifiers.SetSource(Source, scaled);
        }

        internal void Say(long now, string text)
        {
            _journal.Insert(0, new KeyValuePair<long, string>(now, text));
            if (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        // ---------------------------------------------------------------- Guardado

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("now", Now).Set("link", LinkedAt).Set("stage", Stage).Set("since", StageSince).Set("noticed", Noticed).Set("waiting", Waiting);
            var reached = new JsonArray();
            for (int i = 0; i < _reached.Length; i++)
            {
                if (_reached[i] >= 0) reached.Add(new JsonObject().Set("id", Plan.Milestones[i].Id).Set("m", _reached[i]));
            }

            root.Set("reached", reached);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Key).Set("t", _journal[i].Value));
            root.Set("journal", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured || state == null) return;
            Now = state.GetLong("now", -1);
            LinkedAt = state.GetLong("link", -1);
            int last = Plan.Stages.Count - 1;
            Stage = LinkedAt < 0 ? -1 : Math.Max(-1, Math.Min(last, state.GetInt("stage", -1)));
            StageSince = Stage < 0 ? -1 : state.GetLong("since", LinkedAt);
            Noticed = Math.Max(-1, Math.Min(last, state.GetInt("noticed", -1)));
            Waiting = Math.Max(-1, Math.Min(last, state.GetInt("waiting", -1)));
            for (int i = 0; i < _reached.Length; i++) _reached[i] = -1;
            JsonArray reached = state.GetArray("reached", true);
            for (int i = 0; reached != null && i < reached.Count; i++)
            {
                JsonObject o = reached[i].AsObject();
                string id = o.GetString("id", string.Empty);
                for (int k = 0; k < _reached.Length; k++)
                {
                    if (Plan.Milestones[k].Id == id) _reached[k] = Math.Max(0, o.GetLong("m", 0));
                }
            }

            _journal.Clear();
            JsonArray journal = state.GetArray("journal", true);
            for (int i = 0; journal != null && i < journal.Count && _journal.Count < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new KeyValuePair<long, string>(o.GetLong("m", 0), o.GetString("t", string.Empty)));
            }

            Apply();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Now).Add(LinkedAt).Add(Stage).Add(StageSince).Add(Noticed).Add(Waiting);
            for (int i = 0; i < _reached.Length; i++) hasher.Add(_reached[i]);
            hasher.Add(_journal.Count);
        }
    }
}
