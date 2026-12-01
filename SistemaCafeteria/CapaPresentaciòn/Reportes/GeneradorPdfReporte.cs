using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CapaEntidades;

namespace CapaPresentaciòn.Reportes
{
    /// <summary>
    /// Exporta el reporte financiero a PDF (RIU-06, RNF-12) generando el archivo PDF 1.4
    /// directamente en código y escribiéndolo en disco: no usa impresoras, la cola de impresión,
    /// el servidor RPC de Windows, internet ni librerías externas (funciona sin conexión).
    /// </summary>
    public static class GeneradorPdfReporte
    {
        private const float AnchoPagina = 792f;  // Carta horizontal (11 in * 72 pt)
        private const float AltoPagina = 612f;   // Carta horizontal (8.5 in * 72 pt)
        private const float MargenIzq = 36f;
        private const float MargenDer = 36f;
        private const float MargenSup = 36f;
        private const float MargenInf = 36f;

        /// <summary>Windows-1252 (WinAnsiEncoding de las fuentes Helvetica del PDF).</summary>
        private static readonly Encoding Win1252;

        static GeneradorPdfReporte()
        {
            // Registro explícito (idempotente): el generador no depende de que otra parte de la app lo haya hecho.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Win1252 = Encoding.GetEncoding(1252);
        }

        /// <summary>
        /// Genera el PDF. secciones vacío o null = reporte completo (resumen + 5.1 a 5.4).
        /// </summary>
        public static bool Exportar(ReporteFinanciero reporte, string rutaPdf, IReadOnlyCollection<SeccionReporte>? secciones = null)
        {
            if (reporte == null)
                throw new ArgumentNullException(nameof(reporte));
            if (string.IsNullOrWhiteSpace(rutaPdf))
                throw new ArgumentException("La ruta del archivo PDF no es válida.", nameof(rutaPdf));

            var lista = (secciones == null || secciones.Count == 0)
                ? Enum.GetValues<SeccionReporte>().ToList()
                : secciones.ToList();

            var elementos = ConstruirElementos(reporte, lista);
            var paginas = PaginarElementos(reporte, elementos);
            byte[] pdfBytes = ConstruirPdfBytes(reporte, paginas);

            string? carpeta = Path.GetDirectoryName(rutaPdf);
            if (!string.IsNullOrEmpty(carpeta) && !Directory.Exists(carpeta))
                Directory.CreateDirectory(carpeta);

            File.WriteAllBytes(rutaPdf, pdfBytes);
            return File.Exists(rutaPdf) && new FileInfo(rutaPdf).Length > 0;
        }

        // =====================================================================
        // CONTENIDO Y PAGINACIÓN
        // =====================================================================

        private enum TipoElemento { Titulo, Parrafo, EncabezadoTabla, Fila, Total, Vacio, Espacio }

        private sealed class Elemento
        {
            public TipoElemento Tipo { get; init; }
            public string Texto { get; init; } = string.Empty;
            public TablaReporte? Tabla { get; init; }
            public string[]? Celdas { get; init; }
        }

        private sealed class LineaDibujo
        {
            public float X { get; init; }
            public float Y { get; init; }
            public float Ancho { get; init; }
            public float Alto { get; init; }
            public string Texto { get; init; } = string.Empty;
            public bool Negrita { get; init; }
            public float TamanoFuente { get; init; } = 8.5f;
            public bool AlinearDerecha { get; init; }
            public (float R, float G, float B) ColorTexto { get; init; } = (0.12f, 0.12f, 0.12f);
            public (float R, float G, float B)? Fondo { get; init; }
            public bool LineaInferior { get; init; }
        }

