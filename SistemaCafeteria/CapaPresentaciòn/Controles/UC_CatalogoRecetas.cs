using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CapaLogica;
using CapaPresentacion.Estilos;
using CapaPresentaciòn.Estilos;
using Ent = CapaEntidades;

namespace CapaPresentaciòn.Controles.Admin
{
    public partial class UC_CatalogoRecetas : UserControl
    {
        private const string TodasLasCategorias = "Todas las categorías";
        private const string FiltroActivos = "Activos";
        private const string FiltroInactivos = "Inactivos";
        private const string FiltroTodos = "Todos";

        private readonly CatalogoNegocio _negocio = new();
        private readonly CultureInfo _culturaMxn = CultureInfo.GetCultureInfo("es-MX");

        // Datos cargados desde MySQL
        private List<Ent.Producto> _productos = new();
        private List<Ent.Categoria> _categorias = new();
        private List<Ent.Insumo> _insumos = new();
        private Dictionary<int, Ent.UnidadMedida> _unidades = new();
        private Dictionary<int, decimal> _costosReferencia = new();

        // Estado de edición
        private Ent.Producto? _productoSeleccionado;
        private List<Ent.DetalleReceta> _recetaEdicion = new();
        private bool _recetaModificada;
        private string? _imagenEdicion;
        private bool _suprimirSeleccion;

        // Barra superior
        private Panel _pnlTopBar = null!;
        private Label _lblRuta = null!;
        private Label _lblTitulo = null!;
        private Label _lblSubtitulo = null!;

        // Columna izquierda: Catálogo de productos vendibles
        private PanelRedondeado _cardCatalogo = null!;
        private TextBox _txtBuscarProd = null!;
        private ComboBox _cmbFiltroCat = null!;
        private ComboBox _cmbFiltroEstado = null!;
        private Button _btnNuevoProducto = null!;
        private DataGridView _dgvProductos = null!;

        // Columna derecha: Ficha de producto + Editor de receta
        private PanelRedondeado _cardDetalle = null!;
        private PictureBox _picProducto = null!;
        private TextBox _txtNombreProd = null!;
        private ComboBox _cmbCategoriaProd = null!;
        private TextBox _txtPrecioProd = null!;
        private TextBox _txtCodigoBarras = null!;
        private Label _lblEstadoProd = null!;
        private Button _btnGuardarProducto = null!;
        private Button _btnEstadoProducto = null!;
        private Button _btnEliminarProducto = null!;

        // Sección inferior derecha: Tabla de receta e insumos
        private ComboBox _cmbNuevoInsumo = null!;
        private TextBox _txtCantidadInsumo = null!;
        private ComboBox _cmbUnidadInsumo = null!;
        private Button _btnAgregarInsumo = null!;
        private DataGridView _dgvReceta = null!;
        private Label _lblCostoRecetaVal = null!;
        private Button _btnEliminarReceta = null!;

        public UC_CatalogoRecetas()
        {
            ConfigurarInterfaz();

            Load += (s, e) =>
            {
                if (LicenseManager.UsageMode == LicenseUsageMode.Designtime || DesignMode)
                    return;

                CargarDatos();
            };
        }

        // =====================================================================
        // CARGA DE DATOS DESDE MYSQL
        // =====================================================================

        private void CargarDatos(int? idSeleccionar = null)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                _categorias = _negocio.ObtenerCategorias();
                _insumos = _negocio.ObtenerInsumosParaReceta();
                _unidades = _negocio.ObtenerUnidadesMedida().ToDictionary(u => u.IdUnidad);
                _costosReferencia = _negocio.ObtenerCostosReferencia();
                _productos = _negocio.ObtenerProductos(soloActivos: false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo cargar el catálogo desde MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            LlenarCombos();

            int? id = idSeleccionar
                      ?? _productoSeleccionado?.IdProducto
                      ?? (_productos.FirstOrDefault(PasaFiltroEstado) ?? _productos.FirstOrDefault())?.IdProducto;
            if (id.HasValue)
                CargarProductoEnFicha(id.Value);
            else
                PrepararProductoNuevo();

            FiltrarProductos();
        }

        private void LlenarCombos()
        {
            string filtroActual = _cmbFiltroCat.SelectedItem?.ToString() ?? TodasLasCategorias;

            _cmbFiltroCat.BeginUpdate();
            _cmbFiltroCat.Items.Clear();
            _cmbFiltroCat.Items.Add(TodasLasCategorias);
            foreach (var c in _categorias)
                _cmbFiltroCat.Items.Add(c.Nombre);
            _cmbFiltroCat.EndUpdate();

            int idx = _cmbFiltroCat.Items.IndexOf(filtroActual);
            _cmbFiltroCat.SelectedIndex = idx >= 0 ? idx : 0;

            _cmbCategoriaProd.Items.Clear();
            foreach (var c in _categorias)
                _cmbCategoriaProd.Items.Add(c.Nombre);

            _cmbUnidadInsumo.Items.Clear();
            foreach (var u in _unidades.Values.OrderBy(u => u.IdUnidad))
                _cmbUnidadInsumo.Items.Add(u);

            _cmbNuevoInsumo.Items.Clear();
            foreach (var i in _insumos)
                _cmbNuevoInsumo.Items.Add(i);
            if (_cmbNuevoInsumo.Items.Count > 0)
                _cmbNuevoInsumo.SelectedIndex = 0;
        }

        private void SeleccionarUnidadPorDefectoDeInsumo(Ent.Insumo? insumo)
        {
            if (insumo == null || _cmbUnidadInsumo.Items.Count == 0)
                return;

            for (int i = 0; i < _cmbUnidadInsumo.Items.Count; i++)
            {
                if (_cmbUnidadInsumo.Items[i] is Ent.UnidadMedida um && um.IdUnidad == insumo.IdUnidad)
                {
                    _cmbUnidadInsumo.SelectedIndex = i;
                    return;
                }
            }
        }

