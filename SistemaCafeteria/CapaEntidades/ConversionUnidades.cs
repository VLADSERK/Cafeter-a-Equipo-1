using System;

namespace CapaEntidades
{
    /// <summary>
    /// Única regla de conversión de unidades (RNF-01): 1 kg = 1 000 g y 1 L = 1 000 ml.
    /// Solo convierte entre unidades del mismo tipo con una equivalencia definida
    /// (masa con masa, volumen con volumen, pieza con pieza). Entre tipos distintos, o entre
    /// unidades sin equivalencia registrada, NO se asume 1:1: la conversión se rechaza.
    /// La usan el registro de ventas, la configuración de recetas y el cálculo de disponibilidad.
    /// </summary>
    public static class ConversionUnidades
    {
        /// <summary>
        /// Equivalencia de la unidad respecto a su unidad base (kg o L).
        /// Devuelve null si la unidad no tiene equivalencia definida.
        /// </summary>
        public static decimal? FactorBase(string? abreviatura) => (abreviatura ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "g" => 0.001m,
            "kg" => 1m,
            "ml" => 0.001m,
            "l" => 1m,
            _ => null
        };

        /// <summary>
        /// Intenta obtener el factor para convertir una cantidad de la unidad "desde" a la unidad "hacia"
        /// (por ejemplo g → kg = 0.001). Devuelve false si los tipos son distintos o no hay equivalencia definida.
        /// </summary>
        public static bool TryFactor(string? abreviaturaDesde, string? tipoDesde, string? abreviaturaHacia, string? tipoHacia, out decimal factor)
        {
            factor = 0m;

            if (!string.Equals(tipoDesde?.Trim(), tipoHacia?.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;

            // Misma unidad (incluye pz → pz): equivalencia trivial
            if (string.Equals(abreviaturaDesde?.Trim(), abreviaturaHacia?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                factor = 1m;
                return true;
            }

            decimal? baseDesde = FactorBase(abreviaturaDesde);
            decimal? baseHacia = FactorBase(abreviaturaHacia);
            if (baseDesde == null || baseHacia == null)
                return false;

            factor = baseDesde.Value / baseHacia.Value;
            return true;
        }

        /// <summary>
        /// Factor para convertir una cantidad de la unidad "desde" a la unidad "hacia".
        /// </summary>
        /// <exception cref="InvalidOperationException">Si las unidades son incompatibles o no tienen equivalencia definida.</exception>
        public static decimal Factor(string abreviaturaDesde, string tipoDesde, string abreviaturaHacia, string tipoHacia)
        {
            if (TryFactor(abreviaturaDesde, tipoDesde, abreviaturaHacia, tipoHacia, out decimal factor))
                return factor;

            throw new InvalidOperationException(
                $"No existe una equivalencia definida entre \"{abreviaturaDesde}\" ({tipoDesde}) y \"{abreviaturaHacia}\" ({tipoHacia}). " +
                "Corrige la unidad en la receta (RNF-01).");
        }
    }
}