        private static List<Elemento> ConstruirElementos(ReporteFinanciero r, List<SeccionReporte> secciones)
        {
            var elementos = new List<Elemento>();

            var resumen = TablasReporte.Resumen(r);
            var nombres = secciones.Select(TablasReporte.NombreSeccion).ToHashSet();
            var resumenFiltrado = new TablaReporte
            {
                Titulo = resumen.Titulo,
                Descripcion = resumen.Descripcion,
                Columnas = resumen.Columnas,
                ColumnaEstado = resumen.ColumnaEstado,
                Filas = resumen.Filas.Where(f => nombres.Contains(f[0])).ToList()
            };
            AgregarTabla(elementos, resumenFiltrado);

            foreach (var s in secciones)
            {
                elementos.Add(new Elemento { Tipo = TipoElemento.Espacio });
                AgregarTabla(elementos, TablasReporte.Detalle(s, r));
            }

            return elementos;
        }

        private static void AgregarTabla(List<Elemento> elementos, TablaReporte t)
        {
            elementos.Add(new Elemento { Tipo = TipoElemento.Titulo, Texto = t.Titulo });
            if (!string.IsNullOrWhiteSpace(t.Descripcion))
                elementos.Add(new Elemento { Tipo = TipoElemento.Parrafo, Texto = t.Descripcion });

            elementos.Add(new Elemento { Tipo = TipoElemento.EncabezadoTabla, Tabla = t });

            if (t.Filas.Count == 0)
            {
                elementos.Add(new Elemento { Tipo = TipoElemento.Vacio, Texto = "Sin registros en el periodo seleccionado." });
                return;
            }

            foreach (var f in t.Filas)
                elementos.Add(new Elemento { Tipo = TipoElemento.Fila, Tabla = t, Celdas = f });

            if (t.Totales != null)
                elementos.Add(new Elemento { Tipo = TipoElemento.Total, Tabla = t, Celdas = t.Totales });
        }

        private static float AltoRequerido(Elemento el) => el.Tipo switch
        {
            TipoElemento.Titulo => 22f + 16f + 22f + 18f,
            TipoElemento.EncabezadoTabla => 22f + 18f,
            TipoElemento.Parrafo => 16f,
            TipoElemento.Espacio => 12f,
            TipoElemento.Vacio => 20f,
            TipoElemento.Total => 20f,
            _ => 18f
        };

        private static List<List<LineaDibujo>> PaginarElementos(ReporteFinanciero reporte, List<Elemento> elementos)
        {
            var paginas = new List<List<LineaDibujo>>();
            float anchoUtil = AnchoPagina - MargenIzq - MargenDer;
            float topContenido = AltoPagina - MargenSup - 58f;
            float bottomLimite = MargenInf + 26f;

            int indice = 0;
            TablaReporte? tablaEnCurso = null;

            while (indice < elementos.Count)
            {
                var lineas = new List<LineaDibujo>();
                float y = topContenido;

                if (tablaEnCurso != null && indice < elementos.Count &&
                    (elementos[indice].Tipo == TipoElemento.Fila || elementos[indice].Tipo == TipoElemento.Total))
                {
                    y = AgregarEncabezadoTabla(lineas, MargenIzq, y, anchoUtil, tablaEnCurso);
                }

                while (indice < elementos.Count)
                {
                    var el = elementos[indice];
                    float alto = AltoRequerido(el);

                    if (y - alto < bottomLimite && y < topContenido - 10f)
                        break;

                    switch (el.Tipo)
                    {
                        case TipoElemento.Titulo:
                            y -= 6f;
                            lineas.Add(new LineaDibujo
                            {
                                X = MargenIzq,
                                Y = y - 14f,
                                Ancho = anchoUtil,
                                Alto = 18f,
                                Texto = el.Texto,
                                Negrita = true,
                                TamanoFuente = 11f,
                                ColorTexto = (0.10f, 0.10f, 0.10f)
                            });
                            y -= 20f;
                            break;

                        case TipoElemento.Parrafo:
                            lineas.Add(new LineaDibujo
                            {
                                X = MargenIzq,
                                Y = y - 12f,
                                Ancho = anchoUtil,
                                Alto = 15f,
                                Texto = el.Texto,
                                Negrita = false,
                                TamanoFuente = 8.5f,
                                ColorTexto = (0.38f, 0.38f, 0.38f)
                            });
                            y -= 16f;
                            break;

                        case TipoElemento.EncabezadoTabla:
                            tablaEnCurso = el.Tabla;
                            y = AgregarEncabezadoTabla(lineas, MargenIzq, y, anchoUtil, el.Tabla!);
                            break;

                        case TipoElemento.Fila:
                            y = AgregarFila(lineas, MargenIzq, y, anchoUtil, el.Tabla!, el.Celdas!, esTotal: false);
                            break;

                        case TipoElemento.Total:
                            y = AgregarFila(lineas, MargenIzq, y, anchoUtil, el.Tabla!, el.Celdas!, esTotal: true);
                            tablaEnCurso = null;
                            break;

                        case TipoElemento.Vacio:
                            lineas.Add(new LineaDibujo
                            {
                                X = MargenIzq + 6f,
                                Y = y - 13f,
                                Ancho = anchoUtil - 12f,
                                Alto = 16f,
                                Texto = el.Texto,
                                Negrita = false,
                                TamanoFuente = 8.5f,
                                ColorTexto = (0.45f, 0.45f, 0.45f),
                                LineaInferior = true
                            });
                            y -= 18f;
                            tablaEnCurso = null;
                            break;

                        case TipoElemento.Espacio:
                            y -= 12f;
                            break;
                    }

                    indice++;
                }

                paginas.Add(lineas);
            }

            if (paginas.Count == 0)
                paginas.Add(new List<LineaDibujo>());

            return paginas;
        }

