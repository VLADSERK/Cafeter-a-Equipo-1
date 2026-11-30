using System;
using System.Collections.Generic;
using CapaEntidades;
using MySql.Data.MySqlClient;

namespace CapaDatos
{
    public class AutorizacionMermaDatos
    {
        /// <summary>
        /// Lista las mermas que exceden el límite económico y esperan autorización del Administrador.
        /// </summary>
        public List<Merma> ObtenerMermasPendientes()
        {
            const string sql = @"
                SELECT m.id_merma, m.id_insumo, m.id_lote, m.id_usuario_registra,
                       m.cantidad, m.motivo, m.descripcion, m.fecha_merma,
                       m.costo_estimado, m.estado,
                       i.nombre       AS nombre_insumo,
                       um.abreviatura AS unidad_abrev,
                       l.codigo_lote,
                       u.nombre       AS nombre_usuario_registra
                FROM Merma m
                INNER JOIN Insumo       i  ON i.id_insumo  = m.id_insumo
                INNER JOIN UnidadMedida um ON um.id_unidad = i.id_unidad
                INNER JOIN Usuario      u  ON u.id_usuario = m.id_usuario_registra
                LEFT  JOIN Lote         l  ON l.id_lote    = m.id_lote
                WHERE m.estado = 'Pendiente'
                ORDER BY m.fecha_merma ASC;";

            return ConsultarMermas(sql);
        }

        /// <summary>
        /// Lista las mermas autorizadas que aún no han sido revertidas (RNF-07).
        /// </summary>
        public List<Merma> ObtenerMermasAutorizadas()
        {
            const string sql = @"
                SELECT m.id_merma, m.id_insumo, m.id_lote, m.id_usuario_registra,
                       m.cantidad, m.motivo, m.descripcion, m.fecha_merma,
                       m.costo_estimado, m.estado,
                       i.nombre       AS nombre_insumo,
                       um.abreviatura AS unidad_abrev,
                       l.codigo_lote,
                       u.nombre       AS nombre_usuario_registra
                FROM Merma m
                INNER JOIN Insumo       i  ON i.id_insumo  = m.id_insumo
                INNER JOIN UnidadMedida um ON um.id_unidad = i.id_unidad
                INNER JOIN Usuario      u  ON u.id_usuario = m.id_usuario_registra
                LEFT  JOIN Lote         l  ON l.id_lote    = m.id_lote
                WHERE m.estado = 'Autorizada'
                  AND NOT EXISTS (
                      SELECT 1
                      FROM MovimientoInventario mi
                      WHERE mi.id_merma = m.id_merma
                        AND mi.tipo = 'REVERSION'
                  )
                ORDER BY m.fecha_merma DESC;";

            return ConsultarMermas(sql);
        }

        private static List<Merma> ConsultarMermas(string sql)
        {
            var lista = new List<Merma>();

            using var conn = ConexionMySql.ObtenerConexion();
            using var cmd = new MySqlCommand(sql, conn);
            using var reader = cmd.ExecuteReader();

            int ordLote = reader.GetOrdinal("id_lote");
            int ordDescripcion = reader.GetOrdinal("descripcion");
            int ordCodigoLote = reader.GetOrdinal("codigo_lote");

            while (reader.Read())
            {
                lista.Add(new Merma
                {
                    IdMerma = reader.GetInt32("id_merma"),
                    IdInsumo = reader.GetInt32("id_insumo"),
                    IdLote = reader.IsDBNull(ordLote) ? null : reader.GetInt32(ordLote),
                    IdUsuarioRegistra = reader.GetInt32("id_usuario_registra"),
                    Cantidad = reader.GetDecimal("cantidad"),
                    Motivo = reader.GetString("motivo"),
                    Descripcion = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
                    FechaMerma = reader.GetDateTime("fecha_merma"),
                    CostoEstimado = reader.GetDecimal("costo_estimado"),
                    Estado = reader.GetString("estado"),
                    NombreInsumo = reader.GetString("nombre_insumo"),
                    UnidadAbreviatura = reader.GetString("unidad_abrev"),
                    CodigoLote = reader.IsDBNull(ordCodigoLote) ? "No identificado (PEPS)" : reader.GetString(ordCodigoLote),
                    NombreUsuarioRegistra = reader.GetString("nombre_usuario_registra")
                });
            }

            return lista;
        }

