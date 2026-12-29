using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de doctrine.json (0.0.61).</summary>
    internal static class DoctrineValidator
    {
        public static void Validate(CatalogReader r, List<DoctrineDefinition> list)
        {
            if (list.Count == 0) return;
            DoctrineDefinition office = null;
            var branches = new Dictionary<string, DoctrineDefinition>(StringComparer.Ordinal);
            var documents = new Dictionary<string, DoctrineDefinition>(StringComparer.Ordinal);
            var codes = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                DoctrineDefinition d = list[i];
                switch (d.Kind)
                {
                    case DoctrineKind.Office:
                        if (office != null) r.Error("doctrine.json [" + d.Id + "]: oficina de doctrina repetida.");
                        office = d;
                        break;
                    case DoctrineKind.Branch:
                        branches[d.Id] = d;
                        break;
                    case DoctrineKind.Document:
                        documents[d.Id] = d;
                        if (!codes.Add(d.Code)) r.Error("doctrine.json [" + d.Id + "]: signatura repetida " + d.Code + ".");
                        break;
                }
            }

            if (office == null) r.Error("doctrine.json: falta la oficina de doctrina.");
            else
            {
                if (office.Officers < 1) r.Error("doctrine.json [" + office.Id + "]: la oficina necesita al menos un oficial.");
                if (office.MaxOfficers < office.Officers) r.Error("doctrine.json [" + office.Id + "]: el tope de oficiales no puede quedar por debajo de la plantilla.");
                if (office.HoursPerOfficer <= 0) r.Error("doctrine.json [" + office.Id + "]: las horas por oficial deben ser positivas.");
                Items.ItemId item;
                if (r.Items == null || !r.Items.TryGet(office.Item, out item)) r.Error("doctrine.json [" + office.Id + "]: artículo desconocido '" + office.Item + "'.");
                else if (!r.Items[item].PersistsOnRegroup) r.Error("doctrine.json [" + office.Id + "]: el artículo '" + office.Item + "' no se conserva en el repliegue.");
            }

            if (branches.Count == 0) r.Error("doctrine.json: falta al menos una rama de doctrina.");
            if (documents.Count == 0) r.Error("doctrine.json: falta al menos un expediente de doctrina.");
            foreach (DoctrineDefinition d in documents.Values)
            {
                if (!branches.ContainsKey(d.Branch)) r.Error("doctrine.json [" + d.Id + "]: rama desconocida '" + d.Branch + "'.");
                if (d.Code.Length == 0) r.Error("doctrine.json [" + d.Id + "]: falta la signatura.");
                if (d.Hours <= 0) r.Error("doctrine.json [" + d.Id + "]: las horas de redacción deben ser positivas.");
                if (d.Reward < 0) r.Error("doctrine.json [" + d.Id + "]: los expedientes que ingresa no pueden ser negativos.");
                if (d.Effects.Count == 0) r.Error("doctrine.json [" + d.Id + "]: un expediente codificado debe dejar al menos una norma.");
                if (d.Measures.Length == 0) r.Error("doctrine.json [" + d.Id + "]: faltan las normas en texto de parte.");
                if (d.Thesis.Length == 0) r.Error("doctrine.json [" + d.Id + "]: falta la tesis del expediente.");
                if (d.Evidence == null) r.Error("doctrine.json [" + d.Id + "]: la doctrina se redacta sobre pruebas de la campaña.");
                else
                {
                    if (string.IsNullOrEmpty(d.Evidence.Counter)) r.Error("doctrine.json [" + d.Id + "]: las pruebas nombran un contador.");
                    if (d.Evidence.Amount <= 0) r.Error("doctrine.json [" + d.Id + "]: las pruebas piden una cifra positiva.");
                    if (string.IsNullOrEmpty(d.Evidence.Label)) r.Error("doctrine.json [" + d.Id + "]: las pruebas llevan leyenda.");
                }

                if (d.Tier < 1) r.Error("doctrine.json [" + d.Id + "]: el escalón empieza en 1.");
                if (d.Tier == 1 && d.Requires.Count > 0) r.Error("doctrine.json [" + d.Id + "]: el primer escalón no tiene requisitos.");
                if (d.Tier > 1 && d.Requires.Count == 0) r.Error("doctrine.json [" + d.Id + "]: un expediente de escalón " + d.Tier + " necesita requisitos.");
                for (int i = 0; i < d.Requires.Count; i++)
                {
                    DoctrineDefinition q;
                    if (!documents.TryGetValue(d.Requires[i], out q))
                    {
                        r.Error("doctrine.json [" + d.Id + "]: requisito desconocido '" + d.Requires[i] + "'.");
                        continue;
                    }

                    if (q.Branch != d.Branch) r.Error("doctrine.json [" + d.Id + "]: el requisito " + q.Code + " es de otra rama.");
                    if (q.Tier >= d.Tier) r.Error("doctrine.json [" + d.Id + "]: el requisito " + q.Code + " debe ser de un escalón inferior.");
                }
            }
        }
    }
}