        private static float[] AnchosColumnas(float anchoTotal, TablaReporte t)
        {
            float suma = t.Columnas.Sum(c => c.Peso);
            return t.Columnas.Select(c => anchoTotal * c.Peso / suma).ToArray();
        }

        private static float AgregarEncabezadoTabla(List<LineaDibujo> lineas, float xInicio, float y, float anchoTotal, TablaReporte t)
        {
            float alto = 20f;
            var anchos = AnchosColumnas(anchoTotal, t);
            float x = xInicio;

            for (int i = 0; i < t.Columnas.Count; i++)
            {
                lineas.Add(new LineaDibujo
                {
                    X = x,
                    Y = y - alto,
                    Ancho = anchos[i],
                    Alto = alto,
                    Texto = t.Columnas[i].Titulo.ToUpperInvariant(),
                    Negrita = true,
                    TamanoFuente = 8f,
                    AlinearDerecha = t.Columnas[i].AlinearDerecha,
                    ColorTexto = (0.35f, 0.35f, 0.35f),
                    Fondo = (0.96f, 0.95f, 0.93f),
                    LineaInferior = true
                });
                x += anchos[i];
            }

            return y - alto;
        }

        private static float AgregarFila(List<LineaDibujo> lineas, float xInicio, float y, float anchoTotal, TablaReporte t, string[] celdas, bool esTotal)
        {
            float alto = esTotal ? 20f : 17f;
            var anchos = AnchosColumnas(anchoTotal, t);
            float x = xInicio;

            for (int i = 0; i < t.Columnas.Count && i < celdas.Length; i++)
            {
                string texto = celdas[i] ?? string.Empty;
                var color = esTotal ? (0.10f, 0.10f, 0.10f) : (0.15f, 0.15f, 0.15f);
                if (!esTotal && i == t.ColumnaEstado)
                    color = ColorEstadoPdf(texto);

                float ancho = anchos[i];
                int ultima = i;
                if (esTotal && texto.Length > 0)
                {
                    while (ultima + 1 < t.Columnas.Count && ultima + 1 < celdas.Length && string.IsNullOrEmpty(celdas[ultima + 1]))
                    {
                        ultima++;
                        ancho += anchos[ultima];
                    }
                }

                lineas.Add(new LineaDibujo
                {
                    X = x,
                    Y = y - alto,
                    Ancho = ancho,
                    Alto = alto,
                    Texto = texto,
                    Negrita = esTotal || i == 0,
                    TamanoFuente = 8.2f,
                    AlinearDerecha = t.Columnas[i].AlinearDerecha && ultima == i,
                    ColorTexto = color,
                    Fondo = esTotal ? (0.937f, 0.902f, 0.863f) : null,
                    LineaInferior = true
                });

                x += ancho;
                i = ultima;
            }

            return y - alto;
        }

