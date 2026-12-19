using System;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Línea de ayuda contextual: en ejecución UI Toolkit no muestra "tooltip", así que la
    /// descripción del elemento bajo el puntero se publica en la cabecera de la consola.
    /// </summary>
    internal sealed class HintLine
    {
        private readonly Label _label;
        private object _owner;
        private Func<string> _source;

        public HintLine(Label label)
        {
            _label = label;
        }

        public void Attach(VisualElement element, Func<string> text)
        {
            element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _owner = element;
                _source = text;
                Ui.SetText(_label, text());
            });
            element.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_owner != element) return;
                _owner = null;
                _source = null;
                Ui.SetText(_label, string.Empty);
            });
        }

        /// <summary>Reevalúa la ayuda activa (el contenido puede cambiar mientras el puntero sigue encima).</summary>
        public void Refresh()
        {
            if (_source != null) Ui.SetText(_label, _source());
        }
    }
}
