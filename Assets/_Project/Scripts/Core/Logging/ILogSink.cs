namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Destino de los partes de radio (consola de Unity, archivo de transcripción,
    /// consola sin cabeza, panel de radio de la interfaz desde 0.0.6).
    /// Recibe cada emisión aceptada, incluidas las repeticiones consolidadas
    /// (<see cref="LogEntry.Repeat"/> &gt; 1). Un destino que lanza una excepción no
    /// interrumpe la simulación: el registro la contabiliza y continúa.
    /// </summary>
    public interface ILogSink
    {
        void Write(in LogEntry entry);
    }
}
