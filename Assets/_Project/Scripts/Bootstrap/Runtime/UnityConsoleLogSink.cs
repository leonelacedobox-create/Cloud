using System.Text;
using Retaguardia.Core.Logging;
using UnityEngine;

namespace Retaguardia.Bootstrap
{
    /// <summary>
    /// Reenvía los partes de radio a la consola de Unity, sin traza de pila (son eventos
    /// de juego, no errores de código). INMEDIATO y FLASH se emiten como advertencia para
    /// destacarlos; las fallas de código siguen apareciendo como errores normales.
    /// </summary>
    public sealed class UnityConsoleLogSink : ILogSink
    {
        private readonly StringBuilder _line = new StringBuilder(160);

        public UnityConsoleLogSink(Precedence minimumPrecedence)
        {
            MinimumPrecedence = minimumPrecedence;
        }

        public Precedence MinimumPrecedence { get; set; }

        public void Write(in LogEntry entry)
        {
            if (entry.Precedence < MinimumPrecedence)
            {
                return;
            }

            _line.Clear();
            _line.Append("[RADIO] ");
            RadioFormatter.Append(entry, _line);

            LogType type = entry.Precedence >= Precedence.Immediate ? LogType.Warning : LogType.Log;
            Debug.LogFormat(type, LogOption.NoStacktrace, null, "{0}", _line.ToString());
        }
    }
}
