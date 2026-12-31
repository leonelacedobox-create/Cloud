using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Sección del panel AJUSTES DE MANDO (0.0.71).</summary>
    public enum SettingSection
    {
        /// <summary>AUDIO: volúmenes y silencio de las señales.</summary>
        Audio = 0,

        /// <summary>PANTALLA: escala, contraste, parpadeo y elementos de la consola.</summary>
        Display = 1,

        /// <summary>RADIO: partes que muestra la consola, líneas retenidas y transcripción.</summary>
        Radio = 2,

        /// <summary>CAMPAÑA: velocidad al abrir, pausa sin foco y autoguardado.</summary>
        Campaign = 3,

        /// <summary>TECLADO: atajos de la consola.</summary>
        Keys = 4,

        /// <summary>RENDIMIENTO: cadencia de los paneles, presupuesto de simulación por cuadro y medición (0.0.79).</summary>
        Performance = 5,
    }

    /// <summary>Clase de valor de un ajuste.</summary>
    public enum SettingKind
    {
        /// <summary>Activado o desactivado.</summary>
        Toggle = 0,

        /// <summary>Cifra entre un mínimo y un máximo, con paso.</summary>
        Range = 1,

        /// <summary>Una opción de una lista cerrada.</summary>
        Choice = 2,

        /// <summary>Tecla de un atajo (nombre de tecla de <see cref="SettingKeys"/>).</summary>
        Key = 3,
    }

    /// <summary>Opción de un ajuste de lista: valor interno y rótulo visible.</summary>
    public sealed class SettingOption
    {
        public SettingOption(string value, string label)
        {
            Value = value;
            Label = label;
        }

        public string Value { get; }

        public string Label { get; }
    }

    /// <summary>
    /// Entrada de settings.json (0.0.71): un ajuste de la consola de mando con su sección, su clase, su valor de
    /// reglamento y, según la clase, su intervalo, sus opciones o su tecla.
    /// </summary>
    public sealed class SettingDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public SettingSection Section { get; set; }

        public SettingKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>Valor de reglamento de un ajuste Toggle.</summary>
        public bool DefaultOn { get; set; }

        /// <summary>Valor de reglamento de un ajuste Range.</summary>
        public double DefaultNumber { get; set; }

        public double Min { get; set; }

        public double Max { get; set; }

        public double Step { get; set; } = 1;

        /// <summary>Unidad de un ajuste Range ("%", "S").</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>Valor de reglamento de un ajuste Choice (valor de una opción) o Key (nombre de tecla).</summary>
        public string DefaultValue { get; set; } = string.Empty;

        public IReadOnlyList<SettingOption> Options { get; set; } = Array.Empty<SettingOption>();

        /// <summary>Posición en el catálogo ordenado (la asigna el cargador).</summary>
        public int Index { get; set; }

        public int OptionIndex(string value)
        {
            for (int i = 0; i < Options.Count; i++)
            {
                if (string.Equals(Options[i].Value, value, StringComparison.Ordinal)) return i;
            }

            return -1;
        }
    }

    /// <summary>
    /// Teclas admitidas en los atajos (nombres de UnityEngine.KeyCode, que la capa de motor traduce) y su rótulo.
    /// ESC queda reservada: cierra el panel de ajustes y cancela una reasignación.
    /// </summary>
    public static class SettingKeys
    {
        public const string Reserved = "Escape";

        private static readonly string[] Names =
        {
            "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
            "Alpha0", "Alpha1", "Alpha2", "Alpha3", "Alpha4", "Alpha5", "Alpha6", "Alpha7", "Alpha8", "Alpha9",
            "Keypad0", "Keypad1", "Keypad2", "Keypad3", "Keypad4", "Keypad5", "Keypad6", "Keypad7", "Keypad8", "Keypad9",
            "KeypadPlus", "KeypadMinus", "KeypadEnter",
            "Space", "Return", "Tab", "Backspace", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
            "UpArrow", "DownArrow", "LeftArrow", "RightArrow",
            "Minus", "Equals", "Comma", "Period", "Slash", "Backslash", "LeftBracket", "RightBracket", "Semicolon", "Quote", "BackQuote",
        };

        private static readonly HashSet<string> Set = new HashSet<string>(Names, StringComparer.Ordinal);

        public static IReadOnlyList<string> All => Names;

        public static bool IsAllowed(string key) => key != null && Set.Contains(key);

        /// <summary>Rótulo de la tecla en la consola: "F5", "ESPACIO", "1", "TECLADO 4", "↑".</summary>
        public static string Label(string key)
        {
            if (string.IsNullOrEmpty(key)) return "SIN TECLA";
            if (key.StartsWith("Alpha", StringComparison.Ordinal) && key.Length == 6) return key.Substring(5);
            if (key.StartsWith("Keypad", StringComparison.Ordinal) && key.Length == 7) return "TECLADO " + key.Substring(6);
            switch (key)
            {
                case "Escape": return "ESC";
                case "Space": return "ESPACIO";
                case "Return": return "INTRO";
                case "KeypadEnter": return "INTRO NUMÉRICO";
                case "KeypadPlus": return "TECLADO +";
                case "KeypadMinus": return "TECLADO −";
                case "Tab": return "TAB";
                case "Backspace": return "RETROCESO";
                case "Insert": return "INSERT";
                case "Delete": return "SUPR";
                case "Home": return "INICIO";
                case "End": return "FIN";
                case "PageUp": return "RE PÁG";
                case "PageDown": return "AV PÁG";
                case "UpArrow": return "↑";
                case "DownArrow": return "↓";
                case "LeftArrow": return "←";
                case "RightArrow": return "→";
                case "Minus": return "-";
                case "Equals": return "=";
                case "Comma": return ",";
                case "Period": return ".";
                case "Slash": return "/";
                case "Backslash": return "\\";
                case "LeftBracket": return "[";
                case "RightBracket": return "]";
                case "Semicolon": return ";";
                case "Quote": return "'";
                case "BackQuote": return "º";
                default: return key.ToUpperInvariant();
            }
        }
    }
}
