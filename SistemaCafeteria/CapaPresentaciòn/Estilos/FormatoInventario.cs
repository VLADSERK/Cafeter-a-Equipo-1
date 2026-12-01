using System.Globalization;

namespace CapaPresentacion.Estilos
{
    /// <summary>
    /// Formato único de cantidades de inventario para todas las pantallas (inventario del cajero,
    /// del Administrador, mermas, autorizaciones, kardex y reportes): al menos 3 decimales cuando existen
    /// (RNF-01) y hasta 6 cuando la cantidad proviene de una conversión (ej. 12.5 g → 0.0125 kg), sin
    /// redondear ni truncar, con separador de miles es-MX. Así un mismo lote muestra el mismo texto en todas.
    /// </summary>
    public static class FormatoInventario
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");

        public static string Numero(decimal valor) => valor.ToString("#,##0.######", Mx);

        public static string Cantidad(decimal valor, string? unidad)
            => string.IsNullOrWhiteSpace(unidad) ? Numero(valor) : $"{Numero(valor)} {unidad}";
    }
}