        /// <summary>
        /// Aprueba o rechaza una merma pendiente.
        /// - Aprobar: vuelve a validar stock (FOR UPDATE), descuenta del lote (o de varios en orden PEPS
        ///   si la merma no trae lote) y registra el movimiento MERMA en el kardex.
        /// - Rechazar: solo cambia el estado; el inventario no se toca.
        /// Todo ocurre en una sola transacción.
        /// </summary>
        public (bool Exito, string Mensaje) ResolverMerma(int idMerma, int idAdmin, bool aprobar, string? observaciones)
        {
            using var conn = ConexionMySql.ObtenerConexion();
            using var tx = conn.BeginTransaction();

            try
            {
                if (!EsAdministradorActivo(conn, tx, idAdmin))
                {
                    tx.Rollback();
                    return (false, "Solo un Administrador activo puede autorizar o rechazar mermas.");
                }

                const string sqlMerma = @"
                    SELECT id_insumo, id_lote, cantidad, motivo, estado
                    FROM Merma
                    WHERE id_merma = @id_merma
                    FOR UPDATE;";

                int idInsumo;
                int? idLote;
                decimal cantidad;
                string motivo;
                string estadoActual;

                using (var cmdMerma = new MySqlCommand(sqlMerma, conn, tx))
                {
                    cmdMerma.Parameters.AddWithValue("@id_merma", idMerma);
                    using var reader = cmdMerma.ExecuteReader();

                    if (!reader.Read())
                    {
                        reader.Close();
                        tx.Rollback();
                        return (false, "La merma indicada no existe.");
                    }

                    int ordLote = reader.GetOrdinal("id_lote");
                    idInsumo = reader.GetInt32("id_insumo");
                    idLote = reader.IsDBNull(ordLote) ? null : reader.GetInt32(ordLote);
                    cantidad = reader.GetDecimal("cantidad");
                    motivo = reader.GetString("motivo");
                    estadoActual = reader.GetString("estado");
                }

                if (estadoActual != "Pendiente")
                {
                    tx.Rollback();
                    return (false, $"La merma ya fue {estadoActual.ToLower()} anteriormente.");
                }

                bool hayObservaciones = !string.IsNullOrWhiteSpace(observaciones);

                if (!aprobar)
                {
                    string sqlRechazar = $@"
                        UPDATE Merma
                        SET estado = 'Rechazada',
                            id_usuario_autoriza = @id_admin
                            {(hayObservaciones ? ", descripcion = LEFT(CONCAT_WS(' | ', descripcion, CONCAT('Rechazo: ', @obs)), 255)" : "")}
                        WHERE id_merma = @id_merma;";

                    using (var cmdRechazar = new MySqlCommand(sqlRechazar, conn, tx))
                    {
                        cmdRechazar.Parameters.AddWithValue("@id_admin", idAdmin);
                        if (hayObservaciones)
                            cmdRechazar.Parameters.AddWithValue("@obs", observaciones!.Trim());
                        cmdRechazar.Parameters.AddWithValue("@id_merma", idMerma);
                        cmdRechazar.ExecuteNonQuery();
                    }

                    tx.Commit();
                    return (true, "Merma rechazada. El inventario no se modificó.");
                }

                string textoMov = hayObservaciones
                    ? $"Merma autorizada por administrador ({motivo}): {observaciones!.Trim()}"
                    : $"Merma autorizada por administrador ({motivo})";

                try
                {
                    DescuentoMerma.Aplicar(conn, tx, idMerma, idInsumo, idLote, cantidad, idAdmin, textoMov, DateTime.Now);
                }
                catch (InvalidOperationException ex)
                {
                    tx.Rollback();
                    return (false, $"No se pudo autorizar la merma. {ex.Message}");
                }

                const string sqlAutorizar = @"
                    UPDATE Merma
                    SET estado = 'Autorizada',
                        id_usuario_autoriza = @id_admin
                    WHERE id_merma = @id_merma;";

                using (var cmdAut = new MySqlCommand(sqlAutorizar, conn, tx))
                {
                    cmdAut.Parameters.AddWithValue("@id_admin", idAdmin);
                    cmdAut.Parameters.AddWithValue("@id_merma", idMerma);
                    cmdAut.ExecuteNonQuery();
                }

                tx.Commit();
                return (true, "Merma autorizada y descontada del inventario.");
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        /// <summary>
        /// Revierte una merma autorizada regresando el stock a sus lotes exactos de origen
        /// y registrando un movimiento REVERSION ligado al registro original sin eliminar nada (RNF-07).
        /// </summary>
        public (bool Exito, string Mensaje) RevertirMerma(int idMerma, int idAdmin, string motivoReversion)
        {
            using var conn = ConexionMySql.ObtenerConexion();
            using var tx = conn.BeginTransaction();

            try
            {
                if (!EsAdministradorActivo(conn, tx, idAdmin))
                {
                    tx.Rollback();
                    return (false, "Solo un Administrador activo puede revertir mermas.");
                }

                // 1. Bloquear la merma y verificar que esté Autorizada
                string estadoActual;
                string? descripcionActual;
                const string sqlMerma = @"
                    SELECT estado, descripcion
                    FROM Merma
                    WHERE id_merma = @id_merma
                    FOR UPDATE;";

                using (var cmdMerma = new MySqlCommand(sqlMerma, conn, tx))
                {
                    cmdMerma.Parameters.AddWithValue("@id_merma", idMerma);
                    using var reader = cmdMerma.ExecuteReader();
                    if (!reader.Read())
                    {
                        reader.Close();
                        tx.Rollback();
                        return (false, "La merma indicada no existe.");
                    }

                    estadoActual = reader.GetString("estado");
                    int ordDesc = reader.GetOrdinal("descripcion");
                    descripcionActual = reader.IsDBNull(ordDesc) ? null : reader.GetString(ordDesc);
                }

                if (estadoActual != "Autorizada")
                {
                    tx.Rollback();
                    return (false, $"Solo se pueden revertir mermas en estado Autorizada (estado actual: {estadoActual}).");
                }

                // 2. Evitar doble reversión
                const string sqlYaRevertida = @"
                    SELECT COUNT(*)
                    FROM MovimientoInventario
                    WHERE id_merma = @id_merma
                      AND tipo = 'REVERSION';";
                using (var cmdCheck = new MySqlCommand(sqlYaRevertida, conn, tx))
                {
                    cmdCheck.Parameters.AddWithValue("@id_merma", idMerma);
                    if (Convert.ToInt32(cmdCheck.ExecuteScalar()) > 0)
                    {
                        tx.Rollback();
                        return (false, "Esta merma ya fue revertida anteriormente.");
                    }
                }

                // 3. Leer los movimientos MERMA originales para restaurar cada lote afectado
                var movimientosOrigen = new List<(int IdMovimiento, int IdLote, decimal Cantidad)>();
                const string sqlMovs = @"
                    SELECT id_movimiento, id_lote, cantidad
                    FROM MovimientoInventario
                    WHERE id_merma = @id_merma
                      AND tipo = 'MERMA';";
                using (var cmdMovs = new MySqlCommand(sqlMovs, conn, tx))
                {
                    cmdMovs.Parameters.AddWithValue("@id_merma", idMerma);
                    using var reader = cmdMovs.ExecuteReader();
                    while (reader.Read())
                    {
                        movimientosOrigen.Add((
                            reader.GetInt32("id_movimiento"),
                            reader.GetInt32("id_lote"),
                            reader.GetDecimal("cantidad")));
                    }
                }

                if (movimientosOrigen.Count == 0)
                {
                    tx.Rollback();
                    return (false, "No se encontraron movimientos de descuento asociados a esta merma.");
                }

                // 4. Reintegrar cantidades al lote e insertar movimiento REVERSION vinculado (sin DELETE)
                const string sqlLote = @"
                    UPDATE Lote
                    SET cantidad_disponible = cantidad_disponible + @cantidad
                    WHERE id_lote = @id_lote;";

                const string sqlReversion = @"
                    INSERT INTO MovimientoInventario (
                        id_lote, id_usuario, id_merma, id_movimiento_origen,
                        tipo, cantidad, fecha_movimiento, observaciones
                    ) VALUES (
                        @id_lote, @id_usuario, @id_merma, @id_origen,
                        'REVERSION', @cantidad, @fecha, @observaciones
                    );";

                DateTime ahora = DateTime.Now;
                string obsMovimiento = $"Reversión de merma #MRM-{idMerma:000}: {motivoReversion.Trim()}";
                if (obsMovimiento.Length > 255)
                    obsMovimiento = obsMovimiento.Substring(0, 255);

                foreach (var mov in movimientosOrigen)
                {
                    using (var cmdLote = new MySqlCommand(sqlLote, conn, tx))
                    {
                        cmdLote.Parameters.AddWithValue("@cantidad", mov.Cantidad);
                        cmdLote.Parameters.AddWithValue("@id_lote", mov.IdLote);
                        cmdLote.ExecuteNonQuery();
                    }

                    using (var cmdRev = new MySqlCommand(sqlReversion, conn, tx))
                    {
                        cmdRev.Parameters.AddWithValue("@id_lote", mov.IdLote);
                        cmdRev.Parameters.AddWithValue("@id_usuario", idAdmin);
                        cmdRev.Parameters.AddWithValue("@id_merma", idMerma);
                        cmdRev.Parameters.AddWithValue("@id_origen", mov.IdMovimiento);
                        cmdRev.Parameters.AddWithValue("@cantidad", mov.Cantidad);
                        cmdRev.Parameters.AddWithValue("@fecha", ahora);
                        cmdRev.Parameters.AddWithValue("@observaciones", obsMovimiento);
                        cmdRev.ExecuteNonQuery();
                    }
                }

                // 5. Conservar el registro de Merma con trazabilidad en descripción y sin impacto de pérdida
                string notaReversion = $"Revertida: {motivoReversion.Trim()}";
                string nuevaDescripcion = string.IsNullOrWhiteSpace(descripcionActual)
                    ? notaReversion
                    : $"{descripcionActual} | {notaReversion}";
                if (nuevaDescripcion.Length > 255)
                    nuevaDescripcion = nuevaDescripcion.Substring(0, 255);

                const string sqlActualizarMerma = @"
                    UPDATE Merma
                    SET estado = 'Rechazada',
                        id_usuario_autoriza = @id_admin,
                        descripcion = @descripcion
                    WHERE id_merma = @id_merma;";

                using (var cmdUpd = new MySqlCommand(sqlActualizarMerma, conn, tx))
                {
                    cmdUpd.Parameters.AddWithValue("@id_admin", idAdmin);
                    cmdUpd.Parameters.AddWithValue("@descripcion", nuevaDescripcion);
                    cmdUpd.Parameters.AddWithValue("@id_merma", idMerma);
                    cmdUpd.ExecuteNonQuery();
                }

                tx.Commit();
                return (true, $"Merma #MRM-{idMerma:000} revertida. El stock regresó a su lote y se registró la reversión en el kardex.");
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        private static bool EsAdministradorActivo(MySqlConnection conn, MySqlTransaction tx, int idAdmin)
        {
            const string sqlAdmin = @"
                SELECT COUNT(*)
                FROM Usuario u
                INNER JOIN Rol r ON r.id_rol = u.id_rol
                WHERE u.id_usuario = @id_admin
                  AND u.estado = 'Activo'
                  AND r.nombre = 'Administrador';";

            using var cmdAdmin = new MySqlCommand(sqlAdmin, conn, tx);
            cmdAdmin.Parameters.AddWithValue("@id_admin", idAdmin);
            return Convert.ToInt32(cmdAdmin.ExecuteScalar()) > 0;
        }
    }
}