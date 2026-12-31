using System;
using Retaguardia.Core.Logging;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Aplicación en pantalla de la respuesta de emergencia (0.0.82, <see cref="EmergencyFeedback"/>): capas de destaque
    /// que no reciben el puntero y solo cambian de estilo cuando cambia su nivel cuantizado, para que el pulso por cuadro
    /// cueste unas pocas asignaciones de estilo y ninguna reserva de memoria.
    /// </summary>
    internal static class EmergencyCue
    {
        /// <summary>Escalones de opacidad del destaque (cambios menores no tocan el estilo).</summary>
        public const float Steps = 48f;

        /// <summary>Capa absoluta de destaque (filo rojo sobre una tarjeta o marca), apagada.</summary>
        public static VisualElement Overlay(string className = "emergency-pulse")
        {
            VisualElement e = Ui.Box(className);
            e.pickingMode = PickingMode.Ignore;
            e.style.display = DisplayStyle.None;
            return e;
        }

        /// <summary>Enciende la capa con el nivel dado (0 la apaga).</summary>
        public static void Apply(VisualElement overlay, float level)
        {
            if (overlay == null) return;
            float q = (float)Math.Round(Math.Max(0f, Math.Min(1f, level)) * Steps) / Steps;
            DisplayStyle display = q > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            StyleEnum<DisplayStyle> shown = overlay.style.display;
            if (shown.keyword != StyleKeyword.Undefined || shown.value != display) overlay.style.display = display;
            if (q > 0 && Math.Abs(overlay.style.opacity.value - q) > 1e-4f) overlay.style.opacity = q;
        }

        /// <summary>Clase de precedencia del filo de la radio.</summary>
        public static void EdgeClass(VisualElement e, Precedence p)
        {
            Ui.Toggle(e, "radio__edge--o", p == Precedence.Immediate);
            Ui.Toggle(e, "radio__edge--z", p >= Precedence.Flash);
        }
    }
}
