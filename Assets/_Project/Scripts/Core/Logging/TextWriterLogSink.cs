using System;
using System.IO;
using System.Text;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Destino de texto plano: consola sin cabeza o archivo de transcripción de radio.
    /// Vacía el búfer en cada parte INMEDIATO o FLASH para no perder tráfico crítico
    /// si el proceso termina de forma abrupta.
    /// </summary>
    public sealed class TextWriterLogSink : ILogSink, IDisposable
    {
        private readonly TextWriter _writer;
        private readonly bool _ownsWriter;
        private readonly StringBuilder _line = new StringBuilder(160);
        private bool _disposed;

        public TextWriterLogSink(TextWriter writer, bool ownsWriter, Precedence minimumPrecedence = Precedence.Routine,
            bool flushEveryLine = false)
        {
            _writer = Guard.NotNull(writer, nameof(writer));
            _ownsWriter = ownsWriter;
            MinimumPrecedence = minimumPrecedence;
            FlushEveryLine = flushEveryLine;
        }

        public Precedence MinimumPrecedence { get; set; }

        public bool FlushEveryLine { get; set; }

        public long LinesWritten { get; private set; }

        /// <summary>Abre (o crea) un archivo de transcripción UTF-8 y escribe su cabecera.</summary>
        public static TextWriterLogSink OpenTranscript(string path, string sessionLabel)
        {
            Guard.NotNullOrWhiteSpace(path, nameof(path));
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var writer = new StreamWriter(path, append: false, encoding: new UTF8Encoding(false));
            writer.WriteLine(RadioFormatter.TranscriptHeader(sessionLabel));
            return new TextWriterLogSink(writer, ownsWriter: true);
        }

        public void Write(in LogEntry entry)
        {
            if (_disposed || entry.Precedence < MinimumPrecedence)
            {
                return;
            }

            _line.Clear();
            RadioFormatter.Append(entry, _line);
            _writer.WriteLine(_line.ToString());
            LinesWritten++;

            if (FlushEveryLine || entry.Precedence >= Precedence.Immediate)
            {
                _writer.Flush();
            }
        }

        public void Flush()
        {
            if (!_disposed)
            {
                _writer.Flush();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _writer.Flush();
            _disposed = true;
            if (_ownsWriter)
            {
                _writer.Dispose();
            }
        }
    }
}