        private static (float R, float G, float B) ColorEstadoPdf(string estado) => estado switch
        {
            "Cancelada" or "Rechazada" or "Rojo" => (0.70f, 0.13f, 0.13f),
            "Pendiente" or "Amarillo" or "Autorizado" => (0.65f, 0.40f, 0.00f),
            "Actualizado" => (0.12f, 0.39f, 0.85f),
            "Blanco" or "Revertida" => (0.45f, 0.45f, 0.45f),
            _ => (0.12f, 0.35f, 0.21f)
        };

        // =====================================================================
        // CONSTRUCCIÓN DE PDF 1.4 PURO (SIN DEPENDENCIA RPC / SPOOLER)
        // =====================================================================

        private static byte[] ConstruirPdfBytes(ReporteFinanciero reporte, List<List<LineaDibujo>> paginas)
        {
            var inv = CultureInfo.InvariantCulture;
            var objetos = new List<byte[]>();

            // Objeto 1: Catálogo
            // Objeto 2: Pages
            // Objeto 3: Fuente regular (Helvetica)
            // Objeto 4: Fuente negrita (Helvetica-Bold)
            objetos.Add(Array.Empty<byte>());
            objetos.Add(Array.Empty<byte>());
            objetos.Add(Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
            objetos.Add(Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

            var idsPaginas = new List<int>();
            int totalPaginas = paginas.Count;

            for (int p = 0; p < totalPaginas; p++)
            {
                string streamContenido = ConstruirStreamPagina(reporte, paginas[p], p + 1, totalPaginas, inv);
                byte[] streamBytes = Win1252.GetBytes(streamContenido);

                var sbContent = new StringBuilder();
                sbContent.AppendLine(string.Format(inv, "<< /Length {0} >>", streamBytes.Length));
                sbContent.AppendLine("stream");
                byte[] headerStream = Encoding.ASCII.GetBytes(sbContent.ToString());
                byte[] footerStream = Encoding.ASCII.GetBytes("\nendstream");

                byte[] contentObj = new byte[headerStream.Length + streamBytes.Length + footerStream.Length];
                Buffer.BlockCopy(headerStream, 0, contentObj, 0, headerStream.Length);
                Buffer.BlockCopy(streamBytes, 0, contentObj, headerStream.Length, streamBytes.Length);
                Buffer.BlockCopy(footerStream, 0, contentObj, headerStream.Length + streamBytes.Length, footerStream.Length);

                objetos.Add(contentObj);
                int idContent = objetos.Count;

                string pageDict = string.Format(inv,
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0} {1}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {2} 0 R >>",
                    AnchoPagina.ToString("0.##", inv),
                    AltoPagina.ToString("0.##", inv),
                    idContent);

                objetos.Add(Encoding.ASCII.GetBytes(pageDict));
                idsPaginas.Add(objetos.Count);
            }

            string kids = string.Join(" ", idsPaginas.Select(id => $"{id} 0 R"));
            objetos[1] = Encoding.ASCII.GetBytes(string.Format(inv, "<< /Type /Pages /Kids [{0}] /Count {1} >>", kids, idsPaginas.Count));
            objetos[0] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>");

            using var ms = new MemoryStream();
            void WriteAscii(string s)
            {
                byte[] b = Encoding.ASCII.GetBytes(s);
                ms.Write(b, 0, b.Length);
            }

            WriteAscii("%PDF-1.4\n");
            var offsets = new long[objetos.Count + 1];

            for (int i = 0; i < objetos.Count; i++)
            {
                int objNum = i + 1;
                offsets[objNum] = ms.Position;
                WriteAscii(string.Format(inv, "{0} 0 obj\n", objNum));
                ms.Write(objetos[i], 0, objetos[i].Length);
                WriteAscii("\nendobj\n");
            }

            long xrefPos = ms.Position;
            WriteAscii(string.Format(inv, "xref\n0 {0}\n", objetos.Count + 1));
            WriteAscii("0000000000 65535 f \n");
            for (int i = 1; i <= objetos.Count; i++)
                WriteAscii(string.Format(inv, "{0:0000000000} 00000 n \n", offsets[i]));

            WriteAscii(string.Format(inv, "trailer\n<< /Size {0} /Root 1 0 R >>\nstartxref\n{1}\n%%EOF", objetos.Count + 1, xrefPos));
            return ms.ToArray();
        }

        private static string ConstruirStreamPagina(ReporteFinanciero r, List<LineaDibujo> lineas, int numPagina, int totalPaginas, CultureInfo inv)
        {
            var sb = new StringBuilder();
            float anchoUtil = AnchoPagina - MargenIzq - MargenDer;
            float yEncabezado = AltoPagina - MargenSup;

            // Encabezado superior
            AgregarTextoPdf(sb, MargenIzq, yEncabezado - 10f, "SISTEMA DE GESTION DE CAFETERIA", "/F2", 8.5f, (0.33f, 0.21f, 0.15f), inv);
            AgregarTextoPdf(sb, MargenIzq, yEncabezado - 25f, "Reporte Financiero y Analitico", "/F2", 14f, (0.08f, 0.08f, 0.08f), inv);
            AgregarTextoPdf(sb, MargenIzq, yEncabezado - 39f,
                $"Periodo: {r.Desde:dd/MM/yyyy} al {r.Hasta:dd/MM/yyyy}   |   Generado: {r.GeneradoEn:dd/MM/yyyy HH:mm}   |   Importes en MXN",
                "/F1", 8.2f, (0.38f, 0.38f, 0.38f), inv);

            sb.AppendLine("0.84 0.82 0.80 RG");
            sb.AppendLine("0.8 w");
            sb.AppendLine(string.Format(inv, "{0} {1} m {2} {1} l S",
                MargenIzq.ToString("0.##", inv),
                (yEncabezado - 45f).ToString("0.##", inv),
                (MargenIzq + anchoUtil).ToString("0.##", inv)));

            // Elementos paginados
            foreach (var l in lineas)
            {
                if (l.Fondo.HasValue)
                {
                    var f = l.Fondo.Value;
                    sb.AppendLine(string.Format(inv, "{0} {1} {2} rg",
                        f.R.ToString("0.###", inv), f.G.ToString("0.###", inv), f.B.ToString("0.###", inv)));
                    sb.AppendLine(string.Format(inv, "{0} {1} {2} {3} re f",
                        l.X.ToString("0.##", inv), l.Y.ToString("0.##", inv),
                        l.Ancho.ToString("0.##", inv), l.Alto.ToString("0.##", inv)));
                }

                if (!string.IsNullOrEmpty(l.Texto))
                {
                    float padX = 4f;
                    float estAnchoTexto = EstimarAnchoTexto(l.Texto, l.TamanoFuente, l.Negrita);
                    float maxAncho = Math.Max(10f, l.Ancho - (padX * 2f));
                    string textoMostrado = estAnchoTexto > maxAncho ? TruncarTexto(l.Texto, l.TamanoFuente, l.Negrita, maxAncho) : l.Texto;
                    float anchoReal = EstimarAnchoTexto(textoMostrado, l.TamanoFuente, l.Negrita);

                    float tx = l.AlinearDerecha
                        ? (l.X + l.Ancho - padX - anchoReal)
                        : (l.X + padX);
                    float ty = l.Y + ((l.Alto - l.TamanoFuente) * 0.5f) + 1f;

                    AgregarTextoPdf(sb, tx, ty, textoMostrado, l.Negrita ? "/F2" : "/F1", l.TamanoFuente, l.ColorTexto, inv);
                }

                if (l.LineaInferior)
                {
                    sb.AppendLine("0.84 0.82 0.80 RG");
                    sb.AppendLine("0.5 w");
                    sb.AppendLine(string.Format(inv, "{0} {1} m {2} {1} l S",
                        l.X.ToString("0.##", inv),
                        l.Y.ToString("0.##", inv),
                        (l.X + l.Ancho).ToString("0.##", inv)));
                }
            }

            // Pie de página
            float yPie = MargenInf + 14f;
            sb.AppendLine("0.84 0.82 0.80 RG");
            sb.AppendLine("0.6 w");
            sb.AppendLine(string.Format(inv, "{0} {1} m {2} {1} l S",
                MargenIzq.ToString("0.##", inv),
                (yPie + 6f).ToString("0.##", inv),
                (MargenIzq + anchoUtil).ToString("0.##", inv)));

            AgregarTextoPdf(sb, MargenIzq, yPie - 4f,
                "Documento generado automaticamente para control administrativo y auditoria interna (RF-10).",
                "/F1", 8f, (0.45f, 0.45f, 0.45f), inv);

            string textoPag = $"Pagina {numPagina} de {totalPaginas}";
            float anchoPag = EstimarAnchoTexto(textoPag, 8f, false);
            AgregarTextoPdf(sb, MargenIzq + anchoUtil - anchoPag, yPie - 4f, textoPag, "/F1", 8f, (0.45f, 0.45f, 0.45f), inv);

            return sb.ToString();
        }

        private static void AgregarTextoPdf(StringBuilder sb, float x, float y, string texto, string fuente, float tamano, (float R, float G, float B) color, CultureInfo inv)
        {
            sb.AppendLine("BT");
            sb.AppendLine(string.Format(inv, "{0} {1} Tf", fuente, tamano.ToString("0.##", inv)));
            sb.AppendLine(string.Format(inv, "{0} {1} {2} rg",
                color.R.ToString("0.###", inv), color.G.ToString("0.###", inv), color.B.ToString("0.###", inv)));
            sb.AppendLine(string.Format(inv, "{0} {1} Td", x.ToString("0.##", inv), y.ToString("0.##", inv)));
            sb.AppendLine($"({EscaparPdf(NormalizarTextoWin1252(texto))}) Tj");
            sb.AppendLine("ET");
        }

        private static float EstimarAnchoTexto(string texto, float tamanoFuente, bool negrita)
        {
            float factor = negrita ? 0.50f : 0.46f;
            return (texto?.Length ?? 0) * tamanoFuente * factor;
        }

        private static string TruncarTexto(string texto, float tamanoFuente, bool negrita, float maxAncho)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            const string sufijo = "...";
            float anchoSufijo = EstimarAnchoTexto(sufijo, tamanoFuente, negrita);
            if (anchoSufijo >= maxAncho) return sufijo;

            int len = texto.Length;
            while (len > 0 && EstimarAnchoTexto(texto.Substring(0, len), tamanoFuente, negrita) + anchoSufijo > maxAncho)
                len--;

            return len > 0 ? texto.Substring(0, len) + sufijo : sufijo;
        }

        private static string NormalizarTextoWin1252(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            return texto
                .Replace('—', '-')
                .Replace('–', '-')
                .Replace('•', '*')
                .Replace('·', '|')
                .Replace('“', '"')
                .Replace('”', '"')
                .Replace('’', '\'');
        }

        private static string EscaparPdf(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            return texto
                .Replace("\\", "\\\\")
                .Replace("(", "\\(")
                .Replace(")", "\\)")
                .Replace("\r", " ")
                .Replace("\n", " ");
        }
    }
}