        // =====================================================================
        // CONSTRUCCIÓN DE LA INTERFAZ
        // =====================================================================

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
                Text = "ADMINISTRACIÓN / CATÁLOGO Y RECETAS PEPS",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.CafePrimario,
                Location = new Point(32, 14),
                AutoSize = true
            };

            _lblTitulo = new Label
            {
                Text = "Catálogo y recetas",
                Font = new Font("Segoe UI", 18.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(30, 32),
                AutoSize = true
            };

            _lblSubtitulo = new Label
            {
                Text = "Administra tu catálogo, código de barras, define las recetas y configura los insumos de tu cafetería.",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(32, 65),
                AutoSize = true
            };

            _pnlTopBar.Controls.AddRange(new Control[] { _lblRuta, _lblTitulo, _lblSubtitulo });

            ConstruirPanelCatalogoIzquierdo();
            ConstruirPanelDetalleDerecho();

            Controls.AddRange(new Control[] { _cardCatalogo, _cardDetalle, _pnlTopBar });

            Resize += (s, e) => AjustarLayoutResponsivo();
            Load += (s, e) => AjustarLayoutResponsivo();
            AjustarLayoutResponsivo();
        }

        private void ConstruirPanelCatalogoIzquierdo()
        {
            _cardCatalogo = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            Label lblTitCat = new Label
            {
                Text = "Catálogo de productos (0)",
                Name = "lblTitCat",
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(20, 18),
                AutoSize = true
            };

            Label lblSubPrecios = new Label
            {
                Name = "lblSubPrecios",
                Text = "Precios en MXN",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = TemaCafeteria.TextoSecundario,
                Location = new Point(22, 42),
                AutoSize = true
            };

            _btnNuevoProducto = new Button
            {
                Text = "+ Nuevo",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(92, 32),
                Cursor = Cursors.Hand
            };
            _btnNuevoProducto.FlatAppearance.BorderSize = 0;
            _btnNuevoProducto.Click += BtnNuevoProducto_Click;

            _txtBuscarProd = new TextBox
            {
                Font = new Font("Segoe UI", 9.5F),
                PlaceholderText = "Buscar por nombre o código de barras...",
                Location = new Point(20, 68),
                Height = 30
            };
            _txtBuscarProd.TextChanged += (s, e) => FiltrarProductos();

            _cmbFiltroCat = new ComboBox
            {
                Font = new Font("Segoe UI", 9.5F),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(20, 102),
                Height = 32
            };
            _cmbFiltroCat.Items.Add(TodasLasCategorias);
            _cmbFiltroCat.SelectedIndex = 0;
            _cmbFiltroCat.SelectedIndexChanged += (s, e) => FiltrarProductos();

            // Filtro rápido por estado (RF-04): los inactivos no estorban en la operación diaria,
            // pero se pueden consultar o reactivar eligiendo "Inactivos" o "Todos".
            _cmbFiltroEstado = new ComboBox
            {
                Font = new Font("Segoe UI", 9.5F),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(20, 102),
                Width = 120,
                Height = 32
            };
            _cmbFiltroEstado.Items.AddRange(new object[] { FiltroActivos, FiltroInactivos, FiltroTodos });
            _cmbFiltroEstado.SelectedIndex = 0;
            _cmbFiltroEstado.SelectedIndexChanged += (s, e) => FiltrarProductos();

            _dgvProductos = new DataGridView
            {
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 38,
                RowTemplate = { Height = 40 },
                EnableHeadersVisualStyles = false,
                GridColor = TemaCafeteria.BordeSuave,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
            };

            _dgvProductos.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#F5F2EE"),
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Padding = new Padding(6, 0, 6, 0)
            };

