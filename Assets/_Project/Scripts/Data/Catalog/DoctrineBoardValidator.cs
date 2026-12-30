using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de board.json (0.0.68) contra las ramas de doctrina y del árbol permanente.</summary>
    internal static class DoctrineBoardValidator
    {
        public static void Validate(CatalogReader r, List<DoctrineBoardDefinition> list, List<DoctrineDefinition> doctrine, List<DoctrineTreeDefinition> tree)
        {
            var branches = new HashSet<string>();
            for (int i = 0; doctrine != null && i < doctrine.Count; i++)
            {
                if (doctrine[i].Kind == DoctrineKind.Branch) branches.Add(doctrine[i].Id);
            }

            for (int i = 0; tree != null && i < tree.Count; i++)
            {
                if (tree[i].Kind == DoctrineTreeKind.Branch) branches.Add(tree[i].Id);
            }

            DoctrineBoardDefinition board = null;
            var areas = new Dictionary<string, int>();
            var abbrs = new HashSet<string>();
            var prefixes = new HashSet<string>();
            var stats = new HashSet<string>();
            var served = new HashSet<string>();
            int catchAll = 0, origins = 0, indicators = 0;
            for (int i = 0; i < list.Count; i++)
            {
                DoctrineBoardDefinition d = list[i];
                if (d.Kind != DoctrineBoardKind.Area) continue;
                string at = "board.json [" + d.Id + "]: ";
                areas[d.Id] = 0;
                if (d.Abbr.Length == 0) r.Error(at + "un área necesita abreviatura.");
                if (d.Branches.Count == 0) r.Error(at + "un área necesita al menos una rama de doctrina o del árbol.");
                for (int b = 0; b < d.Branches.Count; b++)
                {
                    if (!branches.Contains(d.Branches[b])) r.Error(at + "rama desconocida '" + d.Branches[b] + "'.");
                    else if (!served.Add(d.Branches[b])) r.Error(at + "la rama '" + d.Branches[b] + "' ya sirve a otra área.");
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                DoctrineBoardDefinition d = list[i];
                string at = "board.json [" + d.Id + "]: ";
                switch (d.Kind)
                {
                    case DoctrineBoardKind.Board:
                        if (board != null) r.Error(at + "cuadro de mando repetido.");
                        board = d;
                        if (d.SeriesDays < 2) r.Error(at + "la serie necesita al menos 2 días.");
                        if (d.Changes < 1) r.Error(at + "el cuadro conserva al menos un cambio.");
                        if (d.ChangeShare <= 0) r.Error(at + "el umbral de cambio debe ser positivo.");
                        break;
                    case DoctrineBoardKind.Origin:
                        origins++;
                        if (d.Abbr.Length == 0) r.Error(at + "un origen necesita abreviatura.");
                        else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura de origen repetida '" + d.Abbr + "'.");
                        if (d.Prefix.Length == 0) catchAll++;
                        else if (!prefixes.Add(d.Prefix)) r.Error(at + "prefijo repetido '" + d.Prefix + "'.");
                        if (d.Prefix.Length == 0 && d.Tier != BoardTier.Transient) r.Error(at + "las fuentes sin origen catalogado no cuentan como permanentes ni de campaña.");
                        break;
                    case DoctrineBoardKind.Indicator:
                        indicators++;
                        if (d.Stat.Length == 0) r.Error(at + "un indicador necesita magnitud.");
                        else if (!stats.Add(d.Stat)) r.Error(at + "magnitud repetida '" + d.Stat + "'.");
                        if (!areas.ContainsKey(d.Area)) r.Error(at + "área desconocida '" + d.Area + "'.");
                        else areas[d.Area]++;
                        if (d.Target <= 0) r.Error(at + "el objetivo de ganancia debe ser positivo.");
                        if (d.Weight <= 0) r.Error(at + "el peso debe ser positivo.");
                        if (d.Scale == BoardScale.Additive && d.Unit.Length == 0) r.Error(at + "un indicador aditivo necesita unidad.");
                        break;
                }
            }

            if (list.Count == 0) return;
            if (board == null) r.Error("board.json: falta el cuadro de mando.");
            if (catchAll != 1) r.Error("board.json: debe haber exactamente un origen de prefijo vacío para las fuentes sin origen catalogado.");
            if (origins < 2) r.Error("board.json: el cuadro necesita orígenes catalogados.");
            if (indicators == 0) r.Error("board.json: el cuadro necesita indicadores.");
            foreach (KeyValuePair<string, int> a in areas)
            {
                if (a.Value == 0) r.Error("board.json [" + a.Key + "]: área sin indicadores.");
            }
        }
    }
}
