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
    /// Alta y edición de un insumo (Administrador, RF-04): nombre, categoría, unidad de medida y stock máximo.
    /// Las reglas (nombre único, stock máximo mayor a cero, cuándo se puede cambiar la unidad) las aplica
    /// InventarioNegocio.GuardarInsumo; aquí se capturan y se muestran las mismas restricciones de antemano.
    /// </summary>
    public sealed class FrmGestionInsumo : Form
    {
        private readonly InventarioNegocio _negocio = new();
        private readonly Insumo? _original;

        private readonly TextBox _txtNombre;
        private readonly ComboBox _cmbCategoria;
        private readonly ComboBox _cmbUnidad;
        private readonly TextBox _txtStockMaximo;
        private readonly Label _lblError;

        /// <summary>Id del insumo guardado (o reactivado) al cerrar con OK.</summary>
        public int IdInsumoGuardado { get; private set; }

        /// <summary>Abre el formulario. idInsumo = 0 para registrar uno nuevo. Devuelve true si se guardó algo.</summary>
        public static bool Mostrar(IWin32Window owner, int idInsumo = 0)
        {
            Insumo? insumo = null;
            UsoInsumo? uso = null;
            List<UnidadMedida> unidades;
            List<string> categorias;
            var negocio = new InventarioNegocio();

            try
            {
                if (idInsumo > 0)
                {
                    insumo = negocio.ObtenerInsumo(idInsumo);
                    if (insumo == null)
                    {
                        MessageBox.Show(owner, "El insumo ya no existe en la base de datos.", "Insumo",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
                    uso = negocio.ObtenerUsoInsumo(idInsumo);
                }

                unidades = negocio.ObtenerUnidades();
                categorias = negocio.ObtenerCategoriasInsumo();
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, $"No se pudieron cargar los datos del insumo:\n{ex.Message}", "Insumo",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            if (unidades.Count == 0)
            {
                MessageBox.Show(owner, "No hay unidades de medida registradas en MySQL (tabla UnidadMedida).", "Insumo",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            using var frm = new FrmGestionInsumo(insumo, uso, unidades, categorias);
            return frm.ShowDialog(owner) == DialogResult.OK;
        }

        private FrmGestionInsumo(Insumo? insumo, UsoInsumo? uso, List<UnidadMedida> unidades, List<string> categorias)
        {
            _original = insumo;
            bool edicion = insumo != null;

            Text = edicion ? $"Editar insumo — {insumo!.Nombre}" : "Registrar insumo";
            ClientSize = new Size(520, 400);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5F);

            var lblTitulo = new Label
            {
                Text = edicion ? "Editar insumo" : "Registrar insumo",
                Font = new Font("Segoe UI", 14F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(24, 16),
                AutoSize = true
            };

            Label Etiqueta(string texto, int x, int yy) => new()
            {
                Text = texto,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(x, yy),
                AutoSize = true
            };

            int y = 60;
            var lblNombre = Etiqueta("Nombre del insumo *", 24, y);
            _txtNombre = new TextBox { Location = new Point(24, y + 20), Width = 472, MaxLength = 100 };

            y += 60;
            var lblCategoria = Etiqueta("Categoría", 24, y);
            _cmbCategoria = new ComboBox { Location = new Point(24, y + 20), Width = 228, DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 60 };
            _cmbCategoria.Items.AddRange(categorias.Cast<object>().ToArray());

            // Unidad: elementos propios con ToString() (sin DataSource ni evento Format). Con DataSource asignado
            // antes de mostrar el formulario, WinForms puede reiniciar la selección al primer elemento.
            var lblUnidad = Etiqueta("Unidad de medida *", 268, y);
            _cmbUnidad = new ComboBox
            {
                Location = new Point(268, y + 20),
                Width = 228,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            y += 60;
            var lblMax = Etiqueta("Stock máximo * (en la unidad del insumo, hasta 3 decimales)", 24, y);
            _txtStockMaximo = new TextBox { Location = new Point(24, y + 20), Width = 228, PlaceholderText = "ej. 20.000" };

            y += 60;
            var lblNota = new Label
            {
                Location = new Point(24, y),
                Size = new Size(472, 50),
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = TemaCafeteria.TextoSecundario
            };

            _lblError = new Label
            {
                Location = new Point(24, y + 52),
                Size = new Size(472, 40),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#C62828")
            };

            var btnGuardar = new Button
            {
                Text = edicion ? "Guardar cambios" : "Registrar insumo",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(160, 36),
                Location = new Point(336, 350),
                Cursor = Cursors.Hand
            };
            btnGuardar.FlatAppearance.BorderSize = 0;
            btnGuardar.Click += (s, e) => Guardar();

            var btnCancelar = new Button
            {
                Text = "Cancelar",
                Font = new Font("Segoe UI", 9.5F),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(110, 36),
                Location = new Point(216, 350),
                DialogResult = DialogResult.Cancel,
                Cursor = Cursors.Hand
            };
            btnCancelar.FlatAppearance.BorderColor = TemaCafeteria.BordeSuave;

            AcceptButton = btnGuardar;
            CancelButton = btnCancelar;

            // ---- Unidades permitidas según el historial (misma regla que GuardarInsumo) ----
            var notas = new List<string>();
            var unidadActual = edicion ? unidades.FirstOrDefault(u => u.IdUnidad == insumo!.IdUnidad) : null;
            IEnumerable<UnidadMedida> permitidas = unidades;

            if (edicion && uso != null && uso.TieneMovimientos)
            {
                permitidas = unidadActual != null ? new[] { unidadActual } : unidades;
                _cmbUnidad.Enabled = false;
                notas.Add("La unidad no se puede cambiar: ya hay lotes, mermas o consumos guardados en ella.");
            }
            else if (edicion && uso != null && uso.LineasReceta > 0 && unidadActual != null)
            {
                permitidas = unidades.Where(u => string.Equals(u.Tipo, unidadActual.Tipo, StringComparison.OrdinalIgnoreCase));
                notas.Add($"Se usa en recetas: solo puedes elegir unidades de tipo {unidadActual.Tipo}.");
            }

            var opciones = permitidas.Select(u => new OpcionUnidad(u)).ToList();
            _cmbUnidad.Items.AddRange(opciones.Cast<object>().ToArray());
            _cmbUnidad.SelectedIndex = unidadActual != null
                ? Math.Max(0, opciones.FindIndex(o => o.IdUnidad == unidadActual.IdUnidad))
                : 0;

            if (edicion)
            {
                _txtNombre.Text = insumo!.Nombre;
                _cmbCategoria.Text = insumo.Categoria;
                _txtStockMaximo.Text = insumo.StockMaximo.ToString("0.###", CultureInfo.InvariantCulture);
            }
            else
            {
                _cmbCategoria.Text = "General";
            }

            notas.Add("Las existencias se agregan con una recepción de mercancía (lote PEPS), no desde aquí.");
            lblNota.Text = string.Join("\n", notas);

            Controls.AddRange(new Control[]
            {
                lblTitulo, lblNombre, _txtNombre, lblCategoria, _cmbCategoria, lblUnidad, _cmbUnidad,
                lblMax, _txtStockMaximo, lblNota, _lblError, btnCancelar, btnGuardar
            });
        }

        /// <summary>Elemento del combo de unidades: "Kilogramo (kg)".</summary>
        private sealed class OpcionUnidad
        {
            public OpcionUnidad(UnidadMedida u)
            {
                IdUnidad = u.IdUnidad;
                Texto = $"{u.Nombre} ({u.Abreviatura})";
            }

            public int IdUnidad { get; }
            public string Texto { get; }
            public override string ToString() => Texto;
        }

        private void Guardar()
        {
            _lblError.Text = string.Empty;

            if (_cmbUnidad.SelectedItem is not OpcionUnidad unidad)
            {
                MostrarError("Selecciona una unidad de medida.", _cmbUnidad);
                return;
            }

            // RNF-03: EntradaNumerica rechaza negativos y más de 3 decimales; la lógica rechaza el cero
            if (!EntradaNumerica.TryLeerCantidad(_txtStockMaximo.Text, out decimal maximo, out string errMax))
            {
                MostrarError($"Stock máximo: {errMax}", _txtStockMaximo);
                return;
            }

            var datos = new Insumo
            {
                IdInsumo = _original?.IdInsumo ?? 0,
                Nombre = _txtNombre.Text,
                Categoria = _cmbCategoria.Text,
                IdUnidad = unidad.IdUnidad,
                StockMaximo = maximo
            };

            Cursor = Cursors.WaitCursor;
            var r = _negocio.GuardarInsumo(datos);
            Cursor = Cursors.Default;

            if (r.Exito)
            {
                IdInsumoGuardado = r.IdInsumo;
                MessageBox.Show(this, r.Mensaje, "Insumo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                return;
            }

            // Mismo nombre que un insumo desactivado: ofrecer reactivarlo en vez de duplicarlo
            if (r.IdInactivoMismoNombre is int idInactivo)
            {
                var respuesta = MessageBox.Show(this,
                    r.Mensaje + "\n\n¿Quieres reactivarlo en lugar de registrar uno nuevo? " +
                    "Conservará sus datos e historial; después podrás editarlo.",
                    "Insumo desactivado", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (respuesta == DialogResult.Yes)
                {
                    var re = _negocio.ReactivarInsumo(idInactivo);
                    MessageBox.Show(this, re.Mensaje, "Insumo", MessageBoxButtons.OK,
                        re.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    if (re.Exito)
                    {
                        IdInsumoGuardado = idInactivo;
                        DialogResult = DialogResult.OK;
                    }
                }
                return;
            }

            Control foco = r.Mensaje.Contains("máximo", StringComparison.OrdinalIgnoreCase) ? _txtStockMaximo
                : r.Mensaje.Contains("unidad", StringComparison.OrdinalIgnoreCase) ? _cmbUnidad
                : r.Mensaje.Contains("categoría", StringComparison.OrdinalIgnoreCase) ? _cmbCategoria
                : _txtNombre;
            MostrarError(r.Mensaje, foco);
        }

        private void MostrarError(string mensaje, Control foco)
        {
            _lblError.Text = "⚠ " + mensaje;
            foco.Focus();
        }
    }
}