            _dgvProductos.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White,
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 8.5F),
                SelectionBackColor = ColorTranslator.FromHtml("#EFE6DC"),
                SelectionForeColor = TemaCafeteria.TextoOscuro,
                Padding = new Padding(6, 0, 6, 0)
            };

            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdId", HeaderText = "Id", Visible = false });
            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdNombre", HeaderText = "Nombre", FillWeight = 28 });
            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdCat", HeaderText = "Categoría", FillWeight = 22 });
            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdPrecio", HeaderText = "Precio", FillWeight = 15 });
            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdEstado", HeaderText = "Estado", FillWeight = 14 });
            _dgvProductos.Columns.Add(new DataGridViewTextBoxColumn { Name = "colProdCodigo", HeaderText = "Código de barras", FillWeight = 23 });

            _dgvProductos.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == _dgvProductos.Columns["colProdEstado"]!.Index)
                {
                    string estado = e.Value?.ToString() ?? "Activo";
                    bool activo = estado == "Activo";
                    e.CellStyle!.ForeColor = activo ? ColorTranslator.FromHtml("#1F4E35") : ColorTranslator.FromHtml("#C62828");
                    e.CellStyle.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
                }
            };

            _dgvProductos.SelectionChanged += (s, e) =>
            {
                if (_suprimirSeleccion || _dgvProductos.SelectedRows.Count == 0)
                    return;

                if (_dgvProductos.SelectedRows[0].Cells["colProdId"].Value is not int id)
                    return;

                if (_productoSeleccionado?.IdProducto == id)
                    return;

                CargarProductoEnFicha(id);
            };

            _cardCatalogo.Controls.AddRange(new Control[] { lblTitCat, lblSubPrecios, _btnNuevoProducto, _txtBuscarProd, _cmbFiltroCat, _cmbFiltroEstado, _dgvProductos });
        }

        private void ConstruirPanelDetalleDerecho()
        {
            _cardDetalle = new PanelRedondeado
            {
                RadioBorde = 16,
                BackColor = Color.White
            };

            _picProducto = new PictureBox
            {
                Location = new Point(24, 22),
                Size = new Size(118, 126),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = ColorTranslator.FromHtml("#F7F3EE"),
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand
            };
            _picProducto.Click += (s, e) => SeleccionarImagen();
            new ToolTip().SetToolTip(_picProducto, "Haz clic para elegir la imagen del producto");

            Label lblNom = new Label { Text = "Nombre del producto", Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = TemaCafeteria.TextoSecundario, Location = new Point(156, 18), AutoSize = true };
            _txtNombreProd = new TextBox { Font = new Font("Segoe UI", 10F, FontStyle.Bold), Location = new Point(156, 38), Width = 220 };

            Label lblCod = new Label { Text = "Código de barras (EAN / SKU)", Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = TemaCafeteria.TextoSecundario, Location = new Point(390, 18), AutoSize = true };
            _txtCodigoBarras = new TextBox
            {
                Font = new Font("Segoe UI", 10F, FontStyle.Regular),
                PlaceholderText = "Opcional, ej. 7501234567893",
                Location = new Point(390, 38),
                Width = 180
            };

            Label lblCat = new Label { Text = "Categoría", Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = TemaCafeteria.TextoSecundario, Location = new Point(156, 74), AutoSize = true };
            _cmbCategoriaProd = new ComboBox { Font = new Font("Segoe UI", 9.5F), DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(156, 94), Width = 155 };

            Label lblPrec = new Label { Text = "Precio ($)", Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = TemaCafeteria.TextoSecundario, Location = new Point(322, 74), AutoSize = true };
            _txtPrecioProd = new TextBox { Font = new Font("Segoe UI", 10F, FontStyle.Bold), Location = new Point(322, 94), Width = 82 };

            // Indicador de estado (solo lectura). El cambio se hace al instante con "Desactivar/Activar producto".
            _lblEstadoProd = new Label
            {
                Text = "● Activo",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = TemaCafeteria.SemaforoVerde,
                Location = new Point(412, 99),
                AutoSize = true
            };

            _btnGuardarProducto = new Button
            {
                Text = "Guardar",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = ColorTranslator.FromHtml("#1F4E35"),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(92, 32),
                Location = new Point(485, 92),
                Cursor = Cursors.Hand
            };
            _btnGuardarProducto.FlatAppearance.BorderSize = 0;
            _btnGuardarProducto.Click += BtnGuardarProducto_Click;

            // Gestión del producto (RF-04 / RNF-04): acciones inmediatas sobre el producto guardado
            _btnEstadoProducto = new Button
            {
                Text = "Desactivar producto",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(150, 28),
                Location = new Point(156, 126),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            _btnEstadoProducto.FlatAppearance.BorderColor = TemaCafeteria.BordeSuave;
            _btnEstadoProducto.Click += BtnEstadoProducto_Click;

            _btnEliminarProducto = new Button
            {
                Text = "Eliminar producto",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#C62828"),
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(140, 28),
                Location = new Point(314, 126),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            _btnEliminarProducto.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#C62828");
            _btnEliminarProducto.Click += BtnEliminarProducto_Click;
            new ToolTip().SetToolTip(_btnEliminarProducto,
                "Solo para productos que nunca se han vendido. Si tiene ventas, desactívalo (RNF-04).");

            Panel sep = new Panel { Name = "sepReceta", Location = new Point(24, 162), Height = 1, BackColor = TemaCafeteria.BordeSuave };

            Label lblRecetaTit = new Label
            {
                Text = "Receta / Explosión de insumos (descuento PEPS por unidad vendida)",
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                Location = new Point(24, 174),
                AutoSize = true
            };

            // Controles para agregar insumo a la receta (incluye selector de unidad RNF-01)
            _cmbNuevoInsumo = new ComboBox
            {
                Font = new Font("Segoe UI", 9.5F),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(24, 204),
                Width = 205,
                DisplayMember = "Nombre"
            };

            _txtCantidadInsumo = new TextBox
            {
                Font = new Font("Segoe UI", 9.5F),
                PlaceholderText = "Cant. (0.020)",
                Location = new Point(236, 204),
                Width = 88
            };

            _cmbUnidadInsumo = new ComboBox
            {
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(330, 204),
                Width = 66,
                DisplayMember = "Abreviatura"
            };

            _cmbNuevoInsumo.SelectedIndexChanged += (s, e) =>
            {
                SeleccionarUnidadPorDefectoDeInsumo(_cmbNuevoInsumo.SelectedItem as Ent.Insumo);
            };

            _btnAgregarInsumo = new Button
            {
                Text = "+ Agregar a receta",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = TemaCafeteria.CafePrimario,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(165, 30),
                Location = new Point(404, 202),
                Cursor = Cursors.Hand
            };
            _btnAgregarInsumo.FlatAppearance.BorderSize = 0;
            _btnAgregarInsumo.Click += BtnAgregarInsumo_Click;

            _dgvReceta = new DataGridView
            {
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 36,
                RowTemplate = { Height = 36 },
                EnableHeadersVisualStyles = false,
                GridColor = TemaCafeteria.BordeSuave,
                Location = new Point(24, 244)
            };

            _dgvReceta.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#F5F2EE"),
                ForeColor = TemaCafeteria.TextoOscuro,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            _dgvReceta.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRecInsumo", HeaderText = "Insumo de inventario", FillWeight = 38 });
            _dgvReceta.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRecCant", HeaderText = "Cantidad", FillWeight = 18 });
            _dgvReceta.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRecUnidad", HeaderText = "Unidad", FillWeight = 14 });
            _dgvReceta.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRecCosto", HeaderText = "Costo est.", FillWeight = 18 });

            var colQuitar = new DataGridViewButtonColumn
            {
                Name = "colRecQuitar",
                HeaderText = "Acción",
                Text = "Quitar",
                UseColumnTextForButtonValue = true,
                FillWeight = 14
            };
            _dgvReceta.Columns.Add(colQuitar);

            _dgvReceta.CellContentClick += (s, e) =>
            {
                if (e.RowIndex >= 0
                    && e.RowIndex < _recetaEdicion.Count
                    && e.ColumnIndex == _dgvReceta.Columns["colRecQuitar"]!.Index)
                {
                    _recetaEdicion.RemoveAt(e.RowIndex);
                    _recetaModificada = true;
                    RefrescarTablaReceta();
                }
            };

            _lblCostoRecetaVal = new Label
            {
                Text = "Costo estimado de receta: $0.00",
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = TemaCafeteria.TextoOscuro,
                AutoSize = true
            };

            _btnEliminarReceta = new Button
            {
                Text = "Eliminar receta",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#C62828"),
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(140, 30),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            _btnEliminarReceta.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#C62828");
            _btnEliminarReceta.FlatAppearance.BorderSize = 1;
            _btnEliminarReceta.Click += BtnEliminarReceta_Click;
            new ToolTip().SetToolTip(_btnEliminarReceta,
                "Quita la receta vigente del producto. Las ventas anteriores conservan su receta (RNF-04).");

            _cardDetalle.Controls.AddRange(new Control[]
            {
                _picProducto, lblNom, _txtNombreProd, lblCod, _txtCodigoBarras,
                lblCat, _cmbCategoriaProd, lblPrec, _txtPrecioProd, _lblEstadoProd, _btnGuardarProducto,
                _btnEstadoProducto, _btnEliminarProducto,
                sep, lblRecetaTit,
                _cmbNuevoInsumo, _txtCantidadInsumo, _cmbUnidadInsumo, _btnAgregarInsumo,
                _dgvReceta, _lblCostoRecetaVal, _btnEliminarReceta
            });
        }

        // =====================================================================
        // LISTA DE PRODUCTOS
        // =====================================================================

        private void FiltrarProductos()
        {
            if (_dgvProductos == null)
                return;

            string texto = Busqueda.Normalizar(_txtBuscarProd.Text);
            string cat = _cmbFiltroCat.SelectedItem?.ToString() ?? TodasLasCategorias;

            _suprimirSeleccion = true;
            _dgvProductos.Rows.Clear();
            int conteo = 0;

            foreach (var p in _productos)
            {
                if (!PasaFiltroEstado(p))
                    continue;

                if (cat != TodasLasCategorias && p.NombreCategoria != cat)
                    continue;

                string codigo = p.CodigoBarras ?? string.Empty;

                if (!Busqueda.Coincide(texto, p.Nombre, codigo))
                    continue;

                string estado = p.Estado != "Activo"
                    ? "Inactivo"
                    : (p.IdVersionRecetaActiva.HasValue ? "Activo" : "Sin receta");

                _dgvProductos.Rows.Add(
                    p.IdProducto,
                    p.Nombre,
                    p.NombreCategoria,
                    p.Precio.ToString("C2", _culturaMxn),
                    estado,
                    string.IsNullOrWhiteSpace(codigo) ? "-" : codigo
                );
                conteo++;
            }

            _dgvProductos.ClearSelection();
            if (_productoSeleccionado != null)
            {
                foreach (DataGridViewRow row in _dgvProductos.Rows)
                {
                    if (row.Cells["colProdId"].Value is int id && id == _productoSeleccionado.IdProducto)
                    {
                        _dgvProductos.CurrentCell = row.Cells["colProdNombre"];
                        row.Selected = true;
                        break;
                    }
                }
            }
            _suprimirSeleccion = false;

            if (_cardCatalogo.Controls["lblTitCat"] is Label lbl)
                lbl.Text = $"Catálogo de productos ({conteo})";
        }

        private bool PasaFiltroEstado(Ent.Producto p)
        {
            string filtro = _cmbFiltroEstado?.SelectedItem?.ToString() ?? FiltroActivos;
            bool activo = p.Estado == "Activo";
            return filtro switch
            {
                FiltroActivos => activo,
                FiltroInactivos => !activo,
                _ => true
            };
        }

        /// <summary>Refleja en la ficha el estado del producto y habilita sus acciones.</summary>
        private void MostrarEstadoProducto(Ent.Producto? prod)
        {
            bool guardado = prod != null;
            bool activo = prod == null || prod.Estado == "Activo";

            _lblEstadoProd.Text = !guardado ? "● Nuevo" : (activo ? "● Activo" : "● Inactivo");
            _lblEstadoProd.ForeColor = !guardado
                ? TemaCafeteria.TextoSecundario
                : (activo ? TemaCafeteria.SemaforoVerde : ColorTranslator.FromHtml("#C62828"));

            _btnEstadoProducto.Enabled = guardado;
            _btnEstadoProducto.Text = activo ? "Desactivar producto" : "Activar producto";
            _btnEliminarProducto.Enabled = guardado;
        }

        // =====================================================================
        // FICHA DEL PRODUCTO
        // =====================================================================

        private void CargarProductoEnFicha(int idProducto)
        {
            Ent.Producto? prod;
            try
            {
                prod = _negocio.ObtenerProductoConReceta(idProducto);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo cargar el producto desde MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (prod == null)
                return;

            _productoSeleccionado = prod;
            _txtNombreProd.Text = prod.Nombre;
            _txtCodigoBarras.Text = prod.CodigoBarras ?? string.Empty;
            _cmbCategoriaProd.SelectedItem = prod.NombreCategoria;
            _txtPrecioProd.Text = prod.Precio.ToString("0.00", CultureInfo.InvariantCulture);
            MostrarEstadoProducto(prod);

            _imagenEdicion = prod.ImagenRuta;
            MostrarImagen(_imagenEdicion);

            _recetaEdicion = prod.RecetaActiva
                .Select(d => new Ent.DetalleReceta
                {
                    IdInsumo = d.IdInsumo,
                    IdUnidad = d.IdUnidad,
                    Cantidad = d.Cantidad,
                    NombreInsumo = d.NombreInsumo,
                    UnidadAbreviatura = d.UnidadAbreviatura
                })
                .ToList();
            _recetaModificada = false;
            _btnEliminarReceta.Enabled = prod.IdVersionRecetaActiva.HasValue;

            RefrescarTablaReceta();
        }

        private void PrepararProductoNuevo()
        {
            _productoSeleccionado = null;

            _suprimirSeleccion = true;
            _dgvProductos.ClearSelection();
            _suprimirSeleccion = false;

            _txtNombreProd.Text = string.Empty;
            _txtCodigoBarras.Text = string.Empty;
            _txtPrecioProd.Text = string.Empty;
            _cmbCategoriaProd.SelectedIndex = _cmbCategoriaProd.Items.Count > 0 ? 0 : -1;
            MostrarEstadoProducto(null);

            _imagenEdicion = null;
            MostrarImagen(null);

            _recetaEdicion = new List<Ent.DetalleReceta>();
            _recetaModificada = false;
            _btnEliminarReceta.Enabled = false;
            RefrescarTablaReceta();

            _txtNombreProd.Focus();
        }

        private void MostrarImagen(string? archivo)
        {
            var anterior = _picProducto.Image;
            _picProducto.Image = null;
            anterior?.Dispose();

            if (string.IsNullOrWhiteSpace(archivo))
                return;

            string ruta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Productos", archivo);
            if (!File.Exists(ruta))
                return;

            try
            {
                using var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read);
                using var img = Image.FromStream(fs);
                _picProducto.Image = new Bitmap(img);
            }
            catch (Exception)
            {
                _picProducto.Image = null;
            }
        }

        private void SeleccionarImagen()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Selecciona la imagen del producto",
                Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp"
            };

            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                string carpeta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Productos");
                Directory.CreateDirectory(carpeta);

                string nombreArchivo = Path.GetFileName(dlg.FileName);
                string destino = Path.Combine(carpeta, nombreArchivo);

                if (!string.Equals(Path.GetFullPath(dlg.FileName), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase))
                    File.Copy(dlg.FileName, destino, overwrite: true);

                _imagenEdicion = nombreArchivo;
                MostrarImagen(nombreArchivo);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo copiar la imagen:\n{ex.Message}",
                    "Imagen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // =====================================================================
        // RECETA
        // =====================================================================

        private void RefrescarTablaReceta()
        {
            if (_dgvReceta == null)
                return;

            _dgvReceta.Rows.Clear();
            CatalogoNegocio.OrdenarLineasReceta(_recetaEdicion);

            decimal costoTotal = 0m;
            bool faltanCostos = false;

            foreach (var item in _recetaEdicion)
            {
                decimal? costo = CalcularCostoLinea(item);
                if (costo.HasValue)
                    costoTotal += costo.Value;
                else
                    faltanCostos = true;

                _dgvReceta.Rows.Add(
                    item.NombreInsumo,
                    item.Cantidad.ToString("0.###", CultureInfo.InvariantCulture),
                    item.UnidadAbreviatura,
                    costo.HasValue ? costo.Value.ToString("C2", _culturaMxn) : "Sin lotes",
                    "Quitar"
                );
            }

            _lblCostoRecetaVal.Text = $"Costo estimado de receta: {costoTotal.ToString("C2", _culturaMxn)}"
                                      + (faltanCostos ? " (algunos insumos sin lotes)" : string.Empty);
        }

        private decimal? CalcularCostoLinea(Ent.DetalleReceta linea)
        {
            if (!_costosReferencia.TryGetValue(linea.IdInsumo, out decimal costoReferencia))
                return null;

            decimal factor = 1m;
            var insumo = _insumos.FirstOrDefault(i => i.IdInsumo == linea.IdInsumo);
            if (insumo != null
                && _unidades.TryGetValue(linea.IdUnidad, out var unidadReceta)
                && _unidades.TryGetValue(insumo.IdUnidad, out var unidadInsumo))
            {
                // Una línea antigua con unidades incompatibles no tiene costo calculable (RNF-01)
                if (!CatalogoNegocio.SonCompatibles(unidadReceta, unidadInsumo))
                    return null;
                factor = CatalogoNegocio.FactorConversion(unidadReceta, unidadInsumo);
            }

            return Ent.Redondeo.Importe(linea.Cantidad * factor * costoReferencia);
        }

        private void BtnAgregarInsumo_Click(object? sender, EventArgs e)
        {
            if (_cmbNuevoInsumo.SelectedItem is not Ent.Insumo insumo)
            {
                MessageBox.Show("Selecciona un insumo de la lista.", "Insumo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_cmbUnidadInsumo.SelectedItem is not Ent.UnidadMedida unidadSeleccionada)
            {
                MessageBox.Show("Selecciona una unidad de medida.", "Unidad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!EntradaNumerica.TryLeerCantidad(_txtCantidadInsumo.Text, out decimal cantidad, out string errorCantidad) || cantidad <= 0)
            {
                string mensaje = errorCantidad.Length > 0
                    ? errorCantidad
                    : "Ingresa una cantidad mayor a cero (por ejemplo: 0.020).";
                MessageBox.Show(mensaje, "Cantidad inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // RNF-01: rechazar conversiones entre unidades incompatibles (ej. pz con ml)
            if (_unidades.TryGetValue(insumo.IdUnidad, out var unidadInsumo)
                && !CatalogoNegocio.SonCompatibles(unidadSeleccionada, unidadInsumo))
            {
                MessageBox.Show(
                    $"La unidad \"{unidadSeleccionada.Abreviatura}\" ({unidadSeleccionada.Tipo}) no es compatible con \"{insumo.Nombre}\", " +
                    $"que se maneja en \"{unidadInsumo.Abreviatura}\" ({unidadInsumo.Tipo}).",
                    "Unidad incompatible",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            var existente = _recetaEdicion.FirstOrDefault(r => r.IdInsumo == insumo.IdInsumo);
            if (existente != null)
            {
                // Al sumar a una línea existente en otra unidad (ej. 0.015 kg + 0.4 g) se expresa el total
                // en la unidad más pequeña de las dos (g o ml): ahí ambas cantidades de 3 decimales son exactas
                // y no se pierde nada al redondear (RNF-01).
                if (_unidades.TryGetValue(existente.IdUnidad, out var uExistente)
                    && uExistente.IdUnidad != unidadSeleccionada.IdUnidad)
                {
                    if (!CatalogoNegocio.SonCompatibles(uExistente, unidadSeleccionada))
                    {
                        MessageBox.Show(
                            $"La línea existente de \"{insumo.Nombre}\" está en \"{uExistente.Abreviatura}\", que no es compatible con \"{unidadSeleccionada.Abreviatura}\". " +
                            "Quita la línea y vuelve a agregarla con una unidad válida.",
                            "Unidad incompatible", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    var destino = (Ent.ConversionUnidades.FactorBase(unidadSeleccionada.Abreviatura) ?? 1m)
                                  < (Ent.ConversionUnidades.FactorBase(uExistente.Abreviatura) ?? 1m)
                        ? unidadSeleccionada
                        : uExistente;

                    decimal total = existente.Cantidad * CatalogoNegocio.FactorConversion(uExistente, destino)
                                  + cantidad * CatalogoNegocio.FactorConversion(unidadSeleccionada, destino);

                    existente.IdUnidad = destino.IdUnidad;
                    existente.UnidadAbreviatura = destino.Abreviatura;
                    existente.Cantidad = total;
                }
                else
                {
                    existente.Cantidad += cantidad;
                }
            }
            else
            {
                _recetaEdicion.Add(new Ent.DetalleReceta
                {
                    IdInsumo = insumo.IdInsumo,
                    IdUnidad = unidadSeleccionada.IdUnidad,
                    Cantidad = cantidad,
                    NombreInsumo = insumo.Nombre,
                    UnidadAbreviatura = unidadSeleccionada.Abreviatura
                });
            }

            _recetaModificada = true;
            _txtCantidadInsumo.Clear();
            RefrescarTablaReceta();
        }

        // =====================================================================
        // BOTONES
        // =====================================================================

        private void BtnNuevoProducto_Click(object? sender, EventArgs e)
        {
            PrepararProductoNuevo();
        }

        private void BtnGuardarProducto_Click(object? sender, EventArgs e)
        {
            string nombre = _txtNombreProd.Text.Trim();

            if (!EntradaNumerica.TryLeerImporte(_txtPrecioProd.Text, out decimal precio, out string errorPrecio) || precio <= 0)
            {
                string mensaje = errorPrecio.Length > 0
                    ? $"Precio de venta: {errorPrecio}"
                    : "El precio de venta debe ser mayor a cero.";
                MessageBox.Show(mensaje, "Validación", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string nombreCategoria = _cmbCategoriaProd.SelectedItem?.ToString() ?? string.Empty;
            var categoria = _categorias.FirstOrDefault(c => c.Nombre == nombreCategoria);
            if (categoria == null)
            {
                MessageBox.Show("Selecciona una categoría.", "Validación", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string codigo = _txtCodigoBarras.Text.Trim();
            bool esNuevo = _productoSeleccionado == null;

            // Receta vacía: se valida ANTES de guardar cualquier cosa para no dejar cambios a medias.
            if (_recetaModificada && _recetaEdicion.Count == 0)
            {
                if (!esNuevo && _productoSeleccionado!.IdVersionRecetaActiva.HasValue)
                {
                    // Tenía receta y se quitaron todos los insumos: no se guarda una versión vacía.
                    MessageBox.Show(
                        "La receta no puede quedar vacía. Agrega al menos un insumo con una cantidad válida.\n\n" +
                        "Si lo que quieres es quitarle la receta a este producto, usa el botón \"Eliminar receta\" " +
                        "(las ventas anteriores conservan su receta).",
                        "Receta sin insumos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Nunca tuvo receta: no hay nada que guardar como receta; se trata como "sin ingredientes".
                _recetaModificada = false;
            }

            var producto = new Ent.Producto
            {
                IdProducto = _productoSeleccionado?.IdProducto ?? 0,
                IdCategoria = categoria.IdCategoria,
                Nombre = nombre,
                Precio = precio,
                CodigoBarras = (codigo.Length == 0 || codigo == "-") ? null : codigo,
                ImagenRuta = _imagenEdicion
            };

            try
            {
                Cursor = Cursors.WaitCursor;

                var resProducto = _negocio.GuardarProducto(producto);
                if (!resProducto.Exito)
                {
                    MessageBox.Show(resProducto.Mensaje, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                int idProducto = resProducto.IdProducto;
                bool huboAvisos = false;
                var resumen = new List<string>
                {
                    $"• Producto: {nombre} — {precio.ToString("C2", _culturaMxn)}"
                };

                // El estado ya no se cambia al guardar: se hace al instante con "Desactivar/Activar producto".
                bool activo = esNuevo || _productoSeleccionado!.Estado == "Activo";
                resumen.Add($"• Estado: {(activo ? "Activo" : "Inactivo")}");

                bool recetaGuardada = false;
                if (_recetaModificada)
                {
                    // La lista ya se validó como no vacía arriba; GuardarReceta vuelve a validarlo.
                    var resReceta = _negocio.GuardarReceta(idProducto, _recetaEdicion);
                    recetaGuardada = resReceta.Exito;
                    if (!resReceta.Exito)
                        huboAvisos = true;

                    resumen.Add(resReceta.Exito
                        ? $"• Receta: nueva versión guardada ({_recetaEdicion.Count} ingredientes)"
                        : $"• Receta: {resReceta.Mensaje}");
                }
                else if (esNuevo || _productoSeleccionado?.IdVersionRecetaActiva == null)
                {
                    huboAvisos = true;
                    resumen.Add("• Receta: sin ingredientes. Agrégalos para que aparezca en el Punto de Venta.");
                }
                else
                {
                    resumen.Add("• Receta: sin cambios");
                }

                bool conservarReceta = _recetaModificada && !recetaGuardada;
                var recetaPendiente = _recetaEdicion;

                _productos = _negocio.ObtenerProductos(soloActivos: false);
                CargarProductoEnFicha(idProducto);

                if (conservarReceta)
                {
                    _recetaEdicion = recetaPendiente;
                    _recetaModificada = true;
                    RefrescarTablaReceta();
                }

                FiltrarProductos();

                MessageBox.Show(
                    string.Join("\n", resumen),
                    huboAvisos ? "Guardado con avisos" : "Catálogo y recetas actualizados",
                    MessageBoxButtons.OK,
                    huboAvisos ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al guardar en MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        /// <summary>Desactiva o reactiva el producto al instante (RF-04).</summary>
        private void BtnEstadoProducto_Click(object? sender, EventArgs e)
        {
            if (_productoSeleccionado == null)
                return;

            bool activar = _productoSeleccionado.Estado != "Activo";
            string nombre = _productoSeleccionado.Nombre;

            if (_recetaModificada
                && MessageBox.Show("Tienes cambios de receta sin guardar que se descartarán al cambiar el estado. ¿Continuar?",
                       "Cambios sin guardar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                       MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            if (!activar)
            {
                var confirmar = MessageBox.Show(
                    $"¿Desactivar \"{nombre}\"?\n\n" +
                    "• Dejará de aparecer en el Punto de Venta y no se podrá vender.\n" +
                    "• Su receta y su historial de ventas se conservan; puedes reactivarlo cuando quieras " +
                    "(filtro \"Inactivos\" o \"Todos\").",
                    "Desactivar producto", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (confirmar != DialogResult.Yes)
                    return;
            }

            CambiarEstado(_productoSeleccionado.IdProducto, activar, mostrarMensaje: true);
        }

        private bool CambiarEstado(int idProducto, bool activar, bool mostrarMensaje)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                var res = _negocio.CambiarEstadoProducto(idProducto, activar);

                _productos = _negocio.ObtenerProductos(soloActivos: false);
                CargarProductoEnFicha(idProducto);
                FiltrarProductos();

                if (mostrarMensaje || !res.Exito)
                {
                    string extra = res.Exito && !activar
                        ? "\n\nPara verlo de nuevo en la lista, elige el filtro \"Inactivos\" o \"Todos\"."
                        : string.Empty;
                    MessageBox.Show(res.Mensaje + extra,
                        res.Exito ? "Estado del producto" : "No se pudo cambiar el estado",
                        MessageBoxButtons.OK, res.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                return res.Exito;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cambiar el estado en MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        /// <summary>
        /// Borra el producto solo si nunca se vendió (RNF-04). Si tiene ventas, explica que hay que
        /// desactivarlo y ofrece hacerlo en ese momento.
        /// </summary>
        private void BtnEliminarProducto_Click(object? sender, EventArgs e)
        {
            if (_productoSeleccionado == null)
                return;

            int idProducto = _productoSeleccionado.IdProducto;
            string nombre = _productoSeleccionado.Nombre;
            bool activo = _productoSeleccionado.Estado == "Activo";

            bool tieneVentas;
            try
            {
                tieneVentas = _negocio.ProductoTieneVentas(idProducto);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo consultar el historial del producto en MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (tieneVentas)
            {
                MostrarBloqueoPorVentas(idProducto, nombre, activo);
                return;
            }

            var confirmar = MessageBox.Show(
                $"¿Eliminar definitivamente \"{nombre}\"?\n\n" +
                "• Se borrarán el producto y todas sus versiones de receta.\n" +
                "• No tiene ventas registradas, así que el historial no se ve afectado.\n" +
                "• Esta acción no se puede deshacer.",
                "Eliminar producto", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirmar != DialogResult.Yes)
                return;

            try
            {
                Cursor = Cursors.WaitCursor;
                var res = _negocio.EliminarProducto(idProducto);

                if (res.TieneVentas)
                {
                    // Se vendió entre la consulta y la confirmación: la capa de datos lo detectó y no borró nada
                    Cursor = Cursors.Default;
                    MostrarBloqueoPorVentas(idProducto, nombre, activo);
                    return;
                }

                _productos = _negocio.ObtenerProductos(soloActivos: false);
                if (res.Exito)
                    PrepararProductoNuevo();   // limpia la ficha de detalle
                else
                    CargarProductoEnFicha(idProducto);
                FiltrarProductos();

                MessageBox.Show(res.Mensaje,
                    res.Exito ? "Producto eliminado" : "No se pudo eliminar",
                    MessageBoxButtons.OK, res.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al eliminar el producto en MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void MostrarBloqueoPorVentas(int idProducto, string nombre, bool activo)
        {
            string mensaje =
                $"\"{nombre}\" no se puede eliminar porque tiene ventas registradas.\n\n" +
                "Borrarlo alteraría el historial de ventas y el consumo de insumos (RNF-04). " +
                "Usa \"Desactivar producto\": deja de aparecer en el Punto de Venta y su historial se conserva intacto.";

            if (!activo)
            {
                MessageBox.Show(mensaje + "\n\nEste producto ya está desactivado.",
                    "No se puede eliminar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var desactivar = MessageBox.Show(mensaje + "\n\n¿Quieres desactivarlo ahora?",
                "No se puede eliminar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (desactivar == DialogResult.Yes)
                CambiarEstado(idProducto, activar: false, mostrarMensaje: true);
        }

        private void BtnEliminarReceta_Click(object? sender, EventArgs e)
        {
            if (_productoSeleccionado == null || !_productoSeleccionado.IdVersionRecetaActiva.HasValue)
            {
                MessageBox.Show("Este producto no tiene una receta guardada que eliminar.",
                    "Eliminar receta", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string aviso = $"¿Eliminar la receta de \"{_productoSeleccionado.Nombre}\"?\n\n" +
                           "• El producto quedará \"Sin receta\" y no aparecerá en el Punto de Venta hasta que le asignes una nueva.\n" +
                           "• Las ventas anteriores y su consumo de insumos NO se modifican.";
            if (_recetaModificada)
                aviso += "\n• Se descartarán los cambios de receta que no has guardado.";

            var confirmacion = MessageBox.Show(aviso, "Confirmar eliminación de receta",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirmacion != DialogResult.Yes)
                return;

            int idProducto = _productoSeleccionado.IdProducto;

            try
            {
                Cursor = Cursors.WaitCursor;

                var res = _negocio.EliminarReceta(idProducto);

                // Recargar siempre: si otro usuario ya la había quitado, la ficha debe reflejarlo
                _productos = _negocio.ObtenerProductos(soloActivos: false);
                CargarProductoEnFicha(idProducto);
                FiltrarProductos();

                MessageBox.Show(res.Mensaje,
                    res.Exito ? "Receta eliminada" : "No se pudo eliminar la receta",
                    MessageBoxButtons.OK,
                    res.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al eliminar la receta en MySQL:\n{ex.Message}",
                    "Error de base de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        // =====================================================================
        // AUXILIARES
        // =====================================================================

        private void AjustarLayoutResponsivo()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            int margenX = 24;
            int topContenido = _pnlTopBar.Height + 16;
            int altoDisponible = Math.Max(480, ClientSize.Height - topContenido - 20);
            int anchoUtil = Math.Max(860, ClientSize.Width - (margenX * 2));
            int gap = 16;

            int anchoIzq = Math.Clamp((int)(anchoUtil * 0.45), 420, 560);
            int anchoDer = anchoUtil - anchoIzq - gap;

            _cardCatalogo.Bounds = new Rectangle(margenX, topContenido, anchoIzq, altoDisponible);
            _cardDetalle.Bounds = new Rectangle(margenX + anchoIzq + gap, topContenido, anchoDer, altoDisponible);

            _btnNuevoProducto.Location = new Point(anchoIzq - _btnNuevoProducto.Width - 18, 16);
            _txtBuscarProd.Width = anchoIzq - 36;
            _cmbFiltroEstado.Location = new Point(anchoIzq - 18 - _cmbFiltroEstado.Width, 102);
            _cmbFiltroCat.Width = _cmbFiltroEstado.Left - 20 - 8;
            _dgvProductos.Bounds = new Rectangle(14, 144, anchoIzq - 28, altoDisponible - 160);

            if (_cardDetalle.Controls["sepReceta"] is Panel sep)
                sep.Width = anchoDer - 48;

            // Fila de captura de receta distribuida al ancho disponible
            int anchoDerInterno = anchoDer - 48;
            _btnAgregarInsumo.Location = new Point(24 + anchoDerInterno - _btnAgregarInsumo.Width, 202);
            _cmbUnidadInsumo.Location = new Point(_btnAgregarInsumo.Left - _cmbUnidadInsumo.Width - 8, 204);
            _txtCantidadInsumo.Location = new Point(_cmbUnidadInsumo.Left - _txtCantidadInsumo.Width - 8, 204);
            _cmbNuevoInsumo.Location = new Point(24, 204);
            _cmbNuevoInsumo.Width = Math.Max(140, _txtCantidadInsumo.Left - 24 - 8);

            // Pie: fila 1 = costo estimado; fila 2 = botón "Eliminar receta"
            int altoPieReceta = 84;
            int yTablaReceta = 244;
            int altoTablaReceta = Math.Max(150, altoDisponible - yTablaReceta - altoPieReceta - 14);
            _dgvReceta.Bounds = new Rectangle(24, yTablaReceta, anchoDerInterno, altoTablaReceta);

            int yPie = yTablaReceta + altoTablaReceta + 12;
            _lblCostoRecetaVal.Location = new Point(24, yPie);
            _btnEliminarReceta.Location = new Point(24 + anchoDerInterno - _btnEliminarReceta.Width, yPie + 30);
        }
    }
}