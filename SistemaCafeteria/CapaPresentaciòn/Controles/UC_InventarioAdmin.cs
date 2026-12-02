using CapaEntidades;
using CapaLogica;
using CapaPresentacion.Estilos;
using CapaPresentaciòn.Formularios;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace CapaPresentaciòn.Controles.Admin
{
    /// <summary>
    /// Gestión de inventario del Administrador (RF-03, RF-08, RIU-02, RIU-03): insumos con su
    /// semáforo, % de abasto y aviso de reabastecimiento; sus lotes en orden PEPS con recepción,
    /// cantidades, proveedor y el kardex real de cada lote.
    /// </summary>
    public partial class UC_InventarioAdmin : UserControl
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
        private static readonly NivelSemaforo[] Niveles = { NivelSemaforo.Verde, NivelSemaforo.Amarillo, NivelSemaforo.Rojo, NivelSemaforo.Blanco };

        private sealed class FilaInventario
        {
            public ResumenInsumoInventario Resumen { get; init; } = null!;
            public Lote? Lote { get; init; }
            public int OrdenPeps { get; init; }   // 0 = lote agotado (ya no entra en el orden de salida)
        }

        private readonly InventarioNegocio _invNegocio = new();
        private readonly ConfiguracionNegocio _configNegocio = new();
        private readonly List<ResumenInsumoInventario> _resumenes = new();
        private ConfiguracionGeneral _config = new();

        // Barra superior
        private Panel _pnlTopBar = null!;
        private Label _lblRuta = null!;
        private Label _lblTitulo = null!;
        private Label _lblSubtitulo = null!;

        // 4 tarjetas KPI del semáforo
        private readonly Dictionary<NivelSemaforo, (PanelRedondeado Card, Label Conteo, Label Descripcion)> _tarjetas = new();

        // Barra de herramientas
        private Panel _pnlToolbar = null!;
        private TextBox _txtBuscar = null!;
        private ComboBox _cmbFiltroSemaforo = null!;
        private CheckBox _chkLotesAgotados = null!;
        private CheckBox _chkInactivos = null!;
        private static readonly Font FuenteMenu = new("Segoe UI", 11F);
        private static readonly Color ColorInactivo = ColorTranslator.FromHtml("#9E9A95");
        private Button _btnRegistrarInsumo = null!;

        // Menú de la columna "Movimientos y gestión"
        private readonly ContextMenuStrip _menuGestion = new();
        private FilaInventario? _filaMenu;

        // Tabla PEPS
        private PanelRedondeado _cardTabla = null!;
        private DataGridView _dgvInventario = null!;

        public UC_InventarioAdmin()
        {
            ConfigurarInterfaz();
            Disposed += (s, e) => _menuGestion.Dispose();

            // Misma regla que las otras pantallas de inventario: carga al abrirse y recarga al volver
            RecargaAutomatica.AlMostrar(this, CargarDatos);
        }

        // =====================================================================
        // CARGA DESDE MYSQL
        // =====================================================================

        private void CargarDatos()
        {
            _resumenes.Clear();

            try
            {
                // Inserta proveedores, insumos y lotes semilla en MySQL solo si la tabla Insumo está vacía
                _invNegocio.AsegurarDatosInicialesInventario();

                _config = _configNegocio.ObtenerConfiguracionActual();
                // Insumos por urgencia (Blanco, Rojo, Amarillo, Verde) y sus lotes en orden PEPS
                _resumenes.AddRange(_invNegocio.ObtenerResumenInventarioCompleto(
                    _chkLotesAgotados.Checked, incluirInactivos: _chkInactivos.Checked));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"No se pudieron cargar los lotes desde MySQL:\n{ex.Message}",
                    "Error de conexión",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            ActualizarContadoresKpi();
            FiltrarTabla();
        }

        // =====================================================================
        // INTERFAZ
        // =====================================================================

        private void ConfigurarInterfaz()
        {
            BackColor = TemaCafeteria.FondoCrema;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;

            // 1. Encabezado superior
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
                Text = "ADMINISTRACIÓN / CONTROL DE EXISTENCIAS PEPS",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.CafePrimario,
                Location = new Point(34, 14),
                AutoSize = true
            };

            _lblTitulo = new Label
            {
                Text = "Gestión de Inventario",
                Font = new Font("Segoe UI", 18.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(32, 32),
                AutoSize = true
            };

            _lblSubtitulo = new Label
            {
                Text = "Insumos con semáforo y % de abasto; sus lotes en orden PEPS. En «Movimientos y gestión» consultas el historial y editas, registras entradas o desactivas cada insumo.",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(34, 65),
                AutoSize = true
            };

            _pnlTopBar.Controls.AddRange(new Control[] { _lblRuta, _lblTitulo, _lblSubtitulo });

            // 2. Tarjetas KPI del semáforo (clic = filtrar por ese estado)
            for (int i = 0; i < Niveles.Length; i++)
            {
                NivelSemaforo nivel = Niveles[i];
                int indiceCombo = i + 1;
                _tarjetas[nivel] = CrearTarjetaSemaforo(nivel, () => AlternarFiltroKpi(indiceCombo));
            }

            // 3. Barra de herramientas
            _pnlToolbar = new Panel { BackColor = Color.Transparent };

            _cmbFiltroSemaforo = new ComboBox
            {
                Font = new Font("Segoe UI", 10F),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(0, 6),
                Width = 210
            };
            _cmbFiltroSemaforo.Items.Add("Todos los estados");
            foreach (var nivel in Niveles)
                _cmbFiltroSemaforo.Items.Add($"● {nivel} · {SemaforoExistencias.Descripcion(nivel)}");
            _cmbFiltroSemaforo.SelectedIndex = 0;
            _cmbFiltroSemaforo.SelectedIndexChanged += (s, e) => FiltrarTabla();

            _chkLotesAgotados = new CheckBox
            {
                Text = "Incluir lotes agotados",
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(226, 10),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            _chkLotesAgotados.CheckedChanged += (s, e) => CargarDatos();

            // Solo Administrador: muestra también los insumos desactivados (para consultarlos o reactivarlos)
            _chkInactivos = new CheckBox
            {
                Text = "Incluir insumos desactivados",
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(_chkLotesAgotados.Right + 16, 10),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            _chkInactivos.CheckedChanged += (s, e) => CargarDatos();

            var pnlBuscar = new Panel
            {
                Name = "pnlBuscar",
                Size = new Size(310, 38),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            var lblLupa = new Label
            {
                Text = "🔍",
                Font = new Font("Segoe UI", 10F),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(8, 8),
                AutoSize = true
            };

            _txtBuscar = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 10F),
                ForeColor = TemaCafeteria.TextoOscuro,
                BackColor = Color.White,
                PlaceholderText = "Buscar por insumo, lote o proveedor...",
                Location = new Point(34, 8),
                Width = 264
            };
            _txtBuscar.TextChanged += (s, e) => FiltrarTabla();
            pnlBuscar.Controls.AddRange(new Control[] { lblLupa, _txtBuscar });

            _btnRegistrarInsumo = new Button
            {
                Text = "+ Registrar insumo",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(165, 38),
                Cursor = Cursors.Hand
            };
            _btnRegistrarInsumo.FlatAppearance.BorderSize = 0;
            _btnRegistrarInsumo.Click += BtnRegistrarInsumo_Click;

            _pnlToolbar.Controls.AddRange(new Control[] { _cmbFiltroSemaforo, _chkLotesAgotados, _chkInactivos, pnlBuscar, _btnRegistrarInsumo });

            // 4. Tarjeta con la tabla PEPS
            _cardTabla = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            ConfigurarTablaInventario();
            _cardTabla.Controls.Add(_dgvInventario);

            Controls.AddRange(_tarjetas.Values.Select(t => (Control)t.Card).ToArray());
            Controls.AddRange(new Control[] { _pnlToolbar, _cardTabla, _pnlTopBar });

            Resize += (s, e) => AjustarLayoutResponsivo();
            Load += (s, e) => AjustarLayoutResponsivo();
            AjustarLayoutResponsivo();
        }

        private (PanelRedondeado Card, Label Conteo, Label Descripcion) CrearTarjetaSemaforo(NivelSemaforo nivel, Action onClick)
        {
            var card = new PanelRedondeado
            {
                RadioBorde = 14,
                BackColor = Color.White,
                Cursor = Cursors.Hand
            };

            var lblBadge = new Label
            {
                Text = $"●  {nivel.ToString().ToUpperInvariant()} · {SemaforoExistencias.Descripcion(nivel).ToUpperInvariant()}",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = SemaforoVisual.Acento(nivel),
                BackColor = SemaforoVisual.FondoSuave(nivel),
                Location = new Point(16, 14),
                Padding = new Padding(8, 3, 8, 3),
                AutoSize = true,
                Cursor = Cursors.Hand
            };

            var lblConteo = new Label
            {
                Text = "0 insumos",
                Font = new Font("Segoe UI", 17F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(14, 44),
                AutoSize = true,
                Cursor = Cursors.Hand
            };

            var lblDesc = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(16, 84),
                AutoSize = true,
                Cursor = Cursors.Hand
            };

            void EjecutarFiltro(object? s, EventArgs e) => onClick();
            card.Click += EjecutarFiltro;
            lblBadge.Click += EjecutarFiltro;
            lblConteo.Click += EjecutarFiltro;
            lblDesc.Click += EjecutarFiltro;

            card.Controls.AddRange(new Control[] { lblBadge, lblConteo, lblDesc });
            return (card, lblConteo, lblDesc);
        }

        private void AlternarFiltroKpi(int indiceEstado)
        {
            _cmbFiltroSemaforo.SelectedIndex = _cmbFiltroSemaforo.SelectedIndex == indiceEstado ? 0 : indiceEstado;
        }

        private void ActualizarContadoresKpi()
        {
            foreach (var (nivel, tarjeta) in _tarjetas)
            {
                // Las tarjetas cuentan solo insumos activos (los desactivados no requieren reabasto)
                int n = _resumenes.Count(r => r.Semaforo == nivel && r.Insumo.Estado);
                tarjeta.Conteo.Text = $"{n} {(n == 1 ? "insumo" : "insumos")}";

                string rango = nivel switch
                {
                    NivelSemaforo.Verde => $"≥ {_config.VerdeMinimo:0.##} % del stock máximo",
                    NivelSemaforo.Amarillo => $"{_config.AmarilloMinimo:0.##} % – {_config.AmarilloMaximo:0.##} %",
                    NivelSemaforo.Rojo => $"≤ {_config.RojoMaximo:0.##} % (con existencia)",
                    _ => "Sin existencias (0)"
                };
                string? aviso = SemaforoExistencias.AvisoReabastecimiento(nivel);
                tarjeta.Descripcion.Text = aviso == null ? rango : $"{rango} · {aviso}";
            }
        }

        private void ConfigurarTablaInventario()
        {
            _dgvInventario = new DataGridView
            {
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 46,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowTemplate = { Height = 44 },
                EnableHeadersVisualStyles = false
                // Sin bordes de celda: las líneas por insumo/lote las dibuja TablaInventario.PintarSeparadores
            };

            _dgvInventario.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#F5F2EE"),
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 6, 0),
                WrapMode = DataGridViewTriState.True
            };

            _dgvInventario.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White,
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                SelectionBackColor = ColorTranslator.FromHtml("#F9F4EE"),
                SelectionForeColor = TemaCafeteria.TextoOscuro,
                Padding = new Padding(6, 0, 6, 0)
            };

            AgregarColumna("colInsumo", "Insumo", 14);
            AgregarColumna("colTotal", "Existencia total", 10, true);
            AgregarColumna("colPorcentaje", "% abasto", 7, true);
            AgregarColumna("colSemaforo", "Semáforo", 9);
            AgregarColumna("colReabasto", "Reabastecimiento", 12);
            AgregarColumna("colLote", "Lote (orden PEPS)", 14);
            AgregarColumna("colFecha", "Fecha/Hora recepción", 12);
            AgregarColumna("colInicial", "Cant. inicial", 9, true);
            AgregarColumna("colDisponible", "Cant. disponible", 9, true);
            AgregarColumna("colProveedor", "Proveedor", 13);

            var colHistorial = new DataGridViewLinkColumn
            {
                Name = "colHistorial",
                HeaderText = "Movimientos y gestión",
                LinkColor = TemaCafeteria.CafePrimario,
                ActiveLinkColor = TemaCafeteria.TextoOscuro,
                TrackVisitedState = false,
                FillWeight = 11,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _dgvInventario.Columns.Add(colHistorial);

            // Insumo, aviso de reabastecimiento y proveedor parten renglón en vez de cortarse con "..."
            TablaInventario.Configurar(_dgvInventario, "colInsumo", "colReabasto", "colProveedor");

            _dgvInventario.RowPostPaint += (s, e) =>
                TablaInventario.PintarSeparadores(_dgvInventario, e, MismoInsumo, "colLote");

            _dgvInventario.CellPainting += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == _dgvInventario.Columns["colSemaforo"]!.Index &&
                    _dgvInventario.Rows[e.RowIndex].Tag is FilaInventario fila && !string.IsNullOrEmpty(e.Value as string))
                {
                    SemaforoVisual.PintarCelda(e, fila.Resumen.Semaforo);
                }
            };

            _dgvInventario.CellContentClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == _dgvInventario.Columns["colHistorial"]!.Index)
                    MostrarMenuGestion(e.RowIndex, e.ColumnIndex);
            };
            ConstruirMenuGestion();
            _dgvInventario.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) AbrirKardex(e.RowIndex);
            };
        }

        private void AgregarColumna(string nombre, string titulo, float peso, bool derecha = false)
        {
            var col = new DataGridViewTextBoxColumn
            {
                Name = nombre,
                HeaderText = titulo,
                FillWeight = peso,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            if (derecha)
            {
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _dgvInventario.Columns.Add(col);
        }

        private void FiltrarTabla()
        {
            string busqueda = Busqueda.Normalizar(_txtBuscar.Text);
            int filtroSem = _cmbFiltroSemaforo.SelectedIndex;
            NivelSemaforo? filtro = filtroSem >= 1 ? Niveles[filtroSem - 1] : null;

            var filas = new List<FilaInventario>();
            foreach (var res in _resumenes)
            {
                if (filtro.HasValue && res.Semaforo != filtro.Value)
                    continue;

                bool coincideInsumo = Busqueda.Coincide(busqueda, res.Insumo.Nombre, res.Insumo.Categoria);

                if (res.LotesActivos.Count == 0)
                {
                    if (coincideInsumo) filas.Add(new FilaInventario { Resumen = res });
                    continue;
                }

                // Lotes ya en orden PEPS; el número indica el orden de salida de los que tienen existencia
                int orden = 0;
                foreach (var lote in res.LotesActivos)
                {
                    int ordenLote = lote.CantidadDisponible > 0 ? ++orden : 0;
                    bool coincide = coincideInsumo ||
                                    Busqueda.Coincide(busqueda, lote.CodigoLote, lote.CodigoBarras, lote.NombreProveedor);
                    if (coincide)
                        filas.Add(new FilaInventario { Resumen = res, Lote = lote, OrdenPeps = ordenLote });
                }
            }

            _dgvInventario.SuspendLayout();
            _dgvInventario.Rows.Clear();

            ResumenInsumoInventario? anterior = null;
            foreach (var fila in filas)
            {
                var res = fila.Resumen;
                var ins = res.Insumo;
                var lote = fila.Lote;
                string u = ins.UnidadAbreviatura;

                bool primeraDelInsumo = !ReferenceEquals(anterior, res);
                anterior = res;

                string textoLote = lote == null
                    ? "Sin lotes con existencia"
                    : fila.OrdenPeps > 0 ? $"{fila.OrdenPeps}. {lote.CodigoLote}" : $"{lote.CodigoLote} (agotado)";

                bool inactivo = !ins.Estado;
                string aviso = inactivo ? "Insumo desactivado" : (res.AvisoReabastecimiento ?? "—");

                int idx = _dgvInventario.Rows.Add(
                    primeraDelInsumo ? (inactivo ? $"{ins.Nombre} (desactivado)" : ins.Nombre) : "",
                    primeraDelInsumo ? $"{Cant(ins.StockActualTotal)} {u}" : "",
                    primeraDelInsumo ? $"{res.PorcentajeStock.ToString("0.0", Mx)} %" : "",
                    primeraDelInsumo ? res.EtiquetaEstado : "",
                    primeraDelInsumo ? aviso : "",
                    textoLote,
                    lote?.FechaRecepcion.ToString("dd/MM/yyyy HH:mm", Mx) ?? "—",
                    lote == null ? "—" : $"{Cant(lote.CantidadInicial)} {u}",
                    lote == null ? "—" : $"{Cant(lote.CantidadDisponible)} {u}",
                    lote?.NombreProveedor ?? "—",
                    "Gestionar ▾");

                var row = _dgvInventario.Rows[idx];
                row.Tag = fila;

                if (inactivo)
                {
                    // Estado claramente distinto: texto gris en toda la fila y aviso "Insumo desactivado"
                    row.DefaultCellStyle.ForeColor = ColorInactivo;
                    row.DefaultCellStyle.BackColor = ColorTranslator.FromHtml("#FAF8F6");
                    if (primeraDelInsumo)
                    {
                        row.Cells["colInsumo"].Style.Font = TablaInventario.FuenteInsumo;
                        row.Cells["colReabasto"].Style.Font = TablaInventario.FuenteAviso;
                    }
                }
                else if (primeraDelInsumo)
                {
                    row.Cells["colInsumo"].Style.Font = TablaInventario.FuenteInsumo;
                    var celdaAviso = row.Cells["colReabasto"];
                    if (res.AvisoReabastecimiento != null)
                    {
                        celdaAviso.Style.ForeColor = SemaforoVisual.Acento(res.Semaforo);
                        celdaAviso.Style.Font = TablaInventario.FuenteAviso;
                    }
                    else
                    {
                        celdaAviso.Style.ForeColor = TemaCafeteria.TextoSecundario;
                    }
                }

                if (lote == null || fila.OrdenPeps == 0)
                {
                    row.Cells["colLote"].Style.ForeColor = TemaCafeteria.TextoSecundario;
                    row.Cells["colDisponible"].Style.ForeColor = TemaCafeteria.TextoSecundario;
                }
                else if (fila.OrdenPeps == 1)
                {
                    row.Cells["colLote"].ToolTipText = "Siguiente lote en salir (PEPS: recepción más antigua)";
                }
            }

            TablaInventario.AjustarAnchosMinimos(_dgvInventario,
                new Dictionary<string, int> { ["colSemaforo"] = TablaInventario.AnchoCeldaSemaforo() });

            _dgvInventario.ResumeLayout();
        }

        /// <summary>True si las dos filas son lotes del mismo insumo (para dibujar el grupo).</summary>
        private bool MismoInsumo(int filaA, int filaB)
            => _dgvInventario.Rows[filaA].Tag is FilaInventario a
               && _dgvInventario.Rows[filaB].Tag is FilaInventario b
               && ReferenceEquals(a.Resumen, b.Resumen);

        private void AbrirKardex(int rowIndex)
        {
            if (_dgvInventario.Rows[rowIndex].Tag is FilaInventario { Lote: { } lote })
                FrmKardexLote.Mostrar(FindForm() ?? (IWin32Window)this, lote);
        }

        private static string Cant(decimal valor) => FormatoInventario.Numero(valor);

        // =====================================================================
        // MOVIMIENTOS Y GESTIÓN DE INSUMOS
        // =====================================================================

        private IWin32Window Dueno => FindForm() ?? (IWin32Window)this;

        /// <summary>"+ Registrar insumo": alta de un insumo nuevo (o reactivación si el nombre es de uno desactivado).</summary>
        private void BtnRegistrarInsumo_Click(object? sender, EventArgs e)
        {
            var permiso = Permisos.Verificar(Operacion.AdministrarInsumosProveedores);
            if (!permiso.Exito)
            {
                MessageBox.Show(permiso.Mensaje, "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (FrmGestionInsumo.Mostrar(Dueno))
                CargarDatos();
        }

        /// <summary>
        /// Menú de "Gestionar ▾": fuente de 11 pt, renglones altos (padding vertical 9 px), ancho mínimo
        /// de 380 px y separadores con aire, para que sea cómodo de leer y de pulsar.
        /// </summary>
        private void ConstruirMenuGestion()
        {
            _menuGestion.Font = FuenteMenu;
            _menuGestion.ShowImageMargin = false;
            _menuGestion.Padding = new Padding(6, 8, 6, 8);
            _menuGestion.MinimumSize = new Size(380, 0);

            ToolStripMenuItem Opcion(string nombre, string texto, Action accion, Color? color = null)
            {
                var item = new ToolStripMenuItem(texto, null, (s, e) => { if (_filaMenu != null) accion(); })
                {
                    Name = nombre,
                    Padding = new Padding(10, 9, 18, 9),
                    Margin = new Padding(0, 1, 0, 1)
                };
                if (color.HasValue) item.ForeColor = color.Value;
                return item;
            }

            ToolStripSeparator Separador() => new() { Margin = new Padding(0, 6, 0, 6) };

            _menuGestion.Items.Add(Opcion("mnuLote", "Historial del lote",
                () => { if (_filaMenu!.Lote is { } lote) FrmKardexLote.Mostrar(Dueno, lote); }));
            _menuGestion.Items.Add(Opcion("mnuMovimientos", "Movimientos del insumo (todos los lotes)",
                () => FrmMovimientosInsumo.Mostrar(Dueno, _filaMenu!.Resumen.Insumo, _filaMenu.Resumen.Insumo.StockActualTotal)));
            _menuGestion.Items.Add(Separador());
            _menuGestion.Items.Add(Opcion("mnuEntrada", "Registrar entrada de mercancía (lote)…",
                () => AbrirRecepcion(_filaMenu!.Resumen.Insumo.IdInsumo)));
            _menuGestion.Items.Add(Opcion("mnuEditar", "Editar insumo…", () =>
            {
                if (FrmGestionInsumo.Mostrar(Dueno, _filaMenu!.Resumen.Insumo.IdInsumo))
                    CargarDatos();
            }));
            _menuGestion.Items.Add(Separador());
            _menuGestion.Items.Add(Opcion("mnuEstado", "Desactivar insumo…", () =>
            {
                var insumo = _filaMenu!.Resumen.Insumo;
                if (insumo.Estado) DesactivarInsumo(insumo);
                else ReactivarInsumo(insumo);
            }));
            _menuGestion.Items.Add(Opcion("mnuEliminar", "Eliminar insumo…",
                () => EliminarInsumo(_filaMenu!.Resumen.Insumo), ColorTranslator.FromHtml("#C62828")));
        }

        private void MostrarMenuGestion(int rowIndex, int columnIndex)
        {
            if (_dgvInventario.Rows[rowIndex].Tag is not FilaInventario fila)
                return;

            _filaMenu = fila;
            bool activo = fila.Resumen.Insumo.Estado;

            if (_menuGestion.Items["mnuLote"] is ToolStripMenuItem mnuLote)
            {
                mnuLote.Enabled = fila.Lote != null;
                mnuLote.Text = fila.Lote != null ? $"Historial del lote {fila.Lote.CodigoLote}" : "Historial del lote (sin lotes)";
            }

            // Un insumo desactivado no aparece en la recepción: primero hay que reactivarlo
            if (_menuGestion.Items["mnuEntrada"] is ToolStripMenuItem mnuEntrada)
            {
                mnuEntrada.Enabled = activo;
                mnuEntrada.Text = activo
                    ? "Registrar entrada de mercancía (lote)…"
                    : "Registrar entrada (reactiva el insumo primero)";
            }

            if (_menuGestion.Items["mnuEstado"] is ToolStripMenuItem mnuEstado)
                mnuEstado.Text = activo ? "Desactivar insumo…" : "Reactivar insumo…";

            var celda = _dgvInventario.GetCellDisplayRectangle(columnIndex, rowIndex, false);
            _menuGestion.Show(_dgvInventario, new Point(celda.Left, celda.Bottom));
        }

        private void ReactivarInsumo(Insumo insumo)
        {
            var confirmar = MessageBox.Show(Dueno,
                $"¿Reactivar \"{insumo.Nombre}\"?\n\nVolverá a aparecer en inventario, recepción, recetas y mermas.",
                "Reactivar insumo", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (confirmar != DialogResult.Yes)
                return;

            var r = _invNegocio.ReactivarInsumo(insumo.IdInsumo);
            MessageBox.Show(Dueno, r.Mensaje, r.Exito ? "Insumo reactivado" : "No se pudo reactivar",
                MessageBoxButtons.OK, r.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (r.Exito)
                CargarDatos();
        }

        /// <summary>
        /// RF-01: abre la misma recepción de mercancía que usa el cajero, en una ventana modal, con el
        /// insumo ya elegido (el proveedor se elige en la recepción). Al registrar un lote se recarga el inventario.
        /// </summary>
        private void AbrirRecepcion(int idInsumo)
        {
            var permiso = Permisos.Verificar(Operacion.RegistrarRecepcion);
            if (!permiso.Exito)
            {
                MessageBox.Show(permiso.Mensaje, "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool huboCambios = false;
            using var ventana = new Form
            {
                Text = "Registrar entrada · Recepción de mercancía",
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(1240, 800),
                MinimumSize = new Size(1000, 700),
                ShowInTaskbar = false,
                MinimizeBox = false,
                BackColor = TemaCafeteria.FondoCrema
            };

            var recepcion = new UC_RecepcionMercancia
            {
                Dock = DockStyle.Fill,
                Ruta = "ADMINISTRACIÓN / INVENTARIO / REGISTRAR ENTRADA"
            };
            recepcion.Preseleccionar(idInsumo);
            recepcion.RecepcionRegistrada += (s, ev) => huboCambios = true;
            ventana.Controls.Add(recepcion);
            ventana.ShowDialog(FindForm());

            if (huboCambios)
                CargarDatos();
        }

        private void DesactivarInsumo(Insumo insumo)
        {
            var confirmar = MessageBox.Show(Dueno,
                $"¿Desactivar \"{insumo.Nombre}\"?\n\n" +
                "• Dejará de aparecer en inventario, recepción, recetas y mermas.\n" +
                "• Sus lotes, kardex y ventas anteriores se conservan.\n" +
                "• Si después registras un insumo con el mismo nombre, se te ofrecerá reactivarlo.",
                "Desactivar insumo", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (confirmar != DialogResult.Yes)
                return;

            var r = _invNegocio.DesactivarInsumo(insumo.IdInsumo);
            MessageBox.Show(Dueno, r.Mensaje, r.Exito ? "Insumo desactivado" : "No se puede desactivar",
                MessageBoxButtons.OK, r.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (r.Exito)
                CargarDatos();
        }

        private void EliminarInsumo(Insumo insumo)
        {
            UsoInsumo uso;
            try
            {
                uso = _invNegocio.ObtenerUsoInsumo(insumo.IdInsumo);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Dueno, $"No se pudo consultar el historial del insumo:\n{ex.Message}", "Eliminar insumo",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (uso.TieneHistorial)
            {
                OfrecerDesactivar(insumo, uso);
                return;
            }

            var confirmar = MessageBox.Show(Dueno,
                $"¿Eliminar definitivamente \"{insumo.Nombre}\"?\n\n" +
                "No tiene lotes, recetas, mermas ni consumos, así que ningún historial se ve afectado.\n" +
                "Esta acción no se puede deshacer.",
                "Eliminar insumo", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirmar != DialogResult.Yes)
                return;

            var r = _invNegocio.EliminarInsumo(insumo.IdInsumo);
            if (r.TieneHistorial)
            {
                // Se usó entre la consulta y la confirmación: la capa de datos lo detectó y no borró nada
                OfrecerDesactivar(insumo, _invNegocio.ObtenerUsoInsumo(insumo.IdInsumo));
                return;
            }

            MessageBox.Show(Dueno, r.Mensaje, r.Exito ? "Insumo eliminado" : "No se pudo eliminar",
                MessageBoxButtons.OK, r.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (r.Exito)
                CargarDatos();
        }

        private void OfrecerDesactivar(Insumo insumo, UsoInsumo uso)
        {
            var respuesta = MessageBox.Show(Dueno,
                $"\"{insumo.Nombre}\" no se puede eliminar porque tiene historial: {uso.Lotes} lotes, " +
                $"{uso.LineasReceta} líneas de receta, {uso.Mermas} mermas y {uso.ConsumosVenta} consumos por venta.\n\n" +
                "Borrarlo alteraría el kardex y las ventas (RNF-04). ¿Quieres desactivarlo en su lugar?",
                "No se puede eliminar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (respuesta != DialogResult.Yes)
                return;

            var r = _invNegocio.DesactivarInsumo(insumo.IdInsumo);
            MessageBox.Show(Dueno, r.Mensaje, r.Exito ? "Insumo desactivado" : "No se puede desactivar",
                MessageBoxButtons.OK, r.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (r.Exito)
                CargarDatos();
        }

        private void AjustarLayoutResponsivo()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            int margenX = 32;
            int anchoUtil = Math.Max(760, ClientSize.Width - (margenX * 2));

            // 1. Fila de 4 tarjetas KPI (Verde, Amarillo, Rojo, Blanco)
            int yKpi = _pnlTopBar.Height + 16;
            int altoKpi = 120;   // cabe la descripción en dos renglones
            int gapKpi = 14;
            int anchoKpi = (anchoUtil - (gapKpi * 3)) / 4;

            for (int i = 0; i < Niveles.Length; i++)
            {
                int x = margenX + i * (anchoKpi + gapKpi);
                int ancho = i == Niveles.Length - 1 ? margenX + anchoUtil - x : anchoKpi;
                _tarjetas[Niveles[i]].Card.Bounds = new Rectangle(x, yKpi, ancho, altoKpi);
                // La descripción ("≥ 50 % del stock máximo · ...") parte renglón dentro de la tarjeta
                _tarjetas[Niveles[i]].Descripcion.MaximumSize = new Size(Math.Max(60, ancho - 34), 0);
            }

            // 2. Barra de filtros y búsqueda
            int topToolbar = yKpi + altoKpi + 14;
            _pnlToolbar.Bounds = new Rectangle(margenX, topToolbar, anchoUtil, 46);
            _btnRegistrarInsumo.Location = new Point(anchoUtil - _btnRegistrarInsumo.Width, 4);

            // Las casillas se colocan según su ancho real; el buscador ocupa el espacio que queda (180–310 px)
            _chkInactivos.Location = new Point(_chkLotesAgotados.Left + _chkLotesAgotados.PreferredSize.Width + 16, 10);
            if (_pnlToolbar.Controls["pnlBuscar"] is Panel pnlB)
            {
                int libre = _btnRegistrarInsumo.Left - 14 - (_chkInactivos.Left + _chkInactivos.PreferredSize.Width + 14);
                pnlB.Width = Math.Clamp(libre, 180, 310);
                _txtBuscar.Width = pnlB.Width - 46;
                pnlB.Location = new Point(_btnRegistrarInsumo.Left - pnlB.Width - 14, 4);
            }

            // 3. Tabla PEPS
            int yTabla = topToolbar + 52;
            int altoTabla = Math.Max(280, ClientSize.Height - yTabla - 22);
            _cardTabla.Bounds = new Rectangle(margenX, yTabla, anchoUtil, altoTabla);
            _dgvInventario.Bounds = new Rectangle(12, 12, anchoUtil - 24, altoTabla - 24);
        }
    }
}
