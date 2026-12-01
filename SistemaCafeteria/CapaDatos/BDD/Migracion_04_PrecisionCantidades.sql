-- ============================================================================
-- MIGRACIÓN 04 · Precisión de cantidades convertidas (RNF-01)
-- Versión 1.0 · 30/11/2026 · RI-06 (scripts SQL versionados)
--
-- Motivo: CP-NFUN-01. Las recetas se capturan con 3 decimales en su propia unidad
--         (ej. 12.5 g de café), pero el inventario se lleva en la unidad del insumo
--         (kg). Con DECIMAL(12,3) el consumo 12.5 g = 0.0125 kg se guardaba como
--         0.013 kg y 0.4 g = 0.0004 kg como 0.000 kg (no se descontaba).
--         Con 6 decimales la conversión g→kg / ml→L de cualquier cantidad de receta
--         de 3 decimales es exacta (0.001 g = 0.000001 kg).
--
-- Solo AMPLÍA columnas de cantidad de inventario (DECIMAL(12,3) → DECIMAL(15,6)):
-- no cambia ningún valor existente (0.955 sigue siendo 0.955000) y conserva la
-- misma parte entera (9 dígitos). Las cantidades que el usuario captura
-- (Merma.cantidad, DetalleReceta.cantidad, stock mínimo/máximo) siguen en 3 decimales.
--
-- Seguro de ejecutar varias veces (MODIFY deja la misma definición).
-- ============================================================================

USE cafeteria_db;

ALTER TABLE Lote
    MODIFY COLUMN cantidad_inicial    DECIMAL(15,6) NOT NULL,
    MODIFY COLUMN cantidad_disponible DECIMAL(15,6) NOT NULL;

ALTER TABLE MovimientoInventario
    MODIFY COLUMN cantidad DECIMAL(15,6) NOT NULL;

ALTER TABLE HistorialRecetaVenta
    MODIFY COLUMN cantidad_consumida DECIMAL(15,6) NOT NULL;

-- Verificación
SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND ((TABLE_NAME = 'Lote' AND COLUMN_NAME IN ('cantidad_inicial', 'cantidad_disponible'))
    OR (TABLE_NAME = 'MovimientoInventario' AND COLUMN_NAME = 'cantidad')
    OR (TABLE_NAME = 'HistorialRecetaVenta' AND COLUMN_NAME = 'cantidad_consumida'))
ORDER BY TABLE_NAME, COLUMN_NAME;
