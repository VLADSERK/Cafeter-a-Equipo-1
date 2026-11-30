using System;
using System.Collections.Generic;
using CapaDatos;
using CapaEntidades;

namespace CapaLogica
{
    public class AutorizacionMermaNegocio
    {
        private readonly AutorizacionMermaDatos _datos = new();

        /// <summary>Bandeja de mermas pendientes (solo Administrador, RNF-10).</summary>
        public List<Merma> ObtenerPendientes()
        {
            var permiso = Permisos.Verificar(Operacion.AutorizarMerma);
            if (!permiso.Exito)
                throw new UnauthorizedAccessException(permiso.Mensaje);

            return _datos.ObtenerMermasPendientes();
        }

        /// <summary>Mermas autorizadas disponibles para reversión (RNF-07).</summary>
        public List<Merma> ObtenerAutorizadas()
        {
            var permiso = Permisos.Verificar(Operacion.AutorizarMerma);
            if (!permiso.Exito)
                throw new UnauthorizedAccessException(permiso.Mensaje);

            return _datos.ObtenerMermasAutorizadas();
        }

        public (bool Exito, string Mensaje) ResolverSolicitud(int idMerma, bool aprobar, string? observaciones)
        {
            var permiso = Permisos.Verificar(Operacion.AutorizarMerma);
            if (!permiso.Exito)
                return permiso;

            if (idMerma <= 0)
                return (false, "Selecciona una merma válida de la lista.");

            try
            {
                var resultado = _datos.ResolverMerma(idMerma, SesionActual.IdUsuario, aprobar, observaciones);

                if (!resultado.Exito)
                    return (false, resultado.Mensaje);

                string accion = aprobar ? "autorizada y aplicada al inventario" : "rechazada";
                return (true, $"La merma #MRM-{idMerma:000} fue {accion} exitosamente.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al procesar la autorización en MySQL:\n{ex.Message}");
            }
        }

        /// <summary>
        /// Revierte una merma autorizada dejando rastro vinculante en MovimientoInventario (RNF-07).
        /// </summary>
        public (bool Exito, string Mensaje) RevertirMerma(int idMerma, string motivo, int idAdminAutoriza, string nombreAdmin)
        {
            var permiso = Permisos.Verificar(Operacion.AutorizarMerma);
            if (!permiso.Exito)
                return permiso;

            if (idMerma <= 0)
                return (false, "Selecciona una merma válida de la lista.");

            if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 5)
                return (false, "Escribe el motivo de la reversión (mínimo 5 caracteres).");

            try
            {
                string motivoFinal = $"{motivo.Trim()} (autorizó: {nombreAdmin})";
                return _datos.RevertirMerma(idMerma, idAdminAutoriza, motivoFinal);
            }
            catch (Exception ex)
            {
                return (false, $"Error al revertir la merma en MySQL:\n{ex.Message}");
            }
        }
    }
}