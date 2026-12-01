using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace CapaDatos
{
    public class ResultadoRespaldoBd
    {
        public bool Exito { get; set; }
        public string Mensaje { get; set; } = string.Empty;
        public string BaseDatos { get; set; } = string.Empty;
        public string RutaArchivo { get; set; } = string.Empty;
        public long TamanoBytes { get; set; }
        public double SegundosTranscurridos { get; set; }
        public int TotalTablas { get; set; }
        public long TotalRegistros { get; set; }
        public List<(string Tabla, long Registros)> DetalleTablas { get; set; } = new();
    }

    public class RespaldoDatos
    {
        public (string Servidor, uint Puerto, string BaseDatos, string Usuario) ObtenerInfoConexion()
        {
            var builder = new MySqlConnectionStringBuilder(ConexionMySql.CadenaConexion);
            return (
                builder.Server ?? "localhost",
                builder.Port == 0 ? 3306u : builder.Port,
                builder.Database ?? "cafeteria_db",
                builder.UserID ?? "root"
            );
        }

        /// <summary>
        /// Genera un respaldo completo (.sql) con estructura DDL y datos DML de todas las tablas.
        /// </summary>
        public ResultadoRespaldoBd GenerarRespaldoSql(string rutaArchivo)
        {
            var sw = Stopwatch.StartNew();
            var builder = new MySqlConnectionStringBuilder(ConexionMySql.CadenaConexion);
            string baseOrigen = builder.Database;

            using var conn = ConexionMySql.ObtenerConexion();

            var tablas = ObtenerNombresTablas(conn, baseOrigen);
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;

            sb.AppendLine("-- ============================================================================");
            sb.AppendLine($"-- RESPALDO COMPLETO DE BASE DE DATOS: {baseOrigen}");
            sb.AppendLine($"-- Fecha de generación: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("-- ============================================================================");
            sb.AppendLine("SET NAMES utf8mb4;");
            sb.AppendLine("SET FOREIGN_KEY_CHECKS = 0;");
            sb.AppendLine("SET SQL_MODE = 'NO_AUTO_VALUE_ON_ZERO';");
            sb.AppendLine();

            var detalle = new List<(string Tabla, long Registros)>();
            long totalRegistros = 0;

            foreach (string tabla in tablas)
            {
                // 1. Estructura DDL (DROP + CREATE TABLE)
                sb.AppendLine($"-- Estructura de tabla `{tabla}`");
                sb.AppendLine($"DROP TABLE IF EXISTS `{tabla}`;");

                using (var cmdCreate = new MySqlCommand($"SHOW CREATE TABLE `{tabla}`;", conn))
                using (var readerCreate = cmdCreate.ExecuteReader())
                {
                    if (readerCreate.Read())
                    {
                        string ddl = readerCreate.GetString(1);
                        sb.AppendLine(ddl + ";");
                    }
                }
                sb.AppendLine();

                // 2. Datos DML (INSERT INTO)
                long filasTabla = 0;
                using (var cmdSelect = new MySqlCommand($"SELECT * FROM `{tabla}`;", conn))
                using (var reader = cmdSelect.ExecuteReader())
                {
                    int fieldCount = reader.FieldCount;
                    var columnas = Enumerable.Range(0, fieldCount)
                        .Select(i => $"`{reader.GetName(i)}`")
                        .ToArray();
                    string listaColumnas = string.Join(", ", columnas);

                    var valoresLote = new List<string>();

                    while (reader.Read())
                    {
                        var celdas = new string[fieldCount];
                        for (int i = 0; i < fieldCount; i++)
                        {
                            if (reader.IsDBNull(i))
                            {
                                celdas[i] = "NULL";
                            }
                            else
                            {
                                object val = reader.GetValue(i);
                                celdas[i] = FormatearValorSql(val, inv);
                            }
                        }

                        valoresLote.Add($"({string.Join(", ", celdas)})");
                        filasTabla++;

                        if (valoresLote.Count >= 250)
                        {
                            sb.AppendLine($"INSERT INTO `{tabla}` ({listaColumnas}) VALUES");
                            sb.AppendLine(string.Join(",\n", valoresLote) + ";");
                            valoresLote.Clear();
                        }
                    }

                    if (valoresLote.Count > 0)
                    {
                        sb.AppendLine($"INSERT INTO `{tabla}` ({listaColumnas}) VALUES");
                        sb.AppendLine(string.Join(",\n", valoresLote) + ";");
                    }
                }

                if (filasTabla > 0)
                    sb.AppendLine();

                detalle.Add((tabla, filasTabla));
                totalRegistros += filasTabla;
            }

            sb.AppendLine("SET FOREIGN_KEY_CHECKS = 1;");

            string? carpeta = Path.GetDirectoryName(rutaArchivo);
            if (!string.IsNullOrEmpty(carpeta) && !Directory.Exists(carpeta))
                Directory.CreateDirectory(carpeta);

            File.WriteAllText(rutaArchivo, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            sw.Stop();

            long tamano = new FileInfo(rutaArchivo).Length;
            return new ResultadoRespaldoBd
            {
                Exito = true,
                Mensaje = $"Respaldo generado correctamente en {sw.Elapsed.TotalSeconds:0.00} segundos.",
                BaseDatos = baseOrigen,
                RutaArchivo = rutaArchivo,
                TamanoBytes = tamano,
                SegundosTranscurridos = sw.Elapsed.TotalSeconds,
                TotalTablas = tablas.Count,
                TotalRegistros = totalRegistros,
                DetalleTablas = detalle
            };
        }

        /// <summary>
        /// Restaura un archivo .sql sobre la base destino indicada (ej. cafeteria_db o cafeteria_db_restaurada)
        /// y verifica el conteo íntegro de tablas y registros.
        /// </summary>
        public ResultadoRespaldoBd RestaurarRespaldoSql(string rutaArchivo, string baseDestino)
        {
            if (!Regex.IsMatch(baseDestino, "^[a-zA-Z0-9_]+$"))
                throw new ArgumentException("El nombre de la base de datos destino solo puede contener letras, números y guion bajo.");

            var sw = Stopwatch.StartNew();
            string sqlContenido = File.ReadAllText(rutaArchivo, Encoding.UTF8);

            // Conectar al servidor sin fijar BD para poder crear baseDestino si aún no existe (ej. cafeteria_db_restaurada)
            var builder = new MySqlConnectionStringBuilder(ConexionMySql.CadenaConexion)
            {
                Database = string.Empty,
                AllowUserVariables = true
            };

            using var conn = new MySqlConnection(builder.ConnectionString);
            conn.Open();

            using (var cmdDb = new MySqlCommand(
                $"CREATE DATABASE IF NOT EXISTS `{baseDestino}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;", conn))
            {
                cmdDb.ExecuteNonQuery();
            }

            conn.ChangeDatabase(baseDestino);

            // Ejecutar el script SQL completo
            var script = new MySqlScript(conn, sqlContenido);
            script.Execute();

            // Verificar integridad de tablas y registros restaurados
            var tablasRestauradas = ObtenerNombresTablas(conn, baseDestino);
            var detalle = new List<(string Tabla, long Registros)>();
            long totalRegistros = 0;

            foreach (string tabla in tablasRestauradas)
            {
                using var cmdCount = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`;", conn);
                long conteo = Convert.ToInt64(cmdCount.ExecuteScalar());
                detalle.Add((tabla, conteo));
                totalRegistros += conteo;
            }

            sw.Stop();

            return new ResultadoRespaldoBd
            {
                Exito = true,
                Mensaje = $"Restauración completada en '{baseDestino}' en {sw.Elapsed.TotalSeconds:0.00} segundos.",
                BaseDatos = baseDestino,
                RutaArchivo = rutaArchivo,
                TamanoBytes = new FileInfo(rutaArchivo).Length,
                SegundosTranscurridos = sw.Elapsed.TotalSeconds,
                TotalTablas = tablasRestauradas.Count,
                TotalRegistros = totalRegistros,
                DetalleTablas = detalle
            };
        }

        private static List<string> ObtenerNombresTablas(MySqlConnection conn, string baseDatos)
        {
            var tablas = new List<string>();
            const string sql = @"
                SELECT TABLE_NAME
                FROM information_schema.TABLES
                WHERE TABLE_SCHEMA = @db
                  AND TABLE_TYPE = 'BASE TABLE'
                ORDER BY TABLE_NAME ASC;";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@db", baseDatos);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                tablas.Add(reader.GetString(0));

            return tablas;
        }

        private static string FormatearValorSql(object val, CultureInfo inv)
        {
            return val switch
            {
                bool b => b ? "1" : "0",
                byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToString(val, inv) ?? "0",
                float f => f.ToString("R", inv),
                double d => d.ToString("R", inv),
                decimal m => m.ToString(inv),
                DateTime dt => $"'{dt:yyyy-MM-dd HH:mm:ss}'",
                TimeSpan ts => $"'{ts:c}'",
                byte[] bytes => bytes.Length == 0 ? "''" : "0x" + BitConverter.ToString(bytes).Replace("-", string.Empty),
                _ => $"'{EscaparSql(val.ToString() ?? string.Empty)}'"
            };
        }

        private static string EscaparSql(string valor)
        {
            return valor
                .Replace("\\", "\\\\")
                .Replace("'", "\\'")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\0", "\\0")
                .Replace("\x1a", "\\Z");
        }
    }
}