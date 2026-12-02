using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using CapaEntidades;
using CapaLogica;
using CapaPresentacion.Estilos;

namespace CapaPresentaciòn.Formularios
{
    /// <summary>
    /// Movimientos consolidados de un insumo (todos sus lotes) en orden cronológico, con el lote de cada
    /// movimiento y el saldo total del insumo. Solo lectura. El kardex de un solo lote sigue en FrmKardexLote.
    /// </summary>
    public sealed class FrmMovimientosInsumo : Form
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
        private static readonly Font FuenteCantidad = new("Segoe UI", 9.5F, FontStyle.Bold);

        public static void Mostrar(IWin32Window owner, Insumo insumo, decimal existenciaActual)
        {
            var (exito, mensaje, movimientos) = new InventarioNegocio().ObtenerMovimientosInsumo(insumo.IdInsumo);
            if (!exito)
            {
                MessageBox.Show(owner, mensaje, "Movimientos del insumo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var frm = new FrmMovimientosInsumo(insumo, existenciaActual, movimientos);
            frm.ShowDialog(owner);
        }

        private FrmMovimientosInsumo(Insumo insumo, decimal existenciaActual, List<MovimientoKardex> movimientos)
        {
            string u = insumo.UnidadAbreviatura;

            Text = $"Movimientos del insumo — {insumo.Nombre}";
            Size = new Size(1140, 640);
            MinimumSize = new Size(880, 460);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = TemaCafeteria.FondoCrema;
            Font = new Font("Segoe UI", 9.5F);

            var pnlEncabezado = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Color.White };
            pnlEncabezado.Controls.Add(new Label
            {
                Text = "MOVIMIENTOS CONSOLIDADOS DEL INSUMO (TODOS LOS LOTES)",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.CafePrimario,
                Location = new Point(24, 12),
                AutoSize = true
            });
            pnlEncabezado.Controls.Add(new Label
            {
                Text = $"{insumo.Nombre}  ·  {insumo.Categoria}  ·  Unidad: {u}  ·  Existencia actual: {FormatoInventario.Cantidad(existenciaActual, u)}",
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(22, 34),
                AutoSize = true
            });

            var dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = TemaCafeteria.BordeSuave,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 38,
                RowTemplate = { Height = 36 }
            };
            dgv.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#F7F3EE"),
                ForeColor = TemaCafeteria.TextoSecundario,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };

            void Col(string nombre, string titulo, float peso, bool derecha = false)
            {
                var c = new DataGridViewTextBoxColumn { Name = nombre, HeaderText = titulo, FillWeight = peso, SortMode = DataGridViewColumnSortMode.NotSortable };
                if (derecha)
                {
                    c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
                }
                dgv.Columns.Add(c);
            }

            Col("colFecha", "FECHA Y HORA", 13);
            Col("colLote", "LOTE", 15);
            Col("colTipo", "TIPO DE MOVIMIENTO", 15);
            Col("colCantidad", "CANTIDAD", 10, true);
            Col("colSaldo", "SALDO DEL INSUMO", 11, true);
            Col("colReferencia", "REFERENCIA DE ORIGEN", 26);
            Col("colUsuario", "USUARIO", 12);

            foreach (var m in movimientos)
            {
                int i = dgv.Rows.Add(
                    m.FechaMovimiento.ToString("dd/MM/yyyy HH:mm:ss", Mx),
                    m.CodigoLote ?? "—",
                    m.TipoDescripcion,
                    $"{(m.EsEntrada ? "+" : "−")}{FormatoInventario.Numero(m.Cantidad)} {u}",
                    $"{FormatoInventario.Numero(m.Saldo)} {u}",
                    m.Referencia,
                    m.Usuario);

                var celda = dgv.Rows[i].Cells["colCantidad"];
                celda.Style.ForeColor = m.EsEntrada ? ColorTranslator.FromHtml("#1F6B3A") : ColorTranslator.FromHtml("#C62828");
                celda.Style.Font = FuenteCantidad;
                if (!string.IsNullOrWhiteSpace(m.Observaciones))
                    dgv.Rows[i].Cells["colReferencia"].ToolTipText = m.Observaciones;
            }

            var contenedor = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 8) };
            contenedor.Controls.Add(dgv);

            decimal entradas = movimientos.Where(m => m.EsEntrada).Sum(m => m.Cantidad);
            decimal salidas = movimientos.Where(m => !m.EsEntrada).Sum(m => m.Cantidad);
            decimal saldo = movimientos.Count > 0 ? movimientos[^1].Saldo : 0m;
            bool cuadra = saldo == Redondeo.CantidadInterna(existenciaActual);

            var pnlPie = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(24, 8, 24, 12) };
            var lblPie = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = cuadra ? TemaCafeteria.TextoOscuro : ColorTranslator.FromHtml("#C62828"),
                Text = movimientos.Count == 0
                    ? "Este insumo todavía no tiene movimientos. Dale entrada con una recepción de mercancía."
                    : $"{movimientos.Count} movimientos  ·  Entradas +{FormatoInventario.Numero(entradas)} {u}  ·  Salidas −{FormatoInventario.Numero(salidas)} {u}  ·  " +
                      (cuadra
                          ? $"Saldo {FormatoInventario.Numero(saldo)} {u} = existencia actual ✓"
                          : $"⚠ Saldo {FormatoInventario.Numero(saldo)} {u} ≠ existencia {FormatoInventario.Numero(existenciaActual)} {u}")
            };
            var btnCerrar = new Button
            {
                Text = "Cerrar",
                Dock = DockStyle.Right,
                Width = 130,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK
            };
            btnCerrar.FlatAppearance.BorderSize = 0;
            CancelButton = btnCerrar;
            pnlPie.Controls.Add(lblPie);
            pnlPie.Controls.Add(btnCerrar);

            Controls.Add(contenedor);
            Controls.Add(pnlPie);
            Controls.Add(pnlEncabezado);
        }
    }
}
