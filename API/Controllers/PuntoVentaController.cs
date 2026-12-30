using BE;
using BE.PuntoVenta;
using BE.Seguridad;
using ClosedXML.Excel;
using DA.Repositorio.Repositorio_Errores;
using DA.Repositorio.Repositorio_PuntoVenta;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using Serilog;
using API.Infrastructure.Filters;

namespace API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]/[action]")]
    public class PuntoVentaController : ControllerBase
    {
        private readonly IPuntoVenta _puntoVenta;
        private readonly IErrores _errores;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _env;
        private readonly BL.Servicios.IDigemidService _digemidService;
        private readonly string? _rutaCrystal_API_PV;
        private readonly string? _rutaCrystal_PDF;

        public PuntoVentaController(
            IErrores errores,
            IPuntoVenta puntoVenta,
            IConfiguration configuration,
            IWebHostEnvironment env,
            BL.Servicios.IDigemidService digemidService)
        {
            _errores = errores;
            _puntoVenta = puntoVenta;
            _configuration = configuration;
            _env = env;
            _digemidService = digemidService;
            _rutaCrystal_API_PV = configuration["RutaCrystal_API_PV"];
            _rutaCrystal_PDF = configuration["RutaCrystal_PDF"];
        }

        private string ObtenerUsuarioActual()
        {
            return User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("usuario") ?? "";
        }

        private string ObtenerIdUsuarioActual()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("id_usuario") ?? "0";
        }

        private int ObtenerCodigoVendedorSap()
        {
            var val = User.FindFirstValue("id_vendedor");
            if (int.TryParse(val, out int id)) return id;
            return 0;
        }

        private async Task<bool> ValidarAccesoVendedor(int docEntry, int docEntrySap = 0)
        {
            int codigoVendedorSap = ObtenerCodigoVendedorSap();
            // Si es Supervisor / Administrador (codigoVendedorSap <= 0), tiene acceso irrestricto
            if (codigoVendedorSap <= 0) return true;

            // Si es Vendedor, consultamos el dueño de la orden
            int? slpCodeDoc = await _puntoVenta.ObtenerVendedorPorDocEntry(docEntry, docEntrySap);
            if (!slpCodeDoc.HasValue) return false;

            return slpCodeDoc.Value == codigoVendedorSap;
        }

        private bool EsUsuarioMantenerSesion()
        {
            return User.Claims.Any(c => c.Type == "pv_action" && c.Value == AccionesPvConstantes.VentaMantenerSesion);
        }

        private bool EsUsuarioAutorizadoAnularEnviadoWms()
        {
            return User.Claims.Any(c => c.Type == "pv_action" && c.Value == AccionesPvConstantes.VentaAnularEnviadoWms);
        }

        [HttpGet]
        public IActionResult KeepAlive()
        {
            var idUsuario = ObtenerIdUsuarioActual();
            if (string.IsNullOrEmpty(idUsuario) || idUsuario == "0")
            {
                return Unauthorized();
            }

            return Ok(new { success = true, keepAlive = EsUsuarioMantenerSesion() });
        }

        private static string? TruncarTexto(string? texto, int max)
        {
            if (string.IsNullOrEmpty(texto) || texto.Length <= max)
                return texto;
            return texto.Substring(0, max);
        }

        [HttpGet]
        public IActionResult VentaInfo()
        {
            return Ok(new
            {
                UsuarioSapCode = ObtenerCodigoVendedorSap(),
                MantenerSesionPuntoVenta = EsUsuarioMantenerSesion(),
                PuedeAnularEnviadoWms = EsUsuarioAutorizadoAnularEnviadoWms(),
                PuedeModificarCondicionPago = !string.IsNullOrEmpty(ObtenerRolCondicionPagoUsuario())
            });
        }

        [HttpGet]
        public IActionResult StockPorAlmacenInfo()
        {
            return Ok(new { MantenerSesionPuntoVenta = EsUsuarioMantenerSesion() });
        }

        [RequierePermisoModulo("PuntoVenta:StockPorAlmacen")]
        [RequiereAccionPv(AccionesPvConstantes.StockAlmacenVer)]
        [HttpPost]
        public async Task<IActionResult> Buscar_StockPorAlmacen([FromBody] StockPorAlmacenFiltroDTO filtro)
        {
            try
            {
                var resultado = await _puntoVenta.BuscarStockPorAlmacen(filtro);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al buscar stock por almacén: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:StockPorAlmacen")]
        [RequiereAccionPv(AccionesPvConstantes.StockAlmacenExportar)]
        [HttpPost]
        public async Task<IActionResult> ExportarExcel_StockPorAlmacen([FromBody] StockPorAlmacenFiltroDTO filtro)
        {
            try
            {
                var resultados = await _puntoVenta.BuscarStockPorAlmacen(filtro);
                if (resultados == null || resultados.Count == 0)
                    return NotFound("No se encontraron datos para exportar.");

                var fileContent = GenerarExcelStockPorAlmacen(resultados);
                return File(
                    fileContent,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "Reporte Stock por Almacen.xlsx"
                );
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, "Error al exportar el reporte.");
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaDescargarListaPrecios)]
        [HttpGet]
        public async Task<IActionResult> ExportarListaPreciosCliente(
            [FromQuery] int priceList = 1,
            [FromQuery] string? nombreLista = null,
            [FromQuery] string? itemCode = null,
            [FromQuery] int incluirStockCero = 0)
        {
            try
            {
                var lista = await _puntoVenta.ObtenerListaPreciosClienteAsync(priceList, itemCode, incluirStockCero == 1);
                if (lista == null || lista.Count == 0)
                {
                    string msgNoEncontrado = (incluirStockCero == 1)
                        ? "No se encontraron artículos para la lista de precios seleccionada."
                        : "No se encontraron artículos con stock para la lista de precios seleccionada.";
                    return NotFound(msgNoEncontrado);
                }

                var fileBytes = GenerarExcelListaPreciosCliente(lista, nombreLista);
                string sufijoLista = string.IsNullOrWhiteSpace(nombreLista) ? "CBF" : nombreLista.Trim();
                string nombreArchivo = $"LISTA DE PRECIOS {sufijoLista} {DateTime.Now:dd-MM-yyyy}.xlsx";

                return File(
                    fileBytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    nombreArchivo
                );
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, "Error al exportar la lista de precios para clientes: " + ex.Message);
            }
        }

        private static byte[] GenerarExcelListaPreciosCliente(List<ListaPrecioClienteItemDTO> lista, string? nombreLista = null)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("LISTA");

            // Fila 1: Título Principal
            ws.Range("B1:K1").Merge();
            var cellTitulo = ws.Cell("B1");
            cellTitulo.Value = string.IsNullOrWhiteSpace(nombreLista)
                ? "LISTA DE PRECIOS GENERAL"
                : $"LISTA DE PRECIOS - {nombreLista.Trim().ToUpper()}";
            cellTitulo.Style.Font.Bold = true;
            cellTitulo.Style.Font.FontSize = 16;
            cellTitulo.Style.Font.FontColor = XLColor.White;
            cellTitulo.Style.Fill.BackgroundColor = XLColor.FromHtml("#1ab394");
            cellTitulo.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cellTitulo.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Row(1).Height = 28;

            // Fila 2: Fecha de Validez
            ws.Range("B2:K2").Merge();
            var cellFecha = ws.Cell("B2");
            cellFecha.Value = $"Válido: {DateTime.Now:dd/MM/yyyy}";
            cellFecha.Style.Font.Bold = true;
            cellFecha.Style.Font.FontSize = 11;
            cellFecha.Style.Font.FontColor = XLColor.FromHtml("#2f4050");
            cellFecha.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Row(2).Height = 18;

            // Fila 3: Aviso diario y Suma Total
            ws.Range("B3:H3").Merge();
            var cellAviso = ws.Cell("B3");
            cellAviso.Value = "🔔 AVISO: Los precios se actualizan diariamente. Por favor, revise la lista del día antes de realizar su pedido.";
            cellAviso.Style.Font.Bold = true;
            cellAviso.Style.Font.FontSize = 9.5;
            cellAviso.Style.Font.FontColor = XLColor.FromHtml("#1c84c6");

            // Total acumulado en celda I3
            int totalFilas = 8 + lista.Count;
            var cellTotalGlobal = ws.Cell("I3");
            cellTotalGlobal.FormulaA1 = $"SUM(I9:I{totalFilas})";
            cellTotalGlobal.Style.Font.Bold = true;
            cellTotalGlobal.Style.Font.FontSize = 12;
            cellTotalGlobal.Style.NumberFormat.Format = "#,##0.00";
            cellTotalGlobal.Style.Fill.BackgroundColor = XLColor.FromHtml("#d1f2eb");
            cellTotalGlobal.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
            cellTotalGlobal.Style.Border.OutsideBorderColor = XLColor.FromHtml("#1ab394");

            // Filas 4 a 7: Leyendas informativas
            ws.Range("B4:K4").Merge();
            ws.Cell("B4").Value = "⚠️ ADVERTENCIA: Verifique su preliminar antes de generar su pedido para evitar inconvenientes.";
            ws.Cell("B4").Style.Font.FontSize = 9;
            ws.Cell("B4").Style.Font.FontColor = XLColor.FromHtml("#ed5565");

            ws.Range("B5:K5").Merge();
            ws.Cell("B5").Value = "📆 LOS ÍTEMS MARCADOS DE COLOR ROJO SON PRODUCTOS CON FECHA DE CONSUMO PREFERENTE PRÓXIMO.";
            ws.Cell("B5").Style.Font.FontSize = 9;
            ws.Cell("B5").Style.Font.FontColor = XLColor.FromHtml("#c0392b");

            ws.Range("B6:K6").Merge();
            ws.Cell("B6").Value = "📢 LOS ÍTEMS MARCADOS DE COLOR AMARILLO, SON PRODUCTOS DE PROMOCIÓN VIGENTE EN EL MES.";
            ws.Cell("B6").Style.Font.FontSize = 9;
            ws.Cell("B6").Style.Font.FontColor = XLColor.FromHtml("#d35400");

            ws.Range("B7:K7").Merge();
            ws.Cell("B7").Value = "📢 NOTA: LOS PRODUCTOS GALÉNICOS SALEN A PARTIR DE 6 UNIDADES.";
            ws.Cell("B7").Style.Font.FontSize = 9;
            ws.Cell("B7").Style.Font.FontColor = XLColor.FromHtml("#2c3e50");

            // Fila 8: Cabeceras de Tabla (Columnas B a K)
            // Regla: Cuando la lista es GENERAL (o no especificada), la promocion en el detalle corresponde a ESCALA 1
            string nombrePromo = string.IsNullOrWhiteSpace(nombreLista) ? "GENERAL" : nombreLista.Trim().ToUpper();
            if (nombrePromo == "GENERAL")
            {
                nombrePromo = "ESCALA 1";
            }
            string sufijoCabeceraPromo = $" ({nombrePromo})";
            string[] cabeceras = {
                "CODIGO", "DESCRIPCION", "LABORATORIO", "PRINC. ACTIVO",
                "F. POR VENCER", "PRECIO X CAJA", "PEDIDOS ", "TOTAL",
                $"CANTIDAD{sufijoCabeceraPromo}", $"PRECIO PROMOCION{sufijoCabeceraPromo}"
            };

            for (int col = 0; col < cabeceras.Length; col++)
            {
                var cellHeader = ws.Cell(8, col + 2);
                cellHeader.Value = cabeceras[col];
                cellHeader.Style.Font.Bold = true;
                cellHeader.Style.Font.FontSize = 10;
                cellHeader.Style.Font.FontColor = XLColor.White;
                cellHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#1ab394");
                cellHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cellHeader.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cellHeader.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cellHeader.Style.Border.OutsideBorderColor = XLColor.FromHtml("#16987e");
            }
            ws.Row(8).Height = 24;

            // Filas 9 en adelante: Datos
            int fila = 9;
            DateTime fechaLimiteProximoVencer = DateTime.Today.AddMonths(12);

            foreach (var item in lista)
            {
                ws.Cell(fila, 2).Value = item.CODIGO ?? "";
                ws.Cell(fila, 3).Value = item.DESCRIPCION ?? "";
                ws.Cell(fila, 4).Value = item.LABORATORIO ?? "";
                ws.Cell(fila, 5).Value = item.PRINCIPIO_ACTIVO ?? "";

                // F. Por Vencer
                var cellVenc = ws.Cell(fila, 6);
                cellVenc.Value = item.FECHA_VENCIMIENTO ?? "";
                cellVenc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                // Precio Caja
                var cellPrecioCaja = ws.Cell(fila, 7);
                cellPrecioCaja.Value = item.PRECIO_CAJA;
                cellPrecioCaja.Style.NumberFormat.Format = "#,##0.00";
                cellPrecioCaja.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                // Pedidos (Editable por el cliente)
                var cellPedidos = ws.Cell(fila, 8);
                cellPedidos.Style.NumberFormat.Format = "#,##0";
                cellPedidos.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cellPedidos.Style.Fill.BackgroundColor = XLColor.FromHtml("#fcf3cf");

                // Total con Fórmula Excel interactiva
                var cellTotal = ws.Cell(fila, 9);
                cellTotal.FormulaA1 = $"IF(AND(J{fila}>0,H{fila}>=J{fila}),H{fila}*K{fila},H{fila}*G{fila})";
                cellTotal.Style.NumberFormat.Format = "#,##0.00";
                cellTotal.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                cellTotal.Style.Font.Bold = true;

                // Cantidad Escala
                var cellEscalaCant = ws.Cell(fila, 10);
                cellEscalaCant.Value = item.CANTIDAD_ESCALA;
                cellEscalaCant.Style.NumberFormat.Format = "#,##0";
                cellEscalaCant.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                // Precio Escala
                var cellEscalaPrecio = ws.Cell(fila, 11);
                cellEscalaPrecio.Value = item.PRECIO_ESCALA;
                cellEscalaPrecio.Style.NumberFormat.Format = "#,##0.00";
                cellEscalaPrecio.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                // Resaltado si tiene promoción activa
                if (item.CANTIDAD_ESCALA > 0 && item.PRECIO_ESCALA > 0)
                {
                    ws.Range(fila, 10, fila, 11).Style.Fill.BackgroundColor = XLColor.FromHtml("#fff2cc");
                    ws.Range(fila, 10, fila, 11).Style.Font.Bold = true;
                }

                // Resaltado de vencimiento próximo
                if (!string.IsNullOrWhiteSpace(item.FECHA_VENCIMIENTO) &&
                    DateTime.TryParseExact(item.FECHA_VENCIMIENTO, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fVenc))
                {
                    if (fVenc < fechaLimiteProximoVencer)
                    {
                        //cellVenc.Style.Fill.BackgroundColor = XLColor.FromHtml("#fce4d6");
                        //cellVenc.Style.Font.FontColor = XLColor.FromHtml("#c0392b");
                        //cellVenc.Style.Font.Bold = true;
                        ws.Range(fila,2,fila,6).Style.Font.FontColor = XLColor.FromHtml("#c0392b");
                        ws.Range(fila, 2, fila, 6).Style.Font.Bold = true;
                    }
                }

                // Bordes delgados para cada celda
                ws.Range(fila, 2, fila, 11).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Range(fila, 2, fila, 11).Style.Border.OutsideBorderColor = XLColor.FromHtml("#e7eaec");
                ws.Range(fila, 2, fila, 11).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                ws.Range(fila, 2, fila, 11).Style.Border.InsideBorderColor = XLColor.FromHtml("#e7eaec");

                fila++;
            }

            ws.Columns(2, 11).AdjustToContents();
            ws.Column(1).Width = 3;
            ws.Column(2).Width = 14; // CODIGO
            ws.Column(3).Width = 45; // DESCRIPCION
            ws.Column(4).Width = 28; // LABORATORIO
            ws.Column(5).Width = 32; // PRINC. ACTIVO
            ws.Column(6).Width = 15; // F. POR VENCER
            ws.Column(7).Width = 15; // PRECIO X CAJA
            ws.Column(8).Width = 12; // PEDIDOS
            ws.Column(9).Width = 15; // TOTAL
            ws.Column(10).Width = Math.Max(14, ($"CANTIDAD{sufijoCabeceraPromo}".Length + 4));
            ws.Column(11).Width = Math.Max(18, ($"PRECIO PROMOCION{sufijoCabeceraPromo}".Length + 4));

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static byte[] GenerarExcelStockPorAlmacen(List<StockPorAlmacenDTO> stock)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Stock");

            ws.Cell(1, 1).Value = "CODIGO";
            ws.Cell(1, 2).Value = "DESCRIPCION";
            ws.Cell(1, 3).Value = "UMD";
            ws.Cell(1, 4).Value = "LABORATORIO";
            ws.Cell(1, 5).Value = "PRECIO";
            ws.Cell(1, 6).Value = "PRECIO CAJA";
            ws.Cell(1, 7).Value = "STOCK";
            ws.Cell(1, 8).Value = "FECHA VENCIMIENTO";
            ws.Cell(1, 9).Value = "PRINCIPIO ACTIVO";
            ws.Cell(1, 10).Value = "ESTADO SKU";
            ws.Cell(1, 11).Value = "OBSERVACION";

            var headerRange = ws.Range("A1:K1");
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;

            int fila = 2;
            foreach (var s in stock)
            {
                ws.Cell(fila, 1).Value = s.CODIGO ?? "";
                ws.Cell(fila, 2).Value = s.DESCRIPCION ?? "";
                ws.Cell(fila, 3).Value = s.UMD ?? "";
                ws.Cell(fila, 4).Value = s.LABORATORIO ?? "";
                ws.Cell(fila, 5).Value = s.PRECIO;
                ws.Cell(fila, 5).Style.NumberFormat.Format = "0.0000";
                ws.Cell(fila, 6).Value = s.PRECIO_CAJA;
                ws.Cell(fila, 6).Style.NumberFormat.Format = "0.0000";
                ws.Cell(fila, 7).Value = s.STOCK;
                ws.Cell(fila, 8).Value = s.FECHA_VENCIMIENTO ?? "";
                ws.Cell(fila, 9).Value = s.PRINCIPIO_ACTIVO ?? "";
                ws.Cell(fila, 10).Value = s.ESTADO_SKU ?? "";
                ws.Cell(fila, 11).Value = s.OBSERVACION ?? "";
                fila++;
            }

            ws.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_Cliente(string criterioBusqueda)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(criterioBusqueda) || criterioBusqueda.Length < 3)
                    return Ok(new List<ClienteBusquedaSapDTO>());

                var lista = await _puntoVenta.BuscarCliente(criterioBusqueda);

                return Ok(lista.Take(30));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ListaPrecios(string? nombreBusqueda)
        {
            try
            {
                var lista = await _puntoVenta.BuscarListaPrecios(nombreBusqueda);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new { error = "Error al buscar listas de precio." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_Vendedores()
        {
            try
            {
                int codigoVendedorSap = ObtenerCodigoVendedorSap();
                var lista = await _puntoVenta.BuscarVendedores(codigoVendedorSap);
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar vendedores: " + ex.Message
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_Almacenes(string? nombreBusqueda)
        {
            try
            {
                var lista = await _puntoVenta.BuscarAlmacenes(nombreBusqueda);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar almacenes."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_DireccionesCliente(string codigoCliente)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoCliente))
                    return Ok(new List<DireccionClienteSapDTO>());

                var lista = await _puntoVenta.BuscarDireccionesCliente(codigoCliente);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar direcciones del cliente."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_TiposEmbalaje()
        {
            try
            {
                var lista = await _puntoVenta.BuscarTiposEmbalaje();

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar tipos de embalaje."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_LugaresEntrega()
        {
            try
            {
                var lista = await _puntoVenta.BuscarLugaresEntrega();

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar lugares de entrega."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_HorasEntrega()
        {
            try
            {
                var lista = await _puntoVenta.BuscarHorasEntrega();

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar horas de entrega."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ModosEnvio()
        {
            try
            {
                var lista = await _puntoVenta.BuscarModosEnvio();

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar modos de envío."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_FormasPago(string? condicionPago)
        {
            try
            {
                var lista = await _puntoVenta.BuscarFormasPago(condicionPago);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar formas de pago."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_TiposComprobante(string? nombreBusqueda)
        {
            try
            {
                var lista = await _puntoVenta.BuscarTiposComprobante(nombreBusqueda);
                var filtrados = lista.Where(x => x.CODIGO == "01" || x.CODIGO == "03").ToList();

                return Ok(filtrados);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar tipos de comprobante."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_NotasCreditoCliente(string codigoCliente, int? docEntryPv = null, bool validarEnUso = true)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoCliente))
                    return Ok(new List<NotaCreditoClienteSapDTO>());

                var lista = await _puntoVenta.BuscarNotasCreditoCliente(codigoCliente, docEntryPv, validarEnUso);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar notas de crédito del cliente."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_DesgloseCreditoCliente(string codigoCliente, int? docEntrySap = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoCliente))
                    return Ok(new List<ClienteDesgloseCreditoSapDTO>());

                var lista = await _puntoVenta.BuscarDesgloseCreditoCliente(codigoCliente, docEntrySap);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar el desglose de crédito del cliente."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ArticulosPorCodigo(string codigoArticulo, int codigoListaPrecio, string codigoAlmacen)
        {
            try
            {
                var lista = await _puntoVenta.BuscarArticulosPorCodigo(
                    TruncarTexto(codigoArticulo, 50),
                    codigoListaPrecio,
                    codigoAlmacen,
                    ObtenerCodigoVendedorSap()
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar detalle del artículo."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_DetalleArticuloVenta(string codigoArticulo, int codigoListaPrecio, string codigoAlmacen, string? codigoCliente, int? codigoUmd)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoArticulo))
                    return Ok(new ArticuloDetalleVentaDTO());

                var detalle = await _puntoVenta.BuscarDetalleArticuloVenta(
                    TruncarTexto(codigoArticulo, 50),
                    codigoListaPrecio,
                    codigoAlmacen,
                    codigoCliente ?? "",
                    codigoUmd,
                    ObtenerCodigoVendedorSap()
                );

                return Ok(detalle);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar detalle optimizado del artículo."
                });
            }
        }
        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Buscar_DetalleArticulosVentaBatch([FromBody] ArticuloDetalleVentaBatchRequestDTO request)
        {
            try
            {
                if (request is null || request.Items is null || request.Items.Count == 0)
                    return Ok(new Dictionary<string, ArticuloDetalleVentaDTO>());

                var dict = await _puntoVenta.BuscarDetalleArticulosVentaBatch(
                    request.Items,
                    request.CodigoListaPrecio,
                    request.CodigoAlmacen ?? "",
                    request.CodigoCliente ?? "",
                    ObtenerCodigoVendedorSap()
                );

                return Ok(dict);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar detalle de artículos en lote."
                });
            }
        }
        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Calcular_PreciosBatch([FromBody] PreciosBatchRequestDTO request)
        {
            try
            {
                if (request is null || request.Items is null || request.Items.Count == 0)
                    return Ok(new List<ArticuloPrecioDTO>());

                var lista = await _puntoVenta.ObtenerPrecios(
                    request.Items,
                    request.CodigoListaPrecio,
                    request.CodigoAlmacen ?? "",
                    request.CodigoCliente ?? ""
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al calcular precios."
                });
            }
        }
        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ArticulosAutocomplete(string? textoBusqueda, int codigoListaPrecio, string codigoAlmacen)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(textoBusqueda))
                    return Ok(new List<ArticuloAutocompleteDTO>());

                var lista = await _puntoVenta.BuscarArticulosAutocomplete(
                    TruncarTexto(textoBusqueda, 200),
                    codigoListaPrecio,
                    codigoAlmacen,
                    ObtenerCodigoVendedorSap()
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar artículos para autocomplete."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ArticulosDescripcion(string? textoBusqueda, int codigoListaPrecio, string codigoAlmacen)
        {
            try
            {
                var lista = await _puntoVenta.BuscarArticulosDescripcion(
                    TruncarTexto(textoBusqueda, 200),
                    null,
                    null,
                    null,
                    codigoListaPrecio,
                    codigoAlmacen,
                    null,
                    ObtenerCodigoVendedorSap()
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar artículos."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta", "PuntoVenta:ArticuloFraccionado")]
        [HttpGet]
        public async Task<IActionResult> Buscar_UmdArticulo(string codigoArticulo)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoArticulo))
                    return Ok(new List<UnidadMedidaArticuloSapDTO>());

                var lista = await _puntoVenta.BuscarUmdArticulo(codigoArticulo);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar unidades de medida."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_PromoArticulo(string codigoArticulo, string codigoCliente, int codigoListaPrecio, int codigoUmd)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoArticulo))
                    return Ok(new List<PromoArticuloSapDTO>());

                var lista = await _puntoVenta.BuscarPromoArticulo(
                    codigoArticulo,
                    codigoCliente ?? "",
                    codigoListaPrecio,
                    codigoUmd
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al consultar promociones."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_LotesArticulo(string codigoArticulo, string codigoAlmacen)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoArticulo))
                    return Ok(new List<LoteDisponibleSapDTO>());

                var lista = await _puntoVenta.BuscarLotesArticulo(codigoArticulo, codigoAlmacen);

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar lotes del artículo."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Buscar_LotesArticulosBatch([FromBody] LotesBatchRequestDTO request)
        {
            try
            {
                if (request is null || request.Items is null || request.Items.Count == 0)
                    return Ok(new Dictionary<string, List<LoteDisponibleSapDTO>>());

                var dict = await _puntoVenta.BuscarLotesArticulosBatch(request.Items, request.CodigoAlmacen ?? "");

                return Ok(dict);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar lotes de artículos en lote."
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ArticulosAvanzado(
            string? descripcion,
            string? codigo,
            string? laboratorio,
            string? principioActivo,
            string? titularRs,
            int codigoListaPrecio,
            string codigoAlmacen,
            string? textoBusqueda = null,
            string? rubro = null)
        {
            try
            {
                var busquedaDesc = !string.IsNullOrWhiteSpace(descripcion) ? descripcion : textoBusqueda;
                if (string.IsNullOrWhiteSpace(busquedaDesc)
                    && string.IsNullOrWhiteSpace(codigo)
                    && string.IsNullOrWhiteSpace(laboratorio)
                    && string.IsNullOrWhiteSpace(principioActivo)
                    && string.IsNullOrWhiteSpace(titularRs)
                    && string.IsNullOrWhiteSpace(rubro))
                    return Ok(new List<ArticuloBusquedaSapDTO>());

                var lista = await _puntoVenta.BuscarArticulosDescripcion(
                    TruncarTexto(busquedaDesc, 200),
                    TruncarTexto(codigo, 200),
                    TruncarTexto(laboratorio, 200),
                    TruncarTexto(principioActivo, 200),
                    codigoListaPrecio,
                    codigoAlmacen,
                    TruncarTexto(titularRs, 200),
                    ObtenerCodigoVendedorSap()
                );

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return StatusCode(500, new
                {
                    error = "Error al buscar artículos: " + ex.Message
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpGet]
        public async Task<IActionResult> Buscar_TitularesRs()
        {
            try
            {
                var lista = await _puntoVenta.ListarTitularesRs();
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar titulares RS." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaCrear, AccionesPvConstantes.VentaGuardarBorrador)]
        [HttpPost]
        public async Task<IActionResult> Guardar_Venta([FromBody] VentaGuardarRequestDTO request)
        {
            try
            {
                if (request is null)
                {
                    var errors = string.Join(" | ", ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage));

                    string rawPreview = "(no disponible)";
                    try
                    {
                        Request.Body.Position = 0;
                        using var reader = new StreamReader(Request.Body, leaveOpen: true);
                        var body = await reader.ReadToEndAsync();
                        rawPreview = body.Length > 500 ? body.Substring(0, 500) + "..." : body;
                    }
                    catch { rawPreview = $"(no se pudo re-leer: ContentLength={Request.ContentLength}, ContentType={Request.ContentType})"; }

                    return StatusCode(400, new
                    {
                        error = "El cuerpo de la solicitud no se pudo deserializar.",
                        modelStateErrors = errors,
                        diagnostic = new
                        {
                            contentType = Request.ContentType?.ToString(),
                            contentLength = Request.ContentLength,
                            rawPreview
                        }
                    });
                }

                var esBorrador = (request.DOCSTATUS ?? "").Trim().ToUpper() == "E";
                if (esBorrador)
                {
                    if (!User.Claims.Any(c => c.Type == "pv_action" && (c.Value == AccionesPvConstantes.VentaGuardarBorrador || c.Value == AccionesPvConstantes.VentaCrear)))
                    {
                        return StatusCode(403, new { error = "No cuenta con permisos para guardar borradores de venta." });
                    }
                }
                else
                {
                    if (!User.Claims.Any(c => c.Type == "pv_action" && c.Value == AccionesPvConstantes.VentaCrear))
                    {
                        return StatusCode(403, new { error = "No cuenta con permisos para emitir y registrar ventas." });
                    }
                }

                // Validación obligatoria: La venta debe contener al menos un artículo comercial SAP
                var tieneArticuloSap = request.DETALLE != null && request.DETALLE.Any(d => !d.ES_MERCH && (esBorrador ? !string.IsNullOrWhiteSpace(d.ITEMCODE) : d.QUANTITY > 0));
                if (!tieneArticuloSap)
                {
                    return BadRequest(new
                    {
                        error = "La venta debe incluir al menos un artículo de SAP. No está permitido registrar una orden únicamente con artículos de Merchandising."
                    });
                }

                // Validación obligatoria: Productos configurados solo para venta al CONTADO
                var payformTexto = (request.PAYFORM_TEXT ?? "").Trim().ToUpperInvariant();
                var payformValor = (request.PAYFORM ?? "").Trim().ToUpperInvariant();
                if (!payformTexto.Contains("CONTADO") && !payformValor.Contains("CONTADO"))
                {
                    var itemcodesVenta = request.DETALLE!
                        .Where(d => !d.ES_MERCH && !string.IsNullOrWhiteSpace(d.ITEMCODE) && (esBorrador || d.QUANTITY > 0))
                        .Select(d => d.ITEMCODE!.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    if (itemcodesVenta.Count > 0)
                    {
                        var productosSoloContado = await _puntoVenta.ValidarProductosVentaContadoBatch(itemcodesVenta);
                        if (productosSoloContado.Count > 0)
                        {
                            return BadRequest(new
                            {
                                error = "La venta no se puede guardar porque para poder vender los siguientes artículos el método de pago debe de ser CONTADO.",
                                productosSoloContado = productosSoloContado.Select(p => new
                                {
                                    codigo = p.ITEMCODE ?? "",
                                    descripcion = p.ARTICULO ?? ""
                                }).ToList()
                            });
                        }
                    }
                }

                bool esLugarCentro = string.Equals(request.DELIVERY_POINT?.Trim(), "CENTRO", StringComparison.OrdinalIgnoreCase);
                if (!esLugarCentro && string.IsNullOrWhiteSpace(request.SEND_PHONE))
                {
                    return BadRequest(new
                    {
                        error = "Debe ingresar el teléfono en la pestaña Logística."
                    });
                }

                int codigoVendedorSap = ObtenerCodigoVendedorSap();
                if (codigoVendedorSap > 0)
                {
                    request.SLPCODE = codigoVendedorSap;

                    if (request.DOCENTRY > 0)
                    {
                        if (!await ValidarAccesoVendedor(request.DOCENTRY))
                        {
                            return StatusCode(403, new { error = "No tiene autorización para modificar esta orden de venta." });
                        }
                    }
                }

                if (request.SLPCODE <= 0)
                {
                    return BadRequest(new
                    {
                        error = "Debe seleccionar un vendedor válido para la orden de venta."
                    });
                }

                var clienteBloqueado = await _puntoVenta.ValidarClienteBloqueado(request.CARDCODE);
                if (clienteBloqueado?.ESTADO == 1)
                {
                    return BadRequest(new
                    {
                        error = "El cliente \"" + request.CARDCODE + "\" se encuentra bloqueado. Motivo: " + (clienteBloqueado.MOTIVO_BLOQUEO ?? "")
                    });
                }

                // Validación obligatoria de Línea de Crédito en Servidor para órdenes definitivas
                if (request.DOCSTATUS != "E")
                {
                    var validacionCredito = await _puntoVenta.ValidarLimiteCredito(
                        request.CARDCODE ?? "",
                        request.PAYFORM,
                        request.IMP_NET,
                        request.DOCENTRY_SAP.HasValue && request.DOCENTRY_SAP.Value > 0 ? request.DOCENTRY_SAP.Value : (int?)null
                    );

                    if (!validacionCredito.Valido)
                    {
                        return BadRequest(new
                        {
                            error = validacionCredito.Mensaje
                        });
                    }
                }

                var lugarEntrega = (request.DELIVERY_POINT ?? "").Trim().ToUpperInvariant();
                var payForm = (request.PAYFORM ?? "").Trim().ToUpperInvariant();

                // Validación Comercial: Si el lugar de entrega es AGENCIA, la forma de pago NO puede ser CONTRA ENTREGA
                if (lugarEntrega == "AGENCIA" && (payForm.Contains("CONTRA ENTREGA") || payForm.Contains("CONTRAENTREGA")))
                {
                    return BadRequest(new
                    {
                        error = "Incompatibilidad comercial: Cuando el Lugar de Entrega es AGENCIA, no se permite la forma de pago CONTRA ENTREGA. Por favor seleccione otra condición de pago o cambie el lugar de entrega."
                    });
                }

                var lugaresRestringidos = new[] { "AGENCIA", "CENTRO", "DOMICILIO" };
                int horaEntrega = ObtenerHoraMilitar(request.DELIVERY_TIME);

                if (lugaresRestringidos.Contains(lugarEntrega))
                {
                    if (horaEntrega != 8 && horaEntrega != 13)
                    {
                        return BadRequest(new
                        {
                            error = "Para el lugar de entrega seleccionado (Agencia, Centro o Domicilio), solo se permiten las horas de entrega de 8:00 a.m. y 1:00 p.m."
                        });
                    }

                    if (horaEntrega == 13 && !string.IsNullOrWhiteSpace(request.DELIVERY_DATE))
                    {
                        var formatosFechaEntrega = new[] { "dd/MM/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "d/M/yyyy" };
                        bool fechaEntregaOk = DateTime.TryParseExact(request.DELIVERY_DATE.Trim(), formatosFechaEntrega, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtEntregaCheck)
                            || DateTime.TryParse(request.DELIVERY_DATE.Trim(), out dtEntregaCheck);

                        if (fechaEntregaOk && dtEntregaCheck.Date == DateTime.Now.Date && DateTime.Now.Hour >= 12)
                        {
                            return BadRequest(new
                            {
                                error = "A partir de las 12:00 p.m. no se puede seleccionar el horario de entrega 1:00 p.m."
                            });
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(request.DOCDATE) && !string.IsNullOrWhiteSpace(request.DELIVERY_DATE))
                {
                    var formatosFecha = new[] { "dd/MM/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "d/M/yyyy" };
                    bool atencionOk = DateTime.TryParseExact(request.DOCDATE.Trim(), formatosFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtAtencion)
                        || DateTime.TryParse(request.DOCDATE.Trim(), out dtAtencion);
                    bool entregaOk = DateTime.TryParseExact(request.DELIVERY_DATE.Trim(), formatosFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtEntrega)
                        || DateTime.TryParse(request.DELIVERY_DATE.Trim(), out dtEntrega);

                    if (atencionOk && entregaOk && dtEntrega.Date < dtAtencion.Date)
                    {
                        return BadRequest(new
                        {
                            error = "La fecha de entrega no puede ser menor a la fecha de atención."
                        });
                    }

                    if (entregaOk && dtEntrega.Date == DateTime.Today)
                    {
                        if (horaEntrega != -1 && horaEntrega <= DateTime.Now.Hour)
                        {
                            return BadRequest(new
                            {
                                error = "La hora de entrega seleccionada ya no se encuentra disponible para la fecha de hoy."
                            });
                        }
                    }
                }

                var erroresFraccionados = new List<string>();
                var itemcodesFraccion = request.DETALLE
                    .Where(d => !d.ES_MERCH && d.QUANTITY > 0)
                    .Select(d => d.ITEMCODE ?? "")
                    .Distinct()
                    .ToList();

                var mapaFracc = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (itemcodesFraccion.Count > 0)
                {
                    var fraccionados = await _puntoVenta.ValidarArticulosFraccionadosBatch(itemcodesFraccion);
                    mapaFracc = fraccionados.ToDictionary(
                        x => x.ITEMCODE ?? "", x => x.FRACCIONADO, StringComparer.OrdinalIgnoreCase);
                }

                foreach (var d in request.DETALLE)
                {
                    if (d.ES_MERCH || d.QUANTITY <= 0) continue;

                    var umdNombre = (d.UMD_NOMBRE ?? "").Trim().ToUpperInvariant();
                    var esPza = umdNombre == "PZA" || umdNombre == "PIEZA";
                    if (!esPza) continue;

                    if (!mapaFracc.TryGetValue(d.ITEMCODE ?? "", out var multiplo))
                    {
                        erroresFraccionados.Add(
                            $"El artículo \"{d.ITEMCODE}\" no permite venta fraccionada y su UMD seleccionada es {d.UMD_NOMBRE}.");
                        continue;
                    }

                    if (d.QUANTITY % multiplo != 0)
                    {
                        erroresFraccionados.Add(
                            $"El artículo \"{d.ITEMCODE}\" cantidad {d.QUANTITY} no es múltiplo de {multiplo}.");
                    }
                }

                if (erroresFraccionados.Count > 0)
                {
                    return BadRequest(new { error = string.Join(" ", erroresFraccionados) });
                }

                // Validación obligatoria de Precios y Promociones en Servidor contra SAP HANA
                if (request.DOCSTATUS != "E")
                {
                    var validacionPrecios = await _puntoVenta.ValidarPreciosYPromociones(request);
                    if (!validacionPrecios.Valido)
                    {
                        return BadRequest(new
                        {
                            error = validacionPrecios.Mensaje
                        });
                    }
                }

                // Validación obligatoria de Notas de Crédito en Servidor (no en uso y disponibles en SAP)
                var validacionNc = await _puntoVenta.ValidarNotasCreditoDisponibles(request);
                if (!validacionNc.Valido)
                {
                    return BadRequest(new
                    {
                        error = validacionNc.Mensaje
                    });
                }

                // Validación de Productos Controlados según Dirección de Envío (OWASP A04 - Server Side Validation)
                // Se aplica cuando no es guardado en borrador (DOCSTATUS != "E")
                if (!string.Equals(request.DOCSTATUS, "E", StringComparison.OrdinalIgnoreCase))
                {
                    var itemcodesActivos = request.DETALLE
                        .Where(d => !d.ES_MERCH && d.QUANTITY > 0 && !string.IsNullOrWhiteSpace(d.ITEMCODE))
                        .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
                        .Distinct()
                        .ToList();

                    if (itemcodesActivos.Count > 0 && !string.IsNullOrWhiteSpace(request.CARDCODE))
                    {
                        int codListaPrecio = 1;
                        if (!string.IsNullOrWhiteSpace(request.PRICE_LIST) && int.TryParse(request.PRICE_LIST, out var parsedLp))
                        {
                            codListaPrecio = parsedLp;
                        }

                        var itemsBatchReq = itemcodesActivos.Select(c => new ArticuloDetalleVentaItemRequestDTO
                        {
                            CodigoArticulo = c,
                            CodigoUmd = null
                        }).ToList();

                        var detalleArticulosMap = await _puntoVenta.BuscarDetalleArticulosVentaBatch(
                            itemsBatchReq,
                            codListaPrecio,
                            request.WHSCODE ?? "",
                            request.CARDCODE ?? ""
                        );

                        var direccionesCliente = await _puntoVenta.BuscarDireccionesCliente(request.CARDCODE);
                        var dirEnvio = direccionesCliente.FirstOrDefault(d =>
                            string.Equals(d.CODIGO_DIRECCION, request.DELIVERY_PLACE, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(d.TIPO_DIRECCION, "S", StringComparison.OrdinalIgnoreCase))
                            ?? direccionesCliente.FirstOrDefault(d =>
                            string.Equals(d.CODIGO_DIRECCION, request.DELIVERY_PLACE, StringComparison.OrdinalIgnoreCase));

                        var erroresControlados = new List<string>();

                        foreach (var det in request.DETALLE.Where(d => !d.ES_MERCH && d.QUANTITY > 0 && !string.IsNullOrWhiteSpace(d.ITEMCODE)))
                        {
                            var codeUpper = det.ITEMCODE!.Trim().ToUpperInvariant();
                            if (detalleArticulosMap.TryGetValue(codeUpper, out var artInfo) && artInfo?.ARTICULO != null)
                            {
                                var tipo = (artInfo.ARTICULO.TIPO_CONTROLADO ?? "01").Trim();
                                if (tipo != "01" && tipo != "1")
                                {
                                    bool permitido = false;
                                    string tipoNombre = "Controlado";
                                    if (tipo == "02" || tipo == "2")
                                    {
                                        tipoNombre = "Precursores";
                                        permitido = dirEnvio != null && string.Equals(dirEnvio.U_CBF_PREC, "SI", StringComparison.OrdinalIgnoreCase);
                                    }
                                    else if (tipo == "03" || tipo == "3")
                                    {
                                        tipoNombre = "Psicotrópicos";
                                        permitido = dirEnvio != null && string.Equals(dirEnvio.U_CBF_PSI, "SI", StringComparison.OrdinalIgnoreCase);
                                    }
                                    else if (tipo == "04" || tipo == "4")
                                    {
                                        tipoNombre = "Estupefacientes";
                                        permitido = dirEnvio != null && string.Equals(dirEnvio.U_CBF_ESTU, "SI", StringComparison.OrdinalIgnoreCase);
                                    }
                                    else if (tipo == "05" || tipo == "5")
                                    {
                                        tipoNombre = "Psicotrópicos IV B";
                                        permitido = dirEnvio != null && string.Equals(dirEnvio.U_CBF_PSI_IV, "SI", StringComparison.OrdinalIgnoreCase);
                                    }
                                    else if (tipo == "06" || tipo == "6")
                                    {
                                        tipoNombre = "Alcohol";
                                        permitido = dirEnvio != null && string.Equals(dirEnvio.U_CBF_ALCO, "SI", StringComparison.OrdinalIgnoreCase);
                                    }

                                    if (!permitido)
                                    {
                                        var desc = !string.IsNullOrWhiteSpace(det.ITEMNAME) ? det.ITEMNAME : (artInfo.ARTICULO.DESCRIPCION ?? det.ITEMCODE);
                                        erroresControlados.Add($"\"{det.ITEMCODE} - {desc}\" ({tipoNombre})");
                                    }
                                }
                            }
                        }

                        if (erroresControlados.Count > 0)
                        {
                            var nombreDir = !string.IsNullOrWhiteSpace(request.DELIVERY_PLACE) ? request.DELIVERY_PLACE : "(Sin dirección seleccionada)";
                            return BadRequest(new
                            {
                                error = $"No se puede guardar la venta porque la dirección de envío \"{nombreDir}\" no está autorizada para comercializar los siguientes productos controlados: {string.Join(", ", erroresControlados.Distinct())}."
                            });
                        }
                    }
                }

                // Validación obligatoria de Constancia DIGEMID (OWASP A04 - Server Side Business Logic Validation)
                // Se aplica cuando no es guardado en borrador (DOCSTATUS != "E") y el cliente tiene RUC (11 dígitos), salvo grupo OTRO (121)
                if (!string.Equals(request.DOCSTATUS, "E", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(request.CARDCODE))
                {
                    var rucLimpio = System.Text.RegularExpressions.Regex.Replace(request.LICTRADNUM ?? "", @"[^\d]", "").Trim();
                    int? groupCode = null;

                    try
                    {
                        var clientesSap = await _puntoVenta.BuscarCliente(request.CARDCODE);
                        var clienteActual = clientesSap.FirstOrDefault(c => string.Equals(c.CODIGO_CLIENTE, request.CARDCODE, StringComparison.OrdinalIgnoreCase));
                        if (clienteActual != null)
                        {
                            groupCode = clienteActual.GROUP_CODE;
                            if (string.IsNullOrWhiteSpace(rucLimpio) && !string.IsNullOrWhiteSpace(clienteActual.RUC))
                            {
                                rucLimpio = System.Text.RegularExpressions.Regex.Replace(clienteActual.RUC, @"[^\d]", "").Trim();
                            }
                        }
                    }
                    catch (Exception exSap)
                    {
                        Log.Warning(exSap, "[DIGEMID-PV] No se pudo verificar el grupo SAP para el cliente {CardCode}", request.CARDCODE);
                    }

                    // Si el cliente tiene RUC (11 dígitos) y NO pertenece al grupo 121 (OTRO), DIGEMID es estrictamente obligatorio
                    if (rucLimpio.Length == 11 && groupCode != 121)
                    {
                        bool esContingencia = request.DIGEMID != null && (
                            request.DIGEMID.REQUIERE_REGULARIZACION ||
                            string.Equals(request.DIGEMID.ESTADO_SERVICIO_DIGEMID, "CONTINGENCIA", StringComparison.OrdinalIgnoreCase)
                        );

                        bool tieneDigemidValido = esContingencia || (request.DIGEMID != null &&
                            (!string.IsNullOrWhiteSpace(request.DIGEMID.IMAGEN_BASE64) || request.DIGEMID.ID_DIGEMID_PV > 0));

                        if (!tieneDigemidValido && request.DOCENTRY > 0)
                        {
                            var digemidExistente = await _puntoVenta.ObtenerImagenDigemidPorDocEntry(request.DOCENTRY);
                            if (digemidExistente != null && (digemidExistente.ID_DIGEMID_PV > 0 || digemidExistente.REQUIERE_REGULARIZACION))
                            {
                                tieneDigemidValido = true;
                            }
                        }

                        if (!tieneDigemidValido)
                        {
                            return BadRequest(new
                            {
                                error = "Para clientes con RUC es obligatorio registrar la captura de la constancia DIGEMID antes de guardar la venta."
                            });
                        }
                    }
                }

                var codigosDuplicados = (request.DETALLE ?? new List<VentaDetalleDTO>())
                    .Where(d => !string.IsNullOrWhiteSpace(d.ITEMCODE))
                    .GroupBy(d => d.ITEMCODE!.Trim().ToUpperInvariant())
                    .Where(g => g.Count() > 1)
                    .Select(g => g.Key)
                    .ToList();

                if (codigosDuplicados.Count > 0)
                {
                    return BadRequest(new
                    {
                        error = $"No se permiten artículos duplicados en el detalle de la venta: {string.Join(", ", codigosDuplicados)}."
                    });
                }

                var validacionMultiLotePza = await _puntoVenta.ValidarLoteUnicoPzaHabilitada(request);
                if (!validacionMultiLotePza.Valido)
                {
                    return BadRequest(new
                    {
                        error = validacionMultiLotePza.Mensaje
                    });
                }

                var validacionDirFactura = await _puntoVenta.ValidarDireccionFacturaControlados(request);
                if (!validacionDirFactura.Valido)
                {
                    return BadRequest(new
                    {
                        error = validacionDirFactura.Mensaje
                    });
                }

                var usuarioActual = ObtenerUsuarioActual();
                var resultado = await _puntoVenta.GuardarVentaCompleta(request, usuarioActual);

                if (resultado.EXITO)
                    return Ok(resultado);

                return BadRequest(new { error = resultado.MENSAJE });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);

                return BadRequest(new
                {
                    error = $"Error al guardar la venta: {ex.Message}"
                });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaExportarExcel)]
        [HttpPost]
        public async Task<IActionResult> ExportarExcel_Ventas([FromBody] VentaBusquedaFiltroDTO filtro)
        {
            try
            {
                int codigoVendedorSap = ObtenerCodigoVendedorSap();
                if (codigoVendedorSap > 0)
                {
                    filtro.VENDEDOR = codigoVendedorSap.ToString();
                }

                // Validación de rango máximo de fechas para proteger recursos del servidor (OWASP A01 / A04)
                if (!string.IsNullOrWhiteSpace(filtro.FECHA_INICIO) && !string.IsNullOrWhiteSpace(filtro.FECHA_FIN))
                {
                    var formatos = new[] { "dd/MM/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "d/M/yyyy" };
                    if ((DateTime.TryParseExact(filtro.FECHA_INICIO.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtInicio) || DateTime.TryParse(filtro.FECHA_INICIO.Trim(), out dtInicio)) &&
                        (DateTime.TryParseExact(filtro.FECHA_FIN.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtFin) || DateTime.TryParse(filtro.FECHA_FIN.Trim(), out dtFin)))
                    {
                        int maxDias = codigoVendedorSap > 0 ? 90 : 180;
                        if ((dtFin.Date - dtInicio.Date).TotalDays > maxDias)
                        {
                            return BadRequest(new
                            {
                                error = $"El rango de fechas no puede superar los {maxDias} días para la exportación de reportes."
                            });
                        }
                    }
                }

                var resultados = await _puntoVenta.ListarVentas(filtro);
                if (resultados == null || resultados.Count == 0)
                    return NotFound("No se encontraron datos para exportar.");

                var fileContent = GenerarExcelVentas(resultados);
                return File(
                    fileContent,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "Reporte Ventas.xlsx"
                );
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, "Error al exportar el reporte.");
            }
        }

        private static byte[] GenerarExcelVentas(List<VentaListaDTO> ventas)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Ventas");

            ws.Cell(1, 1).Value = "CLIENTE";
            ws.Cell(1, 2).Value = "RUC/DNI";
            ws.Cell(1, 3).Value = "FECHA";
            ws.Cell(1, 4).Value = "VENDEDOR";
            ws.Cell(1, 5).Value = "ALMACEN";
            ws.Cell(1, 6).Value = "COMENTARIO";
            ws.Cell(1, 7).Value = "LUGAR ENTREGA";
            ws.Cell(1, 8).Value = "TOTAL";
            ws.Cell(1, 9).Value = "NROSAP";
            ws.Cell(1, 10).Value = "ESTADO ENVIO";

            var headerRange = ws.Range("A1:J1");
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;

            int fila = 2;
            foreach (var v in ventas)
            {
                ws.Cell(fila, 1).Value = v.CLIENTE ?? "";
                ws.Cell(fila, 2).Value = v.RUC_DNI ?? "";
                ws.Cell(fila, 3).Value = v.FECHA?.Length >= 10 ? v.FECHA[..10] : (v.FECHA ?? "");
                ws.Cell(fila, 4).Value = v.VENDEDOR ?? "";
                ws.Cell(fila, 5).Value = v.ALMACEN ?? "";
                ws.Cell(fila, 6).Value = v.COMENTARIO ?? "";
                ws.Cell(fila, 7).Value = v.LUGAR_ENTREGA ?? "";
                ws.Cell(fila, 8).Value = v.TOTAL;
                ws.Cell(fila, 9).Value = v.NROSAP ?? "";
                ws.Cell(fila, 10).Value = v.ESTADO_ENVIO ?? "";
                fila++;
            }

            ws.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaVer)]
        [HttpPost]
        public async Task<IActionResult> Buscar_Ventas([FromBody] VentaBusquedaFiltroDTO filtro)
        {
            try
            {
                int codigoVendedorSap = ObtenerCodigoVendedorSap();
                if (codigoVendedorSap > 0)
                {
                    filtro.VENDEDOR = codigoVendedorSap.ToString();
                }

                var resultado = await _puntoVenta.ListarVentas(filtro);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al buscar ventas: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Buscar_LogImportador([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para consultar los logs de esta orden de venta." });

                var lista = await _puntoVenta.ListarLogImportador(data.DocEntry);
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al consultar el log del importador: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Cargar_Venta([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para consultar o editar esta orden de venta." });

                var resultado = await _puntoVenta.CargarVenta(data.DocEntry);
                if (resultado is null)
                    return NotFound(new { error = "Venta no encontrada." });
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al cargar venta: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [HttpPost]
        public async Task<IActionResult> Ver_Venta([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para ver esta orden de venta." });

                var resultado = await _puntoVenta.VerVenta(data.DocEntry);
                if (resultado is null)
                    return NotFound(new { error = "Venta no encontrada." });
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al cargar venta: {ex.Message}" });
            }
        }

        private string? BuscarRutaFisicaImagen(string? codigoArticulo)
        {
            if (string.IsNullOrWhiteSpace(codigoArticulo)) return null;

            // Si vino con query string residual (ej. ?t=...), limpiar
            int idxQuery = codigoArticulo.IndexOf('?');
            if (idxQuery >= 0)
            {
                codigoArticulo = codigoArticulo.Substring(0, idxQuery);
            }

            // Sanitizar nombre de archivo para evitar Directory/Path Traversal
            string nombreLimpio = Path.GetFileName(codigoArticulo.Trim());
            if (string.IsNullOrWhiteSpace(nombreLimpio)) return null;

            // Colección de rutas base candidatas a inspeccionar
            var rutasCandidatas = new List<string>();

            string? rutaConfig = _configuration["RutaImagenesCatalogo"];
            if (!string.IsNullOrWhiteSpace(rutaConfig))
            {
                rutasCandidatas.Add(rutaConfig);
                if (!Path.IsPathRooted(rutaConfig))
                {
                    if (!string.IsNullOrWhiteSpace(_env.WebRootPath))
                        rutasCandidatas.Add(Path.Combine(_env.WebRootPath, rutaConfig.TrimStart('~', '/', '\\')));
                    if (!string.IsNullOrWhiteSpace(_env.ContentRootPath))
                        rutasCandidatas.Add(Path.Combine(_env.ContentRootPath, rutaConfig.TrimStart('~', '/', '\\')));
                }
            }

            if (!string.IsNullOrWhiteSpace(_env.WebRootPath))
            {
                rutasCandidatas.Add(Path.Combine(_env.WebRootPath, "img", "Img_Catalogo_Articulos"));
                rutasCandidatas.Add(Path.Combine(_env.WebRootPath, "Catalogo", "Articulos"));
            }

            if (!string.IsNullOrWhiteSpace(_env.ContentRootPath))
            {
                rutasCandidatas.Add(Path.Combine(_env.ContentRootPath, "wwwroot", "img", "Img_Catalogo_Articulos"));
                rutasCandidatas.Add(Path.Combine(_env.ContentRootPath, "wwwroot", "Catalogo", "Articulos"));
            }

            string[] extensiones = { "", ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".JPG", ".JPEG", ".PNG", ".WEBP", ".BMP", ".GIF" };

            foreach (var rutaBase in rutasCandidatas.Distinct())
            {
                if (string.IsNullOrWhiteSpace(rutaBase) || !Directory.Exists(rutaBase)) continue;

                foreach (var ext in extensiones)
                {
                    string rutaCompleta = Path.Combine(rutaBase, nombreLimpio + ext);
                    if (System.IO.File.Exists(rutaCompleta))
                    {
                        Log.Information("[BuscarRutaFisicaImagen] Archivo encontrado: {Ruta}", rutaCompleta);
                        return rutaCompleta;
                    }
                }
            }

            Log.Warning("[BuscarRutaFisicaImagen] No se encontró imagen para el artículo {Codigo} en ninguna de las {Count} rutas examinadas.", nombreLimpio, rutasCandidatas.Count);
            return null;
        }

        [HttpGet]
        public async Task<IActionResult> Obtener_ImagenArticulo(string codigoArticulo)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigoArticulo))
                    return Ok(new { imgRuta = "" });

                string? rutaFisica = BuscarRutaFisicaImagen(codigoArticulo);
                if (string.IsNullOrEmpty(rutaFisica))
                {
                    return Ok(new { imgRuta = "" });
                }

                // Servir vía endpoint seguro directamente desde la ruta física configurada en appsettings
                string urlVirtual = $"/PuntoVenta/Ver_ImagenArticulo?codigoArticulo={Uri.EscapeDataString(codigoArticulo.Trim())}";
                return Ok(new { imgRuta = urlVirtual });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[Obtener_ImagenArticulo] Error al resolver imagen para {Codigo}", codigoArticulo);
                await _errores.Insertar_Exception(ex);
                return Ok(new { imgRuta = "" });
            }
        }

        [HttpGet]
        public IActionResult Ver_ImagenArticulo(string codigoArticulo)
        {
            try
            {
                string? rutaFisica = BuscarRutaFisicaImagen(codigoArticulo);
                if (string.IsNullOrEmpty(rutaFisica) || !System.IO.File.Exists(rutaFisica))
                {
                    return NotFound();
                }

                string ext = Path.GetExtension(rutaFisica).ToLowerInvariant();
                string contentType = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    ".webp" => "image/webp",
                    ".gif" => "image/gif",
                    ".bmp" => "image/bmp",
                    _ => "application/octet-stream"
                };

                return PhysicalFile(rutaFisica, contentType);
            }
            catch
            {
                return NotFound();
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaAnular)]
        [HttpPost]
        public async Task<IActionResult> Anular_Venta([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                {
                    return BadRequest(new { error = "El número de documento no es válido." });
                }

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para anular esta orden de venta." });

                bool puedeAnularWms = EsUsuarioAutorizadoAnularEnviadoWms();
                await _puntoVenta.AnularVenta(data.DocEntry, puedeAnularWms, data.DOCSTATUS);
                return Ok(new { success = true, message = "Documento anulado correctamente." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al anular la venta: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaCrear)]
        [RequiereAccionPv(AccionesPvConstantes.VentaReabrir)]
        [HttpPost]
        public async Task<IActionResult> Reabrir_Venta([FromBody] ReabrirVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para reabrir esta orden de venta." });

                var resultado = await _puntoVenta.PrepararReaperturaVenta(data.DocEntry, data.DOCSTATUS);
                if (resultado is null)
                    return NotFound(new { error = "Venta no encontrada." });

                return Ok(resultado);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al reabrir la venta: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaCrear)]
        [HttpPost]
        public async Task<IActionResult> Trasladar_Venta([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para trasladar esta orden de venta." });

                await _puntoVenta.TrasladarVenta(data.DocEntry, data.DOCSTATUS);
                return Ok(new { success = true, message = "BORRADOR TRASLADADO CORRECTAMENTE" });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al trasladar la venta: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaEnviarWms)]
        [HttpPost]
        public async Task<IActionResult> EnviarWMS_Venta([FromBody] CargarVentaRequestDTO data)
        {
            try
            {
                if (data == null || data.DocEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(data.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para enviar a WMS esta orden de venta." });

                await _puntoVenta.EnviarWMS(data.DocEntry, data.DOCSTATUS);
                return Ok(new { success = true, message = "DOCUMENTO ENVIADO A WMS CORRECTAMENTE" });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al enviar a WMS la venta: {ex.Message}" });
            }
        }

        private static string ObtenerNumeroSapDeTabla(DataTable? tabla, int fallbackDocEntry)
        {
            if (tabla != null && tabla.Rows.Count > 0)
            {
                foreach (DataColumn col in tabla.Columns)
                {
                    if (col.ColumnName.Equals("DocNum", StringComparison.OrdinalIgnoreCase) ||
                        col.ColumnName.Equals("DOCNUM", StringComparison.OrdinalIgnoreCase) ||
                        col.ColumnName.Equals("DOCNUM_SAP", StringComparison.OrdinalIgnoreCase) ||
                        col.ColumnName.Equals("NROSAP", StringComparison.OrdinalIgnoreCase) ||
                        col.ColumnName.Equals("NRO_SAP", StringComparison.OrdinalIgnoreCase) ||
                        col.ColumnName.Equals("DocNumSap", StringComparison.OrdinalIgnoreCase))
                    {
                        var val = tabla.Rows[0][col]?.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(val))
                            return val;
                    }
                }
            }
            return fallbackDocEntry > 0 ? fallbackDocEntry.ToString() : "0";
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaImprimir)]
        [HttpGet]
        public async Task<IActionResult> Imprimir_Venta([FromQuery] VentaReporteParamDTO dto)
        {
            try
            {
                if (dto.DocEntrySap <= 0)
                    return BadRequest(new { error = "REFRESQUE LA PANTALLA PARA TRAER EL NRO SAP" });

                if (!await ValidarAccesoVendedor(dto.DocEntry, dto.DocEntrySap))
                    return StatusCode(403, new { error = "No tiene autorización para imprimir esta orden de venta." });

                var tabla = await _puntoVenta.ObtenerReportePreliminarSap(dto.DocEntrySap, dto.DocEntryOwtr);

                if (tabla is null)
                    return NotFound(new { error = "No se encontró la venta para generar el reporte." });

                var sb = new StringBuilder();

                using (var sw = new StringWriter(sb))
                {
                    tabla.WriteXml(sw, XmlWriteMode.WriteSchema);
                }

                var reportPath = Path.Combine(_rutaCrystal_PDF, "RPT_ORDEN_V.rpt");

                var requestBody = JsonConvert.SerializeObject(new
                {
                    reportPath,
                    dto.Whs,
                    xml = sb.ToString()
                });

                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(90);

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    _rutaCrystal_API_PV)
                {
                    Content = new StringContent(
                        requestBody,
                        Encoding.UTF8,
                        "application/json")
                };

                using var response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    return StatusCode(500, new { error = $"Error al generar el reporte: {error}" });
                }

                var pdf = await response.Content.ReadAsByteArrayAsync();

                if (pdf.Length == 0)
                    return StatusCode(500, new { error = "No se obtuvo PDF del reporte." });

                await _puntoVenta.MarcarImpreso(dto.DocEntry);

                var docNum = !string.IsNullOrWhiteSpace(dto.NroSap) ? dto.NroSap.Trim() : ObtenerNumeroSapDeTabla(tabla, dto.DocEntrySap);
                var nombreArchivo = $"Impreso_{docNum}.pdf";

                Response.Headers["Content-Disposition"] = $"inline; filename=\"{nombreArchivo}\"";
                Response.Headers["Access-Control-Expose-Headers"] = "Content-Disposition";
                return File(pdf, "application/pdf");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al generar el reporte: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaImprimir)]
        [HttpGet]
        public async Task<IActionResult> Ticket_Venta([FromQuery] VentaReporteParamDTO dto)
        {
            try
            {
                if (dto.DocEntrySap <= 0)
                    return BadRequest(new { error = "DocEntry inválido." });

                if (!await ValidarAccesoVendedor(dto.DocEntry, dto.DocEntrySap))
                    return StatusCode(403, new { error = "No tiene autorización para generar el ticket de esta orden de venta." });

                var tabla = await _puntoVenta.ObtenerReporteTicket(dto.DocEntrySap);

                if (tabla is null)
                    return NotFound(new { error = "No se encontró la venta para generar el ticket." });

                var sb = new StringBuilder();

                using (var sw = new StringWriter(sb))
                {
                    tabla.WriteXml(sw, XmlWriteMode.WriteSchema);
                }

                var reportPath = Path.Combine(_rutaCrystal_PDF, "RPT_ORDEN_T.rpt");

                var requestBody = JsonConvert.SerializeObject(new
                {
                    reportPath,
                    whs = (string?)null,
                    xml = sb.ToString()
                });

                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(90);

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    _rutaCrystal_API_PV)
                {
                    Content = new StringContent(
                        requestBody,
                        Encoding.UTF8,
                        "application/json")
                };

                using var response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    return StatusCode(500, new { error = $"Error al generar el ticket: {error}" });
                }

                var pdf = await response.Content.ReadAsByteArrayAsync();

                if (pdf.Length == 0)
                    return StatusCode(500, new { error = "No se obtuvo PDF del ticket." });

                var docNum = !string.IsNullOrWhiteSpace(dto.NroSap) ? dto.NroSap.Trim() : ObtenerNumeroSapDeTabla(tabla, dto.DocEntrySap);
                var nombreArchivo = $"Ticket_{docNum}.pdf";

                Response.Headers["Content-Disposition"] = $"inline; filename=\"{nombreArchivo}\"";
                Response.Headers["Access-Control-Expose-Headers"] = "Content-Disposition";
                return File(pdf, "application/pdf");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al generar el ticket: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaImprimir)]
        [HttpGet]
        public async Task<IActionResult> PreliminarSap_Venta([FromQuery] VentaReporteParamDTO dto)
        {
            try
            {
                if (dto.DocEntrySap <= 0)
                    return BadRequest(new { error = "REFRESQUE LA PANTALLA PARA TRAER EL NRO SAP" });

                if (!await ValidarAccesoVendedor(dto.DocEntry, dto.DocEntrySap))
                    return StatusCode(403, new { error = "No tiene autorización para generar el preliminar SAP de esta orden de venta." });

                var tabla = await _puntoVenta.ObtenerReportePreliminarSap(dto.DocEntrySap, dto.DocEntryOwtr);

                if (tabla is null)
                    return NotFound(new { error = "No se encontró la venta para generar el preliminar SAP." });

                var sb = new StringBuilder();

                using (var sw = new StringWriter(sb))
                {
                    tabla.WriteXml(sw, XmlWriteMode.WriteSchema);
                }

                var reportPath = Path.Combine(_rutaCrystal_PDF, "RPT_ORDEN_V.rpt");

                var requestBody = JsonConvert.SerializeObject(new
                {
                    reportPath,
                    dto.Whs,
                    xml = sb.ToString()
                });

                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(90);

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    _rutaCrystal_API_PV)
                {
                    Content = new StringContent(
                        requestBody,
                        Encoding.UTF8,
                        "application/json")
                };

                using var response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    return StatusCode(500, new { error = $"Error al generar el preliminar SAP: {error}" });
                }

                var pdf = await response.Content.ReadAsByteArrayAsync();

                if (pdf.Length == 0)
                    return StatusCode(500, new { error = "No se obtuvo PDF del preliminar SAP." });

                var docNum = !string.IsNullOrWhiteSpace(dto.NroSap) ? dto.NroSap.Trim() : ObtenerNumeroSapDeTabla(tabla, dto.DocEntrySap);
                var nombreArchivo = $"PreliminarSap_{docNum}.pdf";

                Response.Headers["Content-Disposition"] = $"inline; filename=\"{nombreArchivo}\"";
                Response.Headers["Access-Control-Expose-Headers"] = "Content-Disposition";
                return File(pdf, "application/pdf");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al generar el preliminar SAP: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaImprimir)]
        [HttpGet]
        public async Task<IActionResult> PreliminarPv_Venta([FromQuery] VentaReporteParamDTO dto)
        {
            try
            {
                if (dto.DocEntry <= 0)
                    return BadRequest(new { error = "DocEntry inválido." });

                if (!await ValidarAccesoVendedor(dto.DocEntry, dto.DocEntrySap))
                    return StatusCode(403, new { error = "No tiene autorización para generar el preliminar PV de esta orden de venta." });

                var tabla = await _puntoVenta.ObtenerReportePreliminarPv(dto.DocEntry);

                if (tabla is null)
                    return NotFound(new { error = "No se encontró la venta para generar el preliminar PV." });

                var sb = new StringBuilder();

                using (var sw = new StringWriter(sb))
                {
                    tabla.WriteXml(sw, XmlWriteMode.WriteSchema);
                }

                var reportPath = Path.Combine(_rutaCrystal_PDF, "RPT_ORDEN_P.rpt");

                var requestBody = JsonConvert.SerializeObject(new
                {
                    reportPath,
                    dto.Whs,
                    xml = sb.ToString()
                });

                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(90);

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    _rutaCrystal_API_PV)
                {
                    Content = new StringContent(
                        requestBody,
                        Encoding.UTF8,
                        "application/json")
                };

                using var response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    return StatusCode(500, new { error = $"Error al generar el preliminar PV: {error}" });
                }

                var pdf = await response.Content.ReadAsByteArrayAsync();

                if (pdf.Length == 0)
                    return StatusCode(500, new { error = "No se obtuvo PDF del preliminar PV." });

                var nombreArchivo = $"PreliminarPv_{dto.DocEntry}.pdf";

                Response.Headers["Content-Disposition"] = $"inline; filename=\"{nombreArchivo}\"";
                Response.Headers["Access-Control-Expose-Headers"] = "Content-Disposition";
                return File(pdf, "application/pdf");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al generar el preliminar PV: {ex.Message}" });
            }
        }

        // ========== CLIENTES BLOQUEADOS ==========

        [HttpGet]
        public IActionResult ClienteBloqueadoInfo()
        {
            return Ok(new { MantenerSesionPuntoVenta = EsUsuarioMantenerSesion() });
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoVer)]
        [HttpPost]
        public async Task<IActionResult> Buscar_ClientesBloqueados([FromBody] ClienteBloqueadoFiltroDTO filtro)
        {
            try
            {
                var lista = await _puntoVenta.BuscarClientesBloqueados(filtro);

                if (!string.IsNullOrWhiteSpace(filtro.CARCODE) && lista.Count == 0)
                {
                    var todosBloqueados = await _puntoVenta.BuscarClientesBloqueados(
                        new ClienteBloqueadoFiltroDTO { ESTADO = filtro.ESTADO });

                    if (todosBloqueados.Count > 0)
                    {
                        var codigosSql = todosBloqueados.Select(x => x.CARCODE ?? "").Distinct().ToList();
                        var detallesSap = await _puntoVenta.ObtenerDetalleClientesSap(codigosSql);
                        var mapaSap = detallesSap.ToDictionary(x => x.CODIGO_CLIENTE ?? "", x => x, StringComparer.OrdinalIgnoreCase);

                        lista = todosBloqueados.Where(x =>
                        {
                            if (string.IsNullOrEmpty(x.CARCODE)) return false;
                            if (!mapaSap.TryGetValue(x.CARCODE, out var sap)) return false;
                            var termino = filtro.CARCODE!.Trim().ToUpperInvariant();
                            return (sap.CLIENTE ?? "").ToUpperInvariant().Contains(termino)
                                || (sap.RUC ?? "").ToUpperInvariant().Contains(termino)
                                || (x.CARCODE ?? "").ToUpperInvariant().Contains(termino);
                        }).ToList();
                    }
                }

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar clientes bloqueados." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoVer)]
        [HttpPost]
        public async Task<IActionResult> Obtener_ClienteBloqueado([FromBody] ClienteBloqueadoIdDTO dto)
        {
            try
            {
                var resultado = await _puntoVenta.ObtenerClienteBloqueado(dto.ID_CLIENTE_BLOQUEADO);
                if (resultado == null)
                    return NotFound(new { error = "Registro no encontrado." });
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al obtener el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Insertar_ClienteBloqueado([FromBody] ClienteBloqueadoGuardarDTO dto)
        {
            try
            {
                var usuarioStr = ObtenerIdUsuarioActual();
                dto.USUARIO = int.TryParse(usuarioStr, out var u) ? u : 0;

                if (string.IsNullOrWhiteSpace(dto.CARCODE))
                    return BadRequest(new { error = "Debe seleccionar un cliente." });

                var clientesSap = await _puntoVenta.BuscarCliente(dto.CARCODE.Trim());
                if (!clientesSap.Any())
                    return BadRequest(new { error = "El código de cliente \"" + dto.CARCODE + "\" no existe en SAP." });

                var existentes = await _puntoVenta.BuscarClientesBloqueados(new ClienteBloqueadoFiltroDTO { CARCODE = dto.CARCODE });
                var registroExistente = existentes
                    .Where(x => x.ESTADO != 0 &&
                        string.Equals(x.CARCODE?.Trim(), dto.CARCODE.Trim(), StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x.ESTADO == 1 ? 0 : x.ESTADO == 2 ? 1 : 2)
                    .FirstOrDefault();
                if (registroExistente != null)
                {
                    var estadoActual = registroExistente.ESTADO == 1 ? "Cliente Bloqueado"
                        : registroExistente.ESTADO == 2 ? "Alerta Punto de Venta"
                        : $"Estado {registroExistente.ESTADO}";
                    return BadRequest(new { error = $"El cliente con código \"{dto.CARCODE}\" ya está registrado. Estado actual: {estadoActual}." });
                }

                if (dto.ESTADO != 1 && dto.ESTADO != 2)
                    dto.ESTADO = 1;

                var id = await _puntoVenta.InsertarClienteBloqueado(dto);
                return Ok(new { success = true, message = "Cliente bloqueado registrado correctamente.", id });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al insertar el registro: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Actualizar_ClienteBloqueado([FromBody] ClienteBloqueadoGuardarDTO dto)
        {
            try
            {
                var existente = await _puntoVenta.ObtenerClienteBloqueado(dto.ID_CLIENTE_BLOQUEADO);
                if (existente == null)
                    return NotFound(new { error = "El registro no fue encontrado." });
                if (existente.ESTADO == 0)
                    return BadRequest(new { error = "No se puede modificar un registro inactivo." });

                var usuarioStr = ObtenerIdUsuarioActual();
                dto.USUARIO = int.TryParse(usuarioStr, out var u) ? u : 0;

                var filas = await _puntoVenta.ActualizarClienteBloqueado(dto);
                return Ok(new { success = true, message = "Registro actualizado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al actualizar el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Eliminar_ClienteBloqueado([FromBody] ClienteBloqueadoIdDTO dto)
        {
            try
            {
                var existente = await _puntoVenta.ObtenerClienteBloqueado(dto.ID_CLIENTE_BLOQUEADO);
                if (existente == null)
                    return NotFound(new { error = "El registro no fue encontrado." });
                if (existente.ESTADO == 0)
                    return BadRequest(new { error = "No se puede eliminar un registro inactivo." });

                var usuarioStr = ObtenerIdUsuarioActual();
                int usuario = int.TryParse(usuarioStr, out var u) ? u : 0;

                var filas = await _puntoVenta.EliminarClienteBloqueado(dto.ID_CLIENTE_BLOQUEADO, usuario);
                return Ok(new { success = true, message = "Registro eliminado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al eliminar el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta", "PuntoVenta:ClienteBloqueado")]
        [HttpGet]
        public async Task<IActionResult> Validar_ClienteBloqueado(string carcode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(carcode))
                    return Ok(new { bloqueado = false, alerta = false, estado = 0 });

                var resultado = await _puntoVenta.ValidarClienteBloqueado(carcode);
                if (resultado != null && resultado.ESTADO == 1)
                    return Ok(new { bloqueado = true, alerta = false, estado = 1, motivo = resultado.MOTIVO_BLOQUEO });
                if (resultado != null && resultado.ESTADO == 2)
                    return Ok(new { bloqueado = false, alerta = true, estado = 2, motivo = resultado.MOTIVO_BLOQUEO });

                return Ok(new { bloqueado = false, alerta = false, estado = 0 });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al validar el cliente." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta", "PuntoVenta:ClienteBloqueado")]
        [HttpGet]
        public async Task<IActionResult> Buscar_ClienteSap(string? criterioBusqueda)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(criterioBusqueda) || criterioBusqueda.Length < 3)
                    return Ok(new List<ClienteBusquedaSapDTO>());

                var lista = await _puntoVenta.BuscarCliente(criterioBusqueda);
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar clientes en SAP." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoVer)]
        [HttpPost]
        public async Task<IActionResult> Exportar_ClientesBloqueados([FromBody] ClienteBloqueadoFiltroDTO filtro)
        {
            try
            {
                var lista = await _puntoVenta.BuscarClientesBloqueados(filtro);
                var fileContent = GenerarExcel(lista);
                return File(fileContent, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Clientes_Bloqueados.xlsx");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al exportar." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ClienteBloqueado")]
        [RequiereAccionPv(AccionesPvConstantes.ClienteBloqueadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Importar_ClientesBloqueados([FromBody] List<ClienteBloqueadoImportarDTO> registros)
        {
            try
            {
                var resultado = new ClienteBloqueadoImportarResultadoDTO();

                if (registros == null || registros.Count == 0)
                    return Ok(resultado);

                var usuarioStr = ObtenerIdUsuarioActual();
                int usuario = int.TryParse(usuarioStr, out var u) ? u : 0;

                var rucsUnicos = registros
                    .Select(r => r.RUC.Trim().ToUpperInvariant())
                    .Where(r => !string.IsNullOrEmpty(r))
                    .Distinct()
                    .ToList();

                var clientesSap = await _puntoVenta.ValidarRucsBatch(rucsUnicos);
                var sapPorRuc = clientesSap
                    .GroupBy(c => (c.RUC ?? "").Trim().ToUpperInvariant())
                    .ToDictionary(g => g.Key, g => g.First());

                var carcodesExistentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var buscarTodos = new ClienteBloqueadoFiltroDTO { CARCODE = null, ESTADO = null };
                var existentes = await _puntoVenta.BuscarClientesBloqueados(buscarTodos);
                foreach (var ex in existentes)
                {
                    if (ex.ESTADO != 0 && !string.IsNullOrEmpty(ex.CARCODE))
                        carcodesExistentes.Add(ex.CARCODE.Trim().ToUpperInvariant());
                }

                foreach (var registro in registros)
                {
                    var ruc = (registro.RUC ?? "").Trim().ToUpperInvariant();
                    var motivo = (registro.MOTIVO ?? "").Trim();

                    if (string.IsNullOrEmpty(ruc))
                    {
                        resultado.Errores.Add(new ClienteBloqueadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Ruc = registro.RUC ?? "",
                            Motivo = motivo,
                            Error = "RUC vacío."
                        });
                        continue;
                    }

                    if (string.IsNullOrEmpty(motivo))
                    {
                        resultado.Errores.Add(new ClienteBloqueadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Ruc = registro.RUC ?? "",
                            Motivo = "",
                            Error = "El motivo no puede estar en blanco."
                        });
                        continue;
                    }

                    if (!sapPorRuc.TryGetValue(ruc, out var clienteSap))
                    {
                        resultado.Errores.Add(new ClienteBloqueadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Ruc = registro.RUC ?? "",
                            Motivo = motivo,
                            Error = "RUC no válido en SAP."
                        });
                        continue;
                    }

                    var carcode = (clienteSap.CODIGO_CLIENTE ?? "").Trim().ToUpperInvariant();

                    if (carcodesExistentes.Contains(carcode))
                    {
                        resultado.Errores.Add(new ClienteBloqueadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Ruc = registro.RUC ?? "",
                            Motivo = motivo,
                            Error = "Ya se encuentra bloqueado."
                        });
                        continue;
                    }

                    try
                    {
                        var dto = new ClienteBloqueadoGuardarDTO
                        {
                            CARCODE = clienteSap.CODIGO_CLIENTE ?? "",
                            MOTIVO_BLOQUEO = motivo,
                            ESTADO = 1,
                            USUARIO = usuario
                        };

                        await _puntoVenta.InsertarClienteBloqueado(dto);
                        carcodesExistentes.Add(carcode);
                        resultado.Exitosos++;
                    }
                    catch
                    {
                        resultado.Errores.Add(new ClienteBloqueadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Ruc = registro.RUC ?? "",
                            Motivo = motivo,
                            Error = "Error al insertar el registro."
                        });
                    }
                }

                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al importar clientes bloqueados." });
            }
        }

        private static byte[] GenerarExcel(List<ClienteBloqueadoDTO> datos)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Clientes Bloqueados");

            string[] headers = { "ID", "CLIENTE", "RUC", "CÓDIGO", "MOTIVO", "ESTADO", "FECHA CREACIÓN" };
            for (int i = 0; i < headers.Length; i++)
                ws.Cell(1, i + 1).Value = headers[i];

            var headerRange = ws.Range("A1:G1");
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;

            int fila = 2;
            foreach (var item in datos)
            {
                ws.Cell(fila, 1).Value = item.ID_CLIENTE_BLOQUEADO;
                ws.Cell(fila, 2).Value = item.CLIENTE ?? "";
                ws.Cell(fila, 3).Value = item.RUC ?? "";
                ws.Cell(fila, 4).Value = item.CARCODE ?? "";
                ws.Cell(fila, 5).Value = item.MOTIVO_BLOQUEO ?? "";
                ws.Cell(fila, 6).Value = item.ESTADO == 1 ? "CLIENTE BLOQUEADO" : (item.ESTADO == 2 ? "ALERTA PUNTO DE VENTA" : "CLIENTE DESBLOQUEADO");
                ws.Cell(fila, 7).Value = item.FECHAHORA_CREACION ?? "";
                fila++;
            }

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        // ========== ARTICULOS FRACCIONADOS ==========

        [HttpGet]
        public IActionResult ArticuloFraccionadoInfo()
        {
            return Ok(new { MantenerSesionPuntoVenta = EsUsuarioMantenerSesion() });
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoVer)]
        [HttpPost]
        public async Task<IActionResult> Buscar_ArticulosFraccionados([FromBody] ArticuloFraccionadoFiltroDTO filtro)
        {
            try
            {
                var lista = await _puntoVenta.BuscarArticulosFraccionados(filtro);

                if (!string.IsNullOrWhiteSpace(filtro.ITEMCODE) && lista.Count == 0)
                {
                    var todos = await _puntoVenta.BuscarArticulosFraccionados(
                        new ArticuloFraccionadoFiltroDTO { ESTADO = filtro.ESTADO });

                    if (todos.Count > 0)
                    {
                        var codigosSql = todos.Select(x => x.ITEMCODE ?? "").Distinct().ToList();
                        var detallesSap = await _puntoVenta.ObtenerDetalleArticulosSap(codigosSql);
                        var mapaSap = detallesSap.ToDictionary(x => x.CODIGO ?? "", x => x, StringComparer.OrdinalIgnoreCase);

                        lista = todos.Where(x =>
                        {
                            if (string.IsNullOrEmpty(x.ITEMCODE)) return false;
                            if (!mapaSap.TryGetValue(x.ITEMCODE, out var sap)) return false;
                            var termino = filtro.ITEMCODE!.Trim().ToUpperInvariant();
                            return (sap.DESCRIPCION ?? "").ToUpperInvariant().Contains(termino)
                                || (x.ITEMCODE ?? "").ToUpperInvariant().Contains(termino);
                        }).ToList();
                    }
                }

                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar artículos fraccionados." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoVer)]
        [HttpPost]
        public async Task<IActionResult> Obtener_ArticuloFraccionado([FromBody] ArticuloFraccionadoIdDTO dto)
        {
            try
            {
                var resultado = await _puntoVenta.ObtenerArticuloFraccionado(dto.ID_ARTICULO_FRACCIONADO);
                if (resultado == null)
                    return NotFound(new { error = "Registro no encontrado." });
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al obtener el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Insertar_ArticuloFraccionado([FromBody] ArticuloFraccionadoGuardarDTO dto)
        {
            try
            {
                var usuarioStr = ObtenerIdUsuarioActual();
                dto.USUARIO = int.TryParse(usuarioStr, out var u) ? u : 0;

                if (string.IsNullOrWhiteSpace(dto.ITEMCODE))
                    return BadRequest(new { error = "Debe seleccionar un artículo." });

                if (dto.FRACCIONADO <= 0)
                    return BadRequest(new { error = "El valor de fraccionado debe ser mayor a 0." });

                var articulosSap = await _puntoVenta.BuscarArticulosPorCodigo(dto.ITEMCODE.Trim(), 0, "");
                if (!articulosSap.Any())
                    return BadRequest(new { error = "El código de artículo \"" + dto.ITEMCODE + "\" no existe en SAP." });

                var umds = await _puntoVenta.BuscarUmdArticulo(dto.ITEMCODE.Trim());
                var predeterminada = umds.FirstOrDefault(u => (u.ES_PREDETERMINADA ?? "").Trim().ToUpper() == "Y") ?? umds.FirstOrDefault();
                var factorPred = predeterminada != null ? predeterminada.FACTOR : 1;

                if (factorPred <= 1)
                {
                    return BadRequest(new { error = "El artículo no se puede registrar como fraccionado porque su unidad de medida predeterminada tiene factor 1." });
                }

                if (dto.FRACCIONADO >= factorPred)
                {
                    return BadRequest(new { error = $"El valor de fraccionado ({dto.FRACCIONADO}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##})." });
                }

                if (dto.MONTO_MINIMO <= 0)
                {
                    return BadRequest(new { error = "Debe seleccionar un monto mínimo mayor a 0." });
                }

                if (dto.MONTO_MINIMO < dto.FRACCIONADO)
                {
                    return BadRequest(new { error = "El monto mínimo no puede ser menor al valor fraccionado." });
                }

                if (dto.MONTO_MINIMO % dto.FRACCIONADO != 0)
                {
                    return BadRequest(new { error = "El monto mínimo debe ser un múltiplo exacto del valor fraccionado." });
                }

                if (dto.MONTO_MINIMO >= factorPred)
                {
                    return BadRequest(new { error = $"El monto mínimo ({dto.MONTO_MINIMO}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##})." });
                }

                var existentes = await _puntoVenta.BuscarArticulosFraccionados(new ArticuloFraccionadoFiltroDTO { ITEMCODE = dto.ITEMCODE });
                if (existentes.Any(x => x.ESTADO))
                    return BadRequest(new { error = "El artículo con código \"" + dto.ITEMCODE + "\" ya se encuentra registrado como fraccionado activo." });

                var id = await _puntoVenta.InsertarArticuloFraccionado(dto);
                return Ok(new { success = true, message = "Artículo fraccionado registrado correctamente.", id });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al insertar el registro: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Actualizar_ArticuloFraccionado([FromBody] ArticuloFraccionadoGuardarDTO dto)
        {
            try
            {
                if (dto.ID_ARTICULO_FRACCIONADO <= 0)
                    return BadRequest(new { error = "ID de artículo fraccionado no válido." });

                if (dto.FRACCIONADO <= 0)
                    return BadRequest(new { error = "El valor de fraccionado debe ser mayor a 0." });

                var existente = await _puntoVenta.ObtenerArticuloFraccionado(dto.ID_ARTICULO_FRACCIONADO);
                if (existente == null)
                    return NotFound(new { error = "El registro no fue encontrado." });
                if (!existente.ESTADO)
                    return BadRequest(new { error = "No se puede modificar un registro inactivo." });

                var itemcode = existente.ITEMCODE ?? dto.ITEMCODE;
                if (!string.IsNullOrWhiteSpace(itemcode))
                {
                    var umds = await _puntoVenta.BuscarUmdArticulo(itemcode.Trim());
                    var predeterminada = umds.FirstOrDefault(u => (u.ES_PREDETERMINADA ?? "").Trim().ToUpper() == "Y") ?? umds.FirstOrDefault();
                    var factorPred = predeterminada != null ? predeterminada.FACTOR : 1;

                    if (factorPred <= 1)
                    {
                        return BadRequest(new { error = "El artículo no se puede registrar como fraccionado porque su unidad de medida predeterminada tiene factor 1." });
                    }

                    if (dto.FRACCIONADO >= factorPred)
                    {
                        return BadRequest(new { error = $"El valor de fraccionado ({dto.FRACCIONADO}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##})." });
                    }

                    if (dto.MONTO_MINIMO <= 0)
                    {
                        return BadRequest(new { error = "Debe seleccionar un monto mínimo mayor a 0." });
                    }

                    if (dto.MONTO_MINIMO < dto.FRACCIONADO)
                    {
                        return BadRequest(new { error = "El monto mínimo no puede ser menor al valor fraccionado." });
                    }

                    if (dto.MONTO_MINIMO % dto.FRACCIONADO != 0)
                    {
                        return BadRequest(new { error = "El monto mínimo debe ser un múltiplo exacto del valor fraccionado." });
                    }

                    if (dto.MONTO_MINIMO >= factorPred)
                    {
                        return BadRequest(new { error = $"El monto mínimo ({dto.MONTO_MINIMO}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##})." });
                    }
                }

                var usuarioStr = ObtenerIdUsuarioActual();
                dto.USUARIO = int.TryParse(usuarioStr, out var u) ? u : 0;

                var filas = await _puntoVenta.ActualizarArticuloFraccionado(dto);
                return Ok(new { success = true, message = "Registro actualizado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al actualizar el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Eliminar_ArticuloFraccionado([FromBody] ArticuloFraccionadoIdDTO dto)
        {
            try
            {
                var existente = await _puntoVenta.ObtenerArticuloFraccionado(dto.ID_ARTICULO_FRACCIONADO);
                if (existente == null)
                    return NotFound(new { error = "El registro no fue encontrado." });
                if (!existente.ESTADO)
                    return BadRequest(new { error = "No se puede eliminar un registro inactivo." });

                var usuarioStr = ObtenerIdUsuarioActual();
                int usuario = int.TryParse(usuarioStr, out var u) ? u : 0;

                var filas = await _puntoVenta.EliminarArticuloFraccionado(dto.ID_ARTICULO_FRACCIONADO, usuario);
                return Ok(new { success = true, message = "Registro eliminado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al eliminar el registro." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> EliminarTodos_ArticulosFraccionados()
        {
            try
            {
                var usuarioStr = ObtenerIdUsuarioActual();
                int usuario = int.TryParse(usuarioStr, out var u) ? u : 0;

                var filas = await _puntoVenta.EliminarTodosArticulosFraccionados(usuario);
                return Ok(new { success = true, filas = filas, message = $"Se inactivaron {filas} artículos fraccionados correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al inactivar los artículos fraccionados." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta", "PuntoVenta:ArticuloFraccionado")]
        [HttpGet]
        public async Task<IActionResult> Validar_ArticuloFraccionado(string itemcode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(itemcode))
                    return Ok(new { fraccionado = false });

                var resultado = await _puntoVenta.ValidarArticuloFraccionado(itemcode);
                if (resultado != null)
                    return Ok(new { fraccionado = true, multiplo = resultado.FRACCIONADO, montoMinimo = resultado.MONTO_MINIMO });

                return Ok(new { fraccionado = false });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al validar el artículo." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar, AccionesPvConstantes.ArticuloFraccionadoVer)]
        [HttpGet]
        public async Task<IActionResult> Buscar_ArticuloSap(string? criterioBusqueda)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(criterioBusqueda) || criterioBusqueda.Length < 3)
                    return Ok(new List<ArticuloAutocompleteDTO>());

                var lista = await _puntoVenta.BuscarArticulosAutocomplete(
                    TruncarTexto(criterioBusqueda, 200),
                    0,
                    ""
                );
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar artículos en SAP." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoVer)]
        [HttpPost]
        public async Task<IActionResult> Exportar_ArticulosFraccionados([FromBody] ArticuloFraccionadoFiltroDTO filtro)
        {
            try
            {
                var lista = await _puntoVenta.BuscarArticulosFraccionados(filtro);
                var fileContent = GenerarExcelFraccionados(lista);
                return File(fileContent, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Articulos_Fraccionados.xlsx");
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al exportar." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ArticuloFraccionado")]
        [RequiereAccionPv(AccionesPvConstantes.ArticuloFraccionadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Importar_ArticulosFraccionados([FromBody] List<ArticuloFraccionadoImportarDTO> registros)
        {
            try
            {
                var resultado = new ArticuloFraccionadoImportarResultadoDTO();

                if (registros == null || registros.Count == 0)
                    return Ok(resultado);

                var usuarioStr = ObtenerIdUsuarioActual();
                int usuario = int.TryParse(usuarioStr, out var u) ? u : 0;

                var itemcodesUnicos = registros
                    .Select(r => r.ITEMCODE.Trim().ToUpperInvariant())
                    .Where(r => !string.IsNullOrEmpty(r))
                    .Distinct()
                    .ToList();

                var articulosSap = await _puntoVenta.ValidarItemcodesBatch(itemcodesUnicos);
                var sapPorCodigo = articulosSap
                    .GroupBy(a => (a.CODIGO ?? "").Trim().ToUpperInvariant())
                    .ToDictionary(g => g.Key, g => g.First());

                var mapaUmds = new Dictionary<string, List<UnidadMedidaArticuloSapDTO>>(StringComparer.OrdinalIgnoreCase);
                foreach (var code in itemcodesUnicos)
                {
                    try
                    {
                        var uList = await _puntoVenta.BuscarUmdArticulo(code);
                        mapaUmds[code] = uList;
                    }
                    catch
                    {
                        mapaUmds[code] = new List<UnidadMedidaArticuloSapDTO>();
                    }
                }

                var mapaExistentes = new Dictionary<string, ArticuloFraccionadoDTO>(StringComparer.OrdinalIgnoreCase);
                var buscarTodos = new ArticuloFraccionadoFiltroDTO { ITEMCODE = null, ESTADO = null };
                var existentes = await _puntoVenta.BuscarArticulosFraccionados(buscarTodos);
                foreach (var ex in existentes)
                {
                    if (!string.IsNullOrEmpty(ex.ITEMCODE))
                    {
                        var key = ex.ITEMCODE.Trim().ToUpperInvariant();
                        if (!mapaExistentes.ContainsKey(key))
                            mapaExistentes[key] = ex;
                    }
                }

                foreach (var registro in registros)
                {
                    var itemcode = (registro.ITEMCODE ?? "").Trim().ToUpperInvariant();
                    var fraccionado = registro.FRACCIONADO;
                    var montoMinimo = registro.MONTO_MINIMO > 0 ? registro.MONTO_MINIMO : fraccionado;

                    if (string.IsNullOrEmpty(itemcode))
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = registro.ITEMCODE ?? "",
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = "Código de artículo vacío."
                        });
                        continue;
                    }

                    if (fraccionado <= 0)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = "El valor de fraccionado debe ser mayor a 0."
                        });
                        continue;
                    }

                    if (!sapPorCodigo.TryGetValue(itemcode, out var articuloSap))
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = "Código no válido en SAP."
                        });
                        continue;
                    }

                    if (!mapaUmds.TryGetValue(itemcode, out var umdsItem) || umdsItem.Count == 0)
                    {
                        try
                        {
                            umdsItem = await _puntoVenta.BuscarUmdArticulo(itemcode);
                            mapaUmds[itemcode] = umdsItem;
                        }
                        catch
                        {
                            umdsItem = new List<UnidadMedidaArticuloSapDTO>();
                        }
                    }

                    var predeterminada = umdsItem.FirstOrDefault(u => (u.ES_PREDETERMINADA ?? "").Trim().ToUpper() == "Y") ?? umdsItem.FirstOrDefault();
                    var factorPred = predeterminada != null ? predeterminada.FACTOR : 1;

                    if (factorPred <= 1)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = "No es fraccionable: la unidad de medida predeterminada tiene factor 1."
                        });
                        continue;
                    }

                    if (fraccionado >= factorPred)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = $"El valor de fraccionado ({fraccionado}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##})."
                        });
                        continue;
                    }

                    if (montoMinimo <= 0)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = "El monto mínimo debe ser mayor a 0."
                        });
                        continue;
                    }

                    if (montoMinimo < fraccionado || montoMinimo % fraccionado != 0)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = $"El monto mínimo ({montoMinimo}) no es múltiplo del valor fraccionado ({fraccionado}). No se importará."
                        });
                        continue;
                    }

                    if (montoMinimo >= factorPred)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = $"El monto mínimo ({montoMinimo}) debe ser menor al factor de la unidad predeterminada ({factorPred:0.##}). No se importará."
                        });
                        continue;
                    }

                    try
                    {
                        if (mapaExistentes.TryGetValue(itemcode, out var itemExistente))
                        {
                            var dto = new ArticuloFraccionadoGuardarDTO
                            {
                                ID_ARTICULO_FRACCIONADO = itemExistente.ID_ARTICULO_FRACCIONADO,
                                ITEMCODE = itemcode,
                                FRACCIONADO = fraccionado,
                                MONTO_MINIMO = montoMinimo,
                                ESTADO = true,
                                USUARIO = usuario
                            };

                            await _puntoVenta.ActualizarArticuloFraccionado(dto);
                            itemExistente.FRACCIONADO = fraccionado;
                            itemExistente.MONTO_MINIMO = montoMinimo;
                            itemExistente.ESTADO = true;
                            resultado.Actualizados++;
                        }
                        else
                        {
                            var dto = new ArticuloFraccionadoGuardarDTO
                            {
                                ITEMCODE = articuloSap.CODIGO ?? "",
                                FRACCIONADO = fraccionado,
                                MONTO_MINIMO = montoMinimo,
                                ESTADO = true,
                                USUARIO = usuario
                            };

                            var nuevoId = await _puntoVenta.InsertarArticuloFraccionado(dto);
                            mapaExistentes[itemcode] = new ArticuloFraccionadoDTO
                            {
                                ID_ARTICULO_FRACCIONADO = nuevoId,
                                ITEMCODE = itemcode,
                                FRACCIONADO = fraccionado,
                                MONTO_MINIMO = montoMinimo,
                                ESTADO = true
                            };
                            resultado.Nuevos++;
                        }

                        resultado.Exitosos++;
                    }
                    catch (Exception ex)
                    {
                        resultado.Errores.Add(new ArticuloFraccionadoImportarErrorDTO
                        {
                            Fila = registro.FILA,
                            Itemcode = itemcode,
                            Fraccionado = fraccionado,
                            MontoMinimo = montoMinimo,
                            Error = $"Error al guardar el registro: {ex.Message}"
                        });
                    }
                }

                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al importar artículos fraccionados." });
            }
        }

        private static byte[] GenerarExcelFraccionados(List<ArticuloFraccionadoDTO> datos)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Artículos Fraccionados");

            string[] headers = { "ID", "ARTÍCULO", "CÓDIGO", "FRACCIONADO", "MONTO MÍNIMO", "ESTADO", "FECHA CREACIÓN" };
            for (int i = 0; i < headers.Length; i++)
                ws.Cell(1, i + 1).Value = headers[i];

            var headerRange = ws.Range("A1:G1");
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;

            int fila = 2;
            foreach (var item in datos)
            {
                ws.Cell(fila, 1).Value = item.ID_ARTICULO_FRACCIONADO;
                ws.Cell(fila, 2).Value = item.ARTICULO ?? "";
                ws.Cell(fila, 3).Value = item.ITEMCODE ?? "";
                ws.Cell(fila, 4).Value = item.FRACCIONADO;
                ws.Cell(fila, 5).Value = item.MONTO_MINIMO;
                ws.Cell(fila, 6).Value = item.ESTADO ? "ACTIVO" : "INACTIVO";
                ws.Cell(fila, 7).Value = item.FECHAHORA_CREACION ?? "";
                fila++;
            }

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static int ObtenerHoraMilitar(string? deliveryTime)
        {
            if (string.IsNullOrWhiteSpace(deliveryTime)) return -1;
            var trimmed = deliveryTime.Trim();

            if (int.TryParse(trimmed, out int codigo) && codigo >= 1 && codigo <= 14)
            {
                return codigo + 6; // "01" -> 7, "06" -> 12, "07" -> 13, "14" -> 20
            }

            var match = System.Text.RegularExpressions.Regex.Match(trimmed, @"(\d{1,2})(?::(\d{2}))?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int h))
            {
                var lower = trimmed.ToLowerInvariant();
                if (lower.Contains("p. m.") || lower.Contains("pm") || lower.Contains("p.m."))
                {
                    if (h < 12) h += 12;
                }
                else if (lower.Contains("a. m.") || lower.Contains("am") || lower.Contains("a.m."))
                {
                    if (h == 12) h = 0;
                }
                return h;
            }

            return -1;
        }

        #region Modificar Condición de Pago

        private string? ObtenerRolCondicionPagoUsuario()
        {
            if (User.Claims.Any(c => c.Type == "pv_action" && c.Value == AccionesPvConstantes.VentaModificarCondPagoCobranza))
            {
                return "COBRANZA";
            }

            if (User.Claims.Any(c => c.Type == "pv_action" && c.Value == AccionesPvConstantes.VentaModificarCondPago))
            {
                return "VENTA";
            }

            return null;
        }

        [RequiereAccionPv(AccionesPvConstantes.VentaModificarCondPago, AccionesPvConstantes.VentaModificarCondPagoCobranza)]
        [HttpGet]
        public async Task<IActionResult> ObtenerDatosModificarCondicionPago(int docEntry, int docEntrySap)
        {
            try
            {
                var rol = ObtenerRolCondicionPagoUsuario();
                if (string.IsNullOrEmpty(rol))
                {
                    return Ok(new { success = false, message = "No tiene permisos para consultar o modificar la condición de pago." });
                }

                if (!await ValidarAccesoVendedor(docEntry, docEntrySap))
                {
                    return Ok(new { success = false, message = "No tiene autorización para consultar o modificar la condición de pago de esta orden de venta." });
                }

                if (docEntrySap <= 0)
                {
                    return Ok(new { success = false, message = "La orden no cuenta con un DocEntry de SAP válido." });
                }

                var ordenSap = await _puntoVenta.ObtenerOrdenCondicionPagoSap(docEntrySap);
                if (ordenSap == null)
                {
                    return Ok(new { success = false, message = $"No se encontró la orden con DocEntry SAP {docEntrySap} en SAP." });
                }

                bool puedeModificar = true;
                string? motivoBloqueo = null;

                if (ordenSap.DocStatus == "C")
                {
                    puedeModificar = false;
                    motivoBloqueo = $"La orden SAP N° {ordenSap.DocNum} se encuentra CERRADA o CANCELADA en SAP.";
                }
                else if (ordenSap.Canceled != "N")
                {
                    puedeModificar = false;
                    motivoBloqueo = $"La orden SAP N° {ordenSap.DocNum} se encuentra CANCELADA en SAP.";
                }
                else
                {
                    bool esEnviadoWms = ordenSap.USophEnwms == "Y" || ordenSap.USophEnwms == "1" || ordenSap.USophEnwms == "S";
                    if (!esEnviadoWms)
                    {
                        puedeModificar = false;
                        motivoBloqueo = $"La orden SAP N° {ordenSap.DocNum} no tiene estado 'ENVIADO WMS' en SAP.";
                    }
                }

                // Obtener lugar de entrega de la orden local
                string lugarEntregaOrden = "";
                if (docEntry > 0)
                {
                    var ventaLocal = await _puntoVenta.VerVenta(docEntry);
                    lugarEntregaOrden = (ventaLocal?.DELIVERY_POINT ?? "").Trim().ToUpperInvariant();
                }

                var todasFormasPago = await _puntoVenta.BuscarFormasPago(null);
                var listaFiltrada = new List<FormaPagoSapDTO>();
                string condActual = (ordenSap.PymntGroup ?? "").ToUpperInvariant();

                if (puedeModificar && !string.IsNullOrEmpty(rol))
                {
                    if (rol == "COBRANZA")
                    {
                        listaFiltrada = (todasFormasPago ?? new List<FormaPagoSapDTO>())
                            .Where(fp => !string.IsNullOrWhiteSpace(fp.NOMBRE) && fp.NOMBRE.Trim() != "*")
                            .OrderBy(fp => fp.NOMBRE)
                            .ToList();
                    }
                    else if (rol == "VENTA")
                    {
                        bool actualEsContraEntrega = condActual.Contains("CONTRA ENTREGA") || condActual.Contains("CONTRAENTREGA");
                        bool actualEsCredito = condActual.Contains("CREDITO") || condActual.Contains("CRÉDITO");
                        bool actualEsContado = !actualEsContraEntrega && condActual.Contains("CONTADO");

                        if (todasFormasPago != null)
                        {
                            foreach (var fp in todasFormasPago)
                            {
                                string nombreFp = (fp.NOMBRE ?? "").Trim().ToUpperInvariant();
                                bool fpEsContraEntrega = nombreFp == "CONTRA ENTREGA *" || nombreFp == "CONTRAENTREGA *" || nombreFp.StartsWith("CONTRA ENTREGA *") || nombreFp.StartsWith("CONTRAENTREGA *");
                                bool fpEsContado = nombreFp == "CONTADO *" || nombreFp.StartsWith("CONTADO *");

                                if (actualEsContraEntrega)
                                {
                                    // Si la orden actual es CONTRA ENTREGA -> solo "CONTADO *"
                                    if (fpEsContado) listaFiltrada.Add(fp);
                                }
                                else if (actualEsContado)
                                {
                                    // Si la orden actual es CONTADO -> solo "CONTRA ENTREGA *"
                                    if (fpEsContraEntrega) listaFiltrada.Add(fp);
                                }
                                else if (actualEsCredito)
                                {
                                    // Si la orden actual contiene CREDITO -> literal solamente "CONTADO *" y "CONTRA ENTREGA *"
                                    if (fpEsContado || fpEsContraEntrega) listaFiltrada.Add(fp);
                                }
                            }
                        }
                    }

                    // Regla Comercial: Si el lugar de entrega es AGENCIA, no se permite ninguna opción CONTRA ENTREGA (salvo autorización de Cobranza)
                    if (rol != "COBRANZA" && lugarEntregaOrden == "AGENCIA")
                    {
                        listaFiltrada = listaFiltrada
                            .Where(fp => {
                                var nom = (fp.NOMBRE ?? "").Trim().ToUpperInvariant();
                                return !nom.Contains("CONTRA ENTREGA") && !nom.Contains("CONTRAENTREGA");
                            })
                            .ToList();
                    }
                }

                var historial = await _puntoVenta.ListarHistorialCondicionPago(docEntry, docEntrySap);

                var resultado = new ModalCondicionPagoDataDTO
                {
                    DocEntry = docEntry,
                    DocEntrySap = docEntrySap,
                    DocNum = ordenSap.DocNum,
                    CardCode = ordenSap.CardCode,
                    CardName = ordenSap.CardName,
                    Ruc = ordenSap.LicTradNum,
                    EstadoSap = ordenSap.EstadoSap,
                    CondicionPagoActualCodigo = ordenSap.GroupNum,
                    CondicionPagoActualNombre = ordenSap.PymntGroup,
                    RolUsuario = rol,
                    PuedeModificar = puedeModificar,
                    MotivoBloqueo = motivoBloqueo,
                    OpcionesPermitidas = listaFiltrada,
                    Historial = historial ?? new List<BE_HistorialCondicionPago>()
                };

                return Ok(new { success = true, data = resultado });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = "Error al obtener datos: " + ex.Message });
            }
        }

        [RequiereAccionPv(AccionesPvConstantes.VentaModificarCondPago, AccionesPvConstantes.VentaModificarCondPagoCobranza)]
        [HttpPost]
        public async Task<IActionResult> ActualizarCondicionPago([FromBody] ActualizarCondicionPagoRequestDTO request)
        {
            if (request == null || request.DocEntrySap <= 0)
            {
                return Ok(new { success = false, message = "Datos de solicitud inválidos." });
            }

            var rol = ObtenerRolCondicionPagoUsuario();
            if (string.IsNullOrEmpty(rol))
            {
                return Ok(new { success = false, message = "No tiene permisos para modificar la condición de pago." });
            }

            if (!await ValidarAccesoVendedor(request.DocEntry, request.DocEntrySap))
            {
                return Ok(new { success = false, message = "No tiene autorización para modificar la condición de pago de esta orden de venta." });
            }

            if (request.NuevoGroupNum <= 0)
            {
                return Ok(new { success = false, message = "Debe seleccionar una condición de pago válida." });
            }

            if (request.NuevoGroupNum == request.ActualGroupNum)
            {
                return Ok(new { success = false, message = "La condición de pago seleccionada es igual a la actual. No hay cambios por realizar." });
            }

            // Revalidación atómica en SAP HANA antes de modificar
            var ordenSap = await _puntoVenta.ObtenerOrdenCondicionPagoSap(request.DocEntrySap);
            if (ordenSap == null)
            {
                return Ok(new { success = false, message = $"No se encontró la orden con DocEntry SAP {request.DocEntrySap} en SAP." });
            }

            if (ordenSap.DocStatus == "C")
            {
                return Ok(new { success = false, message = $"La orden SAP N° {ordenSap.DocNum} se encuentra CERRADA o CANCELADA en SAP. No se puede modificar." });
            }

            if (ordenSap.Canceled != "N")
            {
                return Ok(new { success = false, message = $"La orden SAP N° {ordenSap.DocNum} se encuentra CANCELADA en SAP. No se puede modificar." });
            }

            bool esEnviadoWms = ordenSap.USophEnwms == "Y" || ordenSap.USophEnwms == "1" || ordenSap.USophEnwms == "S";
            if (!esEnviadoWms)
            {
                return Ok(new { success = false, message = $"La orden SAP N° {ordenSap.DocNum} no tiene estado 'ENVIADO WMS' en SAP. No se puede modificar." });
            }

            if (ordenSap.GroupNum == request.NuevoGroupNum)
            {
                return Ok(new { success = false, message = "La orden en SAP ya tiene configurada la condición de pago seleccionada." });
            }

            // Obtener lugar de entrega de la orden local
            string lugarEntregaOrden = "";
            if (request.DocEntry > 0)
            {
                var ventaLocal = await _puntoVenta.VerVenta(request.DocEntry);
                lugarEntregaOrden = (ventaLocal?.DELIVERY_POINT ?? "").Trim().ToUpperInvariant();
            }

            // Obtener nombre de la nueva condición de pago si no viene en el request
            string condicionNuevoNombre = request.CondicionPagoNuevoNombre?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(condicionNuevoNombre))
            {
                var formasPago = await _puntoVenta.BuscarFormasPago(null);
                var fpEncontrada = formasPago?.FirstOrDefault(x => x.CODIGO == request.NuevoGroupNum);
                condicionNuevoNombre = fpEncontrada?.NOMBRE?.Trim() ?? $"GroupNum: {request.NuevoGroupNum}";
            }

            // Regla Comercial: Si el lugar de entrega es AGENCIA, no se permite cambiar a CONTRA ENTREGA (salvo autorización de Cobranza)
            var condNuevoUpper = condicionNuevoNombre.ToUpperInvariant();
            if (rol != "COBRANZA" && lugarEntregaOrden == "AGENCIA" && (condNuevoUpper.Contains("CONTRA ENTREGA") || condNuevoUpper.Contains("CONTRAENTREGA")))
            {
                return Ok(new { success = false, message = "Incompatibilidad comercial: Cuando el Lugar de Entrega es AGENCIA, no se permite cambiar a la condición de pago CONTRA ENTREGA." });
            }

            var usuarioActual = string.IsNullOrWhiteSpace(ObtenerUsuarioActual()) ? "SISTEMA" : ObtenerUsuarioActual().Trim();

            var resultado = await _puntoVenta.ActualizarCondicionPago_ServiceLayer(
                request.DocEntry,
                request.DocEntrySap,
                ordenSap.GroupNum,
                ordenSap.PymntGroup,
                request.NuevoGroupNum,
                condicionNuevoNombre,
                usuarioActual,
                ordenSap.DocNum,
                request.Motivo
            );

            return Ok(resultado);
        }

        #region Scraping y Consulta Oficial DIGEMID

        [HttpGet]
        public async Task<IActionResult> ConsultarDigemid([FromQuery] string ruc)
        {
            var resultado = await _digemidService.ConsultarEstablecimientosPorRucAsync(ruc);
            if (!resultado.Success && !string.IsNullOrWhiteSpace(resultado.Error))
            {
                // Si el RUC es inválido, devolver 400; en otros casos devolver Ok con Success=false para que el frontend maneje la alerta
                if (resultado.Error.Contains("11 dígitos"))
                {
                    return BadRequest(resultado);
                }
            }

            return Ok(resultado);
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerDigemidPorDocEntry([FromQuery] int docEntry)
        {
            if (docEntry <= 0) return BadRequest("El DocEntry es requerido.");
            var resultado = await _puntoVenta.ObtenerImagenDigemidPorDocEntry(docEntry);
            return Ok(resultado);
        }

        [HttpPost]
        public async Task<IActionResult> RegularizarDigemid([FromBody] VentaDigemidRegularizarRequestDTO request)
        {
            if (request == null || request.DOCENTRY <= 0) return BadRequest("Datos de regularización inválidos.");
            request.USUARIO = ObtenerUsuarioActual();
            var resultado = await _puntoVenta.RegularizarImagenDigemid(request);
            if (!resultado.Exito)
            {
                return BadRequest(new { success = false, message = resultado.Mensaje });
            }
            return Ok(new { success = true, message = resultado.Mensaje });
        }

        [HttpGet]
        public IActionResult Ver_ImagenDigemid([FromQuery] string nombreArchivo)
        {
            if (string.IsNullOrWhiteSpace(nombreArchivo)) return BadRequest("El nombre del archivo es requerido.");
            var (bytes, contentType) = _puntoVenta.ObtenerArchivoImagenDigemid(nombreArchivo);
            if (bytes == null || bytes.Length == 0) return NotFound("No se encontró la imagen de la constancia DIGEMID.");
            return File(bytes, contentType ?? "image/png");
        }

        #endregion

        #region Activar / Inactivar Notas de Crédito

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaActivarInactivarNc)]
        [HttpGet]
        public async Task<IActionResult> ObtenerNotasCreditoOrden([FromQuery] int docEntry)
        {
            try
            {
                if (docEntry <= 0)
                    return BadRequest(new { error = "El DocEntry es requerido." });

                if (!await ValidarAccesoVendedor(docEntry))
                    return StatusCode(403, new { error = "No tiene autorización para consultar notas de crédito de esta orden de venta." });

                var datos = await _puntoVenta.ObtenerDatosNotasCreditoOrden(docEntry);
                if (datos.DocStatus == null && datos.OrinRecord == null)
                {
                    return NotFound(new { error = $"No se encontró la orden de venta N° {docEntry}." });
                }

                return Ok(new
                {
                    success = true,
                    docEntry,
                    orinRecord = datos.OrinRecord ?? "",
                    docStatus = datos.DocStatus ?? "",
                    estadoEnvio = datos.EstadoEnvio ?? "",
                    esModificable = datos.EsModificable,
                    items = datos.Items
                });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al obtener notas de crédito de la orden: {ex.Message}" });
            }
        }

        [RequierePermisoModulo("PuntoVenta:Venta")]
        [RequiereAccionPv(AccionesPvConstantes.VentaActivarInactivarNc)]
        [HttpPost]
        public async Task<IActionResult> ActualizarEstadoNotasCredito([FromBody] ActualizarEstadoNcRequestDTO request)
        {
            try
            {
                if (request == null || request.DocEntry <= 0)
                    return BadRequest(new { error = "DocEntry inválido." });

                if (!await ValidarAccesoVendedor(request.DocEntry))
                    return StatusCode(403, new { error = "No tiene autorización para modificar notas de crédito de esta orden de venta." });

                if (request.OrinRecord != null && request.OrinRecord.Length > 254)
                    return BadRequest(new { error = "El formato de notas de crédito excede la longitud permitida (254 caracteres)." });

                // Validación de formato seguro para ORIN_RECORD: ESTADO|DOCENTRY_NC|SALDO|NUMATCARD;
                if (!string.IsNullOrWhiteSpace(request.OrinRecord))
                {
                    var tokens = request.OrinRecord.Split(';', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var token in tokens)
                    {
                        var parts = token.Split('|');
                        if (parts.Length < 4)
                            return BadRequest(new { error = "Formato de notas de crédito inválido." });

                        var estado = parts[0].Trim();
                        if (estado != "0" && estado != "1")
                            return BadRequest(new { error = "Estado de nota de crédito no permitido (debe ser 0 o 1)." });

                        if (!int.TryParse(parts[1].Trim(), out int ncDocEntry) || ncDocEntry <= 0)
                            return BadRequest(new { error = "DocEntry de nota de crédito inválido en el registro." });
                    }
                }

                var ok = await _puntoVenta.ActualizarEstadoNotasCredito(request.DocEntry, request.OrinRecord);
                return Ok(new { success = ok, message = ok ? "Estado de notas de crédito actualizado exitosamente." : "No se encontró el registro para actualizar." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al actualizar estado de notas de crédito: {ex.Message}" });
            }
        }

        #endregion

        #region Merchandising PVD (Almacén Nicolás Arriola)

        [HttpPost]
        public async Task<IActionResult> Buscar_ArticulosMerch([FromBody] MerchBusquedaFiltroDTO? filtro)
        {
            try
            {
                var resultado = await _puntoVenta.BuscarArticulosMerch(filtro?.Filtro);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = $"Error al buscar artículos merchandising: {ex.Message}" });
            }
        }
        #endregion

        #region Productos Ventas Contado

        [RequierePermisoModulo("PuntoVenta:ProductoVentaContado")]
        [HttpPost]
        public async Task<IActionResult> Buscar_ProductosVentaContado([FromBody] ProductoVentaContadoFiltroDTO filtro)
        {
            try
            {
                var lista = await _puntoVenta.BuscarProductosVentaContado(filtro ?? new ProductoVentaContadoFiltroDTO());
                return Ok(lista);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al buscar productos de venta contado." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ProductoVentaContado")]
        [HttpPost]
        public async Task<IActionResult> Obtener_ProductoVentaContado([FromBody] ProductoVentaContadoIdDTO dto)
        {
            try
            {
                if (dto == null || dto.ID_PRODUCTO_VENTA_CONTADO <= 0)
                    return BadRequest(new { error = "ID inválido." });

                var item = await _puntoVenta.ObtenerProductoVentaContado(dto.ID_PRODUCTO_VENTA_CONTADO);
                if (item == null)
                    return NotFound(new { error = "Registro no encontrado." });

                return Ok(item);
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al obtener producto de venta contado." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ProductoVentaContado")]
        [RequiereAccionPv(AccionesPvConstantes.ProductoVentaContadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Insertar_ProductoVentaContado([FromBody] ProductoVentaContadoGuardarDTO dto)
        {
            try
            {
                if (dto == null || string.IsNullOrWhiteSpace(dto.ITEMCODE))
                    return BadRequest(new { error = "Debe seleccionar un artículo SAP válido." });

                var id = await _puntoVenta.InsertarProductoVentaContado(dto);
                return Ok(new { id, mensaje = "Producto agregado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al insertar producto de venta contado." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ProductoVentaContado")]
        [RequiereAccionPv(AccionesPvConstantes.ProductoVentaContadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Actualizar_ProductoVentaContado([FromBody] ProductoVentaContadoGuardarDTO dto)
        {
            try
            {
                if (dto == null || dto.ID_PRODUCTO_VENTA_CONTADO <= 0)
                    return BadRequest(new { error = "Datos inválidos para actualizar." });

                await _puntoVenta.ActualizarProductoVentaContado(dto);
                return Ok(new { mensaje = "Estado actualizado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al actualizar producto de venta contado." });
            }
        }

        [RequierePermisoModulo("PuntoVenta:ProductoVentaContado")]
        [RequiereAccionPv(AccionesPvConstantes.ProductoVentaContadoGestionar)]
        [HttpPost]
        public async Task<IActionResult> Eliminar_ProductoVentaContado([FromBody] ProductoVentaContadoIdDTO dto)
        {
            try
            {
                if (dto == null || dto.ID_PRODUCTO_VENTA_CONTADO <= 0)
                    return BadRequest(new { error = "ID inválido." });

                int usuarioId = 0;
                var claimId = User.Claims.FirstOrDefault(c => c.Type == "sub" || c.Type == "id" || c.Type == "ID")?.Value;
                int.TryParse(claimId, out usuarioId);

                await _puntoVenta.EliminarProductoVentaContado(dto.ID_PRODUCTO_VENTA_CONTADO, usuarioId);
                return Ok(new { mensaje = "Producto inactivado correctamente." });
            }
            catch (Exception ex)
            {
                await _errores.Insertar_Exception(ex);
                return StatusCode(500, new { error = "Error al eliminar producto de venta contado." });
            }
        }

        #endregion

        #endregion
    }
}


