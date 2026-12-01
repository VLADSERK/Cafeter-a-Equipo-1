using System;
using System.IO;
using System.Text.RegularExpressions;
using CapaDatos;
using CapaEntidades;

namespace CapaLogica
{
    public class RespaldoNegocio
    {
        // RNF-11: límite de 1 GB y tiempo máximo de 30 minutos (1800 segundos)
        public const long TamanoMaximoBytes = 1024L * 1024L * 1024L;
        public const double TiempoMaximoSegundos = 1800.0;

        private readonly RespaldoDatos _datos = new();

        public (string Servidor, uint Puerto, string BaseDatos, string Usuario) ObtenerInfoConexion()
            => _datos.ObtenerInfoConexion();

        public ResultadoRespaldoBd GenerarRespaldo(string rutaArchivo)
        {
            var permiso = Permisos.Verificar(Operacion.GenerarReportes);
            if (!permiso.Exito)
                return new ResultadoRespaldoBd { Exito = false, Mensaje = permiso.Mensaje };

            if (string.IsNullOrWhiteSpace(rutaArchivo))
                return new ResultadoRespaldoBd { Exito = false, Mensaje = "Selecciona una ruta válida para guardar el respaldo." };

            try
            {
                var res = _datos.GenerarRespaldoSql(rutaArchivo);
                if (res.SegundosTranscurridos > TiempoMaximoSegundos)
                {
                    res.Mensaje += " (Advertencia: excedió el tiempo objetivo de 30 minutos).";
                }
                return res;
            }
            catch (Exception ex)
            {
                return new ResultadoRespaldoBd
                {
                    Exito = false,
                    Mensaje = $"Error al generar el respaldo en MySQL:\n{ex.Message}"
                };
            }
        }

        public ResultadoRespaldoBd RestaurarRespaldo(string rutaArchivo, string baseDestino)
        {
            var permiso = Permisos.Verificar(Operacion.GenerarReportes);
            if (!permiso.Exito)
                return new ResultadoRespaldoBd { Exito = false, Mensaje = permiso.Mensaje };

            if (string.IsNullOrWhiteSpace(rutaArchivo) || !File.Exists(rutaArchivo))
                return new ResultadoRespaldoBd { Exito = false, Mensaje = "Selecciona un archivo .sql existente." };

            var info = new FileInfo(rutaArchivo);
            if (info.Length == 0)
                return new ResultadoRespaldoBd { Exito = false, Mensaje = "El archivo .sql seleccionado está vacío." };

            if (info.Length > TamanoMaximoBytes)
                return new ResultadoRespaldoBd { Exito = false, Mensaje = "El archivo supera el límite permitido de 1 GB (RNF-11)." };

            string bd = (baseDestino ?? string.Empty).Trim();
            if (bd.Length == 0 || !Regex.IsMatch(bd, "^[a-zA-Z0-9_]+$"))
                return new ResultadoRespaldoBd { Exito = false, Mensaje = "Escribe un nombre válido para la base destino (solo letras, números y guion bajo)." };

            try
            {
                var res = _datos.RestaurarRespaldoSql(rutaArchivo, bd);
                if (res.SegundosTranscurridos > TiempoMaximoSegundos)
                {
                    res.Mensaje += " (Advertencia: excedió el tiempo objetivo de 30 minutos).";
                }
                return res;
            }
            catch (Exception ex)
            {
                return new ResultadoRespaldoBd
                {
                    Exito = false,
                    Mensaje = $"Error al restaurar la base de datos:\n{ex.Message}"
                };
            }
        }
    }
}