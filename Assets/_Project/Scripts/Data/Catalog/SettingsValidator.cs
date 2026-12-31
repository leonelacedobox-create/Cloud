using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de settings.json (0.0.71).</summary>
    internal static class SettingsValidator
    {
        public static void Validate(CatalogReader r, List<SettingDefinition> list)
        {
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            var sections = new HashSet<SettingSection>();
            for (int i = 0; i < list.Count; i++)
            {
                SettingDefinition d = list[i];
                string at = "settings.json [" + d.Id + "]: ";
                sections.Add(d.Section);
                if (d.Description.Length == 0) r.Error(at + "falta la descripción del ajuste.");
                switch (d.Kind)
                {
                    case SettingKind.Range:
                        if (d.Step <= 0) r.Error(at + "el paso de un ajuste de cifra ha de ser positivo.");
                        if (d.Max <= d.Min) r.Error(at + "el máximo ha de superar al mínimo.");
                        if (d.DefaultNumber < d.Min || d.DefaultNumber > d.Max) r.Error(at + "el valor de reglamento queda fuera del intervalo.");
                        else if (d.Step > 0 && Math.Abs(Math.Round((d.DefaultNumber - d.Min) / d.Step) * d.Step - (d.DefaultNumber - d.Min)) > 1e-9)
                            r.Error(at + "el valor de reglamento no cae en un paso del intervalo.");
                        if (d.Unit.Length == 0) r.Error(at + "un ajuste de cifra necesita unidad.");
                        if (d.Section == SettingSection.Keys) r.Error(at + "la sección TECLADO solo admite atajos.");
                        break;
                    case SettingKind.Choice:
                    {
                        if (d.Options.Count < 2) r.Error(at + "un ajuste de lista necesita al menos 2 opciones.");
                        var values = new HashSet<string>(StringComparer.Ordinal);
                        var labels = new HashSet<string>(StringComparer.Ordinal);
                        for (int k = 0; k < d.Options.Count; k++)
                        {
                            if (d.Options[k].Value.Length == 0) r.Error(at + "opción sin valor.");
                            else if (!values.Add(d.Options[k].Value)) r.Error(at + "opción repetida '" + d.Options[k].Value + "'.");
                            if (!labels.Add(d.Options[k].Label)) r.Error(at + "rótulo de opción repetido '" + d.Options[k].Label + "'.");
                        }

                        if (d.OptionIndex(d.DefaultValue) < 0) r.Error(at + "el valor de reglamento '" + d.DefaultValue + "' no es una de sus opciones.");
                        if (d.Section == SettingSection.Keys) r.Error(at + "la sección TECLADO solo admite atajos.");
                        break;
                    }
                    case SettingKind.Key:
                        if (d.Section != SettingSection.Keys) r.Error(at + "un atajo va en la sección TECLADO.");
                        if (d.DefaultValue == SettingKeys.Reserved) r.Error(at + "ESC está reservada para cerrar los ajustes.");
                        else if (!SettingKeys.IsAllowed(d.DefaultValue)) r.Error(at + "tecla desconocida '" + d.DefaultValue + "'.");
                        else if (keys.TryGetValue(d.DefaultValue, out string other)) r.Error(at + "la tecla " + SettingKeys.Label(d.DefaultValue) + " ya es de " + other + ".");
                        else keys[d.DefaultValue] = d.Id;
                        break;
                    default:
                        if (d.Section == SettingSection.Keys) r.Error(at + "la sección TECLADO solo admite atajos.");
                        break;
                }
            }

            foreach (SettingSection s in Enum.GetValues(typeof(SettingSection)))
            {
                if (!sections.Contains(s)) r.Error("settings.json: la sección " + s + " no tiene ajustes.");
            }

            foreach (string id in Required)
            {
                bool found = false;
                for (int i = 0; i < list.Count && !found; i++) found = list[i].Id == id;
                if (!found) r.Error("settings.json: falta el ajuste " + id + ", que la consola aplica.");
            }
        }

        /// <summary>Ajustes que la consola y el anfitrión leen por su identificador (SettingIds en SaveSystem).</summary>
        private static readonly string[] Required =
        {
            "set.audio.master", "set.audio.alerts", "set.audio.mute", "set.audio.background",
            "set.display.scale", "set.display.contrast", "set.display.flash", "set.display.shake", "set.display.grid", "set.display.hints", "set.display.motion",
            "set.radio.filter", "set.radio.lines", "set.radio.transcript", "set.radio.highlight",
            "set.radio.net.system", "set.radio.net.command", "set.radio.net.industry", "set.radio.net.logistics",
            "set.radio.net.combat", "set.radio.net.intel", "set.radio.net.doctrine",
            "set.campaign.speed", "set.campaign.focus", "set.campaign.autosave", "set.campaign.instruction",
            "set.perf.refresh", "set.perf.budget", "set.perf.profile",
            "set.key.settings", "set.key.search", "set.key.book", "set.key.help", "set.key.instruction", "set.key.notices", "set.key.palette",
        };
    }
}
