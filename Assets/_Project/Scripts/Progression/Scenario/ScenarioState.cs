using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Progression.Scenario
{
    /// <summary>
    /// ESCENARIO DE CAMPAÑA (0.0.95): grado de dificultad fijo para toda la campaña. Al arrancar, el núcleo toma el escenario
    /// de la configuración (el de referencia si viene vacío), abre la Base Central con su fracción de las existencias
    /// iniciales y aplica sus ajustes como fuente <see cref="Source"/> del registro de modificadores. Con la configuración
    /// vacía el escenario queda pendiente de confirmar: el mando puede elegir otro con <see cref="SelectScenarioCommand"/>
    /// mientras la campaña no haya dado su primer ciclo. Al primer ciclo queda fijado y el Alto Mando transmite la orden de
    /// operaciones. El escenario de la campaña siguiente se elige al replegarse; el de esta no cambia.
    /// </summary>
    public sealed class ScenarioState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "ALTO MANDO";

        /// <summary>Fuente de los ajustes del escenario en el registro de modificadores.</summary>
        public const string Source = "sce.rules";

        private readonly ModifierRegistry _modifiers;
        private readonly EconomyState _economy;

        public ScenarioState(GameCatalog catalog, ModifierRegistry modifiers, EconomyState economy)
        {
            GameCatalog = Guard.NotNull(catalog, nameof(catalog));
            _modifiers = modifiers;
            _economy = economy;
            Current = Catalog.Default;
        }

        public GameCatalog GameCatalog { get; }

        public ScenarioCatalog Catalog => GameCatalog.Scenarios;

        public bool Configured => !Catalog.IsEmpty;

        public string SaveKey => "prog.scenario";

        public int Revision { get; private set; }

        /// <summary>Escenario de la campaña (el de referencia hasta que se fije otro).</summary>
        public ScenarioDefinition Current { get; private set; }

        /// <summary>El escenario está fijado: por la configuración, por orden del mando o al primer ciclo.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>Se fijó al primer ciclo sin orden del mando (el de referencia por defecto).</summary>
        public bool Implicit { get; private set; }

        /// <summary>La campaña ya dio su primer ciclo: el escenario no admite cambio.</summary>
        public bool Underway { get; private set; }

        /// <summary>La orden de operaciones ya se transmitió por radio.</summary>
        public bool Announced { get; internal set; }

        /// <summary>Minuto de campaña en que quedó fijado (-1 pendiente).</summary>
        public long ConfirmedAt { get; private set; } = -1;

        /// <summary>Fracción de las existencias iniciales aplicada a la Base Central.</summary>
        public double StockApplied { get; private set; } = 1;

        /// <summary>El mando puede aún elegir escenario (pendiente y sin primer ciclo).</summary>
        public bool Selectable => Configured && !Confirmed && !Underway;

        /// <summary>Restaurado de un archivo en esta carga (sin persistir).</summary>
        internal bool Restored { get; private set; }

        public void Touch() => Revision++;

        /// <summary>Ajuste del escenario en curso sobre una estadística (0 si no la toca).</summary>
        public double EffectOn(string stat) => ScenarioCatalog.EffectOn(Current, stat);

        /// <summary>
        /// Apertura de la campaña desde la configuración (al inicializar los subsistemas): fija el escenario si la
        /// configuración lo nombra, aplica su fracción de existencias a la Base Central y sus ajustes.
        /// </summary>
        internal void Begin(string configured)
        {
            if (!Configured) return;
            ScenarioDefinition named = Catalog.Find(configured);
            Current = named ?? Catalog.Default;
            Confirmed = named != null;
            Implicit = false;
            Underway = false;
            Announced = false;
            ConfirmedAt = -1;
            ScaleStock(Current.Stock);
            Apply();
            Touch();
        }

        /// <summary>Comprueba si se puede elegir <paramref name="id"/> ahora, sin elegirlo.</summary>
        public ScenarioResult CanSelect(string id, out ScenarioDefinition scenario, out string detail)
        {
            scenario = Catalog.Find(id);
            if (!Configured)
            {
                detail = "SIN ESCENARIOS EN EL CATÁLOGO";
                return ScenarioResult.NotConfigured;
            }

            if (scenario == null)
            {
                detail = "ESCENARIO DESCONOCIDO '" + (id ?? string.Empty) + "'";
                return ScenarioResult.Unknown;
            }

            // Sin elección expresa, lo que cierra la ventana es el primer ciclo: el parte lo dice así.
            if (Confirmed && !(Implicit && Underway))
            {
                detail = "ESCENARIO YA FIJADO PARA ESTA CAMPAÑA: " + Current.Name;
                return ScenarioResult.Fixed;
            }

            if (Underway)
            {
                detail = "LA CAMPAÑA YA ESTÁ EN MARCHA CON " + Current.Name + ": EL ESCENARIO SE ELIGE AL REPLEGARSE O EN UNA CAMPAÑA NUEVA";
                return ScenarioResult.Underway;
            }

            detail = string.Empty;
            return ScenarioResult.Ok;
        }

        /// <summary>Fija el escenario elegido por el mando: rehace las existencias iniciales y aplica sus ajustes.</summary>
        internal void Select(ScenarioDefinition scenario, long now)
        {
            Current = scenario;
            Confirmed = true;
            Implicit = false;
            ConfirmedAt = now;
            ScaleStock(scenario.Stock);
            Apply();
            Touch();
        }

        /// <summary>Primer ciclo de la campaña: fija el escenario pendiente (el de referencia) y cierra la elección.</summary>
        internal void Open(long now)
        {
            Underway = true;
            if (!Confirmed)
            {
                Confirmed = true;
                Implicit = true;
                ConfirmedAt = now;
            }
            else if (ConfirmedAt < 0)
            {
                ConfirmedAt = now;
            }

            Touch();
        }

        /// <summary>Aplica o retira los ajustes del escenario en curso en el registro de modificadores.</summary>
        public void Apply()
        {
            if (_modifiers == null) return;
            if (Configured && Current != null && Current.Effects.Count > 0) _modifiers.SetSource(Source, Current.Effects);
            else _modifiers.ClearSource(Source);
        }

        /// <summary>
        /// Campaña restaurada de un archivo anterior a 0.0.95 (sin registro de escenario): ya estaba en marcha con el
        /// plan de referencia; el escenario queda fijado en el de referencia sin orden de operaciones.
        /// </summary>
        internal void AdoptReference()
        {
            if (!Configured) return;
            Current = Catalog.Default;
            Confirmed = true;
            Implicit = true;
            Underway = true;
            Announced = true;
            StockApplied = 1;
            Apply();
            Touch();
        }

        /// <summary>Orden de operaciones en una línea de parte (se transmite al primer ciclo).</summary>
        public string OrderText()
        {
            if (Current == null) return string.Empty;
            var sb = new StringBuilder();
            sb.Append("ORDEN DE OPERACIONES: ESCENARIO ").Append(Current.Name).Append(" (").Append(Current.Abbreviation)
                .Append(", GRADO ").Append(Current.Grade.ToString(CultureInfo.InvariantCulture)).Append(')');
            if (Implicit) sb.Append(" POR DEFECTO");
            sb.Append(". EXISTENCIAS INICIALES ").Append(Math.Round(Current.Stock * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" %");
            for (int i = 0; i < Catalog.Rules.Count; i++)
            {
                ScenarioDefinition rule = Catalog.Rules[i];
                for (int k = 0; k < Current.Effects.Count; k++)
                {
                    if (Current.Effects[k].Stat != rule.Stat) continue;
                    sb.Append("; ").Append(rule.Name).Append(' ').Append(ScenarioCatalog.Signed(Current.Effects[k], rule.Unit));
                }
            }

            if (Current.Effects.Count == 0) sb.Append("; SIN AJUSTES SOBRE EL PLAN DEL ALTO MANDO");
            return sb.ToString();
        }

        private void ScaleStock(double factor)
        {
            if (_economy == null || double.IsNaN(factor) || factor <= 0) return;
            double previous = StockApplied > 0 ? StockApplied : 1;
            if (Math.Abs(factor - previous) < 1e-12) return;
            Stockpile b = _economy.Base;
            ItemCatalog items = _economy.Catalog;
            for (int i = 0; i < items.Count; i++)
            {
                var item = new ItemId(i);
                double amount = b.Get(item);
                if (amount <= 0) continue;
                b.SetAmount(item, Math.Floor(amount * factor / previous + 1e-9));
            }

            StockApplied = factor;
        }

        // ---------------------------------------------------------------- Guardado

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured || Current == null) return root;
            root.Set("id", Current.Id).Set("confirmed", Confirmed).Set("implicit", Implicit).Set("underway", Underway)
                .Set("announced", Announced).Set("at", ConfirmedAt).Set("stock", StockApplied);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured || state == null) return;
            string id = state.GetString("id", string.Empty);
            ScenarioDefinition d = Catalog.Find(id);
            if (d == null)
            {
                context?.Warn("ESCENARIO '" + id + "' RETIRADO DEL CATÁLOGO: LA CAMPAÑA SIGUE CON EL ESCENARIO " + Catalog.Default.Name);
                d = Catalog.Default;
            }

            Current = d;
            Confirmed = state.GetBool("confirmed", true);
            Implicit = state.GetBool("implicit", false);
            Underway = state.GetBool("underway", true);
            Announced = state.GetBool("announced", Underway);
            ConfirmedAt = state.GetLong("at", -1);
            double stock = state.GetDouble("stock", d.Stock);
            StockApplied = double.IsNaN(stock) || stock <= 0 || stock > 1 ? d.Stock : stock;
            Restored = true;
            Apply();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Current != null ? Current.Id : string.Empty).Add(Confirmed).Add(Implicit).Add(Underway).Add(Announced).Add(ConfirmedAt).Add(StockApplied);
        }
    }

    /// <summary>Resultado de la elección de escenario.</summary>
    public enum ScenarioResult
    {
        Ok = 0,
        NotConfigured = 1,
        Unknown = 2,
        Fixed = 3,
        Underway = 4,
    }
}
