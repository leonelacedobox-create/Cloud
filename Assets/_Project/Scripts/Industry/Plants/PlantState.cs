using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Plants
{
    /// <summary>
    /// Situación de una planta (0.0.21): horas-máquina acumuladas, nivel, hito reformado y
    /// reforma en curso. El nivel se deriva de las horas; lo demás se guarda.
    /// </summary>
    public sealed class PlantRecord
    {
        internal PlantRecord(PlantDefinition definition)
        {
            Definition = definition;
            Level = 1;
        }

        public PlantDefinition Definition { get; }

        public LineDefinition Line => Definition.Line;

        /// <summary>Horas-máquina de trabajo nominal entregado por las líneas de la planta.</summary>
        public double Hours { get; internal set; }

        /// <summary>Nivel de planta (1..100).</summary>
        public int Level { get; internal set; }

        /// <summary>Nivel del último hito reformado (0 = ninguno).</summary>
        public int ReformedLevel { get; internal set; }

        /// <summary>Hito en reforma (null = ninguna en curso).</summary>
        public PlantMilestone Reforming { get; internal set; }

        /// <summary>Minutos de reforma pendientes.</summary>
        public double ReformRemaining { get; internal set; }

        /// <summary>Nivel del último hito anunciado por radio.</summary>
        public int AnnouncedLevel { get; internal set; }

        /// <summary>Reformas concluidas en la campaña.</summary>
        public int Reforms { get; internal set; }

        public bool InReform => Reforming != null;

        /// <summary>Siguiente hito por reformar (en orden; null si están todos reformados).</summary>
        public PlantMilestone PendingMilestone => Definition.NextMilestoneAfter(ReformedLevel);

        /// <summary>El siguiente hito por reformar ya está alcanzado y no hay reforma en curso.</summary>
        public bool ReformAvailable
        {
            get
            {
                PlantMilestone m = PendingMilestone;
                return m != null && !InReform && Level >= m.Level;
            }
        }

        /// <summary>Hitos alcanzados y aún sin reformar (incluido el que está en reforma).</summary>
        public int ReformsPending
        {
            get
            {
                int n = 0;
                IReadOnlyList<PlantMilestone> list = Definition.Milestones;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Level > ReformedLevel && list[i].Level <= Level) n++;
                }

                return n;
            }
        }

        /// <summary>Siguiente hito por alcanzar (null en el último).</summary>
        public PlantMilestone NextMilestone => Definition.NextMilestoneAfter(Level);

        public bool AtMaxLevel => Level >= PlantDefinition.MaxLevel;

        /// <summary>Horas-máquina del nivel actual al siguiente.</summary>
        public double LevelSpan => AtMaxLevel ? 0 : Definition.HoursForLevel(Level + 1) - Definition.HoursForLevel(Level);

        /// <summary>Horas-máquina ya hechas dentro del nivel actual.</summary>
        public double LevelDone => Hours - Definition.HoursForLevel(Level);

        /// <summary>Avance dentro del nivel en [0, 1] (1 en el nivel máximo).</summary>
        public double LevelProgress => AtMaxLevel ? 1 : Math.Max(0, Math.Min(1, LevelDone / LevelSpan));

        /// <summary>Avance de la reforma en curso en [0, 1].</summary>
        public double ReformProgress => Reforming == null ? 0 : Reforming.Minutes <= 0 ? 1 : 1 - Math.Min(1, ReformRemaining / Reforming.Minutes);

        public bool IsReformed(int level) => ReformedLevel >= level;

        public override string ToString() => Definition.Id + " NV " + Level;
    }

    /// <summary>
    /// Plantas de producción (0.0.21): una por tipo de línea. Las líneas suman horas-máquina al
    /// completar cada ciclo; al cruzar un hito se anuncia la reforma, que ordena el mando. Las
    /// reformas concluidas son la fuente de modificadores "plant:&lt;línea&gt;" y autorizan sus
    /// utillajes.
    /// </summary>
    public sealed class PlantState : ISaveParticipant, IStateHashContributor
    {
        public const string SourcePrefix = "plant:";

        public const string Callsign = "JEFE DE PLANTA";

        private readonly List<PlantRecord> _plants = new List<PlantRecord>();
        private readonly Dictionary<LineDefinition, PlantRecord> _byLine = new Dictionary<LineDefinition, PlantRecord>();

        public PlantState(DefinitionTable<PlantDefinition> definitions)
        {
            if (definitions == null) throw new ArgumentNullException(nameof(definitions));
            foreach (PlantDefinition def in definitions)
            {
                var record = new PlantRecord(def);
                _plants.Add(record);
                _byLine[def.Line] = record;
            }
        }

        public IReadOnlyList<PlantRecord> Plants => _plants;

        /// <summary>Se incrementa con cada cambio de nivel o de reforma: la presentación recompone.</summary>
        public long Revision { get; private set; }

        public PlantRecord Of(LineDefinition line)
        {
            PlantRecord record;
            return line != null && _byLine.TryGetValue(line, out record) ? record : null;
        }

        public bool TryGet(string plantOrLineId, out PlantRecord record)
        {
            for (int i = 0; i < _plants.Count; i++)
            {
                if (_plants[i].Definition.Id == plantOrLineId || _plants[i].Line.Id == plantOrLineId)
                {
                    record = _plants[i];
                    return true;
                }
            }

            record = null;
            return false;
        }

        /// <summary>Las líneas de este tipo están paradas por reforma.</summary>
        public bool IsReforming(LineDefinition line)
        {
            PlantRecord record;
            return line != null && _byLine.TryGetValue(line, out record) && record.Reforming != null;
        }

        /// <summary>El utillaje no depende de reforma o su reforma ya concluyó.</summary>
        public bool IsAvailable(RecipeDefinition recipe)
        {
            if (recipe.RequiredPlant == null) return true;
            PlantRecord record;
            return _byLine.TryGetValue(recipe.RequiredPlant.Line, out record) && record.ReformedLevel >= recipe.RequiredPlantLevel;
        }

        /// <summary>
        /// Suma el trabajo de un ciclo completado (máquinas cargadas × minutos de receta) y anuncia
        /// los hitos que cruza. Sin asignaciones salvo al anunciar.
        /// </summary>
        internal void Accrue(LineDefinition line, double machineMinutes, SimulationContext context)
        {
            PlantRecord record;
            if (machineMinutes <= 0 || line == null || !_byLine.TryGetValue(line, out record)) return;
            record.Hours += machineMinutes / 60.0;
            if (record.AtMaxLevel || record.Hours + 1e-9 < record.Definition.HoursForLevel(record.Level + 1)) return;
            int level = record.Definition.LevelFor(record.Hours);
            if (level <= record.Level) return;
            record.Level = level;
            Revision++;
            IReadOnlyList<PlantMilestone> list = record.Definition.Milestones;
            for (int i = 0; i < list.Count; i++)
            {
                PlantMilestone m = list[i];
                if (m.Level <= record.AnnouncedLevel || m.Level > level) continue;
                record.AnnouncedLevel = m.Level;
                context.Counters.Increment(ProductionCounters.PlantMilestones);
                context.Log.Priority(LogChannel.Industry, Callsign, record.Definition.Name + " ALCANZA NIVEL " + Num(m.Level) + " ("
                    + Num(Math.Floor(record.Hours)) + " H-MÁQUINA). REFORMA DISPONIBLE: " + m.Name + ". "
                    + Num(m.Minutes) + " MIN CON LAS LÍNEAS " + record.Line.Abbreviation + " PARADAS");
            }
        }

        /// <summary>
        /// Fija las horas-máquina de una planta sin partes de radio (preparación de escenarios y
        /// pruebas, doctrina de reagrupamiento). Los hitos que quedan por debajo se dan por anunciados.
        /// </summary>
        public void SetHours(string plantOrLineId, double hours)
        {
            PlantRecord record;
            if (!TryGet(plantOrLineId, out record)) throw new ArgumentException("Planta desconocida: " + plantOrLineId, nameof(plantOrLineId));
            record.Hours = Math.Max(0, hours);
            record.Level = record.Definition.LevelFor(record.Hours);
            int announced = 0;
            IReadOnlyList<PlantMilestone> list = record.Definition.Milestones;
            for (int i = 0; i < list.Count && list[i].Level <= record.Level; i++) announced = list[i].Level;
            record.AnnouncedLevel = Math.Max(record.ReformedLevel, announced);
            Revision++;
        }

        /// <summary>Abre la reforma del hito pendiente (coste ya pagado por la orden).</summary>
        internal void BeginReform(PlantRecord record, PlantMilestone milestone, SimulationContext context)
        {
            record.Reforming = milestone;
            record.ReformRemaining = milestone.Minutes;
            Revision++;
            if (milestone.Minutes <= 0) CompleteReform(record, context);
        }

        /// <summary>Avanza las reformas en curso (subsistema de plantas, antes que las líneas).</summary>
        internal void Advance(SimulationContext context, double dt)
        {
            for (int i = 0; i < _plants.Count; i++)
            {
                PlantRecord record = _plants[i];
                if (record.Reforming == null) continue;
                record.ReformRemaining -= dt;
                if (record.ReformRemaining > 1e-9) continue;
                CompleteReform(record, context);
            }
        }

        private void CompleteReform(PlantRecord record, SimulationContext context)
        {
            PlantMilestone m = record.Reforming;
            record.Reforming = null;
            record.ReformRemaining = 0;
            record.ReformedLevel = m.Level;
            record.Reforms++;
            Revision++;
            Apply(record, context.Modifiers);
            context.Counters.Increment(ProductionCounters.PlantReforms);
            string recipes = string.Empty;
            for (int i = 0; i < m.Recipes.Count; i++)
            {
                recipes += (i == 0 ? ". UTILLAJE AUTORIZADO: " : ", ") + m.Recipes[i].Name;
            }

            context.Log.Priority(LogChannel.Industry, Callsign, record.Definition.Name + ": REFORMA " + m.Name + " CONCLUIDA. LÍNEAS "
                + record.Line.Abbreviation + " EN SERVICIO" + recipes);
        }

        /// <summary>Modificadores de todas las reformas concluidas de la planta.</summary>
        private static void Apply(PlantRecord record, ModifierRegistry modifiers)
        {
            string source = SourcePrefix + record.Line.Id;
            var list = new List<StatModifier>();
            IReadOnlyList<PlantMilestone> milestones = record.Definition.Milestones;
            for (int i = 0; i < milestones.Count && milestones[i].Level <= record.ReformedLevel; i++)
            {
                for (int k = 0; k < milestones[i].Effects.Count; k++) list.Add(milestones[i].Effects[k]);
            }

            if (list.Count == 0) modifiers.ClearSource(source);
            else modifiers.SetSource(source, list);
        }

        /// <summary>Reconstruye las fuentes de modificadores de todas las plantas (tras cargar partida).</summary>
        public void ApplyAll(ModifierRegistry modifiers)
        {
            modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _plants.Count; i++) Apply(_plants[i], modifiers);
        }

        public string SaveKey => "ind.plants";

        public JsonObject CaptureState()
        {
            var plants = new JsonArray();
            foreach (PlantRecord p in _plants)
            {
                var o = new JsonObject();
                o.Set("plant", p.Definition.Id);
                o.Set("hours", p.Hours);
                o.Set("reformed", p.ReformedLevel);
                o.Set("reforming", p.Reforming != null ? p.Reforming.Level : 0);
                o.Set("remaining", p.ReformRemaining);
                o.Set("announced", p.AnnouncedLevel);
                o.Set("reforms", p.Reforms);
                plants.Add(o);
            }

            return new JsonObject().Set("plants", plants);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _plants.Count; i++) Reset(_plants[i]);
            JsonArray plants = state.GetArray("plants", true);
            for (int i = 0; i < plants.Count; i++)
            {
                JsonObject o = plants[i].AsObject();
                string id = o.GetString("plant", string.Empty);
                PlantRecord record = _plants.Find(x => x.Definition.Id == id);
                if (record == null)
                {
                    context.Warn("PLANTA RETIRADA DEL CATÁLOGO: " + id + ". HORAS-MÁQUINA DESCARTADAS");
                    continue;
                }

                PlantDefinition def = record.Definition;
                record.Hours = Math.Max(0, Math.Min(def.HoursForLevel(PlantDefinition.MaxLevel) * 4, o.GetDouble("hours", 0)));
                record.Level = def.LevelFor(record.Hours);
                record.ReformedLevel = ValidReformed(def, Math.Min(record.Level, o.GetInt("reformed", 0)));
                PlantMilestone reforming = def.MilestoneAt(o.GetInt("reforming", 0));
                if (reforming != null && reforming == record.PendingMilestone && reforming.Level <= record.Level)
                {
                    record.Reforming = reforming;
                    record.ReformRemaining = Math.Max(0, Math.Min(reforming.Minutes, o.GetDouble("remaining", reforming.Minutes)));
                }

                int announced = o.GetInt("announced", record.ReformedLevel);
                record.AnnouncedLevel = Math.Max(record.ReformedLevel, Math.Min(record.Level, announced));
                record.Reforms = Math.Max(0, o.GetInt("reforms", 0));
            }

            Revision++;
            ApplyAll(context.Simulation.Modifiers);
        }

        /// <summary>El nivel reformado guardado debe ser un hito (o 0); si no, el hito inferior.</summary>
        private static int ValidReformed(PlantDefinition def, int level)
        {
            int valid = 0;
            for (int i = 0; i < def.Milestones.Count && def.Milestones[i].Level <= level; i++) valid = def.Milestones[i].Level;
            return valid;
        }

        private static void Reset(PlantRecord record)
        {
            record.Hours = 0;
            record.Level = 1;
            record.ReformedLevel = 0;
            record.Reforming = null;
            record.ReformRemaining = 0;
            record.AnnouncedLevel = 0;
            record.Reforms = 0;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_plants.Count);
            foreach (PlantRecord p in _plants)
            {
                hasher.Add(p.Definition.Id).Add(p.Hours).Add(p.Level).Add(p.ReformedLevel).Add(p.Reforming != null ? p.Reforming.Level : 0)
                    .Add(p.ReformRemaining).Add(p.AnnouncedLevel).Add(p.Reforms);
            }
        }

        public static string Num(double value) => value.ToString("0", CultureInfo.InvariantCulture);
    }
}
