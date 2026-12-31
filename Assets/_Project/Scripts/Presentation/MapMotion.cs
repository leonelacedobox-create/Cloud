using System;
using System.Collections.Generic;

namespace Retaguardia.Presentation
{
    /// <summary>Marca que acaba de salir del plano (convoy llegado o perdido) y se desvanece en su última posición.</summary>
    public struct MapGhost
    {
        public int Key;
        public double X;
        public double Y;
        public double Alpha;
    }

    /// <summary>
    /// Transiciones del plano de operaciones (0.0.81), en C# puro: las marcas móviles se deslizan hacia la posición de la
    /// última lectura en vez de saltar (aproximación exponencial con constante <see cref="PositionSeconds"/>), aparecen y se
    /// desvanecen en <see cref="FadeSeconds"/>, y los tonos de las rutas y del tiempo cambian en <see cref="ShadeSeconds"/>.
    /// Un salto mayor que <see cref="SnapDistance"/> (cambio de tramo lejano, carga de partida) se coloca sin deslizar.
    /// Desactivado (ajuste TRANSICIONES SUAVES), todo se coloca al instante. No toca la simulación.
    /// </summary>
    public sealed class MapMotion
    {
        public const double PositionSeconds = 0.30;

        public const double FadeSeconds = 0.6;

        public const double ShadeSeconds = 0.8;

        /// <summary>Salto en coordenadas normalizadas del plano por encima del cual la marca se coloca sin deslizar.</summary>
        public const double SnapDistance = 0.18;

        /// <summary>Diferencia por debajo de la cual una transición se da por terminada.</summary>
        public const double Settle = 1e-3;

        private readonly Dictionary<int, Point> _points = new Dictionary<int, Point>();
        private readonly Dictionary<int, Scalar> _scalars = new Dictionary<int, Scalar>();
        private readonly List<int> _scratch = new List<int>();
        private readonly List<MapGhost> _ghosts = new List<MapGhost>();
        private int _pass;

        /// <summary>Transiciones activas (ajuste del mando).</summary>
        public bool Enabled { get; private set; } = true;

        /// <summary>Queda algo moviéndose o cambiando de tono: el plano debe repintarse en el siguiente cuadro.</summary>
        public bool Active { get; private set; }

        /// <summary>Marcas desvaneciéndose tras salir del plano.</summary>
        public IReadOnlyList<MapGhost> Ghosts => _ghosts;

        public int PointCount => _points.Count;

        public void SetEnabled(bool enabled)
        {
            if (Enabled == enabled) return;
            Enabled = enabled;
            if (!enabled) Finish();
        }

        /// <summary>Abre una lectura del modelo: las marcas no vistas hasta <see cref="EndPass"/> salen del plano.</summary>
        public void BeginPass() => _pass++;

        /// <summary>Destino de una marca móvil en esta lectura. Una marca nueva aparece en su sitio, desde transparente.</summary>
        public void Target(int key, double x, double y)
        {
            Point p;
            if (!_points.TryGetValue(key, out p))
            {
                p = new Point { X = x, Y = y, Alpha = Enabled ? 0 : 1 };
            }
            else if (!Enabled || Math.Abs(x - p.X) > SnapDistance || Math.Abs(y - p.Y) > SnapDistance)
            {
                p.X = x;
                p.Y = y;
            }

            p.Tx = x;
            p.Ty = y;
            p.Pass = _pass;
            p.Leaving = false;
            _points[key] = p;
            if (Enabled && (p.Alpha < 1 || Math.Abs(p.Tx - p.X) > Settle || Math.Abs(p.Ty - p.Y) > Settle)) Active = true;
        }

        /// <summary>Cierra la lectura: lo no visto empieza a desvanecerse (o desaparece, sin transiciones).</summary>
        public void EndPass()
        {
            _scratch.Clear();
            foreach (KeyValuePair<int, Point> pair in _points)
            {
                if (pair.Value.Pass != _pass) _scratch.Add(pair.Key);
            }

            for (int i = 0; i < _scratch.Count; i++)
            {
                if (!Enabled)
                {
                    _points.Remove(_scratch[i]);
                    continue;
                }

                Point p = _points[_scratch[i]];
                p.Leaving = true;
                p.Pass = _pass;
                _points[_scratch[i]] = p;
                Active = true;
            }

            RebuildGhosts();
        }

        /// <summary>Posición y opacidad mostradas de una marca (falso si no existe).</summary>
        public bool TryGet(int key, out double x, out double y, out double alpha)
        {
            Point p;
            if (_points.TryGetValue(key, out p))
            {
                x = p.X;
                y = p.Y;
                alpha = p.Alpha;
                return true;
            }

            x = y = 0;
            alpha = 0;
            return false;
        }

