using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Fondo cuadriculado de plano de mando, azul marino en el tema Core (0.0.93): líneas finas cada celda y líneas
    /// mayores cada cinco. Se compone con elementos de 1 px (sin texturas ni sombreadores),
    /// reconstruidos solo cuando cambia el tamaño del panel.
    /// </summary>
    internal sealed class GridBackground : VisualElement
    {
        private const float Cell = 24f;
        private const int MajorEvery = 5;

        private static readonly Color Minor = new Color(0.071f, 0.102f, 0.133f, 1f);
        private static readonly Color Major = new Color(0.094f, 0.137f, 0.18f, 1f);

        private readonly List<VisualElement> _lines = new List<VisualElement>();
        private Vector2 _builtFor;

        public GridBackground()
        {
            AddToClassList("cc-grid");
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            Vector2 size = evt.newRect.size;
            if (Mathf.Approximately(size.x, _builtFor.x) && Mathf.Approximately(size.y, _builtFor.y)) return;
            _builtFor = size;
            int columns = Mathf.CeilToInt(size.x / Cell) + 1;
            int rows = Mathf.CeilToInt(size.y / Cell) + 1;
            int needed = columns + rows;
            while (_lines.Count < needed)
            {
                var line = new VisualElement { pickingMode = PickingMode.Ignore };
                line.style.position = Position.Absolute;
                _lines.Add(line);
                Add(line);
            }

            for (int i = 0; i < _lines.Count; i++)
            {
                VisualElement line = _lines[i];
                if (i >= needed)
                {
                    line.style.display = DisplayStyle.None;
                    continue;
                }

                line.style.display = DisplayStyle.Flex;
                bool vertical = i < columns;
                int index = vertical ? i : i - columns;
                float offset = index * Cell;
                line.style.backgroundColor = index % MajorEvery == 0 ? Major : Minor;
                if (vertical)
                {
                    line.style.left = offset;
                    line.style.top = 0;
                    line.style.width = 1;
                    line.style.height = Length.Percent(100);
                }
                else
                {
                    line.style.left = 0;
                    line.style.top = offset;
                    line.style.width = Length.Percent(100);
                    line.style.height = 1;
                }
            }
        }
    }
}
