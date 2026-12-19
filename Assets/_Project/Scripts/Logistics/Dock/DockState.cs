using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Logistics.Dock
{
    /// <summary>Situación del muelle de expedición (derivada en cada ciclo; se guarda la última informada).</summary>
    public enum DockStatus
    {
        /// <summary>Sin autorización de paletización.</summary>
        Locked = 0,

        /// <summary>Paletizado suspendido por Base Central.</summary>
        Suspended = 1,

        /// <summary>Algún equipo arma o paletiza.</summary>
        Working = 2,

        /// <summary>Sin carga que paletizar ni palés vacíos que armar.</summary>
        Idle = 3,

        /// <summary>Hay cajas para paletizar pero faltan palés vacíos y chatarra para armarlos.</summary>
        NoPallets = 4,

        /// <summary>Sin posiciones libres en el muelle: palés terminados a la espera.</summary>
        DockFull = 5,
    }

    /// <summary>
    /// Regla de paletizado de una clase de caja: si se paletiza y cuántas cajas se dejan
    /// sueltas en el polvorín (reserva suelta). Se deriva de una receta de muelle.
    /// </summary>
    public sealed class PalletRule
    {
        internal PalletRule(RecipeDefinition recipe, ItemId box, ItemId pallet, double boxesPerPallet, double boxMassKg)
        {
            Recipe = recipe;
            Box = box;
            Pallet = pallet;
            BoxesPerPallet = boxesPerPallet;
            BoxMassKg = boxMassKg;
            Enabled = true;
        }

        public RecipeDefinition Recipe { get; }

        /// <summary>Caja cerrada que se paletiza.</summary>
        public ItemId Box { get; }

        /// <summary>Palé cargado que resulta.</summary>
        public ItemId Pallet { get; }

        public double BoxesPerPallet { get; }

        public double BoxMassKg { get; }

        /// <summary>El muelle paletiza esta caja.</summary>
        public bool Enabled { get; internal set; }

        /// <summary>Cajas que se dejan sueltas en el polvorín (no se paletizan).</summary>
        public double LooseReserve { get; internal set; }

        /// <summary>Palés montados de esta caja en la campaña.</summary>
        public int Built { get; internal set; }

        /// <summary>Ya se informó del primer palé de esta caja.</summary>
        internal bool Announced { get; set; }
    }

    /// <summary>Equipo de carga del muelle: un ciclo de armado o de paletizado a la vez.</summary>
    public sealed class DockCrew
    {
        internal DockCrew(int number)
        {
            Number = number;
        }

        /// <summary>Número de equipo (1…).</summary>
        public int Number { get; }

        /// <summary>Receta en curso (null si libre).</summary>
        public RecipeDefinition Recipe { get; internal set; }

        /// <summary>Segundos nominales de ciclo cumplidos.</summary>
        public double Progress { get; internal set; }

        /// <summary>Ciclo terminado a la espera de posición libre para entregar.</summary>
        public bool Holding { get; internal set; }

        public bool Busy => Recipe != null;

        /// <summary>Avance del ciclo [0, 1].</summary>
        public double Fraction => Recipe == null ? 0 : Math.Min(1, Progress / Recipe.Seconds);

        internal void Clear()
        {
            Recipe = null;
            Progress = 0;
            Holding = false;
        }
    }

    /// <summary>
    /// Estado del muelle de expedición (0.0.19): equipos de carga con su ciclo en curso, reglas
    /// de paletizado por caja, objetivo de palés vacíos y orden de Base Central. Las recetas
    /// (armado de palé y paletizado por caja) salen del catálogo, puesto <see cref="RecipeStation.Dock"/>.
    /// </summary>
    public sealed class DockState : ISaveParticipant, IStateHashContributor
    {
        /// <summary>Autorización que abre el muelle.</summary>
        public const string Unlock = "unl.palletizing";

        /// <summary>Intervalo del parte de muelle (6 h de campaña).</summary>
        public const double ReportIntervalSeconds = 360;

        public const int DefaultEmptyTarget = 4;

        public const int MaxEmptyTarget = 40;

        public const int MaxCrews = 6;

        private readonly List<PalletRule> _rules = new List<PalletRule>();
        private readonly List<DockCrew> _crews = new List<DockCrew>();
        private readonly Dictionary<string, RecipeDefinition> _recipes = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal);

        public DockState(GameCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            ItemCatalog items = catalog.Items;
            foreach (RecipeDefinition r in catalog.Recipes)
            {
                if (r.Station != RecipeStation.Dock) continue;
                _recipes[r.Id] = r;
                ItemDefinition output = items[r.Outputs[0].Item];
                if (output.Category != ItemCategory.Cargo)
                {
                    if (FrameRecipe == null)
                    {
                        FrameRecipe = r;
                        EmptyPallet = r.Outputs[0].Item;
                    }

                    continue;
                }

                for (int i = 0; i < r.Inputs.Count; i++)
                {
                    ItemDefinition input = items[r.Inputs[i].Item];
                    if (input.Category != ItemCategory.Supply) continue;
                    _rules.Add(new PalletRule(r, r.Inputs[i].Item, r.Outputs[0].Item, r.Inputs[i].Amount, input.UnitMassKg));
                }
            }

            _crews.Add(new DockCrew(1));
            Active = true;
            EmptyTarget = DefaultEmptyTarget;
        }

        /// <summary>Receta de armado de palé vacío (null si el catálogo no la tiene).</summary>
        public RecipeDefinition FrameRecipe { get; }

        /// <summary>Palé vacío que arma el muelle.</summary>
        public ItemId EmptyPallet { get; }

        public bool HasFrames => FrameRecipe != null;

        public IReadOnlyList<PalletRule> Rules => _rules;

        public IReadOnlyList<DockCrew> Crews => _crews;

        /// <summary>Base Central autoriza el paletizado (los ciclos en curso terminan igual).</summary>
        public bool Active { get; internal set; }

        /// <summary>Palés vacíos que el muelle mantiene armados.</summary>
        public int EmptyTarget { get; internal set; }

        /// <summary>Última situación informada por radio.</summary>
        public DockStatus Status { get; internal set; }

        /// <summary>Segundos acumulados hacia el próximo parte de muelle.</summary>
        public double ReportSeconds { get; internal set; }

        /// <summary>Palés montados desde el último parte.</summary>
        public int PeriodPallets { get; internal set; }

        /// <summary>Cajas paletizadas desde el último parte.</summary>
        public double PeriodBoxes { get; internal set; }

        /// <summary>Equipos ocupados (armando, paletizando o a la espera de posición).</summary>
        public int BusyCrews
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _crews.Count; i++)
                {
                    if (_crews[i].Busy) n++;
                }

                return n;
            }
        }

        public PalletRule RuleForBox(ItemId box)
        {
            for (int i = 0; i < _rules.Count; i++)
            {
                if (_rules[i].Box.Index == box.Index) return _rules[i];
            }

            return null;
        }

        public PalletRule RuleForPallet(ItemId pallet)
        {
            for (int i = 0; i < _rules.Count; i++)
            {
                if (_rules[i].Pallet.Index == pallet.Index) return _rules[i];
            }

            return null;
        }

        /// <summary>Ajusta el número de equipos (solo crece mientras haya equipos ocupados por encima).</summary>
        internal void EnsureCrews(int count)
        {
            count = Math.Max(1, Math.Min(MaxCrews, count));
            while (_crews.Count < count) _crews.Add(new DockCrew(_crews.Count + 1));
            while (_crews.Count > count && !_crews[_crews.Count - 1].Busy) _crews.RemoveAt(_crews.Count - 1);
        }

        public string SaveKey => "log.dock";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active);
            root.Set("emptyTarget", EmptyTarget);
            root.Set("status", (int)Status);
            root.Set("reportTimer", ReportSeconds);
            root.Set("periodPallets", PeriodPallets);
            root.Set("periodBoxes", PeriodBoxes);
            var crews = new JsonArray();
            for (int i = 0; i < _crews.Count; i++)
            {
                DockCrew c = _crews[i];
                var o = new JsonObject();
                o.Set("recipe", c.Recipe != null ? c.Recipe.Id : null);
                o.Set("progress", c.Progress);
                o.Set("holding", c.Holding);
                crews.Add(o);
            }

            root.Set("crews", crews);
            var rules = new JsonArray();
            for (int i = 0; i < _rules.Count; i++)
            {
                PalletRule r = _rules[i];
                var o = new JsonObject();
                o.Set("recipe", r.Recipe.Id);
                o.Set("enabled", r.Enabled);
                o.Set("reserve", r.LooseReserve);
                o.Set("built", r.Built);
                o.Set("announced", r.Announced);
                rules.Add(o);
            }

            root.Set("rules", rules);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", true);
            EmptyTarget = Math.Max(0, Math.Min(MaxEmptyTarget, state.GetInt("emptyTarget", DefaultEmptyTarget)));
            int status = state.GetInt("status", 0);
            Status = status >= 0 && status <= (int)DockStatus.DockFull ? (DockStatus)status : DockStatus.Locked;
            ReportSeconds = Math.Max(0, Math.Min(ReportIntervalSeconds, state.GetDouble("reportTimer", 0)));
            PeriodPallets = Math.Max(0, state.GetInt("periodPallets", 0));
            PeriodBoxes = Math.Max(0, state.GetDouble("periodBoxes", 0));
            _crews.Clear();
            JsonArray crews = state.GetArray("crews", true);
            for (int i = 0; i < crews.Count && i < MaxCrews; i++)
            {
                JsonObject o = crews[i].AsObject();
                var crew = new DockCrew(i + 1);
                string id = o.GetString("recipe", null);
                RecipeDefinition recipe;
                if (id != null)
                {
                    if (_recipes.TryGetValue(id, out recipe))
                    {
                        crew.Recipe = recipe;
                        crew.Progress = Math.Max(0, Math.Min(recipe.Seconds, o.GetDouble("progress", 0)));
                        crew.Holding = o.GetBool("holding", false);
                    }
                    else
                    {
                        context.Warn("CICLO DE MUELLE CON RECETA RETIRADA DESCARTADO: " + id);
                    }
                }

                _crews.Add(crew);
            }

            if (_crews.Count == 0) _crews.Add(new DockCrew(1));
            for (int i = 0; i < _rules.Count; i++)
            {
                _rules[i].Enabled = true;
                _rules[i].LooseReserve = 0;
                _rules[i].Built = 0;
                _rules[i].Announced = false;
            }

            JsonArray rules = state.GetArray("rules", true);
            for (int i = 0; i < rules.Count; i++)
            {
                JsonObject o = rules[i].AsObject();
                string id = o.GetString("recipe", string.Empty);
                PalletRule rule = _rules.Find(r => r.Recipe.Id == id);
                if (rule == null)
                {
                    context.Warn("REGLA DE PALETIZADO RETIRADA DESCARTADA: " + id);
                    continue;
                }

                rule.Enabled = o.GetBool("enabled", true);
                double reserve = o.GetDouble("reserve", 0);
                rule.LooseReserve = double.IsNaN(reserve) ? 0 : Math.Max(0, Math.Floor(reserve));
                rule.Built = Math.Max(0, o.GetInt("built", 0));
                rule.Announced = o.GetBool("announced", rule.Built > 0);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(EmptyTarget).Add((int)Status).Add(ReportSeconds).Add(PeriodPallets).Add(PeriodBoxes).Add(_crews.Count);
            for (int i = 0; i < _crews.Count; i++)
            {
                DockCrew c = _crews[i];
                hasher.Add(c.Recipe != null ? c.Recipe.Id : string.Empty).Add(c.Progress).Add(c.Holding);
            }

            for (int i = 0; i < _rules.Count; i++)
            {
                PalletRule r = _rules[i];
                hasher.Add(r.Enabled).Add(r.LooseReserve).Add(r.Built).Add(r.Announced);
            }
        }
    }
}
