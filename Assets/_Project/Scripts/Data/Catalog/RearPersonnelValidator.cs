using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de trades.json y rationing.json (0.0.56): los cinco oficios, uno por clase, con dotación
    /// inicial dentro del tope, plantilla no mayor que el tope y efectos sin estadísticas repetidas; factores
    /// que mejoran al crecer la plantilla (o empeoran, si la estadística es una avería); una intendencia con
    /// cupo, comidas ordenadas y el artículo de raciones en el catálogo; las tres órdenes de racionamiento con
    /// partes que bajan y, si la hay, la ración extraordinaria (escalón 3, 0.0.58) por encima de la completa;
    /// los cuatro estados de ración, el último desde 0, con umbrales y rendimientos que bajan.
    /// </summary>
    internal static class RearPersonnelValidator
    {
        public const int TradeCount = 5;

        public const int OrderCount = 3;

        /// <summary>Escalón de la ración extraordinaria (0.0.58), optativa: reparte más que la ración completa.</summary>
        public const int ExtraLevel = GameCatalog.ExtraRationOrder;

        public const int StateCount = 4;

        public static void Validate(CatalogReader r, List<TradeDefinition> trades, List<RationingDefinition> rationing, ItemCatalog items)
        {
            if (trades.Count > 0)
            {
                var byTrade = new TradeDefinition[TradeCount];
                foreach (TradeDefinition t in trades)
                {
                    int i = (int)t.Trade;
                    if (i < 0 || i >= TradeCount) continue;
                    if (byTrade[i] != null) r.Error("trades.json [" + t.Id + "]: oficio repetido " + t.Trade + ".");
                    byTrade[i] = t;
                    if (t.Establishment > t.Max) r.Error("trades.json [" + t.Id + "]: la plantilla (" + t.Establishment + ") no puede pasar del tope (" + t.Max + ").");
                    if (t.Initial > t.Max) r.Error("trades.json [" + t.Id + "]: la dotación inicial (" + t.Initial + ") no puede pasar del tope (" + t.Max + ").");
                    var seen = new HashSet<string>();
                    for (int k = 0; k < t.Proficiency.Count; k++)
                    {
                        TradeEffect e = t.Proficiency[k];
                        if (!seen.Add(e.Stat)) r.Error("trades.json [" + t.Id + "]: estadística repetida '" + e.Stat + "'.");
                        bool improves = e.AtZero <= 1 && e.AtMax >= 1;
                        bool worsens = e.AtZero >= 1 && e.AtMax <= 1;
                        if (!improves && !worsens) r.Error("trades.json [" + t.Id + "]: la pericia sobre '" + e.Stat + "' tiene que pasar por 1 con todos titulares (bisoños " + e.AtZero + ", decanos " + e.AtMax + ").");
                    }

                    for (int k = 0; k < t.Effects.Count; k++)
                    {
                        TradeEffect e = t.Effects[k];
                        if (!seen.Add(e.Stat)) r.Error("trades.json [" + t.Id + "]: estadística repetida '" + e.Stat + "'.");
                        if (e.Kind != TradeEffectKind.Factor) continue;
                        bool improves = e.AtZero <= 1 && e.AtMax >= 1;
                        bool worsens = e.AtZero >= 1 && e.AtMax <= 1;
                        if (!improves && !worsens) r.Error("trades.json [" + t.Id + "]: el efecto sobre '" + e.Stat + "' tiene que pasar por 1 con la plantilla justa (sin nadie " + e.AtZero + ", al tope " + e.AtMax + ").");
                    }
                }

                for (int i = 0; i < TradeCount; i++)
                {
                    if (byTrade[i] == null) r.Error("trades.json: falta el oficio " + (RearTrade)i + ".");
                }
            }

            if (rationing.Count == 0) return;
            RationingDefinition commissary = null;
            var orders = new RationingDefinition[OrderCount];
            RationingDefinition extra = null;
            var states = new RationingDefinition[StateCount];
            foreach (RationingDefinition d in rationing)
            {
                switch (d.Kind)
                {
                    case RationingKind.Commissary:
                        if (commissary != null) r.Error("rationing.json [" + d.Id + "]: intendencia repetida.");
                        commissary = d;
                        break;
                    case RationingKind.Order:
                        if (d.Level == ExtraLevel)
                        {
                            if (extra != null) r.Error("rationing.json [" + d.Id + "]: orden repetida en el escalón " + d.Level + ".");
                            extra = d;
                        }
                        else if (d.Level >= OrderCount) r.Error("rationing.json [" + d.Id + "]: orden de racionamiento fuera de escala (" + d.Level + ").");
                        else if (orders[d.Level] != null) r.Error("rationing.json [" + d.Id + "]: orden repetida en el escalón " + d.Level + ".");
                        else orders[d.Level] = d;
                        break;
                    case RationingKind.State:
                        if (d.Level >= StateCount) r.Error("rationing.json [" + d.Id + "]: estado de ración fuera de escala (" + d.Level + ").");
                        else if (states[d.Level] != null) r.Error("rationing.json [" + d.Id + "]: estado repetido en el escalón " + d.Level + ".");
                        else states[d.Level] = d;
                        break;
                }
            }

            if (commissary == null) r.Error("rationing.json: falta la intendencia (kind Commissary).");
            else
            {
                if (commissary.Meals.Count == 0) r.Error("rationing.json [" + commissary.Id + "]: la intendencia necesita al menos una comida.");
                for (int i = 1; i < commissary.Meals.Count; i++)
                {
                    if (commissary.Meals[i] <= commissary.Meals[i - 1]) r.Error("rationing.json [" + commissary.Id + "]: las comidas van en orden de hora y sin repetir.");
                }
            }

            if (items != null)
            {
                ItemId rations;
                if (!items.TryGet(ItemKeys.Rations, out rations)) r.Error("rationing.json: el catálogo de artículos no tiene '" + ItemKeys.Rations + "'.");
            }

            for (int i = 0; i < OrderCount; i++)
            {
                if (orders[i] == null)
                {
                    r.Error("rationing.json: falta la orden de racionamiento del escalón " + i + ".");
                    continue;
                }

                if (i == 0 && orders[i].Share < 1) r.Error("rationing.json [" + orders[i].Id + "]: la ración normal es completa (share 1).");
                if (i == 0 && orders[i].Share > 1) r.Error("rationing.json [" + orders[i].Id + "]: la ración normal es completa (share 1).");
                if (i > 0 && orders[i - 1] != null && orders[i].Share >= orders[i - 1].Share) r.Error("rationing.json [" + orders[i].Id + "]: cada orden reparte menos que la anterior.");
            }

            if (extra != null && extra.Share <= 1) r.Error("rationing.json [" + extra.Id + "]: la ración extraordinaria reparte más que la completa.");

            for (int i = 0; i < StateCount; i++)
            {
                if (states[i] == null)
                {
                    r.Error("rationing.json: falta el estado de ración del escalón " + i + ".");
                    continue;
                }

                if (i == 0 && states[i].Efficiency < 1) r.Error("rationing.json [" + states[i].Id + "]: con ración completa el rendimiento es pleno (efficiency 1).");
                if (i == StateCount - 1 && states[i].From > 0) r.Error("rationing.json [" + states[i].Id + "]: el último estado rige desde 0.");
                if (i > 0 && states[i - 1] != null)
                {
                    if (states[i].From >= states[i - 1].From) r.Error("rationing.json [" + states[i].Id + "]: los umbrales bajan al empeorar el estado.");
                    if (states[i].Efficiency > states[i - 1].Efficiency) r.Error("rationing.json [" + states[i].Id + "]: el rendimiento no puede subir al empeorar el estado.");
                    if (states[i].Precedence < states[i - 1].Precedence) r.Error("rationing.json [" + states[i].Id + "]: la precedencia no puede bajar al empeorar el estado.");
                }
            }
        }
    
        /// <summary>
        /// Validación de experience.json (0.0.57): cuatro grados, uno por escalón, el primero desde 0 días, con
        /// días y rendimientos que suben, el titular (escalón 1) con rendimiento 1 y sin accidentes y riesgos que
        /// no suben; una instrucción, unos accidentes con horas de enfermería ordenadas y un servicio cuya
        /// dotación inicial queda entera dentro del grado de titular y cuyos traslados llegan como titulares.
        /// </summary>
        public static void ValidateExperience(CatalogReader r, List<TradeDefinition> trades, List<ExperienceDefinition> experience)
        {
            if (experience.Count == 0) return;
            var grades = new ExperienceDefinition[GameCatalog.GradeCount];
            ExperienceDefinition instruction = null, accidents = null, service = null;
            foreach (ExperienceDefinition d in experience)
            {
                switch (d.Kind)
                {
                    case ExperienceKind.Grade:
                        if (d.Level >= grades.Length) r.Error("experience.json [" + d.Id + "]: grado fuera de escala (" + d.Level + ").");
                        else if (grades[d.Level] != null) r.Error("experience.json [" + d.Id + "]: grado repetido en el escalón " + d.Level + ".");
                        else grades[d.Level] = d;
                        break;
                    case ExperienceKind.Instruction:
                        if (instruction != null) r.Error("experience.json [" + d.Id + "]: instrucción repetida.");
                        instruction = d;
                        break;
                    case ExperienceKind.Accidents:
                        if (accidents != null) r.Error("experience.json [" + d.Id + "]: accidentes repetidos.");
                        accidents = d;
                        break;
                    case ExperienceKind.Service:
                        if (service != null) r.Error("experience.json [" + d.Id + "]: servicio repetido.");
                        service = d;
                        break;
                }
            }

            for (int i = 0; i < grades.Length; i++)
            {
                if (grades[i] == null)
                {
                    r.Error("experience.json: falta el grado del escalón " + i + ".");
                    continue;
                }

                if (i == 0 && grades[i].FromDays > 1e-9) r.Error("experience.json [" + grades[i].Id + "]: el primer grado tiene que regir desde 0 días.");
                if (i == 0) continue;
                ExperienceDefinition prev = grades[i - 1];
                if (prev == null) continue;
                if (grades[i].FromDays <= prev.FromDays) r.Error("experience.json [" + grades[i].Id + "]: los días de los grados suben (" + prev.FromDays + " → " + grades[i].FromDays + ").");
                if (grades[i].Efficiency <= prev.Efficiency) r.Error("experience.json [" + grades[i].Id + "]: el rendimiento de los grados sube (" + prev.Efficiency + " → " + grades[i].Efficiency + ").");
                if (grades[i].Accidents > prev.Accidents + 1e-12) r.Error("experience.json [" + grades[i].Id + "]: el riesgo de accidente no sube con la veteranía.");
            }

            ExperienceDefinition neutral = grades[GameCatalog.NeutralGrade];
            if (neutral != null)
            {
                if (System.Math.Abs(neutral.Efficiency - 1) > 1e-9) r.Error("experience.json [" + neutral.Id + "]: el titular rinde 1 (" + neutral.Efficiency + ").");
                if (neutral.Accidents > 1e-12) r.Error("experience.json [" + neutral.Id + "]: el titular no tiene riesgo de accidente propio.");
            }

            if (instruction == null) r.Error("experience.json: falta la instrucción (kind Instruction).");
            if (accidents == null) r.Error("experience.json: faltan los accidentes (kind Accidents).");
            else if (accidents.InjuryHoursMax < accidents.InjuryHoursMin || accidents.InjuryHoursMin < 1)
                r.Error("experience.json [" + accidents.Id + "]: horas de enfermería no válidas (" + accidents.InjuryHoursMin + "–" + accidents.InjuryHoursMax + ").");
            if (service == null) r.Error("experience.json: falta el servicio (kind Service).");
            else if (neutral != null && grades[GameCatalog.NeutralGrade + 1] != null)
            {
                ExperienceDefinition veteran = grades[GameCatalog.NeutralGrade + 1];
                if (service.InitialMinDays < neutral.FromDays || service.InitialMaxDays >= veteran.FromDays || service.InitialMaxDays < service.InitialMinDays)
                    r.Error("experience.json [" + service.Id + "]: la dotación inicial tiene que quedar entera entre los " + neutral.FromDays + " y los " + veteran.FromDays + " días (titulares).");
                if (service.TransferDays < neutral.FromDays || service.TransferDays >= veteran.FromDays)
                    r.Error("experience.json [" + service.Id + "]: un titular trasladado llega con días de titular (" + service.TransferDays + ").");
            }
        }
}
}
