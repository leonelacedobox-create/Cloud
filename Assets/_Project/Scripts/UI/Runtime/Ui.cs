using System;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Fábrica de elementos del puesto de mando. Quita las clases del tema por defecto de
    /// Unity a etiquetas y botones para que la hoja propia mande sin pelear especificidad.
    /// </summary>
    internal static class Ui
    {
        public static VisualElement Box(params string[] classes)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            return e;
        }

        public static Label Text(string text, params string[] classes)
        {
            var label = new Label(text ?? string.Empty);
            label.RemoveFromClassList(Label.ussClassName);
            label.RemoveFromClassList(TextElement.ussClassName);
            label.AddToClassList("cc-label");
            AddClasses(label, classes);
            return label;
        }

        /// <summary>0.0.72: aviso de cada pulsación de un mando, para la pulsación audible del puesto.</summary>
        public static Action Pressed;

        public static Button Command(string text, Action onClick, params string[] classes)
        {
            var button = new Button(() =>
            {
                Pressed?.Invoke();
                onClick?.Invoke();
            }) { text = text };
            button.RemoveFromClassList(Button.ussClassName);
            button.RemoveFromClassList(TextElement.ussClassName);
            button.AddToClassList("cc-button");
            button.focusable = false;
            AddClasses(button, classes);
            return button;
        }

        public static ScrollView Scroll(params string[] classes)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
            };
            AddClasses(scroll, classes);
            return scroll;
        }

        public static void SetText(Label label, string text)
        {
            text = text ?? string.Empty;
            if (!string.Equals(label.text, text, StringComparison.Ordinal)) label.text = text;
        }

        public static void SetWidthPercent(VisualElement e, double fraction)
        {
            float pct = (float)(fraction < 0 ? 0 : fraction > 1 ? 100 : fraction * 100);
            e.style.width = Length.Percent(pct);
        }

        /// <summary>Alto en porcentaje del contenedor (0.0.68: barras de serie del cuadro de mando).</summary>
        public static void SetHeightPercent(VisualElement e, double fraction)
        {
            float pct = (float)(fraction < 0 ? 0 : fraction > 1 ? 100 : fraction * 100);
            e.style.height = Length.Percent(pct);
        }

        public static void Toggle(VisualElement e, string className, bool on)
        {
            e.EnableInClassList(className, on);
        }

        public static VisualElement Panel(string title, out VisualElement body, params string[] classes)
        {
            VisualElement panel = Box("panel");
            AddClasses(panel, classes);
            panel.Add(Text(title, "cc-title"));
            body = Box("panel__body");
            panel.Add(body);
            return panel;
        }

        private static void AddClasses(VisualElement e, string[] classes)
        {
            if (classes == null) return;
            foreach (string c in classes)
            {
                if (!string.IsNullOrEmpty(c)) e.AddToClassList(c);
            }
        }
    }
}
