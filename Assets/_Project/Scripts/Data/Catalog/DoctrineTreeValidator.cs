using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de tree.json (0.0.62).</summary>
    internal static class DoctrineTreeValidator
    {
        public static void Validate(CatalogReader r, List<DoctrineTreeDefinition> list, List<UnlockDefinition> unlocks)
        {
            if (list.Count == 0) return;
            DoctrineTreeDefinition board = null;
            var branches = new Dictionary<string, DoctrineTreeDefinition>(StringComparer.Ordinal);
            var nodes = new Dictionary<string, DoctrineTreeDefinition>(StringComparer.Ordinal);
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            for (int i = 0; i < list.Count; i++)
            {
                DoctrineTreeDefinition d = list[i];
                if (d.Kind == DoctrineTreeKind.Board)
                {
                    if (board != null) r.Error("tree.json [" + d.Id + "]: junta de doctrina repetida.");
                    board = d;
                }
                else if (d.Kind == DoctrineTreeKind.Branch) branches[d.Id] = d;
                else nodes[d.Id] = d;
            }

            if (board == null) r.Error("tree.json: falta la junta de doctrina.");
            else
            {
                Items.ItemId item;
                if (r.Items == null || !r.Items.TryGet(board.Item, out item)) r.Error("tree.json [" + board.Id + "]: artículo desconocido '" + board.Item + "'.");
                else if (!r.Items[item].PersistsOnRegroup) r.Error("tree.json [" + board.Id + "]: el artículo '" + board.Item + "' no se conserva en el repliegue.");
            }

            if (branches.Count == 0) r.Error("tree.json: falta al menos una rama.");
            if (nodes.Count == 0) r.Error("tree.json: falta al menos una norma.");
            foreach (DoctrineTreeDefinition n in nodes.Values)
            {
                string at = "tree.json [" + n.Id + "]: ";
                if (!branches.ContainsKey(n.Branch)) r.Error(at + "rama desconocida '" + n.Branch + "'.");
                if (n.Ranks < 1 || n.Ranks > 5) r.Error(at + "los rangos van de 1 a 5.");
                if (n.Cost < 1) r.Error(at + "el coste del primer rango es de al menos un artículo.");
                if (n.Growth < 1) r.Error(at + "el coste no puede bajar con el rango.");
                bool any = n.Effects.Count > 0 || n.Stock.Count > 0 || n.Unlocks.Count > 0;
                if (!any) r.Error(at + "la norma no tiene efectos, acopio ni autorizaciones.");
                if (n.Effects.Count > 0 && string.IsNullOrEmpty(n.Label)) r.Error(at + "falta la leyenda del efecto.");
                if (n.Unlocks.Count > 0 && n.Ranks != 1) r.Error(at + "una norma con autorizaciones tiene un solo rango.");
                for (int i = 0; i < n.Stock.Count; i++)
                {
                    Items.ItemId item;
                    if (r.Items == null || !r.Items.TryGet(n.Stock[i].Item, out item)) r.Error(at + "artículo de acopio desconocido '" + n.Stock[i].Item + "'.");
                    if (n.Stock[i].Amount <= 0) r.Error(at + "el acopio debe ser positivo.");
                }

                for (int i = 0; i < n.Unlocks.Count; i++)
                    if (!unlockIds.Contains(n.Unlocks[i])) r.Error(at + "autorización desconocida '" + n.Unlocks[i] + "'.");
                for (int i = 0; i < n.Requires.Count; i++)
                {
                    DoctrineTreeRequirement q = n.Requires[i];
                    DoctrineTreeDefinition req;
                    if (!nodes.TryGetValue(q.Node, out req)) { r.Error(at + "requisito desconocido '" + q.Node + "'."); continue; }
                    if (req.Branch != n.Branch) r.Error(at + "el requisito '" + q.Node + "' es de otra rama.");
                    if (req.Order >= n.Order) r.Error(at + "el requisito '" + q.Node + "' debe ir antes en el árbol.");
                    if (q.Rank < 1 || q.Rank > req.Ranks) r.Error(at + "rango de requisito fuera de los de '" + q.Node + "'.");
                }
            }
        }
    }
}
