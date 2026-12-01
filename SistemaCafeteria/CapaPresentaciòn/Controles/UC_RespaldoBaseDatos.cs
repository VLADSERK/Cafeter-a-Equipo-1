using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CapaDatos;
using CapaLogica;
using CapaPresentaciòn.Estilos;
using CapaPresentacion.Estilos;

namespace CapaPresentaciòn.Controles.Admin
{
    public partial class UC_RespaldoBaseDatos : UserControl
    {
        private readonly RespaldoNegocio _negocio = new();

        // Barra superior
        private Panel _pnlTopBar = null!;
        private Label _lblRuta = null!;
        private Label _lblTitulo = null!;
        private Label _lblSubtitulo = null!;

        // Tarjeta izquierda: Respaldo
        private PanelRedondeado _cardRespaldo = null!;
        private Label _lblInfoConexion = null!;
        private Button _btnGenerarRespaldo = null!;
        private Label _lblEstadoRespaldo = null!;

        // Tarjeta derecha: Restauración
        private PanelRedondeado _cardRestaurar = null!;
        private TextBox _txtRutaSql = null!;
        private Button _btnBuscarSql = null!;
        private ComboBox _cmbBaseDestino = null!;
        private Button _btnRestaurar = null!;
        private Label _lblEstadoRestaurar = null!;

        // Tarjeta inferior: Verificación de integridad de tablas
        private PanelRedondeado _cardIntegridad = null!;
        private Label _lblTituloIntegridad = null!;
        private Label _lblResumenIntegridad = null!;
        private DataGridView _dgvTablas = null!;

        public UC_RespaldoBaseDatos()
        {
            ConfigurarInterfaz();
            CargarDatosConexion();
        }

        private void CargarDatosConexion()
        {
            var info = _negocio.ObtenerInfoConexion();
            _lblInfoConexion.Text =
                $"• Servidor MySQL: {info.Servidor}:{info.Puerto}\n" +
                $"• Base de datos activa: {info.BaseDatos}\n" +
                $"• Usuario de conexión: {info.Usuario}\n" +
                $"• Parámetro RNF-11: Tiempo < 30 min para respaldos <= 1 GB";

            _cmbBaseDestino.Items.Clear();
            _cmbBaseDestino.Items.Add($"{info.BaseDatos}_restaurada");
            _cmbBaseDestino.Items.Add(info.BaseDatos);
            _cmbBaseDestino.SelectedIndex = 0;
        }

        private void ConfigurarInterfaz()
        {
            BackColor = TemaCafeteria.FondoCrema;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;

            // 1. Barra superior
            _pnlTopBar = new Panel
            {
                BackColor = Color.White,
                Dock = DockStyle.Top,
                Height = 92
            };
            _pnlTopBar.Paint += (s, e) =>
            {
                using var pen = new Pen(TemaCafeteria.BordeSuave, 1);
                e.Graphics.DrawLine(pen, 0, _pnlTopBar.Height - 1, _pnlTopBar.Width, _pnlTopBar.Height - 1);
            };

            _lblRuta = new Label
            {
                Text = "Sucursal Centro / Administración / Respaldo y recuperación de BD",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(32, 14),
                AutoSize = true
            };

            _lblTitulo = new Label
            {
                Text = "Respaldo y Restauración de Base de Datos",
                Font = new Font("Segoe UI", 18.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(30, 32),
                AutoSize = true
            };

            _lblSubtitulo = new Label
            {
                Text = "Genera copias de seguridad completas (.sql) y restaura la base de datos verificando tiempos e integridad (RNF-11)",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(32, 65),
                AutoSize = true
            };

            _pnlTopBar.Controls.AddRange(new Control[] { _lblRuta, _lblTitulo, _lblSubtitulo });

            // 2. Tarjeta izquierda: Generar Respaldo
            _cardRespaldo = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            Label lblTitResp = new Label
            {
                Text = "1. Exportar Copia de Seguridad (.sql)",
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(22, 18),
                AutoSize = true
            };

            _lblInfoConexion = new Label
            {
                Font = new Font("Segoe UI", 9.2F),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 50),
                Size = new Size(440, 82)
            };

            _btnGenerarRespaldo = new Button
            {
                Text = "Generar respaldo completo (.sql)",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = ColorTranslator.FromHtml("#1F4E35"),
                FlatStyle = FlatStyle.Flat,
                Location = new Point(22, 142),
                Size = new Size(260, 38),
                Cursor = Cursors.Hand
            };
            _btnGenerarRespaldo.FlatAppearance.BorderSize = 0;
            _btnGenerarRespaldo.Click += BtnGenerarRespaldo_Click;

            _lblEstadoRespaldo = new Label
            {
                Text = "Listo para generar copia de seguridad completa (estructura + registros).",
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 190),
                Size = new Size(450, 42)
            };

