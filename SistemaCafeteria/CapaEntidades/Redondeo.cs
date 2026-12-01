using System;

namespace CapaEntidades
{
    /// <summary>
    /// Reglas de precisión compartidas por todas las capas.
    /// RNF-08: importes en pesos con 2 decimales y redondeo comercial Half-Up
    ///         (MidpointRounding.AwayFromZero). Math.Round por defecto usa el redondeo
    ///         bancario (ToEven), que NO cumple el requisito: 2.345 → 2.34 en vez de 2.35.
    /// RNF-01: cantidades capturadas (recepción, mermas, recetas) con 3 decimales en su propia unidad.
    ///         Las cantidades convertidas (ej. 12.5 g → 0.0125 kg) se conservan con 6 decimales
    ///         para que la conversión g→kg / ml→L de una receta de 3 decimales sea exacta
    ///         (0.001 g = 0.000001 kg) y no se pierdan ni se inflen cantidades pequeñas.
    /// </summary>
    public static class Redondeo
    {
        public const int DecimalesImporte = 2;
        public const int DecimalesCantidad = 3;
        public const int DecimalesCantidadInterna = 6;

        /// <summary>Redondea un importe en MXN a 2 decimales (Half-Up).</summary>
        public static decimal Importe(decimal valor) =>
            Math.Round(valor, DecimalesImporte, MidpointRounding.AwayFromZero);

        /// <summary>Redondea una cantidad de inventario o receta a 3 decimales (Half-Up).</summary>
        public static decimal Cantidad(decimal valor) =>
            Math.Round(valor, DecimalesCantidad, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Cantidad de inventario ya convertida a la unidad del insumo (consumos por venta, saldos de kardex):
        /// 6 decimales, suficiente para que la conversión de una receta de 3 decimales no pierda nada.
        /// </summary>
        public static decimal CantidadInterna(decimal valor) =>
            Math.Round(valor, DecimalesCantidadInterna, MidpointRounding.AwayFromZero);

        /// <summary>Redondeo Half-Up a un número arbitrario de decimales (porcentajes, costos de referencia).</summary>
        public static decimal A(decimal valor, int decimales) =>
            Math.Round(valor, decimales, MidpointRounding.AwayFromZero);

        /// <summary>True si el valor tiene más decimales significativos de los permitidos.</summary>
        public static bool ExcedeDecimales(decimal valor, int decimales) =>
            decimal.Round(valor, decimales, MidpointRounding.AwayFromZero) != valor;
    }
}
