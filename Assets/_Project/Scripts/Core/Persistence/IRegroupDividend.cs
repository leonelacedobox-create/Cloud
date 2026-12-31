namespace Retaguardia.Core.Persistence
{
    /// <summary>
    /// Ingreso que un servicio deja pendiente para la campaña siguiente (0.0.88): lo que entra en el archivo al abrirla,
    /// aparte de lo que gana la valoración del repliegue. Los grados de servicio de los hitos del mando, por ejemplo, se
    /// cuentan en la primera campaña y se inscriben e ingresan al abrir la segunda. El repliegue estratégico suma estos
    /// ingresos a su pronóstico para que el mando sepa con exactitud cuántos expedientes encontrará en el archivo.
    /// </summary>
    public interface IRegroupDividend
    {
        /// <summary>Rótulo del concepto en el pronóstico (p. ej. "HITOS DEL MANDO").</summary>
        string DividendLabel { get; }

        /// <summary>Cantidad del artículo (id de catálogo) que ingresaría al abrir la campaña siguiente si el repliegue se ejecutara ahora.</summary>
        double RegroupDividend(string itemId);
    }
}