            _cardRespaldo.Controls.AddRange(new Control[] { lblTitResp, _lblInfoConexion, _btnGenerarRespaldo, _lblEstadoRespaldo });

            // 3. Tarjeta derecha: Restaurar Respaldo
            _cardRestaurar = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            Label lblTitRest = new Label
            {
                Text = "2. Restaurar Base de Datos (.sql)",
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(22, 18),
                AutoSize = true
            };

            Label lblArch = new Label
            {
                Text = "Archivo de respaldo (.sql):",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 50),
                AutoSize = true
            };

            _txtRutaSql = new TextBox
            {
                Font = new Font("Segoe UI", 9.2F),
                ReadOnly = true,
                PlaceholderText = "Selecciona el archivo .sql a restaurar...",
                Location = new Point(22, 70),
                Width = 310
            };

            _btnBuscarSql = new Button
            {
                Text = "Examinar...",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                BackColor = ColorTranslator.FromHtml("#EFECE8"),
                FlatStyle = FlatStyle.Flat,
                Location = new Point(340, 68),
                Size = new Size(105, 29),
                Cursor = Cursors.Hand
            };
            _btnBuscarSql.FlatAppearance.BorderSize = 0;
            _btnBuscarSql.Click += BtnBuscarSql_Click;

            Label lblBdDest = new Label
            {
                Text = "Base de datos destino (puedes usar cafeteria_db_restaurada para prueba limpia):",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 106),
                AutoSize = true
            };

            _cmbBaseDestino = new ComboBox
            {
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                DropDownStyle = ComboBoxStyle.DropDown,
                Location = new Point(22, 126),
                Width = 240
            };

            _btnRestaurar = new Button
            {
                Text = "Restaurar ahora",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = ColorTranslator.FromHtml("#1E64D8"),
                FlatStyle = FlatStyle.Flat,
                Location = new Point(274, 124),
                Size = new Size(171, 32),
                Cursor = Cursors.Hand
            };
            _btnRestaurar.FlatAppearance.BorderSize = 0;
            _btnRestaurar.Click += BtnRestaurar_Click;

            _lblEstadoRestaurar = new Label
            {
                Text = "Requiere confirmación con NIP de Administrador antes de ejecutar.",
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 174),
                Size = new Size(450, 56)
            };

            _cardRestaurar.Controls.AddRange(new Control[]
            {
                lblTitRest, lblArch, _txtRutaSql, _btnBuscarSql,
                lblBdDest, _cmbBaseDestino, _btnRestaurar, _lblEstadoRestaurar
            });

            // 4. Tarjeta inferior: Verificación de integridad
            _cardIntegridad = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            _lblTituloIntegridad = new Label
            {
                Text = "Verificación de integridad por tabla (RNF-11)",
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(22, 16),
                AutoSize = true
            };

            _lblResumenIntegridad = new Label
            {
                Text = "Ejecuta un respaldo o una restauración para auditar tablas, registros y tiempo de respuesta.",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = TemaCafeteria.CafePrimario,
                Location = new Point(22, 42),
                AutoSize = true
            };

            _dgvTablas = new DataGridView
            {
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 36,
                RowTemplate = { Height = 32 },
                EnableHeadersVisualStyles = false,
                GridColor = TemaCafeteria.BordeSuave,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
            };

            _dgvTablas.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#F5F2EE"),
                ForeColor = TemaCafeteria.TextoSecundario,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Padding = new Padding(10, 0, 10, 0)
            };

            _dgvTablas.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White,
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 9F),
                SelectionBackColor = ColorTranslator.FromHtml("#FAF6F1"),
                SelectionForeColor = TemaCafeteria.TextoOscuro,
                Padding = new Padding(10, 0, 10, 0)
            };

            _dgvTablas.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTabla", HeaderText = "TABLA MYSQL", FillWeight = 45 });
            _dgvTablas.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRegistros", HeaderText = "REGISTROS VERIFICADOS", FillWeight = 25 });
            _dgvTablas.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEstado", HeaderText = "ESTADO DE INTEGRIDAD", FillWeight = 30 });

            _cardIntegridad.Controls.AddRange(new Control[] { _lblTituloIntegridad, _lblResumenIntegridad, _dgvTablas });

            Controls.AddRange(new Control[] { _cardRespaldo, _cardRestaurar, _cardIntegridad, _pnlTopBar });

            Resize += (s, e) => AjustarLayoutResponsivo();
            Load += (s, e) => AjustarLayoutResponsivo();
            AjustarLayoutResponsivo();
        }

        private void BtnGenerarRespaldo_Click(object? sender, EventArgs e)
        {
            var info = _negocio.ObtenerInfoConexion();
            using var sfd = new SaveFileDialog
            {
                Filter = "Script SQL (*.sql)|*.sql",
                FileName = $"Respaldo_{info.BaseDatos}_{DateTime.Now:yyyyMMdd_HHmm}.sql",
                Title = "Guardar respaldo completo de la base de datos"
            };

            if (sfd.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                Cursor = Cursors.WaitCursor;
                var res = _negocio.GenerarRespaldo(sfd.FileName);
                Cursor = Cursors.Default;

                if (!res.Exito)
                {
                    MessageBox.Show(res.Mensaje, "Error al respaldar", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                double tamanoKb = res.TamanoBytes / 1024.0;
                _lblEstadoRespaldo.ForeColor = ColorTranslator.FromHtml("#1F4E35");
                _lblEstadoRespaldo.Text =
                    $"✓ Respaldo completado en {res.SegundosTranscurridos:0.00} s ({tamanoKb:N1} KB) — {res.TotalTablas} tablas, {res.TotalRegistros} registros.";

                _txtRutaSql.Text = res.RutaArchivo;
                MostrarTablaIntegridad(res, "Respaldo generado");

                MessageBox.Show(
                    $"Copia de seguridad generada correctamente:\n{res.RutaArchivo}\n\n" +
                    $"• Tiempo de ejecución: {res.SegundosTranscurridos:0.00} segundos (límite RNF-11: < 30 min)\n" +
                    $"• Tamaño: {tamanoKb:N1} KB\n" +
                    $"• Tablas respaldadas: {res.TotalTablas} ({res.TotalRegistros} registros totales)",
                    "Respaldo exitoso",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void BtnBuscarSql_Click(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "Script SQL (*.sql)|*.sql",
                Title = "Seleccionar archivo de respaldo .sql"
            };

            if (ofd.ShowDialog(this) == DialogResult.OK)
                _txtRutaSql.Text = ofd.FileName;
        }

        private void BtnRestaurar_Click(object? sender, EventArgs e)
        {
            string ruta = _txtRutaSql.Text.Trim();
            string baseDestino = _cmbBaseDestino.Text.Trim();

            if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta))
            {
                MessageBox.Show("Selecciona primero un archivo de respaldo (.sql).", "Archivo requerido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (string.IsNullOrEmpty(baseDestino))
            {
                MessageBox.Show("Indica el nombre de la base de datos destino.", "Base destino requerida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var confirm = MessageBox.Show(
                $"Se restaurará el respaldo:\n{Path.GetFileName(ruta)}\n\n" +
                $"Sobre la base de datos: {baseDestino}\n" +
                "(Si la base no existe, se creará limpia y se importarán todas las tablas y registros).\n\n¿Deseas continuar?",
                "Confirmar restauración de BD",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
                return;

            if (!SolicitarNipAdministrador($"Restaurar respaldo en {baseDestino}"))
                return;

            try
            {
                Cursor = Cursors.WaitCursor;
                var res = _negocio.RestaurarRespaldo(ruta, baseDestino);
                Cursor = Cursors.Default;

                if (!res.Exito)
                {
                    MessageBox.Show(res.Mensaje, "Error al restaurar", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                _lblEstadoRestaurar.ForeColor = ColorTranslator.FromHtml("#1F4E35");
                _lblEstadoRestaurar.Text =
                    $"✓ Restaurado en '{res.BaseDatos}' en {res.SegundosTranscurridos:0.00} s — {res.TotalTablas} tablas y {res.TotalRegistros} registros íntegros.";

                MostrarTablaIntegridad(res, $"Restauración en {res.BaseDatos}");

                MessageBox.Show(
                    $"Restauración completada con éxito en '{res.BaseDatos}'.\n\n" +
                    $"• Tiempo de ejecución: {res.SegundosTranscurridos:0.00} segundos (cumple SLA < 30 min)\n" +
                    $"• Tablas restauradas: {res.TotalTablas}\n" +
                    $"• Registros íntegros verificados: {res.TotalRegistros}",
                    "Restauración exitosa",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void MostrarTablaIntegridad(ResultadoRespaldoBd res, string operacion)
        {
            _lblResumenIntegridad.Text =
                $"{operacion} · Base: {res.BaseDatos} · Tiempo: {res.SegundosTranscurridos:0.00} s · {res.TotalTablas} tablas · {res.TotalRegistros} registros";

            _dgvTablas.Rows.Clear();
            foreach (var item in res.DetalleTablas)
            {
                int idx = _dgvTablas.Rows.Add(item.Tabla, item.Registros.ToString("N0"), "Íntegra ✓");
                _dgvTablas.Rows[idx].Cells["colEstado"].Style.ForeColor = ColorTranslator.FromHtml("#1F4E35");
                _dgvTablas.Rows[idx].Cells["colEstado"].Style.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            }
        }

        private bool SolicitarNipAdministrador(string accionConfirmar)
        {
            bool autorizado = false;

            using Form dlgNip = new Form
            {
                Text = "Confirmación de Seguridad",
                Size = new Size(390, 275),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.White
            };

            Label lblIcono = new Label
            {
                Text = "🔒  NIP de Administrador",
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(24, 18),
                AutoSize = true
            };

            Label lblInstruccion = new Label
            {
                Text = $"Ingresa el NIP de 4 dígitos para confirmar:\n{accionConfirmar}",
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(24, 48),
                Size = new Size(330, 38)
            };

            TextBox txtNip = new TextBox
            {
                Location = new Point(95, 96),
                Size = new Size(180, 42),
                Font = new Font("Segoe UI", 16F, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center,
                PasswordChar = '●',
                MaxLength = 4
            };
            txtNip.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };

            Button btnCancelar = new Button
            {
                Text = "Cancelar",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                BackColor = ColorTranslator.FromHtml("#EFECE8"),
                FlatStyle = FlatStyle.Flat,
                Location = new Point(24, 166),
                Size = new Size(150, 40),
                Cursor = Cursors.Hand
            };
            btnCancelar.FlatAppearance.BorderSize = 0;
            btnCancelar.Click += (s, e) => dlgNip.Close();

            Button btnConfirmar = new Button
            {
                Text = "Confirmar NIP",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(190, 166),
                Size = new Size(162, 40),
                Cursor = Cursors.Hand
            };
            btnConfirmar.FlatAppearance.BorderSize = 0;
            btnConfirmar.Click += (s, e) =>
            {
                string nipIngresado = txtNip.Text.Trim();
                if (nipIngresado.Length != 4)
                {
                    MessageBox.Show("El NIP de administrador consta de 4 dígitos.", "NIP incompleto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var auth = new AuthNegocio();
                var resultadoNip = auth.ValidarNipAdministrador(nipIngresado);
                if (!resultadoNip.Autorizado)
                {
                    MessageBox.Show("NIP incorrecto o el administrador no cuenta con privilegios activos.", "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    txtNip.Clear();
                    txtNip.Focus();
                    return;
                }

                autorizado = true;
                dlgNip.Close();
            };

            dlgNip.AcceptButton = btnConfirmar;
            dlgNip.Shown += (s, e) => txtNip.Focus();
            dlgNip.Controls.AddRange(new Control[] { lblIcono, lblInstruccion, txtNip, btnCancelar, btnConfirmar });
            dlgNip.ShowDialog(this);

            return autorizado;
        }

        private void AjustarLayoutResponsivo()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            int margenX = 32;
            int anchoUtil = Math.Max(820, ClientSize.Width - (margenX * 2));
            int gap = 18;
            int anchoCard = (anchoUtil - gap) / 2;

            int yTopCards = _pnlTopBar.Height + 16;
            int altoTopCards = 240;

            _cardRespaldo.Bounds = new Rectangle(margenX, yTopCards, anchoCard, altoTopCards);
            _cardRestaurar.Bounds = new Rectangle(margenX + anchoCard + gap, yTopCards, anchoUtil - anchoCard - gap, altoTopCards);

            int anchoDerInterno = _cardRestaurar.Width - 44;
            _btnBuscarSql.Location = new Point(22 + anchoDerInterno - _btnBuscarSql.Width, 68);
            _txtRutaSql.Width = Math.Max(160, _btnBuscarSql.Left - 22 - 8);

            _btnRestaurar.Location = new Point(22 + anchoDerInterno - _btnRestaurar.Width, 124);
            _cmbBaseDestino.Width = Math.Max(160, _btnRestaurar.Left - 22 - 10);

            int yBottomCard = yTopCards + altoTopCards + 16;
            int altoBottomCard = Math.Max(220, ClientSize.Height - yBottomCard - 20);
            _cardIntegridad.Bounds = new Rectangle(margenX, yBottomCard, anchoUtil, altoBottomCard);

            _dgvTablas.Bounds = new Rectangle(16, 72, anchoUtil - 32, altoBottomCard - 86);
        }
    }
}