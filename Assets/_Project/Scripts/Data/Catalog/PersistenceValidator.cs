using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de persistence.json (0.0.93): claves de guardado únicas y bien formadas, secciones existentes, versiones
    /// legibles y no posteriores a la que se ejecuta, y un retirado nunca con la misma clave que un registro vigente.
    /// </summary>
    internal static class PersistenceValidator
    {
        public const int MaxName = 40;

        public const int MaxDescription = 260;

        public const int MaxKey = 32;

        public static void Validate(CatalogReader r, List<PersistenceDefinition> list)
        {
            if (list.Count == 0) return;
            var sections = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (PersistenceDefinition d in list)
            {
                if (d.Kind == PersistenceKind.Section) sections.Add(d.Id);
            }

            if (sections.Count == 0) r.Error("persistence.json: sin secciones.");
            var used = new HashSet<string>(StringComparer.Ordinal);
            int records = 0;
            foreach (PersistenceDefinition d in list)
            {
                string at = "persistence.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Description.Length > MaxDescription) r.Error(at + "descripción de más de " + MaxDescription + " caracteres.");
                if (d.Kind == PersistenceKind.Section)
                {
                    if (!names.Add("S|" + d.Name)) r.Error(at + "nombre de sección repetido.");
                    continue;
                }

                if (!WellFormedKey(d.Key)) r.Error(at + "clave de guardado '" + d.Key + "' mal formada (minúsculas, un punto como mínimo, hasta " + MaxKey + " caracteres).");
                if (!keys.Add(d.Key)) r.Error(at + "la clave '" + d.Key + "' ya está en el catálogo.");
                if (!GameVersion.TryParse(d.Since, out _, out _, out _)) r.Error(at + "versión de alta '" + d.Since + "' ilegible.");
                else if (GameVersion.Compare(d.Since, GameVersion.Current) > 0) r.Error(at + "versión de alta " + d.Since + " posterior a la que se ejecuta (" + GameVersion.Current + ").");
                if (d.Kind == PersistenceKind.Record)
                {
                    records++;
                    if (!names.Add("R|" + d.Name)) r.Error(at + "nombre de registro repetido.");
                    if (!sections.Contains(d.Section)) r.Error(at + "sección '" + d.Section + "' inexistente.");
                    else used.Add(d.Section);
                    if (d.Until.Length > 0) r.Error(at + "un registro vigente no lleva versión de retirada.");
                }
                else
                {
                    if (d.Legacy) r.Error(at + "un registro retirado no pasa al legado.");
                    if (d.Until.Length > 0)
                    {
                        if (!GameVersion.TryParse(d.Until, out _, out _, out _)) r.Error(at + "versión de retirada '" + d.Until + "' ilegible.");
                        else if (GameVersion.Compare(d.Until, d.Since) <= 0) r.Error(at + "la retirada no es posterior al alta.");
                    }
                }
            }

            if (records == 0) r.Error("persistence.json: sin registros.");
            foreach (string s in sections)
            {
                if (!used.Contains(s)) r.Error("persistence.json [" + s + "]: sección sin registros.");
            }
        }

        private static bool WellFormedKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > MaxKey || key.IndexOf('.') <= 0 || key[key.Length - 1] == '.') return false;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_')) return false;
            }

            return true;
        }
    }
}