        /// <summary>Tono mostrado de una magnitud (nivel de color de una ruta, intensidad del tiempo) hacia su destino.</summary>
        public double Shade(int key, double target)
        {
            Scalar s;
            if (!_scalars.TryGetValue(key, out s) || !Enabled)
            {
                s = new Scalar { Value = target, Target = target };
                _scalars[key] = s;
                return target;
            }

            s.Target = target;
            _scalars[key] = s;
            if (Math.Abs(s.Value - target) > Settle) Active = true;
            return s.Value;
        }

        /// <summary>Avanza las transiciones <paramref name="seconds"/> de tiempo real. Devuelve si sigue habiendo movimiento.</summary>
        public bool Step(double seconds)
        {
            if (double.IsNaN(seconds) || seconds <= 0) return Active;
            seconds = Math.Min(seconds, 0.25);
            bool active = false;
            double kMove = 1 - Math.Exp(-seconds / PositionSeconds);
            double kShade = 1 - Math.Exp(-seconds / (ShadeSeconds / 4));
            double fade = seconds / FadeSeconds;
            _scratch.Clear();
            foreach (KeyValuePair<int, Point> pair in _points) _scratch.Add(pair.Key);
            for (int i = 0; i < _scratch.Count; i++)
            {
                int key = _scratch[i];
                Point p = _points[key];
                if (p.Leaving)
                {
                    p.Alpha -= fade;
                    if (p.Alpha <= 0)
                    {
                        _points.Remove(key);
                        continue;
                    }

                    active = true;
                    _points[key] = p;
                    continue;
                }

                p.X += (p.Tx - p.X) * kMove;
                p.Y += (p.Ty - p.Y) * kMove;
                if (Math.Abs(p.Tx - p.X) <= Settle) p.X = p.Tx;
                else active = true;
                if (Math.Abs(p.Ty - p.Y) <= Settle) p.Y = p.Ty;
                else active = true;
                if (p.Alpha < 1)
                {
                    p.Alpha = Math.Min(1, p.Alpha + fade);
                    active = true;
                }

                _points[key] = p;
            }

            _scratch.Clear();
            foreach (KeyValuePair<int, Scalar> pair in _scalars) _scratch.Add(pair.Key);
            for (int i = 0; i < _scratch.Count; i++)
            {
                Scalar s = _scalars[_scratch[i]];
                s.Value += (s.Target - s.Value) * kShade;
                if (Math.Abs(s.Target - s.Value) <= Settle) s.Value = s.Target;
                else active = true;
                _scalars[_scratch[i]] = s;
            }

            Active = active;
            RebuildGhosts();
            return active;
        }

        /// <summary>Lleva todo a su destino (sin transiciones o al cambiar de partida).</summary>
        public void Finish()
        {
            _scratch.Clear();
            foreach (KeyValuePair<int, Point> pair in _points) _scratch.Add(pair.Key);
            for (int i = 0; i < _scratch.Count; i++)
            {
                Point p = _points[_scratch[i]];
                if (p.Leaving)
                {
                    _points.Remove(_scratch[i]);
                    continue;
                }

                p.X = p.Tx;
                p.Y = p.Ty;
                p.Alpha = 1;
                _points[_scratch[i]] = p;
            }

            _scratch.Clear();
            foreach (KeyValuePair<int, Scalar> pair in _scalars) _scratch.Add(pair.Key);
            for (int i = 0; i < _scratch.Count; i++)
            {
                Scalar s = _scalars[_scratch[i]];
                s.Value = s.Target;
                _scalars[_scratch[i]] = s;
            }

            Active = false;
            RebuildGhosts();
        }

        /// <summary>Olvida todas las marcas y tonos (otra partida).</summary>
        public void Clear()
        {
            _points.Clear();
            _scalars.Clear();
            _ghosts.Clear();
            Active = false;
        }

        private void RebuildGhosts()
        {
            _ghosts.Clear();
            foreach (KeyValuePair<int, Point> pair in _points)
            {
                if (pair.Value.Leaving) _ghosts.Add(new MapGhost { Key = pair.Key, X = pair.Value.X, Y = pair.Value.Y, Alpha = pair.Value.Alpha });
            }
        }

        private struct Point
        {
            public double X;
            public double Y;
            public double Tx;
            public double Ty;
            public double Alpha;
            public int Pass;
            public bool Leaving;
        }

        private struct Scalar
        {
            public double Value;
            public double Target;
        }
    }
}
