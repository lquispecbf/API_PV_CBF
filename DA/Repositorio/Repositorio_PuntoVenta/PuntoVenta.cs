using BE.PuntoVenta;
using DA.AccesoDatos;
using DA.API;
using DA.API.v2;
using DA.Configuracion;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.IO;
using System.Text.RegularExpressions;

namespace DA.Repositorio.Repositorio_PuntoVenta;

public class PuntoVenta : IPuntoVenta
{
    private readonly IHanaExecutor _hana;
    private readonly ISqlExecutor _sql;
    private readonly ISapServiceClient _sapClient;
    private readonly string _cadenaSQLPOS;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _env;

    public PuntoVenta(
        IHanaExecutor hana, 
        ISqlExecutor sql, 
        IOptions<ConfiguracionConexion> config, 
        ISapServiceClient sapClient,
        IConfiguration configuration,
        IHostEnvironment env)
    {
        _hana = hana;
        _sql = sql;
        _sapClient = sapClient ?? throw new ArgumentNullException(nameof(sapClient));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _env = env ?? throw new ArgumentNullException(nameof(env));
        _cadenaSQLPOS = config.Value.CadenaSQLPOS
            ?? throw new ArgumentNullException(nameof(config.Value.CadenaSQLPOS));
    }
    public async Task<List<ClienteBusquedaSapDTO>> BuscarCliente(string term)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_CLIENTE", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapClienteBusquedaSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(term) ? DBNull.Value : term.Trim()),
            _hana.CreateParameter("p2", "ACTIVO")
        );
    }
    private static ClienteBusquedaSapDTO MapClienteBusquedaSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordRuc = reader.GetOrdinal("RUC");
        int ordEstado = reader.GetOrdinal("ESTADO");
        int ordCondicionPago = reader.GetOrdinal("CONDICION_PAGO");
        int ordLimiteCredito = reader.GetOrdinal("LIMITE_CREDITO");
        int ordSlpCode = reader.GetOrdinal("SLPCODE");
        int ordSlpName = reader.GetOrdinal("SLPNAME");

        return new ClienteBusquedaSapDTO
        {
            CODIGO_CLIENTE = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            CLIENTE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            RUC = reader.IsDBNull(ordRuc) ? null : reader.GetString(ordRuc),
            ESTADO_CLIENTE = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado),
            CONDICION_PAGO = reader.IsDBNull(ordCondicionPago) ? null : reader.GetString(ordCondicionPago),
            LIMITE_CREDITO = reader.IsDBNull(ordLimiteCredito) ? 0 : Convert.ToDecimal(reader.GetValue(ordLimiteCredito)),
            SLPCODE = reader.IsDBNull(ordSlpCode) ? 0 : reader.GetInt32(ordSlpCode),
            SLPNAME = reader.IsDBNull(ordSlpName) ? null : reader.GetString(ordSlpName),
            LISTA_PRECIO = TryGetString(reader, "LISTA_PRECIO"),
            GROUP_CODE = TryGetInt32(reader, "GROUP_CODE")
        };
    }
    public async Task<List<ListaPrecioSapDTO>> BuscarListaPrecios(string? nombreBusqueda)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_LISTA_PRECIOS", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapListaPrecioSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(nombreBusqueda) ? DBNull.Value : nombreBusqueda.Trim()),
            _hana.CreateParameter("p2", "ACTIVO")
        );
    }
    private static ListaPrecioSapDTO MapListaPrecioSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new ListaPrecioSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? 0 : Convert.ToInt32(reader.GetValue(ordCodigo)),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<VendedorSapDTO>> BuscarVendedores(int codigoVendedorSap)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_VENDEDORES", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapVendedorSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoVendedorSap),
            _hana.CreateParameter("p2", "ACTIVO")
        );
    }
    private static VendedorSapDTO MapVendedorSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new VendedorSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? 0 : Convert.ToInt32(reader.GetValue(ordCodigo)),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<AlmacenSapDTO>> BuscarAlmacenes(string? nombreBusqueda)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ALMACENES", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapAlmacenSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(nombreBusqueda) ? DBNull.Value : nombreBusqueda.Trim()),
            _hana.CreateParameter("p2", "ACTIVO")
        );
    }
    private static AlmacenSapDTO MapAlmacenSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new AlmacenSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<StockPorAlmacenDTO>> BuscarStockPorAlmacen(StockPorAlmacenFiltroDTO filtro)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_STOCK_ALMACEN", 3);

        return await _hana.QueryListAsync(
            commandText,
            MapStockPorAlmacen,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(filtro.TEXTO_BUSQUEDA) ? DBNull.Value : filtro.TEXTO_BUSQUEDA.Trim()),
            _hana.CreateParameter("p2", filtro.CODIGO_LISTA_PRECIO),
            _hana.CreateParameter("p3", string.IsNullOrWhiteSpace(filtro.CODIGO_ALMACEN) ? DBNull.Value : filtro.CODIGO_ALMACEN.Trim())
        );
    }
    private static StockPorAlmacenDTO MapStockPorAlmacen(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordDescripcion = reader.GetOrdinal("DESCRIPCION");
        int ordUmd = reader.GetOrdinal("UMD");
        int ordLaboratorio = reader.GetOrdinal("LABORATORIO");
        int ordPrecio = reader.GetOrdinal("PRECIO");
        int ordPrecioCaja = reader.GetOrdinal("PRECIO_CAJA");
        int ordStock = reader.GetOrdinal("STOCK");
        int ordFechaVencimiento = reader.GetOrdinal("FECHA_VENCIMIENTO");
        int ordPrincipioActivo = reader.GetOrdinal("PRINCIPIO_ACTIVO");
        int ordEstadoSku = reader.GetOrdinal("ESTADO_SKU");
        int ordObservacion = reader.GetOrdinal("OBSERVACION");

        return new StockPorAlmacenDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            DESCRIPCION = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
            UMD = reader.IsDBNull(ordUmd) ? null : reader.GetString(ordUmd),
            LABORATORIO = reader.IsDBNull(ordLaboratorio) ? null : reader.GetString(ordLaboratorio),
            PRECIO = reader.IsDBNull(ordPrecio) ? 0 : reader.GetDecimal(ordPrecio),
            PRECIO_CAJA = reader.IsDBNull(ordPrecioCaja) ? 0 : reader.GetDecimal(ordPrecioCaja),
            STOCK = reader.IsDBNull(ordStock) ? 0 : reader.GetDecimal(ordStock),
            FECHA_VENCIMIENTO = reader.IsDBNull(ordFechaVencimiento) ? null : reader.GetValue(ordFechaVencimiento).ToString(),
            PRINCIPIO_ACTIVO = reader.IsDBNull(ordPrincipioActivo) ? null : reader.GetString(ordPrincipioActivo),
            ESTADO_SKU = reader.IsDBNull(ordEstadoSku) ? null : reader.GetString(ordEstadoSku),
            OBSERVACION = reader.IsDBNull(ordObservacion) ? null : reader.GetString(ordObservacion)
        };
    }
    public async Task<List<DireccionClienteSapDTO>> BuscarDireccionesCliente(string codigoCliente)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_DIRECCIONES_CLIENTE", 1);

        return await _hana.QueryListAsync(
            commandText,
            MapDireccionClienteSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoCliente)
        );
    }
    private static DireccionClienteSapDTO MapDireccionClienteSap(DbDataReader reader)
    {
        int ordCliente = reader.GetOrdinal("CODIGO_CLIENTE");
        int ordDireccion = reader.GetOrdinal("CODIGO_DIRECCION");
        int ordTipo = reader.GetOrdinal("TIPO_DIRECCION");
        int ordDir = reader.GetOrdinal("DIRECCION");
        int ordBarrio = reader.GetOrdinal("BARRIO");
        int ordCiudad = reader.GetOrdinal("CIUDAD");
        int ordProvincia = reader.GetOrdinal("PROVINCIA");
        int ordDepartamento = reader.GetOrdinal("DEPARTAMENTO");
        int ordCodigoPostal = reader.GetOrdinal("CODIGO_POSTAL");
        int ordPais = reader.GetOrdinal("PAIS");

        int ordPredeterminada = -1;
        try { ordPredeterminada = reader.GetOrdinal("ES_PREDETERMINADA"); } catch { }

        int ordPrec = -1, ordPsi = -1, ordEstu = -1, ordPsiIv = -1;
        try { ordPrec = reader.GetOrdinal("U_CBF_PREC"); } catch { }
        try { ordPsi = reader.GetOrdinal("U_CBF_PSI"); } catch { }
        try { ordEstu = reader.GetOrdinal("U_CBF_ESTU"); } catch { }
        try { ordPsiIv = reader.GetOrdinal("U_CBF_PSI_IV"); } catch { }
        int ordAlco = -1;
        try { ordAlco = reader.GetOrdinal("U_CBF_ALCO"); } catch { }

        return new DireccionClienteSapDTO
        {
            CODIGO_CLIENTE = reader.IsDBNull(ordCliente) ? null : reader.GetString(ordCliente),
            CODIGO_DIRECCION = reader.IsDBNull(ordDireccion) ? null : reader.GetString(ordDireccion),
            TIPO_DIRECCION = reader.IsDBNull(ordTipo) ? null : reader.GetString(ordTipo),
            DIRECCION = reader.IsDBNull(ordDir) ? null : reader.GetString(ordDir),
            BARRIO = reader.IsDBNull(ordBarrio) ? null : reader.GetString(ordBarrio),
            CIUDAD = reader.IsDBNull(ordCiudad) ? null : reader.GetString(ordCiudad),
            PROVINCIA = reader.IsDBNull(ordProvincia) ? null : reader.GetString(ordProvincia),
            DEPARTAMENTO = reader.IsDBNull(ordDepartamento) ? null : reader.GetString(ordDepartamento),
            CODIGO_POSTAL = reader.IsDBNull(ordCodigoPostal) ? null : reader.GetString(ordCodigoPostal),
            PAIS = reader.IsDBNull(ordPais) ? null : reader.GetString(ordPais),
            ES_PREDETERMINADA = (ordPredeterminada >= 0 && !reader.IsDBNull(ordPredeterminada))
                ? reader.GetString(ordPredeterminada)
                : "N",
            U_CBF_PREC = (ordPrec >= 0 && !reader.IsDBNull(ordPrec)) ? (reader.GetString(ordPrec) ?? "NO") : "NO",
            U_CBF_PSI = (ordPsi >= 0 && !reader.IsDBNull(ordPsi)) ? (reader.GetString(ordPsi) ?? "NO") : "NO",
            U_CBF_ESTU = (ordEstu >= 0 && !reader.IsDBNull(ordEstu)) ? (reader.GetString(ordEstu) ?? "NO") : "NO",
            U_CBF_PSI_IV = (ordPsiIv >= 0 && !reader.IsDBNull(ordPsiIv)) ? (reader.GetString(ordPsiIv) ?? "NO") : "NO",
            U_CBF_ALCO = (ordAlco >= 0 && !reader.IsDBNull(ordAlco)) ? (reader.GetString(ordAlco) ?? "NO") : "NO"
        };
    }
    public async Task<List<TipoEmbalajeSapDTO>> BuscarTiposEmbalaje()
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_TIPO_EMBALAJE", 0);

        return await _hana.QueryListAsync(
            commandText,
            MapTipoEmbalajeSap,
            CommandType.Text
        );
    }
    private static TipoEmbalajeSapDTO MapTipoEmbalajeSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new TipoEmbalajeSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<LugarEntregaSapDTO>> BuscarLugaresEntrega()
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_LUGAR_ENTREGA", 0);

        return await _hana.QueryListAsync(
            commandText,
            MapLugarEntregaSap,
            CommandType.Text
        );
    }
    private static LugarEntregaSapDTO MapLugarEntregaSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new LugarEntregaSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<HoraEntregaSapDTO>> BuscarHorasEntrega()
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_HORAS_ENTREGA", 0);

        return await _hana.QueryListAsync(
            commandText,
            MapHoraEntregaSap,
            CommandType.Text
        );
    }
    private static HoraEntregaSapDTO MapHoraEntregaSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new HoraEntregaSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<ModoEnvioSapDTO>> BuscarModosEnvio()
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_MODOS_ENVIO", 0);

        return await _hana.QueryListAsync(
            commandText,
            MapModoEnvioSap,
            CommandType.Text
        );
    }
    private static ModoEnvioSapDTO MapModoEnvioSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new ModoEnvioSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<FormaPagoSapDTO>> BuscarFormasPago(string? condicionPago)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_FORMAS_PAGO", 1);

        return await _hana.QueryListAsync(
            commandText,
            MapFormaPagoSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(condicionPago) ? DBNull.Value : condicionPago.Trim())
        );
    }
    private static FormaPagoSapDTO MapFormaPagoSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new FormaPagoSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? 0 : (int)reader.GetInt16(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<TipoComprobanteSapDTO>> BuscarTiposComprobante(string? nombreBusqueda)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_TIPOS_COMPROBANTE", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapTipoComprobanteSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(nombreBusqueda) ? DBNull.Value : nombreBusqueda.Trim()),
            _hana.CreateParameter("p2", "ACTIVO")
        );
    }
    private static TipoComprobanteSapDTO MapTipoComprobanteSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordEstado = reader.GetOrdinal("ESTADO");

        return new TipoComprobanteSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            ESTADO = reader.IsDBNull(ordEstado) ? null : reader.GetString(ordEstado)
        };
    }
    public async Task<List<NotaCreditoClienteSapDTO>> BuscarNotasCreditoCliente(string codigoCliente, int? docEntryPv = null, bool validarEnUso = true)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_NOTAS_CREDITO_CLIENTE", 1);

        var lista = await _hana.QueryListAsync(
            commandText,
            MapNotaCreditoClienteSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoCliente)
        );

        // Si docEntryPv > 0 (estamos en "VER" o "REABRIR" de una orden existente),
        // verificar si la orden consultada utilizó alguna NC que ya esté cerrada en SAP (DocStatus = 'C').
        // De ser así, se debe recuperar de SAP y agregarse a la lista para que se muestre en pantalla y cuadre el total.
        if (docEntryPv.HasValue && docEntryPv.Value > 0)
        {
            try
            {
                var ordenActual = await _sql.QuerySingleOrDefaultAsync(
                    @"SELECT ISNULL(ORIN_RECORD, '') AS ORIN_RECORD, 
                             ISNULL(NOTA_CREDITO, '') AS NOTA_CREDITO, 
                             ISNULL(DOCNUM_SAP, '') AS DOCNUM_SAP,
                             ISNULL(CONVERT(VARCHAR(10), DOCDATE, 103), '') AS DOCDATE
                      FROM T_SK_ODOCS WITH (NOLOCK) 
                      WHERE DOCENTRY = @DOCENTRY",
                    reader => new OrdenEstadoNcDTO
                    {
                        OrinRecord = reader.GetString(0),
                        NotaCredito = reader.GetString(1),
                        DocNumSap = reader.GetString(2),
                        DocDate = reader.FieldCount > 3 ? reader.GetString(3) : ""
                    },
                    TipoConexionSql.POS,
                    CommandType.Text,
                    _sql.CreateParameter("@DOCENTRY", docEntryPv.Value)
                );

                if (ordenActual != default && (!string.IsNullOrWhiteSpace(ordenActual.OrinRecord) || !string.IsNullOrWhiteSpace(ordenActual.NotaCredito)))
                {
                    var ncsOrdenActual = ExtraerNotasCreditoDeOrden(ordenActual.OrinRecord, ordenActual.NotaCredito);
                    var ncsFaltantes = ncsOrdenActual.Where(ncReq => 
                        !lista.Any(l => (ncReq.DocEntry > 0 && l.DOCENTRY == ncReq.DocEntry) || 
                                        (ncReq.DocNum > 0 && l.DOCNUM == ncReq.DocNum) ||
                                        (!string.IsNullOrEmpty(ncReq.NumAtCard) && !string.IsNullOrEmpty(l.NUMATCARD) && 
                                         LimpiarPrefijoNumAtCard(l.NUMATCARD).Equals(LimpiarPrefijoNumAtCard(ncReq.NumAtCard), StringComparison.OrdinalIgnoreCase)))
                    ).ToList();

                    if (ncsFaltantes.Count > 0)
                    {
                        foreach (var falta in ncsFaltantes)
                        {
                            try
                            {
                                string sqlHanaNc = string.Format(
                                    @"SELECT T0.""DocEntry"" AS ""DOCENTRY"",
                                             COALESCE(NULLIF(TRIM(T0.""NumAtCard""), ''), TO_VARCHAR(T0.""DocNum"")) AS ""NUMATCARD"",
                                             T0.""DocNum"" AS ""DOCNUM"",
                                             T0.""CardCode"" AS ""CODIGO_CLIENTE"",
                                             TO_VARCHAR(T0.""DocDate"", 'YYYY-MM-DD') AS ""FECHA"",
                                             ROUND(T0.""DocTotal"", 2) AS ""TOTAL"",
                                             T0.""DocCur"" AS ""MONEDA"",
                                             T0.""DocStatus"" AS ""DOCSTATUS""
                                      FROM ""{0}"".""ORIN"" T0
                                      WHERE T0.""DocEntry"" = ? OR T0.""DocNum"" = ?",
                                    _hana.CompanyDB
                                );

                                var ncHana = await _hana.QuerySingleOrDefaultAsync(
                                    sqlHanaNc,
                                    reader => new
                                    {
                                        DocEntry = reader.GetInt32(0),
                                        NumAtCard = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                        DocNum = reader.GetInt32(2),
                                        CardCode = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                                        Fecha = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                                        Total = reader.GetDecimal(5),
                                        Moneda = reader.IsDBNull(6) ? string.Empty : reader.GetString(6),
                                        DocStatus = reader.IsDBNull(7) ? string.Empty : reader.GetString(7)
                                    },
                                    CommandType.Text,
                                    _hana.CreateParameter("p1", falta.DocEntry > 0 ? falta.DocEntry : falta.DocNum),
                                    _hana.CreateParameter("p2", falta.DocNum > 0 ? falta.DocNum : falta.DocEntry)
                                );

                                decimal saldoUsado = falta.Monto > 0 ? falta.Monto : (ncHana?.Total ?? 0);

                                var dtoCerrada = new NotaCreditoClienteSapDTO
                                {
                                    DOCENTRY = ncHana?.DocEntry ?? (falta.DocEntry > 0 ? falta.DocEntry : falta.DocNum),
                                    DOCNUM = ncHana?.DocNum ?? falta.DocNum,
                                    NUMATCARD = !string.IsNullOrEmpty(ncHana?.NumAtCard) ? ncHana.NumAtCard : (!string.IsNullOrEmpty(falta.NumAtCard) ? falta.NumAtCard : $"NC {falta.DocNum}"),
                                    CODIGO_CLIENTE = codigoCliente,
                                    FECHA = ncHana?.Fecha ?? string.Empty,
                                    SALDO = saldoUsado,
                                    TOTAL = ncHana?.Total ?? saldoUsado,
                                    MONEDA = ncHana?.Moneda ?? "SOL",
                                    ES_CERRADA = ncHana?.DocStatus == "C" || true,
                                    EN_USO = true,
                                    DOCENTRY_ORDEN_USO = docEntryPv.Value,
                                    DOCNUM_SAP_ORDEN_USO = !string.IsNullOrWhiteSpace(ordenActual.DocNumSap) ? ordenActual.DocNumSap.Trim() : null,
                                    FECHA_ORDEN_USO = !string.IsNullOrWhiteSpace(ordenActual.DocDate) ? ordenActual.DocDate.Trim() : null,
                                    ES_MISMA_ORDEN = true
                                };

                                lista.Add(dtoCerrada);
                            }
                            catch (Exception exHana)
                            {
                                Console.WriteLine($"[BuscarNotasCreditoCliente] Error al buscar NC cerrada en SAP HANA: {exHana.Message}");
                            }
                        }
                    }
                }
            }
            catch (Exception exCerradas)
            {
                Console.WriteLine($"[BuscarNotasCreditoCliente] Error al recuperar NCs de la orden consultada: {exCerradas.Message}");
            }
        }

        if (lista.Count == 0 || !validarEnUso) return lista;

        try
        {
            var ordenesConNc = await _sql.QueryListAsync(
                "dbo.CBF_SP_PV_OBTENER_NCS_ACTIVAS_CLIENTE",
                reader => (
                    DocEntry: reader.GetInt32(0),
                    OrinRecord: reader.GetString(2),
                    NotaCredito: reader.GetString(3),
                    DocNumSap: reader.FieldCount > 4 && !reader.IsDBNull(4) ? reader.GetString(4) : string.Empty,
                    DocDate: reader.FieldCount > 5 && !reader.IsDBNull(5) ? reader.GetString(5) : string.Empty
                ),
                TipoConexionSql.POS,
                CommandType.StoredProcedure,
                _sql.CreateParameter("@CARDCODE", codigoCliente),
                _sql.CreateParameter("@DOCENTRY_PV", 0) // Validar todas las órdenes activas
            );

            // Fallback resiliente: Si el SP en base de datos aún no ha sido actualizado con la columna DOCDATE,
            // consultar las fechas de las órdenes encontradas directamente de T_SK_ODOCS
            var ordenesSinFecha = ordenesConNc.Where(o => string.IsNullOrWhiteSpace(o.DocDate) && o.DocEntry > 0).Select(o => o.DocEntry).Distinct().ToList();
            var fechasDict = new Dictionary<int, string>();
            if (ordenesSinFecha.Count > 0)
            {
                try
                {
                    var sqlFechas = $"SELECT DOCENTRY, ISNULL(CONVERT(VARCHAR(10), DOCDATE, 103), '') AS DOCDATE FROM T_SK_ODOCS WITH (NOLOCK) WHERE DOCENTRY IN ({string.Join(",", ordenesSinFecha)})";
                    var fechasList = await _sql.QueryListAsync(
                        sqlFechas,
                        r => (DocEntry: r.GetInt32(0), DocDate: r.GetString(1)),
                        TipoConexionSql.POS,
                        CommandType.Text
                    );
                    foreach (var f in fechasList)
                    {
                        fechasDict[f.DocEntry] = f.DocDate;
                    }
                }
                catch (Exception exFmt)
                {
                    Console.WriteLine($"[BuscarNotasCreditoCliente] Error al consultar fechas de órdenes en T_SK_ODOCS: {exFmt.Message}");
                }
            }

            if (ordenesConNc.Count > 0)
            {
                foreach (var orden in ordenesConNc)
                {
                    bool esMismaOrden = docEntryPv.HasValue && docEntryPv.Value > 0 && orden.DocEntry == docEntryPv.Value;
                    string? fechaOrden = !string.IsNullOrWhiteSpace(orden.DocDate)
                        ? orden.DocDate.Trim()
                        : (fechasDict.TryGetValue(orden.DocEntry, out var fd) && !string.IsNullOrWhiteSpace(fd) ? fd.Trim() : null);

                    // 1. Verificación por ORIN_RECORD
                    if (!string.IsNullOrWhiteSpace(orden.OrinRecord))
                    {
                        var partes = orden.OrinRecord.Split(';', StringSplitOptions.RemoveEmptyEntries);
                        foreach (var parte in partes)
                        {
                            var trimmed = parte.Trim();
                            if (string.IsNullOrEmpty(trimmed)) continue;

                            if (trimmed.Contains('|'))
                            {
                                // Nuevo formato: 1|DOCENTRY_NC|SALDO|NUMATCARD
                                var tokens = trimmed.Split('|');
                                if (tokens.Length >= 3)
                                {
                                    var estadoActivo = tokens[0].Trim() == "1";
                                    if (!estadoActivo) continue; // Si fue desactivada (0), no bloquea

                                    int.TryParse(tokens[1].Trim(), out int docEntryNc);
                                    string numAtCardNcOrden = tokens.Length >= 4 ? tokens[3].Trim() : string.Empty;

                                    foreach (var nc in lista)
                                    {
                                        bool coincideDocEntry = docEntryNc > 0 && nc.DOCENTRY == docEntryNc;
                                        bool coincideNumAtCard = !string.IsNullOrEmpty(numAtCardNcOrden) && !string.IsNullOrEmpty(nc.NUMATCARD)
                                            && LimpiarPrefijoNumAtCard(nc.NUMATCARD).Equals(LimpiarPrefijoNumAtCard(numAtCardNcOrden), StringComparison.OrdinalIgnoreCase);

                                        if (coincideDocEntry || coincideNumAtCard)
                                        {
                                            nc.EN_USO = true;
                                            nc.DOCENTRY_ORDEN_USO = orden.DocEntry;
                                            nc.DOCNUM_SAP_ORDEN_USO = !string.IsNullOrWhiteSpace(orden.DocNumSap) ? orden.DocNumSap.Trim() : null;
                                            nc.FECHA_ORDEN_USO = fechaOrden;
                                            if (esMismaOrden) nc.ES_MISMA_ORDEN = true;
                                        }
                                    }
                                }
                            }
                            else
                            {
                                // Formato anterior: DOCNUM.SALDO
                                var firstDot = trimmed.IndexOf('.');
                                if (firstDot > 0 && firstDot < trimmed.Length - 1)
                                {
                                    var docNumStr = trimmed.Substring(0, firstDot);

                                    if (int.TryParse(docNumStr.Trim(), out int docNumNc))
                                    {
                                        foreach (var nc in lista)
                                        {
                                            if (nc.DOCNUM == docNumNc)
                                            {
                                                nc.EN_USO = true;
                                                nc.DOCENTRY_ORDEN_USO = orden.DocEntry;
                                                nc.DOCNUM_SAP_ORDEN_USO = !string.IsNullOrWhiteSpace(orden.DocNumSap) ? orden.DocNumSap.Trim() : null;
                                                nc.FECHA_ORDEN_USO = fechaOrden;
                                                if (esMismaOrden) nc.ES_MISMA_ORDEN = true;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    // 2. Verificación complementaria por NOTA_CREDITO (solo para órdenes legadas que NO tengan ORIN_RECORD)
                    else if (!string.IsNullOrWhiteSpace(orden.NotaCredito))
                    {
                        var ncsTexto = orden.NotaCredito.Split('|', StringSplitOptions.RemoveEmptyEntries);
                        foreach (var ncTexto in ncsTexto)
                        {
                            var limpio = ncTexto.Trim();
                            if (string.IsNullOrEmpty(limpio)) continue;

                            var numAtCardOrden = limpio.Split(';')[0].Trim();

                            foreach (var nc in lista)
                            {
                                var numAtCardNc = LimpiarPrefijoNumAtCard(nc.NUMATCARD);
                                if (!string.IsNullOrEmpty(numAtCardNc) && string.Equals(numAtCardNc, LimpiarPrefijoNumAtCard(numAtCardOrden), StringComparison.OrdinalIgnoreCase))
                                {
                                    nc.EN_USO = true;
                                    nc.DOCENTRY_ORDEN_USO = orden.DocEntry;
                                    nc.DOCNUM_SAP_ORDEN_USO = !string.IsNullOrWhiteSpace(orden.DocNumSap) ? orden.DocNumSap.Trim() : null;
                                    nc.FECHA_ORDEN_USO = fechaOrden;
                                    if (esMismaOrden) nc.ES_MISMA_ORDEN = true;
                                }
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BuscarNotasCreditoCliente] Error al verificar NC en uso en T_SK_ODOCS: {ex.Message}");
        }

        return lista;
    }

    private static List<(int DocEntry, int DocNum, string NumAtCard, decimal Monto)> ExtraerNotasCreditoDeOrden(string? orinRecord, string? notaCredito)
    {
        var result = new List<(int DocEntry, int DocNum, string NumAtCard, decimal Monto)>();

        if (!string.IsNullOrWhiteSpace(orinRecord))
        {
            var partes = orinRecord.Split(';', StringSplitOptions.RemoveEmptyEntries);
            foreach (var parte in partes)
            {
                var trimmed = parte.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed.Contains('|'))
                {
                    // 1|DOCENTRY|SALDO|NUMATCARD
                    var tokens = trimmed.Split('|');
                    if (tokens.Length >= 3)
                    {
                        int.TryParse(tokens[1].Trim(), out int de);
                        var saldoStr = tokens[2].Trim().Replace(',', '.');
                        decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal monto);
                        string numAtCard = tokens.Length >= 4 ? tokens[3].Trim() : string.Empty;
                        result.Add((de, 0, numAtCard, monto));
                    }
                }
                else
                {
                    // DOCNUM.SALDO
                    var firstDot = trimmed.IndexOf('.');
                    if (firstDot > 0 && firstDot < trimmed.Length - 1)
                    {
                        int.TryParse(trimmed.Substring(0, firstDot).Trim(), out int dn);
                        var saldoStr = trimmed.Substring(firstDot + 1).Trim().Replace(',', '.');
                        decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal monto);
                        result.Add((0, dn, string.Empty, monto));
                    }
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(notaCredito))
        {
            var partes = notaCredito.Split('|', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in partes)
            {
                var trimmed = p.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                var tokens = trimmed.Split(';');
                var numAtCard = tokens[0].Trim();
                decimal monto = 0;
                if (tokens.Length > 1)
                {
                    decimal.TryParse(tokens[1].Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out monto);
                }
                result.Add((0, 0, numAtCard, monto));
            }
        }

        return result;
    }

    private static NotaCreditoClienteSapDTO MapNotaCreditoClienteSap(DbDataReader reader)
    {
        int ordDocEntry = reader.GetOrdinal("DOCENTRY");
        int ordNumAtCard = reader.GetOrdinal("NUMATCARD");
        int ordDocNum = reader.GetOrdinal("DOCNUM");
        int ordCodigoCliente = reader.GetOrdinal("CODIGO_CLIENTE");
        int ordFecha = reader.GetOrdinal("FECHA");
        int ordSaldo = reader.GetOrdinal("SALDO");
        int ordTotal = reader.GetOrdinal("TOTAL");
        int ordMoneda = reader.GetOrdinal("MONEDA");

        return new NotaCreditoClienteSapDTO
        {
            DOCENTRY = reader.IsDBNull(ordDocEntry) ? 0 : Convert.ToInt32(reader[ordDocEntry]),
            NUMATCARD = reader.IsDBNull(ordNumAtCard) ? null : Convert.ToString(reader[ordNumAtCard]),
            DOCNUM = reader.IsDBNull(ordDocNum) ? 0 : Convert.ToInt32(reader[ordDocNum]),
            CODIGO_CLIENTE = reader.IsDBNull(ordCodigoCliente) ? null : Convert.ToString(reader[ordCodigoCliente]),
            FECHA = reader.IsDBNull(ordFecha) ? null : Convert.ToString(reader[ordFecha]),
            SALDO = reader.IsDBNull(ordSaldo) ? 0 : Convert.ToDecimal(reader[ordSaldo]),
            TOTAL = reader.IsDBNull(ordTotal) ? 0 : Convert.ToDecimal(reader[ordTotal]),
            MONEDA = reader.IsDBNull(ordMoneda) ? null : Convert.ToString(reader[ordMoneda])
        };
    }
    public async Task<List<ClienteDesgloseCreditoSapDTO>> BuscarDesgloseCreditoCliente(string codigoCliente, int? docEntrySap = null)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_DESGLOSE_CREDITO_CLIENTE", 1);

        var lista = await _hana.QueryListAsync(
            commandText,
            MapClienteDesgloseCreditoSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoCliente)
        );

        if (lista.Count > 0)
        {
            var item = lista[0];
            decimal montoRetenido = 0;

            if (docEntrySap.HasValue && docEntrySap.Value > 0)
            {
                try
                {
                    const string sqlCheckOrdr = @"
                        SELECT IFNULL(""DocTotal"", 0) AS ""DocTotal""
                        FROM ORDR 
                        WHERE ""DocEntry"" = :pDocEntrySap 
                          AND ""DocStatus"" = 'O' 
                          AND IFNULL(""CANCELED"", 'N') = 'N'";

                    var montos = await _hana.QueryListAsync<decimal>(
                        sqlCheckOrdr,
                        r => r.IsDBNull(0) ? 0 : Convert.ToDecimal(r.GetValue(0)),
                        CommandType.Text,
                        _hana.CreateParameter("pDocEntrySap", docEntrySap.Value)
                    );

                    if (montos.Count > 0 && montos[0] > 0)
                    {
                        montoRetenido = montos[0];
                    }
                }
                catch
                {
                    montoRetenido = 0;
                }
            }

            item.MONTO_ORDEN_RETENIDA_SAP = montoRetenido;
            item.DISPONIBLE_EFECTIVO = item.DISPONIBLE + montoRetenido;
        }

        return lista;
    }
    private static ClienteDesgloseCreditoSapDTO MapClienteDesgloseCreditoSap(DbDataReader reader)
    {
        int ordLimite = reader.GetOrdinal("LIMITE");
        int ordBalance = reader.GetOrdinal("BALANCE");
        int ordSaldoOrdenes = reader.GetOrdinal("SALDO_ORDENES");
        int ordSaldoNotasDebito = reader.GetOrdinal("SALDO_NOTAS_DEBITO");
        int ordDisponible = reader.GetOrdinal("DISPONIBLE");

        var disp = reader.IsDBNull(ordDisponible) ? 0 : Convert.ToDecimal(reader[ordDisponible]);

        return new ClienteDesgloseCreditoSapDTO
        {
            LIMITE = reader.IsDBNull(ordLimite) ? 0 : Convert.ToDecimal(reader[ordLimite]),
            BALANCE = reader.IsDBNull(ordBalance) ? 0 : Convert.ToDecimal(reader[ordBalance]),
            SALDO_ORDENES = reader.IsDBNull(ordSaldoOrdenes) ? 0 : Convert.ToDecimal(reader[ordSaldoOrdenes]),
            SALDO_NOTAS_DEBITO = reader.IsDBNull(ordSaldoNotasDebito) ? 0 : Convert.ToDecimal(reader[ordSaldoNotasDebito]),
            DISPONIBLE = disp,
            MONTO_ORDEN_RETENIDA_SAP = 0,
            DISPONIBLE_EFECTIVO = disp
        };
    }

    public async Task<bool> EsFormaPagoCredito(string? payForm)
    {
        if (string.IsNullOrWhiteSpace(payForm)) return false;

        // Si viene como código numérico (GroupNum de SAP OCTG)
        if (int.TryParse(payForm.Trim(), out int groupNum))
        {
            try
            {
                var formas = await BuscarFormasPago(null);
                var match = formas.FirstOrDefault(f => f.CODIGO == groupNum);
                if (match != null)
                {
                    var nombre = (match.NOMBRE ?? "").ToUpperInvariant();
                    return (nombre.Contains("CREDITO") || nombre.Contains("CRÉDITO"))
                        && !nombre.Contains("CONTRA ENTREGA")
                        && !nombre.Contains("CONTRAENTREGA")
                        && !nombre.Contains("CONTADO");
                }
            }
            catch
            {
                // Fallback si falla la consulta
            }
        }

        // Si viene como texto descriptivo
        var nombreTexto = payForm.Trim().ToUpperInvariant();
        return (nombreTexto.Contains("CREDITO") || nombreTexto.Contains("CRÉDITO"))
            && !nombreTexto.Contains("CONTRA ENTREGA")
            && !nombreTexto.Contains("CONTRAENTREGA")
            && !nombreTexto.Contains("CONTADO");
    }

    public async Task<(bool Valido, decimal Disponible, string? Mensaje)> ValidarLimiteCredito(string cardCode, string? payForm, decimal montoNeto, int? docEntrySap = null)
    {
        if (string.IsNullOrWhiteSpace(cardCode))
            return (true, 0, null);

        bool esCredito = await EsFormaPagoCredito(payForm);
        if (!esCredito)
            return (true, 0, null);

        var desglose = await BuscarDesgloseCreditoCliente(cardCode, docEntrySap);
        if (desglose == null || desglose.Count == 0)
            return (true, 0, null);

        var credito = desglose[0];
        decimal disponible = credito.DISPONIBLE_EFECTIVO;

        if (montoNeto > disponible)
        {
            return (
                false,
                disponible,
                $"El total de la orden a crédito (S/ {montoNeto:N2}) supera la línea de crédito disponible en SAP (S/ {disponible:N2})."
            );
        }

        return (true, disponible, null);
    }

    public async Task<(bool Valido, string? Mensaje)> ValidarLoteUnicoPzaHabilitada(VentaGuardarRequestDTO request)
    {
        if (request == null || request.DETALLE == null || request.DETALLE.Count == 0)
            return (true, null);

        var lineasMultiLote = request.DETALLE
            .Where(d => !d.ES_MERCH && !string.IsNullOrWhiteSpace(d.ITEMCODE) && d.LOTES != null && d.LOTES.Count > 1)
            .Where(d => d.LOTES
                .Select(l => (!string.IsNullOrWhiteSpace(l.SYSNUMBER) ? l.SYSNUMBER : (l.DISTNUMBER ?? "")).Trim())
                .Where(k => !string.IsNullOrEmpty(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() > 1)
            .ToList();

        if (lineasMultiLote.Count == 0)
            return (true, null);

        var codigos = lineasMultiLote
            .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        var fraccionados = await ValidarArticulosFraccionadosBatch(codigos);
        var setFraccionados = new HashSet<string>(
            (fraccionados ?? new List<ArticuloFraccionadoDTO>())
                .Where(f => !string.IsNullOrWhiteSpace(f.ITEMCODE) && f.ESTADO)
                .Select(f => f.ITEMCODE!.Trim().ToUpperInvariant()),
            StringComparer.OrdinalIgnoreCase);

        var articulosNoPermitidos = lineasMultiLote
            .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
            .Where(code => setFraccionados.Contains(code))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (articulosNoPermitidos.Count > 0)
        {
            return (false, $"Los siguientes artículos están configurados como fraccionados (PZA habilitada) y no permiten asignar múltiples lotes (deben asignarse de un solo lote): {string.Join(", ", articulosNoPermitidos)}.");
        }

        return (true, null);
    }

    public async Task<(bool Valido, string? Mensaje)> ValidarDireccionFacturaControlados(VentaGuardarRequestDTO request)
    {
        if (request == null || request.DETALLE == null || request.DETALLE.Count == 0 || string.IsNullOrWhiteSpace(request.CARDCODE))
            return (true, null);

        var itemCodes = request.DETALLE
            .Where(d => !d.ES_MERCH && !string.IsNullOrWhiteSpace(d.ITEMCODE) && d.QUANTITY > 0)
            .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        if (itemCodes.Count == 0)
            return (true, null);

        var tiposControlados = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in itemCodes.Chunk(200))
        {
            var placeholders = string.Join(",", chunk.Select((_, idx) => $"?"));
            var sqlOitm = $@"SELECT ""ItemCode"", IFNULL(""U_SYP_TCONTROLADO"", '01') AS ""TIPO_CONTROLADO"" FROM ""{_hana.CompanyDB}"".""OITM"" WHERE ""ItemCode"" IN ({placeholders})";
            var parameters = chunk.Select((code, idx) => _hana.CreateParameter($"p{idx}", code)).ToArray();

            var rows = await _hana.QueryListAsync(
                sqlOitm,
                r => (ItemCode: r.IsDBNull(0) ? "" : r.GetString(0), Tipo: r.IsDBNull(1) ? "01" : r.GetString(1)),
                CommandType.Text,
                parameters
            );

            foreach (var row in rows)
            {
                if (!string.IsNullOrWhiteSpace(row.ItemCode))
                    tiposControlados[row.ItemCode.Trim().ToUpperInvariant()] = (row.Tipo ?? "01").Trim();
            }
        }

        var tiposPresentes = tiposControlados.Values
            .Where(t => !string.IsNullOrWhiteSpace(t) && t != "01" && t != "1")
            .Distinct()
            .ToList();

        if (tiposPresentes.Count == 0)
            return (true, null);

        var direcciones = await BuscarDireccionesCliente(request.CARDCODE.Trim());
        if (direcciones == null || direcciones.Count == 0)
            return (true, null);

        var dirEnvio = direcciones.FirstOrDefault(d =>
            string.Equals(d.TIPO_DIRECCION?.Trim(), "S", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.CODIGO_DIRECCION?.Trim(), request.DELIVERY_PLACE?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (dirEnvio == null)
            return (false, "La dirección de envío seleccionada no está autorizada para comercializar los artículos controlados del detalle.");

        foreach (var tipo in tiposPresentes)
        {
            bool autorizado = tipo switch
            {
                "02" or "2" => IsAutorizado(dirEnvio.U_CBF_PREC),
                "03" or "3" => IsAutorizado(dirEnvio.U_CBF_PSI),
                "04" or "4" => IsAutorizado(dirEnvio.U_CBF_ESTU),
                "05" or "5" => IsAutorizado(dirEnvio.U_CBF_PSI_IV),
                "06" or "6" => IsAutorizado(dirEnvio.U_CBF_ALCO),
                _ => false
            };

            if (!autorizado)
                return (false, "La dirección de envío seleccionada no está autorizada para comercializar los artículos controlados del detalle.");
        }

        var dirFactura = direcciones.FirstOrDefault(d =>
            string.Equals(d.TIPO_DIRECCION?.Trim(), "B", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.CODIGO_DIRECCION?.Trim(), request.INVOICE_PLACE?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (dirFactura == null)
            return (false, "La dirección de factura seleccionada no está autorizada para comercializar los artículos controlados del detalle.");

        if (string.Equals(dirFactura.ES_PREDETERMINADA?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
            return (true, null);

        foreach (var tipo in tiposPresentes)
        {
            bool autorizadoFactura = tipo switch
            {
                "02" or "2" => IsAutorizado(dirFactura.U_CBF_PREC),
                "03" or "3" => IsAutorizado(dirFactura.U_CBF_PSI),
                "04" or "4" => IsAutorizado(dirFactura.U_CBF_ESTU),
                "05" or "5" => IsAutorizado(dirFactura.U_CBF_PSI_IV),
                "06" or "6" => IsAutorizado(dirFactura.U_CBF_ALCO),
                _ => false
            };

            if (!autorizadoFactura)
                return (false, "La dirección de factura seleccionada no está autorizada para comercializar los artículos controlados del detalle.");
        }

        return (true, null);

        static bool IsAutorizado(string? val)
        {
            var v = (val ?? "").Trim().ToUpperInvariant();
            return v == "SI" || v == "Y" || v == "1";
        }
    }

    public async Task<(bool Valido, string? Mensaje)> ValidarPreciosYPromociones(VentaGuardarRequestDTO request)
    {
        if (request == null || request.DETALLE == null || request.DETALLE.Count == 0)
            return (true, null);

        var lineasAValidar = request.DETALLE
            .Where(d => !d.ES_MERCH && !string.IsNullOrWhiteSpace(d.ITEMCODE) && d.QUANTITY > 0)
            .ToList();

        if (lineasAValidar.Count == 0)
            return (true, null);

        int codigoListaPrecio = 0;
        if (!string.IsNullOrWhiteSpace(request.PRICE_LIST) && int.TryParse(request.PRICE_LIST.Trim(), out int lp))
        {
            codigoListaPrecio = lp;
        }
        else
        {
            var firstPl = request.DETALLE.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d.PRICE_LIST) && int.TryParse(d.PRICE_LIST.Trim(), out _));
            if (firstPl != null && int.TryParse(firstPl.PRICE_LIST!.Trim(), out lp))
            {
                codigoListaPrecio = lp;
            }
        }

        if (codigoListaPrecio <= 0)
            return (true, null);

        string codigoAlmacen = string.IsNullOrWhiteSpace(request.WHSCODE) ? "01" : request.WHSCODE.Trim();
        string codigoCliente = string.IsNullOrWhiteSpace(request.CARDCODE) ? "" : request.CARDCODE.Trim();

        var itemsRequest = lineasAValidar.Select(d => new ArticuloDetalleVentaItemRequestDTO
        {
            CodigoArticulo = d.ITEMCODE!.Trim().ToUpperInvariant(),
            CodigoUmd = d.UOMENTRY
        }).ToList();

        var catalogo = await BuscarDetalleArticulosVentaBatch(itemsRequest, codigoListaPrecio, codigoAlmacen, codigoCliente);

        var errores = new List<string>();

        foreach (var d in lineasAValidar)
        {
            string cod = d.ITEMCODE!.Trim().ToUpperInvariant();
            if (!catalogo.TryGetValue(cod, out var artDetalle) || artDetalle?.ARTICULO == null)
            {
                errores.Add($"El artículo '{d.ITEMNAME ?? cod}' no existe en la lista de precios seleccionada en SAP.");
                continue;
            }

            decimal precioBase = artDetalle.ARTICULO.PRECIO;
            var umds = artDetalle.UMDS ?? new List<UnidadMedidaArticuloSapDTO>();
            var umd = umds.FirstOrDefault(u => u.CODIGO_UMD == d.UOMENTRY)
                   ?? umds.FirstOrDefault(u => string.Equals(u.CODIGO, d.UMD_NOMBRE, StringComparison.OrdinalIgnoreCase))
                   ?? umds.FirstOrDefault();

            decimal factor = (umd != null && umd.FACTOR > 0) ? umd.FACTOR : 1m;
            decimal precioNormal = precioBase * factor;

            decimal precioEsperado = precioNormal;
            decimal descuentoEsperado = 0;
            string regaloEsperado = "NO";
            decimal cantidad = d.QUANTITY;

            var promos = artDetalle.PROMOS ?? new List<PromoArticuloSapDTO>();

            // Filtrar estrictamente por la Unidad de Medida (UMD) de la línea que se está vendiendo.
            // Si la promoción configurada no coincide con la UMD seleccionada en la venta,
            // la promoción NO aplica para esta línea y se debe considerar el precio de lista regular sin descuento.
            string umdLinea = (d.UMD_NOMBRE ?? umd?.NOMBRE ?? umd?.CODIGO ?? "").Trim();
            var promosUmd = promos.Where(p =>
            {
                if (string.IsNullOrWhiteSpace(p.PROMO_TYPE)) return false;
                if (string.IsNullOrWhiteSpace(p.UMD)) return true;
                var pUmd = p.UMD.Trim();
                return string.Equals(pUmd, umdLinea, StringComparison.OrdinalIgnoreCase)
                    || (umd != null && (string.Equals(pUmd, (umd.CODIGO ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
                                     || string.Equals(pUmd, (umd.NOMBRE ?? "").Trim(), StringComparison.OrdinalIgnoreCase)));
            }).ToList();

            var lineaBase = promosUmd.FirstOrDefault();

            if (lineaBase != null)
            {
                switch (lineaBase.PROMO_TYPE)
                {
                    case "P":
                        var promoP = promosUmd.FirstOrDefault(p => p.PROMO_TYPE == "P" && p.CANTIDAD == 0 && p.PRECIO > 0 && p.DESCUENTO == 0);
                        if (promoP != null)
                        {
                            precioEsperado = promoP.PRECIO;
                        }
                        break;
                    case "Q":
                        var promoQ = promosUmd
                            .Where(p => p.PROMO_TYPE == "Q" && p.CANTIDAD > 0 && p.PRECIO > 0 && p.DESCUENTO == 0 && cantidad >= p.CANTIDAD)
                            .OrderByDescending(p => p.CANTIDAD)
                            .FirstOrDefault();
                        if (promoQ != null)
                        {
                            precioEsperado = promoQ.PRECIO;
                        }
                        break;
                    case "D":
                        var promoD = promosUmd
                            .Where(p => p.PROMO_TYPE == "D" && p.PRECIO == 0 && p.DESCUENTO > 0 && cantidad >= p.CANTIDAD)
                            .OrderByDescending(p => p.CANTIDAD)
                            .FirstOrDefault();
                        if (promoD != null)
                        {
                            descuentoEsperado = promoD.DESCUENTO;
                        }
                        break;
                    case "R":
                        var promoR = promosUmd
                            .Where(p => p.PROMO_TYPE == "R" && p.PRECIO == 0 && p.DESCUENTO == 0 && cantidad >= p.CANTIDAD)
                            .OrderByDescending(p => p.CANTIDAD)
                            .FirstOrDefault();
                        if (promoR != null)
                        {
                            regaloEsperado = "SI";
                        }
                        break;
                }
            }

            decimal precioUnitarioBaseEsperado = factor > 0 ? (precioEsperado / factor) : precioEsperado;

            bool precioValido = (Math.Abs(d.PRICE - precioUnitarioBaseEsperado) <= 0.05m)
                             || (d.PRICE_UOM > 0 && Math.Abs(d.PRICE_UOM - precioEsperado) <= 0.05m)
                             || (precioEsperado == 0 && d.PRICE == 0);

            if (!precioValido)
            {
                errores.Add($"Precio no válido para '{d.ITEMNAME ?? cod}' (Enviado: S/ {d.PRICE:N2}, Oficial SAP: S/ {precioUnitarioBaseEsperado:N2}).");
            }

            if (Math.Abs(d.DSCT_PERCENT - descuentoEsperado) > 0.05m)
            {
                errores.Add($"Descuento no autorizado para '{d.ITEMNAME ?? cod}' (Enviado: {d.DSCT_PERCENT:N2}%, Oficial SAP: {descuentoEsperado:N2}%).");
            }

            if (regaloEsperado == "NO" && string.Equals(d.WMS_GIF, "SI", StringComparison.OrdinalIgnoreCase))
            {
                errores.Add($"La bonificación/regalo para '{d.ITEMNAME ?? cod}' no cumple con las cantidades mínimas requeridas por la promoción en SAP.");
            }
        }

        if (errores.Count > 0)
        {
            return (false, string.Join(" | ", errores));
        }

        return (true, null);
    }

    public async Task<(bool Valido, string? Mensaje)> ValidarNotasCreditoDisponibles(VentaGuardarRequestDTO request)
    {
        if (request == null) return (true, null);

        // Si no tiene notas de crédito seleccionadas, la validación pasa directamente
        bool tieneOrin = !string.IsNullOrWhiteSpace(request.ORIN_RECORD);
        bool tieneNc = !string.IsNullOrWhiteSpace(request.NOTA_CREDITO);
        bool tieneListaNc = request.NOTAS_CREDITO != null && request.NOTAS_CREDITO.Count > 0;

        if (!tieneOrin && !tieneNc && !tieneListaNc)
        {
            return (true, null);
        }

        // 1. Extraer los datos de las notas de crédito seleccionadas en el request
        var ncsRequest = new List<(int DocEntry, string NumAtCard, decimal Saldo)>();

        if (tieneOrin)
        {
            var partes = request.ORIN_RECORD!.Split(';', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in partes)
            {
                var trimmed = p.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed.Contains('|'))
                {
                    // Formato: 1|DOCENTRY|SALDO|NUMATCARD
                    var cols = trimmed.Split('|');
                    if (cols.Length >= 3 && cols[0].Trim() == "1")
                    {
                        int.TryParse(cols[1].Trim(), out int de);
                        var saldoStr = cols[2].Trim().Replace(',', '.');
                        decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal s);
                        string numAtCard = cols.Length >= 4 ? cols[3].Trim() : string.Empty;
                        ncsRequest.Add((de, numAtCard, s));
                    }
                }
                else
                {
                    // Formato anterior: DOCNUM.SALDO
                    var firstDot = trimmed.IndexOf('.');
                    if (firstDot > 0)
                    {
                        int.TryParse(trimmed.Substring(0, firstDot), out int dn);
                        var saldoStr = trimmed.Substring(firstDot + 1).Trim().Replace(',', '.');
                        decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal s);
                        ncsRequest.Add((dn, string.Empty, s));
                    }
                }
            }
        }

        if (tieneNc)
        {
            var partesNc = request.NOTA_CREDITO!.Split('|', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in partesNc)
            {
                var trimmed = p.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    // Si viene NUMATCARD;MONTO_C, aislar NUMATCARD
                    var numAtCardOnly = trimmed.Split(';')[0].Trim();
                    if (!ncsRequest.Any(x => LimpiarPrefijoNumAtCard(x.NumAtCard).Equals(LimpiarPrefijoNumAtCard(numAtCardOnly), StringComparison.OrdinalIgnoreCase)))
                    {
                        ncsRequest.Add((0, numAtCardOnly, 0));
                    }
                }
            }
        }

        if (tieneListaNc)
        {
            foreach (var de in request.NOTAS_CREDITO!)
            {
                if (de > 0 && !ncsRequest.Any(x => x.DocEntry == de))
                {
                    ncsRequest.Add((de, string.Empty, 0));
                }
            }
        }

        if (ncsRequest.Count == 0)
        {
            return (true, null);
        }

        // 2. Validar contra T_SK_ODOCS (otras órdenes activas en Punto de Venta)
        try
        {
            var ordenesActivas = await _sql.QueryListAsync(
                "dbo.CBF_SP_PV_OBTENER_NCS_ACTIVAS_CLIENTE",
                reader => (
                    DocEntry: reader.GetInt32(0),
                    CardCode: reader.GetString(1),
                    OrinRecord: reader.GetString(2),
                    NotaCredito: reader.GetString(3)
                ),
                TipoConexionSql.POS,
                CommandType.StoredProcedure,
                _sql.CreateParameter("@CARDCODE", (object?)request.CARDCODE ?? string.Empty),
                _sql.CreateParameter("@DOCENTRY_PV", request.DOCENTRY)
            );

            foreach (var orden in ordenesActivas)
            {
                // Revisar ORIN_RECORD de la orden existente
                if (!string.IsNullOrWhiteSpace(orden.OrinRecord))
                {
                    var partes = orden.OrinRecord.Split(';', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var parte in partes)
                    {
                        var trimmed = parte.Trim();
                        if (trimmed.Contains('|'))
                        {
                            var tokens = trimmed.Split('|');
                            if (tokens.Length >= 3 && tokens[0].Trim() == "1")
                            {
                                int.TryParse(tokens[1].Trim(), out int deOrden);
                                var saldoStr = tokens[2].Trim().Replace(',', '.');
                                decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal sOrden);
                                string numAtCardOrden = tokens.Length >= 4 ? tokens[3].Trim() : string.Empty;

                                foreach (var reqNc in ncsRequest)
                                {
                                    bool coincideDocEntry = reqNc.DocEntry > 0 && reqNc.DocEntry == deOrden;
                                    bool coincideNumAtCard = !string.IsNullOrEmpty(reqNc.NumAtCard) && !string.IsNullOrEmpty(numAtCardOrden)
                                        && LimpiarPrefijoNumAtCard(reqNc.NumAtCard).Equals(LimpiarPrefijoNumAtCard(numAtCardOrden), StringComparison.OrdinalIgnoreCase);

                                    if (coincideDocEntry || coincideNumAtCard)
                                    {
                                        string identificador = !string.IsNullOrEmpty(reqNc.NumAtCard) ? reqNc.NumAtCard : (deOrden > 0 ? $"DocEntry {deOrden}" : "seleccionada");
                                        return (false, $"La nota de crédito \"{identificador}\" ya está siendo utilizada en la orden N° {orden.DocEntry}. No se puede guardar la venta.");
                                    }
                                }
                            }
                        }
                        else
                        {
                            // Formato anterior: DOCNUM.SALDO
                            var firstDot = trimmed.IndexOf('.');
                            if (firstDot > 0 && firstDot < trimmed.Length - 1)
                            {
                                int.TryParse(trimmed.Substring(0, firstDot).Trim(), out int dnOrden);
                                foreach (var reqNc in ncsRequest)
                                {
                                    if (reqNc.DocEntry > 0 && reqNc.DocEntry == dnOrden)
                                    {
                                        string identificador = !string.IsNullOrEmpty(reqNc.NumAtCard) ? reqNc.NumAtCard : $"NC {dnOrden}";
                                        return (false, $"La nota de crédito \"{identificador}\" ya está siendo utilizada en la orden N° {orden.DocEntry}. No se puede guardar la venta.");
                                    }
                                }
                            }
                        }
                    }
                }

                // Revisar NOTA_CREDITO de la orden existente (solo si no tiene ORIN_RECORD)
                else if (!string.IsNullOrWhiteSpace(orden.NotaCredito))
                {
                    var ncsTexto = orden.NotaCredito.Split('|', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var ncTexto in ncsTexto)
                    {
                        var item = ncTexto.Trim();
                        if (string.IsNullOrEmpty(item)) continue;
                        var numAtCardOnly = item.Split(';')[0].Trim();
                        var limpio = LimpiarPrefijoNumAtCard(numAtCardOnly);
                        if (string.IsNullOrEmpty(limpio)) continue;

                        foreach (var reqNc in ncsRequest)
                        {
                            var reqLimpio = LimpiarPrefijoNumAtCard(reqNc.NumAtCard);
                            if (!string.IsNullOrEmpty(reqLimpio) && reqLimpio.Equals(limpio, StringComparison.OrdinalIgnoreCase))
                            {
                                return (false, $"La nota de crédito \"{numAtCardOnly}\" ya está siendo utilizada en la orden N° {orden.DocEntry}. No se puede guardar la venta.");
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ValidarNotasCreditoDisponibles] Error verificando T_SK_ODOCS: {ex.Message}");
        }

        // 3. Validar contra SAP HANA (que las NCs sigan abiertas y con saldo > 0)
        try
        {
            var docEntriesParaHana = ncsRequest.Where(x => x.DocEntry > 0).Select(x => x.DocEntry).Distinct().ToList();
            if (docEntriesParaHana.Count > 0)
            {
                var placeholders = string.Join(",", docEntriesParaHana);
                var hanaSql = $"SELECT \"DocEntry\", \"DocNum\", \"NumAtCard\", \"DocStatus\", (\"DocTotal\" - IFNULL(\"PaidToDate\", 0)) AS \"Saldo\" FROM \"ORIN\" WHERE \"DocEntry\" IN ({placeholders})";

                var hanaList = await _hana.QueryListAsync(
                    hanaSql,
                    reader => (
                        DocEntry: reader.GetInt32(0),
                        DocNum: reader.GetInt32(1),
                        NumAtCard: reader.IsDBNull(2) ? "" : reader.GetString(2),
                        DocStatus: reader.IsDBNull(3) ? "" : reader.GetString(3),
                        Saldo: reader.IsDBNull(4) ? 0m : Convert.ToDecimal(reader.GetValue(4))
                    ),
                    CommandType.Text
                );

                var mapaHana = hanaList.ToDictionary(x => x.DocEntry);
                foreach (var de in docEntriesParaHana)
                {
                    if (!mapaHana.TryGetValue(de, out var ncHana) || ncHana.DocStatus != "O" || ncHana.Saldo <= 0)
                    {
                        var reqNc = ncsRequest.FirstOrDefault(x => x.DocEntry == de);
                        string identificador = !string.IsNullOrEmpty(reqNc.NumAtCard) ? reqNc.NumAtCard : $"DocEntry {de}";
                        return (false, $"La nota de crédito \"{identificador}\" ya no se encuentra abierta o disponible en SAP (Saldo 0 o cerrada). Por favor retírela de la venta.");
                    }
                }
            }
        }
        catch (Exception exHana)
        {
            Console.WriteLine($"[ValidarNotasCreditoDisponibles] Error verificando SAP HANA: {exHana.Message}");
        }

        return (true, null);
    }
    public async Task<List<ArticuloAutocompleteDTO>> BuscarArticulosAutocomplete(string? textoBusqueda, int codigoListaPrecio, string codigoAlmacen, int codigoVendedorSap = 0)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULOS_AUTOCOMPLETE", 4);

        return await _hana.QueryListAsync(
            commandText,
            MapArticuloAutocomplete,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(textoBusqueda) ? DBNull.Value : textoBusqueda.Trim()),
            _hana.CreateParameter("p2", codigoListaPrecio),
            _hana.CreateParameter("p3", codigoAlmacen),
            _hana.CreateParameter("p4", codigoVendedorSap)
        );
    }
    private static ArticuloAutocompleteDTO MapArticuloAutocomplete(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordDescripcion = reader.GetOrdinal("DESCRIPCION");
        int ordTipoControlado = -1;
        try { ordTipoControlado = reader.GetOrdinal("TIPO_CONTROLADO"); } catch { }

        return new ArticuloAutocompleteDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            DESCRIPCION = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
            TIPO_CONTROLADO = (ordTipoControlado >= 0 && !reader.IsDBNull(ordTipoControlado))
                ? (reader.GetString(ordTipoControlado) ?? "01")
                : "01"
        };
    }
    public async Task<List<ArticuloBusquedaSapDTO>> BuscarArticulosDescripcion(string? descripcion, string? codigo, string? laboratorio, string? principioActivo, int codigoListaPrecio, string codigoAlmacen, string? titularRs = null, int codigoVendedorSap = 0)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULOS_DESCRIPCION", 8);

        return await _hana.QueryListAsync(
            commandText,
            MapArticuloBusquedaSap,
            CommandType.Text,
            _hana.CreateParameter("p1", string.IsNullOrWhiteSpace(descripcion) ? DBNull.Value : descripcion.Trim()),
            _hana.CreateParameter("p2", string.IsNullOrWhiteSpace(codigo) ? DBNull.Value : codigo.Trim()),
            _hana.CreateParameter("p3", string.IsNullOrWhiteSpace(laboratorio) ? DBNull.Value : laboratorio.Trim()),
            _hana.CreateParameter("p4", string.IsNullOrWhiteSpace(principioActivo) ? DBNull.Value : principioActivo.Trim()),
            _hana.CreateParameter("p5", codigoListaPrecio),
            _hana.CreateParameter("p6", codigoAlmacen),
            _hana.CreateParameter("p7", string.IsNullOrWhiteSpace(titularRs) ? DBNull.Value : titularRs.Trim()),
            _hana.CreateParameter("p8", codigoVendedorSap)
        );
    }

    public async Task<List<string>> ListarTitularesRs()
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_LISTAR_TITULARES_RS", 0);

        return await _hana.QueryListAsync(
            commandText,
            reader => reader.IsDBNull(0) ? string.Empty : (reader.GetValue(0)?.ToString() ?? string.Empty),
            CommandType.Text
        );
    }

    public async Task<List<ArticuloBusquedaSapDTO>> BuscarArticulosPorCodigo(string codigoArticulo, int codigoListaPrecio, string codigoAlmacen, int codigoVendedorSap = 0)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULO_POR_CODIGO", 4);

        return await _hana.QueryListAsync(
            commandText,
            MapArticuloBusquedaSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoArticulo),
            _hana.CreateParameter("p2", codigoListaPrecio),
            _hana.CreateParameter("p3", codigoAlmacen),
            _hana.CreateParameter("p4", codigoVendedorSap)
        );
    }
    public async Task<ArticuloDetalleVentaDTO> BuscarDetalleArticuloVenta(string codigoArticulo, int codigoListaPrecio, string codigoAlmacen, string codigoCliente, int? codigoUmd = null, int codigoVendedorSap = 0)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULO_VENTA_RAPIDO", 4);

        var articulo = await _hana.QuerySingleOrDefaultAsync(
            commandText,
            MapArticuloBusquedaSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoArticulo.Trim().ToUpperInvariant()),
            _hana.CreateParameter("p2", codigoListaPrecio),
            _hana.CreateParameter("p3", codigoAlmacen),
            _hana.CreateParameter("p4", codigoVendedorSap)
        );

        if (articulo is null)
            return new ArticuloDetalleVentaDTO();

        var umds = await BuscarUmdArticuloConFallback(codigoArticulo);
        var umdPromo = codigoUmd.GetValueOrDefault();

        if (umdPromo <= 0)
        {
            umdPromo = umds.FirstOrDefault(u => string.Equals(u.ES_PREDETERMINADA, "Y", StringComparison.OrdinalIgnoreCase))?.CODIGO_UMD
                ?? umds.FirstOrDefault()?.CODIGO_UMD
                ?? 0;
        }

        var promos = umdPromo > 0
            ? await BuscarPromoArticuloConFallback(codigoArticulo, codigoCliente, codigoListaPrecio, umdPromo)
            : new List<PromoArticuloSapDTO>();

        var fraccionado = await ValidarArticuloFraccionado(codigoArticulo);

        return new ArticuloDetalleVentaDTO
        {
            ARTICULO = articulo,
            UMDS = umds,
            PROMOS = promos,
            FRACCIONADO = fraccionado
        };
    }
    public async Task<Dictionary<string, ArticuloDetalleVentaDTO>> BuscarDetalleArticulosVentaBatch(
        List<ArticuloDetalleVentaItemRequestDTO> items,
        int codigoListaPrecio,
        string codigoAlmacen,
        string codigoCliente,
        int codigoVendedorSap = 0)
    {
        var resultado = new Dictionary<string, ArticuloDetalleVentaDTO>(StringComparer.OrdinalIgnoreCase);
        if (items is null || items.Count == 0)
            return resultado;

        var articulosUnicos = items
            .Where(i => !string.IsNullOrWhiteSpace(i.CodigoArticulo))
            .GroupBy(i => i.CodigoArticulo.Trim().ToUpperInvariant())
            .Select(g => g.First())
            .ToList();

        if (articulosUnicos.Count == 0)
            return resultado;

        try
        {
            var listaCodigos = articulosUnicos.Select(a => a.CodigoArticulo.Trim().ToUpperInvariant()).ToList();
            var articulosHana = new List<ArticuloBusquedaSapDTO>();

            var chunks = listaCodigos.Chunk(500).ToList();
            var tasksHana = chunks.Select(async chunk =>
            {
                string strCodigos = string.Join(",", chunk);
                var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULOS_VENTA_BATCH", 4);
                return await _hana.QueryListAsync(
                    commandText,
                    MapArticuloBusquedaSap,
                    CommandType.Text,
                    _hana.CreateParameter("p1", strCodigos),
                    _hana.CreateParameter("p2", codigoListaPrecio),
                    _hana.CreateParameter("p3", codigoAlmacen),
                    _hana.CreateParameter("p4", codigoVendedorSap)
                );
            });

            var chunkResults = await Task.WhenAll(tasksHana);
            foreach (var chunkResult in chunkResults)
            {
                if (chunkResult != null)
                {
                    articulosHana.AddRange(chunkResult);
                }
            }

            if (articulosHana.Count > 0)
            {
                var dictUmds = await BuscarUmdsArticulosBatch(listaCodigos);
                var dictPromos = await BuscarPromosArticulosBatch(listaCodigos, codigoCliente, codigoListaPrecio);
                var listaFraccionados = await ValidarArticulosFraccionadosBatch(listaCodigos);
                var dictFraccionados = listaFraccionados
                    .Where(f => !string.IsNullOrWhiteSpace(f.ITEMCODE))
                    .ToDictionary(f => f.ITEMCODE!.Trim().ToUpperInvariant(), f => f, StringComparer.OrdinalIgnoreCase);

                foreach (var art in articulosHana)
                {
                    if (string.IsNullOrWhiteSpace(art.CODIGO)) continue;
                    string code = art.CODIGO.Trim().ToUpperInvariant();

                    dictUmds.TryGetValue(code, out var umds);
                    umds ??= new List<UnidadMedidaArticuloSapDTO>();

                    dictPromos.TryGetValue(code, out var promos);
                    promos ??= new List<PromoArticuloSapDTO>();

                    dictFraccionados.TryGetValue(code, out var fraccionado);

                    resultado[code] = new ArticuloDetalleVentaDTO
                    {
                        ARTICULO = art,
                        UMDS = umds,
                        PROMOS = promos,
                        FRACCIONADO = fraccionado
                    };
                }

                return resultado;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PuntoVenta] Fallback en BuscarDetalleArticulosVentaBatch: {ex.Message}");
        }

        using (var semaphore = new SemaphoreSlim(15))
        {
            var tasks = articulosUnicos.Select(async item =>
            {
                await semaphore.WaitAsync();
                try
                {
                    var detalle = await BuscarDetalleArticuloVenta(
                        item.CodigoArticulo,
                        codigoListaPrecio,
                        codigoAlmacen,
                        codigoCliente,
                        item.CodigoUmd
                    );
                    return (Codigo: item.CodigoArticulo.Trim().ToUpperInvariant(), Detalle: detalle);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            var resArray = await Task.WhenAll(tasks);
            foreach (var r in resArray)
            {
                if (r.Detalle != null && r.Detalle.ARTICULO != null)
                {
                    resultado[r.Codigo] = r.Detalle;
                }
            }
        }

        return resultado;
    }
    private async Task<List<UnidadMedidaArticuloSapDTO>> BuscarUmdArticuloConFallback(string codigoArticulo)
    {
        try
        {
            return await BuscarUmdArticulo(codigoArticulo);
        }
        catch
        {
            return new List<UnidadMedidaArticuloSapDTO>();
        }
    }

    private async Task<Dictionary<string, List<UnidadMedidaArticuloSapDTO>>> BuscarUmdsArticulosBatch(List<string> codigosArticulos)
    {
        var dict = new Dictionary<string, List<UnidadMedidaArticuloSapDTO>>(StringComparer.OrdinalIgnoreCase);
        if (codigosArticulos == null || codigosArticulos.Count == 0) return dict;

        var codigosUnicos = codigosArticulos
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        try
        {
            var chunks = codigosUnicos.Chunk(500).ToList();
            var tasksUmd = chunks.Select(async chunk =>
            {
                string strCodigos = string.Join(",", chunk);
                var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_UMDS_BATCH", 1);
                return await _hana.QueryListAsync(
                    commandText,
                    reader =>
                    {
                        string itemcode = reader.GetString(reader.GetOrdinal("ITEMCODE")).Trim().ToUpperInvariant();
                        var dto = new UnidadMedidaArticuloSapDTO
                        {
                            CODIGO_UMD = reader.GetInt32(reader.GetOrdinal("CODIGO_UMD")),
                            CODIGO = reader.IsDBNull(reader.GetOrdinal("CODIGO")) ? null : reader.GetString(reader.GetOrdinal("CODIGO")),
                            NOMBRE = reader.IsDBNull(reader.GetOrdinal("NOMBRE")) ? null : reader.GetString(reader.GetOrdinal("NOMBRE")),
                            FACTOR = reader.IsDBNull(reader.GetOrdinal("FACTOR")) ? 1 : reader.GetDecimal(reader.GetOrdinal("FACTOR")),
                            ES_PREDETERMINADA = reader.IsDBNull(reader.GetOrdinal("ES_PREDETERMINADA")) ? "N" : reader.GetString(reader.GetOrdinal("ES_PREDETERMINADA"))
                        };
                        return (ItemCode: itemcode, UMD: dto);
                    },
                    CommandType.Text,
                    _hana.CreateParameter("p1", strCodigos)
                );
            });

            var chunkResults = await Task.WhenAll(tasksUmd);
            foreach (var lista in chunkResults)
            {
                if (lista != null)
                {
                    foreach (var item in lista)
                    {
                        if (!dict.TryGetValue(item.ItemCode, out var listUmds))
                        {
                            listUmds = new List<UnidadMedidaArticuloSapDTO>();
                            dict[item.ItemCode] = listUmds;
                        }
                        listUmds.Add(item.UMD);
                    }
                }
            }

            if (dict.Count > 0) return dict;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PuntoVenta] Fallback en BuscarUmdsArticulosBatch: {ex.Message}");
        }

        using var sem = new SemaphoreSlim(15);
        var tasks = codigosUnicos.Select(async code =>
        {
            await sem.WaitAsync();
            try
            {
                var umds = await BuscarUmdArticuloConFallback(code);
                lock (dict) { dict[code] = umds; }
            }
            finally
            {
                sem.Release();
            }
        });
        await Task.WhenAll(tasks);
        return dict;
    }
    public async Task<Dictionary<string, List<PromoArticuloSapDTO>>> BuscarPromosArticulosBatch(List<string> codigos, string codigoCliente, int codigoListaPrecio)
    {
        var dict = new Dictionary<string, List<PromoArticuloSapDTO>>(StringComparer.OrdinalIgnoreCase);
        if (codigos is null || codigos.Count == 0) return dict;

        var codigosUnicos = codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        if (codigosUnicos.Count == 0) return dict;

        try
        {
            var chunks = codigosUnicos.Chunk(500).ToList();
            var tasksPromo = chunks.Select(async chunk =>
            {
                string strCodigos = string.Join(",", chunk);
                var commandText = _hana.BuildProcedureCall("CBF_SP_PV_GET_PROMO_BATCH", 3);
                return await _hana.QueryListAsync(
                    commandText,
                    MapPromoArticuloSap,
                    CommandType.Text,
                    _hana.CreateParameter("p1", strCodigos),
                    _hana.CreateParameter("p2", codigoCliente),
                    _hana.CreateParameter("p3", codigoListaPrecio)
                );
            });

            var chunkResults = await Task.WhenAll(tasksPromo);
            foreach (var chunkResult in chunkResults)
            {
                if (chunkResult != null)
                {
                    foreach (var promo in chunkResult)
                    {
                        if (string.IsNullOrWhiteSpace(promo.CODIGO_ARTICULO)) continue;
                        string cod = promo.CODIGO_ARTICULO.Trim().ToUpperInvariant();
                        if (!dict.TryGetValue(cod, out var list))
                        {
                            list = new List<PromoArticuloSapDTO>();
                            dict[cod] = list;
                        }
                        list.Add(promo);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PuntoVenta] Fallback en BuscarPromosArticulosBatch: {ex.Message}");
        }

        return dict;
    }

    private async Task<List<PromoArticuloSapDTO>> BuscarPromoArticuloConFallback(string codigoArticulo, string codigoCliente, int codigoListaPrecio, int codigoUmd)
    {
        try
        {
            return await BuscarPromoArticulo(codigoArticulo, codigoCliente, codigoListaPrecio, codigoUmd);
        }
        catch
        {
            return new List<PromoArticuloSapDTO>();
        }
    }
    private static ArticuloBusquedaSapDTO MapArticuloBusquedaSap(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordDescripcion = reader.GetOrdinal("DESCRIPCION");
        int ordUmd = reader.GetOrdinal("UMD");
        int ordPrecio = reader.GetOrdinal("PRECIO");
        int ordPrecioCaja = reader.GetOrdinal("PRECIO_CAJA");
        int ordStock = reader.GetOrdinal("STOCK");
        int ordStockCajas = reader.GetOrdinal("STOCK_CAJAS");
        int ordGestionaLote = reader.GetOrdinal("GESTIONA_LOTE");
        int ordLoteProximo = reader.GetOrdinal("LOTE_PROXIMO");
        int ordFechaVencimiento = reader.GetOrdinal("FECHA_VENCIMIENTO");
        int ordPrincipioActivo = reader.GetOrdinal("PRINCIPIO_ACTIVO");
        int ordEstadoSku = reader.GetOrdinal("ESTADO_SKU");
        int ordObservacion = reader.GetOrdinal("OBSERVACION");
        int ordCajonM = reader.GetOrdinal("CAJON_M");
        int ordEspecificacion = reader.GetOrdinal("ESPECIFICACION");
        int ordProtocolos = reader.GetOrdinal("PROTOCOLOS");
        int ordRegistroSanitario = reader.GetOrdinal("REGISTRO_SANITARIO");
        int ordLaboratorio = reader.GetOrdinal("LABORATORIO");
        int ordCodebars = reader.GetOrdinal("CODEBARS");
        int ordIgvAfect = reader.GetOrdinal("IGV_AFECT");
        int ordUomentry = reader.GetOrdinal("UOMENTRY");
        int ordPriceBef = reader.GetOrdinal("PRICE_BEF");
        int ordTipoControlado = -1;
        try { ordTipoControlado = reader.GetOrdinal("TIPO_CONTROLADO"); } catch { }

        return new ArticuloBusquedaSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            DESCRIPCION = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
            UMD = reader.IsDBNull(ordUmd) ? null : reader.GetString(ordUmd),
            PRECIO = reader.IsDBNull(ordPrecio) ? 0 : Convert.ToDecimal(reader[ordPrecio]),
            PRECIO_CAJA = reader.IsDBNull(ordPrecioCaja) ? 0 : Convert.ToDecimal(reader[ordPrecioCaja]),
            STOCK = reader.IsDBNull(ordStock) ? 0 : Convert.ToDecimal(reader[ordStock]),
            STOCK_CAJAS = reader.IsDBNull(ordStockCajas) ? 0 : Convert.ToDecimal(reader[ordStockCajas]),
            GESTIONA_LOTE = reader.IsDBNull(ordGestionaLote) ? null : reader.GetString(ordGestionaLote),
            LOTE_PROXIMO = reader.IsDBNull(ordLoteProximo) ? null : reader.GetString(ordLoteProximo),
            FECHA_VENCIMIENTO = reader.IsDBNull(ordFechaVencimiento) ? null : reader.GetValue(ordFechaVencimiento).ToString(),
            PRINCIPIO_ACTIVO = reader.IsDBNull(ordPrincipioActivo) ? null : reader.GetString(ordPrincipioActivo),
            ESTADO_SKU = reader.IsDBNull(ordEstadoSku) ? null : reader.GetString(ordEstadoSku),
            OBSERVACION = reader.IsDBNull(ordObservacion) ? null : reader.GetString(ordObservacion),
            CAJON_M = reader.IsDBNull(ordCajonM) ? null : reader.GetString(ordCajonM),
            ESPECIFICACION = reader.IsDBNull(ordEspecificacion) ? null : reader.GetString(ordEspecificacion),
            PROTOCOLOS = reader.IsDBNull(ordProtocolos) ? null : reader.GetString(ordProtocolos),
            REGISTRO_SANITARIO = reader.IsDBNull(ordRegistroSanitario) ? null : reader.GetString(ordRegistroSanitario),
            LABORATORIO = reader.IsDBNull(ordLaboratorio) ? null : reader.GetString(ordLaboratorio),
            CODEBARS = reader.IsDBNull(ordCodebars) ? null : reader.GetString(ordCodebars),
            IGV_AFECT = reader.IsDBNull(ordIgvAfect) ? null : reader.GetString(ordIgvAfect),
            UOMENTRY = reader.IsDBNull(ordUomentry) ? 0 : Convert.ToInt32(reader[ordUomentry]),
            PRICE_BEF = reader.IsDBNull(ordPriceBef) ? 0 : Convert.ToDecimal(reader[ordPriceBef]),
            TIPO_CONTROLADO = (ordTipoControlado >= 0 && !reader.IsDBNull(ordTipoControlado))
                ? (reader.GetString(ordTipoControlado) ?? "01")
                : "01"
        };
    }
    public async Task<List<UnidadMedidaArticuloSapDTO>> BuscarUmdArticulo(string codigoArticulo)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_UMD_ARTICULO", 1);

        return await _hana.QueryListAsync(
            commandText,
            MapUnidadMedidaArticuloSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoArticulo.Trim().ToUpperInvariant())
        );
    }
    private static UnidadMedidaArticuloSapDTO MapUnidadMedidaArticuloSap(DbDataReader reader)
    {
        int ordCodigoUmd = reader.GetOrdinal("CODIGO_UMD");
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordFactor = reader.GetOrdinal("FACTOR");
        int ordEsPredeterminada = reader.GetOrdinal("ES_PREDETERMINADA");

        return new UnidadMedidaArticuloSapDTO
        {
            CODIGO_UMD = reader.IsDBNull(ordCodigoUmd) ? 0 : reader.GetInt32(ordCodigoUmd),
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            NOMBRE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            FACTOR = reader.IsDBNull(ordFactor) ? 0 : reader.GetDecimal(ordFactor),
            ES_PREDETERMINADA = reader.IsDBNull(ordEsPredeterminada) ? null : reader.GetString(ordEsPredeterminada)
        };
    }

    public async Task<List<PromoArticuloSapDTO>> BuscarPromoArticulo(string codigoArticulo, string codigoCliente, int codigoListaPrecio, int codigoUmd)
    {
        if (codigoUmd <= 0)
        {
            var dict = await BuscarPromosArticulosBatch(new List<string> { codigoArticulo.Trim().ToUpperInvariant() }, codigoCliente, codigoListaPrecio);
            dict.TryGetValue(codigoArticulo.Trim().ToUpperInvariant(), out var promos);
            return promos ?? new List<PromoArticuloSapDTO>();
        }

        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_GET_PROMO", 4);

        return await _hana.QueryListAsync(
            commandText,
            MapPromoArticuloSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoArticulo.Trim().ToUpperInvariant()),
            _hana.CreateParameter("p2", codigoCliente),
            _hana.CreateParameter("p3", codigoListaPrecio),
            _hana.CreateParameter("p4", codigoUmd)
        );
    }
    private static PromoArticuloSapDTO MapPromoArticuloSap(DbDataReader reader)
    {
        int ordCodigoArticulo = reader.GetOrdinal("CODIGO_ARTICULO");
        int ordPrecio = reader.GetOrdinal("PRECIO");
        int ordCantidad = reader.GetOrdinal("CANTIDAD");
        int ordDescuento = reader.GetOrdinal("DESCUENTO");
        int ordPromoType = reader.GetOrdinal("PROMO_TYPE");
        int ordWmsGif = reader.GetOrdinal("WMS_GIF");
        int ordUmd = reader.GetOrdinal("UMD");
        int ordCodigoListaPrecio = reader.GetOrdinal("CODIGO_LISTA_PRECIO");

        return new PromoArticuloSapDTO
        {
            CODIGO_ARTICULO = reader.IsDBNull(ordCodigoArticulo) ? null : reader.GetString(ordCodigoArticulo),
            PRECIO = reader.IsDBNull(ordPrecio) ? 0 : reader.GetDecimal(ordPrecio),
            CANTIDAD = reader.IsDBNull(ordCantidad) ? 0 : reader.GetDecimal(ordCantidad),
            DESCUENTO = reader.IsDBNull(ordDescuento) ? 0 : reader.GetDecimal(ordDescuento),
            PROMO_TYPE = reader.IsDBNull(ordPromoType) ? null : reader.GetString(ordPromoType),
            WMS_GIF = reader.IsDBNull(ordWmsGif) ? null : reader.GetString(ordWmsGif),
            UMD = reader.IsDBNull(ordUmd) ? null : reader.GetString(ordUmd),
            CODIGO_LISTA_PRECIO = reader.IsDBNull(ordCodigoListaPrecio) ? null : reader.GetString(ordCodigoListaPrecio)
        };
    }

    public async Task<List<ArticuloPrecioDTO>> ObtenerPrecios(List<string> codigosArticulos, int codigoListaPrecio, string codigoAlmacen, string codigoCliente)
    {
        if (codigosArticulos is null || codigosArticulos.Count == 0)
            return new List<ArticuloPrecioDTO>();

        var codigosUnicos = codigosArticulos
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (codigosUnicos.Count == 0)
            return new List<ArticuloPrecioDTO>();

        var chunks = codigosUnicos.Chunk(500).ToList();
        var tasks = chunks.Select(async chunk =>
        {
            var codigosConcatenados = string.Join(",", chunk);
            var commandText = _hana.BuildProcedureCall("CBF_SP_PV_CALCULAR_PRECIOS_BATCH", 4);

            return await _hana.QueryListAsync(
                commandText,
                MapArticuloPrecio,
                CommandType.Text,
                _hana.CreateParameter("p1", codigosConcatenados),
                _hana.CreateParameter("p2", codigoListaPrecio),
                _hana.CreateParameter("p3", codigoAlmacen),
                _hana.CreateParameter("p4", codigoCliente)
            );
        });

        var results = await Task.WhenAll(tasks);
        var listaCompleta = new List<ArticuloPrecioDTO>();
        foreach (var r in results)
        {
            if (r != null) listaCompleta.AddRange(r);
        }
        return listaCompleta;
    }
    private static ArticuloPrecioDTO MapArticuloPrecio(DbDataReader reader)
    {
        int ordCodigoArticulo = reader.GetOrdinal("CODIGO_ARTICULO");
        int ordPrecio = reader.GetOrdinal("PRECIO");
        int ordPromoType = reader.GetOrdinal("PROMO_TYPE");
        int ordPrecioPromo = reader.GetOrdinal("PRECIO_PROMO");
        int ordCantidadPromo = reader.GetOrdinal("CANTIDAD_PROMO");
        int ordDescuentoPromo = reader.GetOrdinal("DESCUENTO_PROMO");
        int ordUmdPromo = reader.GetOrdinal("UMD_PROMO");

        return new ArticuloPrecioDTO
        {
            CODIGO_ARTICULO = reader.IsDBNull(ordCodigoArticulo) ? null : reader.GetString(ordCodigoArticulo),
            PRECIO = reader.IsDBNull(ordPrecio) ? 0 : reader.GetDecimal(ordPrecio),
            PROMO_TYPE = reader.IsDBNull(ordPromoType) ? null : reader.GetString(ordPromoType),
            PRECIO_PROMO = reader.IsDBNull(ordPrecioPromo) ? null : reader.GetDecimal(ordPrecioPromo),
            CANTIDAD_PROMO = reader.IsDBNull(ordCantidadPromo) ? null : reader.GetDecimal(ordCantidadPromo),
            DESCUENTO_PROMO = reader.IsDBNull(ordDescuentoPromo) ? null : reader.GetDecimal(ordDescuentoPromo),
            UMD_PROMO = reader.IsDBNull(ordUmdPromo) ? null : reader.GetString(ordUmdPromo)
        };
    }

    public async Task<List<LoteDisponibleSapDTO>> BuscarLotesArticulo(string codigoArticulo, string codigoAlmacen)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_LOTES_ARTICULO", 2);

        return await _hana.QueryListAsync(
            commandText,
            MapLoteDisponibleSap,
            CommandType.Text,
            _hana.CreateParameter("p1", codigoArticulo.Trim().ToUpperInvariant()),
            _hana.CreateParameter("p2", codigoAlmacen)
        );
    }

    public async Task<Dictionary<string, List<LoteDisponibleSapDTO>>> BuscarLotesArticulosBatch(List<string> codigosArticulos, string codigoAlmacen)
    {
        var resultado = new Dictionary<string, List<LoteDisponibleSapDTO>>(StringComparer.OrdinalIgnoreCase);
        if (codigosArticulos is null || codigosArticulos.Count == 0)
            return resultado;

        var codigosUnicos = codigosArticulos
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        if (codigosUnicos.Count == 0)
            return resultado;

        foreach (var cod in codigosUnicos)
        {
            resultado[cod] = new List<LoteDisponibleSapDTO>();
        }

        var chunks = codigosUnicos.Chunk(500).ToList();
        var tasksLotes = chunks.Select(async chunk =>
        {
            var codigosConcatenados = string.Join(",", chunk);
            var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_LOTES_BATCH", 2);

            return await _hana.QueryListAsync(
                commandText,
                reader =>
                {
                    int ordItemCode = reader.GetOrdinal("ITEMCODE");
                    int ordSysnumber = reader.GetOrdinal("SYSNUMBER");
                    int ordDistnumber = reader.GetOrdinal("DISTNUMBER");
                    int ordQuantity = reader.GetOrdinal("QUANTITY");
                    int ordFechaVencimiento = reader.GetOrdinal("FECHA_VENCIMIENTO");
                    int ordUbicacion = reader.GetOrdinal("UBICACION");
                    int ordFechaIngreso = reader.GetOrdinal("FECHA_INGRESO");
                    int ordProtocolo = reader.GetOrdinal("PROTOCOLO");

                    var itemCode = reader.IsDBNull(ordItemCode) ? "" : reader.GetString(ordItemCode).Trim().ToUpperInvariant();
                    var lote = new LoteDisponibleSapDTO
                    {
                        SYSNUMBER = reader.IsDBNull(ordSysnumber) ? null : reader.GetString(ordSysnumber),
                        DISTNUMBER = reader.IsDBNull(ordDistnumber) ? null : reader.GetString(ordDistnumber),
                        QUANTITY = reader.IsDBNull(ordQuantity) ? 0 : reader.GetDecimal(ordQuantity),
                        FECHA_VENCIMIENTO = reader.IsDBNull(ordFechaVencimiento) ? null : reader.GetValue(ordFechaVencimiento).ToString(),
                        UBICACION = reader.IsDBNull(ordUbicacion) ? null : reader.GetString(ordUbicacion),
                        FECHA_INGRESO = reader.IsDBNull(ordFechaIngreso) ? null : reader.GetValue(ordFechaIngreso).ToString(),
                        PROTOCOLO = reader.IsDBNull(ordProtocolo) ? null : reader.GetString(ordProtocolo)
                    };

                    return (ItemCode: itemCode, Lote: lote);
                },
                CommandType.Text,
                _hana.CreateParameter("p1", codigosConcatenados),
                _hana.CreateParameter("p2", codigoAlmacen)
            );
        });

        var chunkResults = await Task.WhenAll(tasksLotes);
        foreach (var lotes in chunkResults)
        {
            if (lotes == null) continue;
            foreach (var (itemCode, lote) in lotes)
            {
                if (!string.IsNullOrEmpty(itemCode))
                {
                    if (!resultado.TryGetValue(itemCode, out var lista))
                    {
                        lista = new List<LoteDisponibleSapDTO>();
                        resultado[itemCode] = lista;
                    }
                    lista.Add(lote);
                }
            }
        }

        return resultado;
    }

    private static LoteDisponibleSapDTO MapLoteDisponibleSap(DbDataReader reader)
    {
        int ordSysnumber = reader.GetOrdinal("SYSNUMBER");
        int ordDistnumber = reader.GetOrdinal("DISTNUMBER");
        int ordQuantity = reader.GetOrdinal("QUANTITY");
        int ordFechaVencimiento = reader.GetOrdinal("FECHA_VENCIMIENTO");
        int ordUbicacion = reader.GetOrdinal("UBICACION");
        int ordFechaIngreso = reader.GetOrdinal("FECHA_INGRESO");
        int ordProtocolo = reader.GetOrdinal("PROTOCOLO");

        return new LoteDisponibleSapDTO
        {
            SYSNUMBER = reader.IsDBNull(ordSysnumber) ? null : reader.GetString(ordSysnumber),
            DISTNUMBER = reader.IsDBNull(ordDistnumber) ? null : reader.GetString(ordDistnumber),
            QUANTITY = reader.IsDBNull(ordQuantity) ? 0 : reader.GetDecimal(ordQuantity),
            FECHA_VENCIMIENTO = reader.IsDBNull(ordFechaVencimiento) ? null : reader.GetValue(ordFechaVencimiento).ToString(),
            UBICACION = reader.IsDBNull(ordUbicacion) ? null : reader.GetString(ordUbicacion),
            FECHA_INGRESO = reader.IsDBNull(ordFechaIngreso) ? null : reader.GetValue(ordFechaIngreso).ToString(),
            PROTOCOLO = reader.IsDBNull(ordProtocolo) ? null : reader.GetString(ordProtocolo)
        };
    }

    private async Task EsperarAnulacionEnSap(SqlConnection con, int docEntry, int docEntrySap)
    {
        // Espera activa asíncrona de hasta 6 segundos (15 intentos x 400ms)
        for (int intento = 0; intento < 15; intento++)
        {
            await Task.Delay(400);

            const string sql = @"
                SELECT DOCSTATUS, SENDSTATUS, ISNULL(DOCENTRY_SAP, 0) AS DOCENTRY_SAP
                FROM T_SK_ODOCS WITH (NOLOCK)
                WHERE DOCENTRY = @DOCENTRY";

            using var cmd = new SqlCommand(sql, con);
            cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                string docStatus = (reader.IsDBNull(0) ? "" : reader.GetString(0)).Trim();
                string sendStatus = (reader.IsDBNull(1) ? "" : reader.GetString(1)).Trim();

                // Si el importador ya procesó y confirmó la anulación en SAP (SENDSTATUS == 'S' y DOCSTATUS == 'C'):
                if (docStatus == "C" && sendStatus == "S")
                {
                    return; // Confirmada anulación en SAP
                }
            }
        }

        throw new InvalidOperationException(
            $"El sistema está terminando de anular la orden previa en SAP (DocEntry SAP: {docEntrySap}). Por favor presione Guardar nuevamente en unos segundos para asegurar que no quede stock comprometido.");
    }

    public async Task<VentaGuardarResponseDTO> GuardarVentaCompleta(VentaGuardarRequestDTO request, string? usuario = null)
    {
        var response = new VentaGuardarResponseDTO();
        var swTotal = Stopwatch.StartNew();
        var swStep = new Stopwatch();

        Console.WriteLine($"[TELEMETRIA-PV] =============================================================");
        Console.WriteLine($"[TELEMETRIA-PV] INICIO GUARDAR ORDEN (DocEntry: {request.DOCENTRY}, Líneas: {request.DETALLE?.Count ?? 0}, DocStatus: {request.DOCSTATUS})");

        swStep.Restart();
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        // 0. Validación obligatoria de vendedor
        if (request.SLPCODE <= 0)
        {
            throw new InvalidOperationException("Debe seleccionar un vendedor válido para registrar la orden de venta.");
        }

        // 0. Validación de existencia obligatoria de artículos SAP en la orden
        var esBorrador = string.Equals(request.DOCSTATUS?.Trim(), "E", StringComparison.OrdinalIgnoreCase);
        var tieneArticuloSap = request.DETALLE != null && request.DETALLE.Any(d => !d.ES_MERCH && (esBorrador ? !string.IsNullOrWhiteSpace(d.ITEMCODE) : d.QUANTITY > 0));
        if (!tieneArticuloSap)
        {
            throw new InvalidOperationException("La venta debe incluir al menos un artículo de SAP. No está permitido registrar una orden únicamente con artículos de Merchandising.");
        }

        // 0.1 Validación de Notas de Crédito no utilizadas en otras órdenes activas y disponibles en SAP
        var validacionNc = await ValidarNotasCreditoDisponibles(request);
        if (!validacionNc.Valido)
        {
            throw new InvalidOperationException(validacionNc.Mensaje);
        }

        // 1. Verificación previa y aseguramiento de anulación en SAP antes de iniciar la transacción de guardado
        if (request.DOCENTRY > 0)
        {
            var estadoInicial = await ObtenerEstadoDocumentoAtómico(con, null, request.DOCENTRY);
            if (!estadoInicial.Existe)
            {
                throw new InvalidOperationException(
                    $"La orden N° {request.DOCENTRY} ya no existe en la base de datos.");
            }

            if (estadoInicial.DocStatus is "W")
            {
                throw new InvalidOperationException(
                    $"No se pueden guardar los cambios en la orden N° {request.DOCENTRY} porque ya fue enviada a WMS en segundo plano. Los cambios NO han sido guardados. Por favor refresque la pestaña Búsqueda.");
            }

            if (estadoInicial.DocStatus is "U")
            {
                throw new InvalidOperationException(
                    $"No se pueden guardar los cambios en la orden N° {request.DOCENTRY} porque ya fue procesada en SAP en segundo plano. Los cambios NO han sido guardados. Por favor refresque la pestaña Búsqueda.");
            }

            // Validación de concurrencia para órdenes reabiertas y borradores de BD:
            if (!string.IsNullOrWhiteSpace(request.DOCSTATUS_ORIGINAL))
            {
                var docStatusOrig = request.DOCSTATUS_ORIGINAL.Trim().ToUpper();
                if (docStatusOrig is "C" or "CANCELADO" or "CANCELADO SAP")
                {
                    if (estadoInicial.DocStatus is not ("C" or "Z"))
                    {
                        string descActual = ObtenerDescripcionEstado(estadoInicial);
                        throw new InvalidOperationException(
                            $"La orden N° {request.DOCENTRY} ya fue modificada o procesada en otra instancia (Estado actual en base de datos: '{descActual}'). Los datos NO se pueden sobreescribir sobre esta orden.");
                    }
                }
                else if (docStatusOrig is "E" or "BORRADOR")
                {
                    if (estadoInicial.DocStatus != "E" && estadoInicial.DocStatus != "C")
                    {
                        string descActual = ObtenerDescripcionEstado(estadoInicial);
                        throw new InvalidOperationException(
                            $"El borrador N° {request.DOCENTRY} ya fue procesado o modificado en otra instancia (Estado actual en base de datos: '{descActual}'). Los datos NO se pueden sobreescribir.");
                    }
                }
            }

            // Si la orden tiene (o adquirió por carrera durante la edición) un número SAP previo:
            if (estadoInicial.DocEntrySap > 0)
            {
                // Si aún no estaba en cola de anulación, la ponemos en cola con SOPH_SP_CAN_SKODOCS
                if (estadoInicial.DocStatus != "C" || estadoInicial.SendStatus != "N")
                {
                    using var cmdCan = new SqlCommand("SOPH_SP_CAN_SKODOCS", con);
                    cmdCan.CommandType = CommandType.StoredProcedure;
                    var paramCan = new SqlParameter("@DOCENTRY", SqlDbType.Int) { Direction = ParameterDirection.InputOutput, Value = request.DOCENTRY };
                    cmdCan.Parameters.Add(paramCan);
                    await cmdCan.ExecuteNonQueryAsync();
                }

                // Esperar a que el Importador complete la anulación en SAP antes de sobreescribir la fila
                await EsperarAnulacionEnSap(con, request.DOCENTRY, estadoInicial.DocEntrySap);
            }
        }

        using var tran = con.BeginTransaction();
        Console.WriteLine($"[TELEMETRIA-PV] 1. Abrir Transacción SQL: {swStep.ElapsedMilliseconds} ms");

        try
        {
            if (request.DOCENTRY > 0)
            {
                swStep.Restart();
                var estadoActual = await ObtenerEstadoDocumentoAtómico(con, tran, request.DOCENTRY);
                if (!estadoActual.Existe)
                {
                    throw new InvalidOperationException(
                        $"La orden N° {request.DOCENTRY} ya no existe en la base de datos.");
                }

                if (estadoActual.DocStatus is "W")
                {
                    throw new InvalidOperationException(
                        $"No se pueden guardar los cambios en la orden N° {request.DOCENTRY} porque ya fue enviada a WMS en segundo plano.");
                }

                if (estadoActual.DocStatus is "U")
                {
                    throw new InvalidOperationException(
                        $"No se pueden guardar los cambios en la orden N° {request.DOCENTRY} porque ya fue procesada en SAP en segundo plano.");
                }

                using var cmdDel2 = new SqlCommand("DELETE FROM T_SK_DOCS2 WHERE DOCENTRY = @DOCENTRY", con, tran);
                cmdDel2.Parameters.AddWithValue("@DOCENTRY", request.DOCENTRY);
                await cmdDel2.ExecuteNonQueryAsync();

                using var cmdDel1 = new SqlCommand("DELETE FROM T_SK_DOCS1 WHERE DOCENTRY = @DOCENTRY", con, tran);
                cmdDel1.Parameters.AddWithValue("@DOCENTRY", request.DOCENTRY);
                await cmdDel1.ExecuteNonQueryAsync();

                // Revertir stock de Merchandising previo si existían líneas Merch en la orden modificada
                await AfectarStockMerch(con, tran, "REVERTIR", request.DOCENTRY, usuario ?? "PVD", "Reversión por modificación de orden en PVD");

                using var cmdDelMerch = new SqlCommand("DELETE FROM T_SK_DOCS_MERCH WHERE DOCENTRY = @DOCENTRY", con, tran);
                cmdDelMerch.Parameters.AddWithValue("@DOCENTRY", request.DOCENTRY);
                await cmdDelMerch.ExecuteNonQueryAsync();

                Console.WriteLine($"[TELEMETRIA-PV] 2. Validación y Limpieza Previa (incluye Merch): {swStep.ElapsedMilliseconds} ms");
            }

            swStep.Restart();
            int docEntry = await InsertarCabecera(con, tran, request);
            Console.WriteLine($"[TELEMETRIA-PV] 3. Insertar Cabecera (SOPH_SP_INS_UPD_SKODOCS): {swStep.ElapsedMilliseconds} ms -> DocEntry: {docEntry}");

            // Separación estricta: Artículos SAP van a T_SK_DOCS1, Merchandising va exclusivamente a T_SK_DOCS_MERCH
            var detallesSAP = request.DETALLE.Where(d => !d.ES_MERCH).ToList();
            var detallesMerch = request.DETALLE.Where(d => d.ES_MERCH).ToList();

            int lineId = 1;
            foreach (var detalle in detallesSAP)
            {
                detalle.LINE_ID = lineId++;
            }

            swStep.Restart();
            await InsertarDetallesYLotesBatch(con, tran, docEntry, detallesSAP);
            Console.WriteLine($"[TELEMETRIA-PV] 4. Inserción de Detalles SAP y Lotes (Batch): {swStep.ElapsedMilliseconds} ms");

            if (detallesMerch.Count > 0)
            {
                int lineIdMerch = 1;
                foreach (var m in detallesMerch)
                {
                    m.LINE_ID = lineIdMerch++;
                }
                await InsertarDetallesMerchBatch(con, tran, docEntry, detallesMerch);
                Console.WriteLine($"[TELEMETRIA-PV] 4.1 Inserción de Detalles Merchandising (T_SK_DOCS_MERCH): {detallesMerch.Count} líneas");

                // Si no es borrador ("E"), descontar automáticamente el stock físico de Merchandising en Almacén Nicolás Arriola



            if (request.DOCSTATUS != "E")
                {
                    await AfectarStockMerch(con, tran, "DESCONTAR", docEntry, usuario ?? "PVD", "Salida por venta en PVD");
                }
            }


            // Actualización de columna MERCH en T_SK_ODOCS: CODIGO_MERCH1;DESCRIPCION_MERCH1;CANTIDAD1|... (o NULL si no hay merch)
            string? columnaMerchFinal = FormatearColumnaMerch(detallesMerch, request.MERCH);
            try
            {
                using var cmdUpdateMerchCol = new SqlCommand("UPDATE dbo.T_SK_ODOCS SET MERCH = @MERCH WHERE DOCENTRY = @DOCENTRY", con, tran);
                cmdUpdateMerchCol.Parameters.AddWithValue("@DOCENTRY", docEntry);
                cmdUpdateMerchCol.Parameters.AddWithValue("@MERCH", (object?)columnaMerchFinal ?? DBNull.Value);
                await cmdUpdateMerchCol.ExecuteNonQueryAsync();
            }
            catch (Exception exMerchCol)
            {
                Console.WriteLine($"[MERCH-COLUMNA] Advertencia al actualizar columna MERCH en T_SK_ODOCS para DocEntry {docEntry}: {exMerchCol.Message}");
            }


            if (request.DOCSTATUS != "E")
            {
                if (request.DOCENTRY > 0)
                {
                    using var cmdClearSap = new SqlCommand("UPDATE T_SK_ODOCS SET DOCENTRY_SAP = NULL WHERE DOCENTRY = @DOCENTRY", con, tran);
                    cmdClearSap.Parameters.AddWithValue("@DOCENTRY", request.DOCENTRY);
                    await cmdClearSap.ExecuteNonQueryAsync();
                }

                swStep.Restart();
                await FinalizarDocumento(con, tran, docEntry);
                Console.WriteLine($"[TELEMETRIA-PV] 5. Finalizar/Cálculo Totales (SOPH_SP_DC_SKODOCS): {swStep.ElapsedMilliseconds} ms");
            }

            swStep.Restart();
            tran.Commit();
            Console.WriteLine($"[TELEMETRIA-PV] 6. Commit de Transacción SQL: {swStep.ElapsedMilliseconds} ms");

            if (request.DIGEMID != null)
            {
                try
                {
                    request.DIGEMID.DOCENTRY = docEntry;
                    request.DIGEMID.CARDCODE = request.CARDCODE ?? request.DIGEMID.CARDCODE;
                    request.DIGEMID.CARDNAME = request.CARDNAME ?? request.DIGEMID.CARDNAME;
                    request.DIGEMID.LICTRADNUM = request.LICTRADNUM ?? request.DIGEMID.LICTRADNUM;
                    
                    var usuarioDigemid = !string.IsNullOrWhiteSpace(usuario)
                        ? usuario
                        : (!string.IsNullOrWhiteSpace(request.DIGEMID.USUARIO_CREACION) ? request.DIGEMID.USUARIO_CREACION : null);

                    await GuardarImagenDigemid(request.DIGEMID, usuarioDigemid);
                }
                catch (Exception exDigemid)
                {
                    Console.WriteLine($"[DIGEMID-PV] Advertencia al guardar constancia DIGEMID para DocEntry {docEntry}: {exDigemid.Message}");
                }
            }

            swTotal.Stop();
            Console.WriteLine($"[TELEMETRIA-PV] === TIEMPO TOTAL EN REPOSITORIO SQL: {swTotal.ElapsedMilliseconds} ms ===");
            Console.WriteLine($"[TELEMETRIA-PV] =============================================================");

            response.EXITO = true;
            response.DOCENTRY = docEntry;
            response.MENSAJE = request.DOCSTATUS == "E"
                ? "Borrador guardado correctamente."
                : "Venta registrada correctamente.";
        }
        catch (Exception ex)
        {
            try { tran.Rollback(); } catch { }
            response.EXITO = false;
            response.MENSAJE = $"Error al guardar la venta: {ex.Message}";
            Console.WriteLine($"[TELEMETRIA-PV] ERROR: {ex.Message} (Tiempo hasta fallo: {swTotal.ElapsedMilliseconds} ms)");
        }

        return response;
    }

    private static string? ConvertirFecha(string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha)) return null;
        if (DateTime.TryParseExact(fecha, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("yyyy-MM-dd");
        return fecha;
    }

    private static string LimpiarSoloNumeros(string? valor, int maxLength)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;
        var soloNumeros = System.Text.RegularExpressions.Regex.Replace(valor, @"\D", "");
        return soloNumeros.Length <= maxLength ? soloNumeros : soloNumeros.Substring(0, maxLength);
    }

    private static string? FormatearColumnaNotaCredito(string? notaCredito, string? orinRecord)
    {
        // 1. Si disponemos de ORIN_RECORD (fuente de verdad de las NCs seleccionadas al guardar la venta),
        // construimos la columna NOTA_CREDITO con formato: NUMATCARD;MONTO_C| tomando siempre todo después del primer '-'
        if (!string.IsNullOrWhiteSpace(orinRecord))
        {
            try
            {
                var partes = orinRecord.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                var lista = new List<string>();
                foreach (var parte in partes)
                {
                    if (string.IsNullOrWhiteSpace(parte)) continue;
                    if (parte.Contains('|'))
                    {
                        // Formato: ESTADO|DOCENTRY|SALDO|NUMATCARD
                        var cols = parte.Split('|');
                        if (cols.Length >= 4)
                        {
                            if (cols[0].Trim() == "0") continue; // Si la NC está desactivada, no se incluye
                            var saldoStr = cols[2].Trim().Replace(',', '.');
                            decimal.TryParse(saldoStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal saldo);
                            var numAtCard = cols[3].Trim();
                            var limpio = LimpiarPrefijoNumAtCard(numAtCard);
                            if (!string.IsNullOrEmpty(limpio))
                            {
                                lista.Add($"{limpio};{saldo.ToString("0.00", CultureInfo.InvariantCulture)}");
                            }
                        }
                    }
                }
                if (lista.Count > 0)
                {
                    return TruncarTexto(string.Join("|", lista) + "|", 200);
                }
            }
            catch
            {
                // Fallback silencioso si el formato no coincide
            }
        }

        // 2. Si vino notaCredito explícito y no hubo orinRecord
        if (!string.IsNullOrWhiteSpace(notaCredito))
        {
            return TruncarTexto(notaCredito.Trim(), 200);
        }

        return null;
    }

    private static string? FormatearColumnaMerch(List<VentaDetalleDTO>? detallesMerch, string? merchRequest)
    {
        if (detallesMerch != null && detallesMerch.Count > 0)
        {
            var partes = new List<string>();
            foreach (var m in detallesMerch)
            {
                var cod = (m.ITEMCODE ?? string.Empty).Trim();
                var desc = (m.ITEMNAME ?? string.Empty).Trim();
                if (desc.StartsWith("[MERCH]", StringComparison.OrdinalIgnoreCase))
                {
                    desc = desc.Substring(7).Trim();
                }
                desc = desc.Replace(";", " ").Replace("|", " ");

                int cant = Convert.ToInt32(m.QUANTITY > 0 ? m.QUANTITY : 1);
                if (!string.IsNullOrEmpty(cod))
                {
                    partes.Add($"{cod};{desc};{cant}");
                }
            }

            if (partes.Count > 0)
            {
                return TruncarTexto(string.Join("|", partes) + "|", 4000);
            }
        }

        if (!string.IsNullOrWhiteSpace(merchRequest))
        {
            return TruncarTexto(merchRequest.Trim(), 4000);
        }

        return null;
    }

    private static string LimpiarPrefijoNumAtCard(string numAtCard)
    {
        if (string.IsNullOrWhiteSpace(numAtCard)) return string.Empty;
        var s = numAtCard.Trim();
        var idx = s.IndexOf('-');
        return idx >= 0 ? s.Substring(idx + 1).Trim() : s;
    }

    private async Task<int> InsertarCabecera(SqlConnection con, SqlTransaction tran, VentaGuardarRequestDTO request)
    {
        using var cmd = new SqlCommand("SOPH_SP_INS_UPD_SKODOCS", con, tran);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.AddWithValue("@OBJTYPE", request.OBJTYPE ?? "17");
        cmd.Parameters.AddWithValue("@WHSCODE", (object?)request.WHSCODE ?? string.Empty);
        cmd.Parameters.AddWithValue("@BINCODE", request.BINCODE);
        cmd.Parameters.AddWithValue("@DOCDATE", (object?)(request.DOCDATE) ?? string.Empty);
        cmd.Parameters.AddWithValue("@CARDCODE", (object?)request.CARDCODE ?? string.Empty);
        cmd.Parameters.AddWithValue("@CARDNAME", (object?)request.CARDNAME ?? string.Empty);
        cmd.Parameters.AddWithValue("@SLPCODE", request.SLPCODE);
        cmd.Parameters.AddWithValue("@SLPNAME", (object?)request.SLPNAME ?? string.Empty);
        cmd.Parameters.AddWithValue("@LICTRADNUM", (object?)request.LICTRADNUM ?? string.Empty);
        cmd.Parameters.AddWithValue("@COMMENTS", TruncarTexto(request.COMMENTS, 254));
        cmd.Parameters.AddWithValue("@ORIN_RECORD", (object?)request.ORIN_RECORD ?? string.Empty);
        cmd.Parameters.AddWithValue("@ORIN_TOTAL", request.ORIN_TOTAL);
        string? notaCreditoFinal = FormatearColumnaNotaCredito(request.NOTA_CREDITO, request.ORIN_RECORD);
        cmd.Parameters.AddWithValue("@NOTA_CREDITO", (object?)notaCreditoFinal ?? DBNull.Value);
        string? columnaMerchFinal = FormatearColumnaMerch(request.DETALLE?.Where(d => d.ES_MERCH).ToList(), request.MERCH);
        cmd.Parameters.AddWithValue("@MERCH", (object?)columnaMerchFinal ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@IMP_DELIVERY", request.IMP_DELIVERY);
        cmd.Parameters.AddWithValue("@IMP_DSCTO", request.IMP_DSCTO);
        cmd.Parameters.AddWithValue("@IMP_NET", request.IMP_NET);
        cmd.Parameters.AddWithValue("@DOCSTATUS", (object?)request.DOCSTATUS ?? "Z");
        cmd.Parameters.AddWithValue("@SENDSTATUS", "N");
        cmd.Parameters.AddWithValue("@DELIVERY_DATE", (object?)(request.DELIVERY_DATE) ?? string.Empty);
        cmd.Parameters.AddWithValue("@DELIVERY_TIME", (object?)request.DELIVERY_TIME ?? string.Empty);
        cmd.Parameters.AddWithValue("@DELIVERY_PLACE", (object?)request.DELIVERY_PLACE ?? string.Empty);
        cmd.Parameters.AddWithValue("@DELIVERY_ADDRESS", (object?)request.DELIVERY_ADDRESS ?? string.Empty);
        cmd.Parameters.AddWithValue("@DELIVERY_ADDRESS2", (object?)request.DELIVERY_ADDRESS2 ?? string.Empty);
        cmd.Parameters.AddWithValue("@DELIVERY_POINT", (object?)request.DELIVERY_POINT ?? string.Empty);
        cmd.Parameters.AddWithValue("@INVOICE_PLACE", (object?)request.INVOICE_PLACE ?? string.Empty);
        cmd.Parameters.AddWithValue("@INVOICE_ADDRESS", (object?)request.INVOICE_ADDRESS ?? string.Empty);
        cmd.Parameters.AddWithValue("@PRICE_LIST", (object?)request.PRICE_LIST?.Trim() ?? string.Empty);
        cmd.Parameters.AddWithValue("@DOCTYPE", (object?)request.DOCTYPE ?? string.Empty);
        cmd.Parameters.AddWithValue("@PAYFORM", (object?)request.PAYFORM ?? string.Empty);
        cmd.Parameters.AddWithValue("@AGENCY_DATA", TruncarTexto(request.AGENCY_DATA, 150));
        cmd.Parameters.AddWithValue("@PACKING_TYPE", (object?)request.PACKING_TYPE ?? string.Empty);
        cmd.Parameters.AddWithValue("@SEND_MODE", (object?)request.SEND_MODE ?? string.Empty);
        cmd.Parameters.AddWithValue("@SEND_NDOC", LimpiarSoloNumeros(request.SEND_NDOC, 25));
        cmd.Parameters.AddWithValue("@SEND_NAME", TruncarTexto(request.SEND_NAME, 50));
        cmd.Parameters.AddWithValue("@SEND_PHONE", LimpiarSoloNumeros(request.SEND_PHONE, 20));
        cmd.Parameters.AddWithValue("@SEND_PLACE", TruncarTexto(request.SEND_PLACE, 250));
        bool esActualizacion = request.DOCENTRY > 0;
        cmd.Parameters.AddWithValue("@PROCEED", esActualizacion ? "U" : "I");

        if (esActualizacion)
        {
            cmd.Parameters.AddWithValue("@DOCENTRY", request.DOCENTRY);
            try
            {
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException exSql)
            {
                if (exSql.Number == 8144 || exSql.Message.IndexOf("demasiados argumentos", StringComparison.OrdinalIgnoreCase) >= 0 || exSql.Message.IndexOf("too many arguments", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cmd.Parameters.Remove(cmd.Parameters["@MERCH"]);
                    await cmd.ExecuteNonQueryAsync();
                }
                else
                {
                    throw;
                }
            }
            return request.DOCENTRY;
        }
        else
        {
            var docEntryParam = new SqlParameter("@DOCENTRY", SqlDbType.Int);
            docEntryParam.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(docEntryParam);

            try
            {
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException exSql)
            {
                if (exSql.Number == 8144 || exSql.Message.IndexOf("demasiados argumentos", StringComparison.OrdinalIgnoreCase) >= 0 || exSql.Message.IndexOf("too many arguments", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cmd.Parameters.Remove(cmd.Parameters["@MERCH"]);
                    await cmd.ExecuteNonQueryAsync();
                }
                else
                {
                    throw;
                }
            }

            return Convert.ToInt32(docEntryParam.Value);
        }
    }

    private async Task InsertarDetallesYLotesBatch(SqlConnection con, SqlTransaction tran, int docEntry, List<VentaDetalleDTO> detalles)
    {
        if (detalles == null || detalles.Count == 0) return;

        // Si la orden tuviera una cantidad muy alta de ítems (> 40), procesamos en bloques
        // para no exceder el límite seguro de parámetros de SQL Server (2,100 parámetros por lote).
        const int batchSize = 40;
        for (int b = 0; b < detalles.Count; b += batchSize)
        {
            var chunk = detalles.Skip(b).Take(batchSize).ToList();
            using var cmd = new SqlCommand();
            cmd.Connection = con;
            cmd.Transaction = tran;
            cmd.CommandType = CommandType.Text;

            var sbSql = new StringBuilder();
            int pIndex = 0;

            foreach (var detalle in chunk)
            {
                int lineId = detalle.LINE_ID;
                string pDoc = $"@d_doc_{pIndex}";
                string pLine = $"@d_line_{pIndex}";
                string pItem = $"@d_item_{pIndex}";
                string pName = $"@d_name_{pIndex}";
                string pCodeBars = $"@d_cb_{pIndex}";
                string pQty = $"@d_qty_{pIndex}";
                string pPrice = $"@d_price_{pIndex}";
                string pDsct = $"@d_dsct_{pIndex}";
                string pIgv = $"@d_igv_{pIndex}";
                string pTotal = $"@d_tot_{pIndex}";
                string pForSale = $"@d_sale_{pIndex}";
                string pUom = $"@d_uom_{pIndex}";
                string pQtyUom = $"@d_qtyu_{pIndex}";
                string pTotUom = $"@d_totu_{pIndex}";
                string pPrcUom = $"@d_prcu_{pIndex}";
                string pUgp = $"@d_ugp_{pIndex}";
                string pPrcBef = $"@d_prcb_{pIndex}";
                string pList = $"@d_list_{pIndex}";
                string pGif = $"@d_gif_{pIndex}";
                string pDsc = $"@d_dsc_{pIndex}";

                sbSql.AppendLine($"EXEC SOPH_SP_INS_SKDOCS1 @DOCENTRY={pDoc}, @LINE_ID={pLine}, @ITEMCODE={pItem}, @ITEMNAME={pName}, @CODEBARS={pCodeBars}, @QUANTITY={pQty}, @PRICE={pPrice}, @DSCT_PERCENT={pDsct}, @IGV_AFECT={pIgv}, @LINE_TOTAL={pTotal}, @FORSALE={pForSale}, @UOMENTRY={pUom}, @QUANTITY_UOM={pQtyUom}, @TOTAL_UOM={pTotUom}, @PRICE_UOM={pPrcUom}, @UGPENTRY={pUgp}, @PRICE_BEF={pPrcBef}, @PRICE_LIST={pList}, @WMS_GIF={pGif}, @WMS_DSC={pDsc};");

                var esAfecto = detalle.IGV_AFECT?.Trim().ToUpperInvariant() switch
                {
                    "S" or "Y" or "IGV" => true,
                    "N" or "IGV_EX" or "EX" or "INA" or "NO" => false,
                    _ => true
                };
                var precioSinIgv = esAfecto
                    ? Math.Round(detalle.PRICE / 1.18m, 10)
                    : detalle.PRICE;

                var igvAfect = detalle.IGV_AFECT?.Trim().ToUpperInvariant() switch
                {
                    "S" or "Y" or "IGV" => "IGV",
                    "N" or "IGV_EX" or "EX" or "INA" or "NO" => "IGV_EX",
                    _ => !string.IsNullOrWhiteSpace(detalle.IGV_AFECT) ? detalle.IGV_AFECT.Trim() : "IGV"
                };

                cmd.Parameters.AddWithValue(pDoc, docEntry);
                cmd.Parameters.AddWithValue(pLine, lineId);
                cmd.Parameters.AddWithValue(pItem, (object?)detalle.ITEMCODE ?? string.Empty);
                cmd.Parameters.AddWithValue(pName, (object?)detalle.ITEMNAME ?? string.Empty);
                cmd.Parameters.AddWithValue(pCodeBars, (object?)detalle.CODEBARS ?? string.Empty);
                cmd.Parameters.AddWithValue(pQty, detalle.QUANTITY);
                cmd.Parameters.AddWithValue(pPrice, precioSinIgv);
                cmd.Parameters.AddWithValue(pDsct, detalle.DSCT_PERCENT);
                cmd.Parameters.AddWithValue(pIgv, igvAfect);
                cmd.Parameters.AddWithValue(pTotal, detalle.LINE_TOTAL);
                cmd.Parameters.AddWithValue(pForSale, detalle.FORSALE);
                cmd.Parameters.AddWithValue(pUom, detalle.UOMENTRY);
                cmd.Parameters.AddWithValue(pQtyUom, detalle.QUANTITY_UOM > 0 ? detalle.QUANTITY_UOM : detalle.QUANTITY);
                cmd.Parameters.AddWithValue(pTotUom, detalle.TOTAL_UOM > 0 ? detalle.TOTAL_UOM : detalle.QUANTITY);
                cmd.Parameters.AddWithValue(pPrcUom, detalle.PRICE_UOM > 0 ? detalle.PRICE_UOM : precioSinIgv);
                cmd.Parameters.AddWithValue(pUgp, detalle.UGPENTRY > 0 ? detalle.UGPENTRY : detalle.UOMENTRY);
                cmd.Parameters.AddWithValue(pPrcBef, detalle.PRICE_BEF > 0 ? detalle.PRICE_BEF : precioSinIgv);
                cmd.Parameters.AddWithValue(pList, (object?)detalle.PRICE_LIST?.Trim() ?? string.Empty);
                cmd.Parameters.AddWithValue(pGif, (object?)(detalle.WMS_GIF ?? "NO") ?? string.Empty);
                cmd.Parameters.AddWithValue(pDsc, detalle.WMS_DSC);

                int lIndex = 0;
                foreach (var lote in detalle.LOTES)
                {
                    string pLDoc = $"@l_doc_{pIndex}_{lIndex}";
                    string pLLineH = $"@l_lh_{pIndex}_{lIndex}";
                    string pLLineId = $"@l_lid_{pIndex}_{lIndex}";
                    string pLItem = $"@l_item_{pIndex}_{lIndex}";
                    string pLQty = $"@l_qty_{pIndex}_{lIndex}";
                    string pLSys = $"@l_sys_{pIndex}_{lIndex}";
                    string pLDist = $"@l_dist_{pIndex}_{lIndex}";

                    sbSql.AppendLine($"EXEC SOPH_SP_INS_SKDOCS2 @DOCENTRY={pLDoc}, @LINE_HEADER={pLLineH}, @LINE_ID={pLLineId}, @ITEMCODE={pLItem}, @QUANTITY={pLQty}, @SYSNUMBER={pLSys}, @DISTNUMBER={pLDist};");

                    cmd.Parameters.AddWithValue(pLDoc, docEntry);
                    cmd.Parameters.AddWithValue(pLLineH, lineId);
                    cmd.Parameters.AddWithValue(pLLineId, 0);
                    cmd.Parameters.AddWithValue(pLItem, (object?)lote.ITEMCODE ?? string.Empty);
                    cmd.Parameters.AddWithValue(pLQty, lote.QUANTITY);
                    cmd.Parameters.AddWithValue(pLSys, (object?)lote.SYSNUMBER ?? string.Empty);
                    cmd.Parameters.AddWithValue(pLDist, (object?)lote.DISTNUMBER ?? string.Empty);

                    lIndex++;
                }

                pIndex++;
            }

            cmd.CommandText = sbSql.ToString();
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private async Task InsertarDetalle(SqlConnection con, SqlTransaction tran, int docEntry, VentaDetalleDTO detalle)
    {
        using var cmd = new SqlCommand("SOPH_SP_INS_SKDOCS1", con, tran);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
        cmd.Parameters.AddWithValue("@LINE_ID", detalle.LINE_ID);
        cmd.Parameters.AddWithValue("@ITEMCODE", (object?)detalle.ITEMCODE ?? string.Empty);
        cmd.Parameters.AddWithValue("@ITEMNAME", (object?)detalle.ITEMNAME ?? string.Empty);
        cmd.Parameters.AddWithValue("@CODEBARS", (object?)detalle.CODEBARS ?? string.Empty);
        cmd.Parameters.AddWithValue("@QUANTITY", detalle.QUANTITY);
        var esAfecto = detalle.IGV_AFECT?.Trim().ToUpperInvariant() switch
        {
            "S" or "Y" or "IGV" => true,
            "N" or "IGV_EX" or "EX" or "INA" or "NO" => false,
            _ => true
        };
        var precioSinIgv = esAfecto
            ? Math.Round(detalle.PRICE / 1.18m, 10)
            : detalle.PRICE;
        cmd.Parameters.AddWithValue("@PRICE", precioSinIgv);
        cmd.Parameters.AddWithValue("@DSCT_PERCENT", detalle.DSCT_PERCENT);
        var igvAfect = detalle.IGV_AFECT?.Trim().ToUpperInvariant() switch
        {
            "S" or "Y" or "IGV" => "IGV",
            "N" or "IGV_EX" or "EX" or "INA" or "NO" => "IGV_EX",
            _ => !string.IsNullOrWhiteSpace(detalle.IGV_AFECT) ? detalle.IGV_AFECT.Trim() : "IGV"
        };
        cmd.Parameters.AddWithValue("@IGV_AFECT", igvAfect);
        cmd.Parameters.AddWithValue("@LINE_TOTAL", detalle.LINE_TOTAL);
        cmd.Parameters.AddWithValue("@FORSALE", detalle.FORSALE);
        cmd.Parameters.AddWithValue("@UOMENTRY", detalle.UOMENTRY);
        cmd.Parameters.AddWithValue("@QUANTITY_UOM", detalle.QUANTITY_UOM > 0 ? detalle.QUANTITY_UOM : detalle.QUANTITY);
        cmd.Parameters.AddWithValue("@TOTAL_UOM", detalle.TOTAL_UOM > 0 ? detalle.TOTAL_UOM : detalle.QUANTITY);
        cmd.Parameters.AddWithValue("@PRICE_UOM",
            detalle.PRICE_UOM > 0 ? detalle.PRICE_UOM : precioSinIgv);
        cmd.Parameters.AddWithValue("@UGPENTRY", detalle.UGPENTRY > 0 ? detalle.UGPENTRY : detalle.UOMENTRY);
        cmd.Parameters.AddWithValue("@PRICE_BEF",
            detalle.PRICE_BEF > 0 ? detalle.PRICE_BEF : precioSinIgv);
        cmd.Parameters.AddWithValue("@PRICE_LIST", (object?)detalle.PRICE_LIST?.Trim() ?? string.Empty);
        cmd.Parameters.AddWithValue("@WMS_GIF", (object?)(detalle.WMS_GIF ?? "NO") ?? string.Empty);
        cmd.Parameters.AddWithValue("@WMS_DSC", detalle.WMS_DSC);

        await cmd.ExecuteNonQueryAsync();
    }

    private async Task InsertarLote(SqlConnection con, SqlTransaction tran, int docEntry, int lineHeader, VentaLoteDTO lote)
    {
        using var cmd = new SqlCommand("SOPH_SP_INS_SKDOCS2", con, tran);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
        cmd.Parameters.AddWithValue("@LINE_HEADER", lineHeader);
        cmd.Parameters.AddWithValue("@LINE_ID", 0);
        cmd.Parameters.AddWithValue("@ITEMCODE", (object?)lote.ITEMCODE ?? string.Empty);
        cmd.Parameters.AddWithValue("@QUANTITY", lote.QUANTITY);
        cmd.Parameters.AddWithValue("@SYSNUMBER", (object?)lote.SYSNUMBER ?? string.Empty);
        cmd.Parameters.AddWithValue("@DISTNUMBER", (object?)lote.DISTNUMBER ?? string.Empty);

        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<int> FinalizarDocumento(SqlConnection con, SqlTransaction tran, int docEntry)
    {
        using var cmd = new SqlCommand("SOPH_SP_DC_SKODOCS", con, tran);
        cmd.CommandType = CommandType.StoredProcedure;

        var docEntryParam = new SqlParameter("@DOCENTRY", Convert.ToInt32(docEntry));
        docEntryParam.Direction = ParameterDirection.InputOutput;
        cmd.Parameters.Add(docEntryParam);

        await cmd.ExecuteNonQueryAsync();

        return Convert.ToInt32(docEntryParam.Value);
    }

    public async Task<int?> ObtenerVendedorPorDocEntry(int docEntry, int docEntrySap = 0)
    {
        if (docEntry <= 0 && docEntrySap <= 0) return null;

        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        const string sql = @"
            SELECT TOP 1 SLPCODE 
            FROM T_SK_ODOCS WITH (NOLOCK)
            WHERE (@DocEntry > 0 AND @DocEntrySap > 0 AND DOCENTRY = @DocEntry AND DOCENTRY_SAP = @DocEntrySap)
               OR (@DocEntry > 0 AND @DocEntrySap <= 0 AND DOCENTRY = @DocEntry)
               OR (@DocEntry <= 0 AND @DocEntrySap > 0 AND DOCENTRY_SAP = @DocEntrySap)";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@DocEntry", docEntry);
        cmd.Parameters.AddWithValue("@DocEntrySap", docEntrySap);

        var val = await cmd.ExecuteScalarAsync();
        if (val != null && val != DBNull.Value && int.TryParse(val.ToString(), out int slpCode))
        {
            return slpCode;
        }

        // Fallback a SAP HANA si la orden solo tiene DocEntrySap y no está en la base local
        if (docEntrySap > 0)
        {
            try
            {
                var commandText = "SELECT \"SlpCode\" FROM \"ORDR\" WHERE \"DocEntry\" = ? LIMIT 1";
                var lista = await _hana.QueryListAsync<int>(
                    commandText,
                    reader => reader.IsDBNull(0) ? 0 : Convert.ToInt32(reader.GetValue(0)),
                    CommandType.Text,
                    _hana.CreateParameter("p1", docEntrySap)
                );
                if (lista != null && lista.Count > 0)
                {
                    return lista[0];
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ObtenerVendedorPorDocEntry] Fallback SAP HANA: {ex.Message}");
            }
        }

        return null;
    }

    public async Task<List<VentaListaDTO>> ListarVentas(VentaBusquedaFiltroDTO filtro)
    {
        var condiciones = new List<string>();
        condiciones.Add("T0.OBJTYPE = 17");

        var termCliente = (filtro.CLIENTE ?? "").Replace("'", "''");
        condiciones.Add($"(T0.CARDNAME LIKE '%{termCliente}%' OR T0.LICTRADNUM LIKE '%{termCliente}%')");

        if (!string.IsNullOrWhiteSpace(filtro.VENDEDOR) && !filtro.VENDEDOR.Equals("-1"))
        {
            var term = filtro.VENDEDOR.Replace("'", "''");
            condiciones.Add($"T0.SLPCODE='{term}'");
        }

        return await _sql.QueryListAsync(
            "SOPH_SP_LST_SKDOCS",
            MapVentaLista,
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", ""),
            _sql.CreateParameter("@DOCDATE", (object?)ConvertirFechaADateTime(filtro.FECHA_INICIO) ?? DBNull.Value),
            _sql.CreateParameter("@DOCDATEE", (object?)ConvertirFechaADateTime(filtro.FECHA_FIN) ?? DBNull.Value),
            _sql.CreateParameter("@CONDITION", string.Join(" AND ", condiciones)),
            _sql.CreateParameter("@PROCEED", "B")
        );
    }

    private static VentaListaDTO MapVentaLista(DbDataReader reader)
    {
        int ordCardName = reader.GetOrdinal("CARDNAME");
        int ordLicTradNum = reader.GetOrdinal("LICTRADNUM");
        int ordDocDate = reader.GetOrdinal("DOCDATE");
        int ordSlpName = reader.GetOrdinal("SLPNAME");
        int ordWhsCode = reader.GetOrdinal("WHSCODE");
        int ordComments = reader.GetOrdinal("COMMENTS");
        int ordDeliveryPoint = reader.GetOrdinal("DELIVERY_POINT");
        int ordImpNet = reader.GetOrdinal("IMP_NET");
        int ordDocNumSap = reader.GetOrdinal("DOCNUM_SAP");
        int ordStat = reader.GetOrdinal("STAT");
        int ordDocEntry = reader.GetOrdinal("DOCENTRY");
        int ordDocStatus = reader.GetOrdinal("DOCSTATUS");
        int ordDocEntrySap = reader.GetOrdinal("DOCENTRY_SAP");
        int ordDocEntryOwtr = reader.GetOrdinal("DOCENTRY_OWTR");

        return new VentaListaDTO
        {
            CLIENTE = reader.IsDBNull(ordCardName) ? null : reader.GetString(ordCardName),
            RUC_DNI = reader.IsDBNull(ordLicTradNum) ? null : reader.GetString(ordLicTradNum),
            FECHA = reader.IsDBNull(ordDocDate) ? null : FormatearFechaDocDate(reader.GetValue(ordDocDate)),
            VENDEDOR = reader.IsDBNull(ordSlpName) ? null : reader.GetString(ordSlpName),
            ALMACEN = reader.IsDBNull(ordWhsCode) ? null : reader.GetString(ordWhsCode),
            COMENTARIO = reader.IsDBNull(ordComments) ? null : reader.GetString(ordComments),
            LUGAR_ENTREGA = reader.IsDBNull(ordDeliveryPoint) ? null : reader.GetString(ordDeliveryPoint),
            TOTAL = reader.IsDBNull(ordImpNet) ? 0 : reader.GetDecimal(ordImpNet),
            NROSAP = reader.IsDBNull(ordDocNumSap) ? null : reader.GetString(ordDocNumSap),
            ESTADO_ENVIO = reader.IsDBNull(ordStat) ? null : reader.GetString(ordStat),
            DOCENTRY = reader.IsDBNull(ordDocEntry) ? 0 : reader.GetInt32(ordDocEntry),
            DOCSTATUS = reader.IsDBNull(ordDocStatus) ? null : reader.GetString(ordDocStatus),
            DOCENTRY_SAP = reader.IsDBNull(ordDocEntrySap) ? 0 : reader.GetInt32(ordDocEntrySap),
            DOCENTRY_OWTR = reader.IsDBNull(ordDocEntryOwtr) ? 0 : reader.GetInt32(ordDocEntryOwtr),
            ORIN_RECORD = TryGetString(reader, "ORIN_RECORD"),
            MERCH = TryGetString(reader, "MERCH")
        };
    }

    private static string? FormatearFechaDocDate(object? valor)
    {
        if (valor == null || valor == DBNull.Value) return null;
        if (valor is DateTime dt)
            return dt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (DateTime.TryParse(valor.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtParsed))
            return dtParsed.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (DateTime.TryParse(valor.ToString(), out var dtDefault))
            return dtDefault.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return valor.ToString();
    }

    private static DateTime? ConvertirFechaADateTime(string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha)) return null;
        if (DateTime.TryParseExact(fecha, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt;
        return null;
    }

    public async Task<VentaCargarResponseDTO?> CargarVenta(int docEntry)
    {
        var header = await _sql.QuerySingleOrDefaultAsync(
            "SOPH_SP_LST_SKDOCS",
            MapVentaCargarHeader,
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry),
            _sql.CreateParameter("@DOCDATE", DBNull.Value),
            _sql.CreateParameter("@DOCDATEE", DBNull.Value),
            _sql.CreateParameter("@CONDITION", ""),
            _sql.CreateParameter("@PROCEED", "F")
        );

        if (header is null) return null;

        var detalle = await _sql.QueryListAsync(
            "SOPH_SP_LST_SKDOCS",
            MapVentaDetalleCargado,
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry),
            _sql.CreateParameter("@DOCDATE", DBNull.Value),
            _sql.CreateParameter("@DOCDATEE", DBNull.Value),
            _sql.CreateParameter("@CONDITION", ""),
            _sql.CreateParameter("@PROCEED", "D")
        );

        var lotes = await _sql.QueryListAsync(
            "SOPH_SP_LST_SKDOCS",
            MapVentaLoteCargado,
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry),
            _sql.CreateParameter("@DOCDATE", DBNull.Value),
            _sql.CreateParameter("@DOCDATEE", DBNull.Value),
            _sql.CreateParameter("@CONDITION", ""),
            _sql.CreateParameter("@PROCEED", "L")
        );

        foreach (var d in detalle)
        {
            d.LOTES = lotes
                .Where(l => l.LINE_HEADER == d.LINE_ID && l.ITEMCODE == d.ITEMCODE)
                .ToList();
        }

        // Cargar líneas de Merchandising asociadas desde T_SK_DOCS_MERCH
        try
        {
            var merchItems = await _sql.QueryListAsync(
                "dbo.CBF_SP_PV_LISTAR_MERCH_ORDEN",
                reader => new VentaDetalleCargadoDTO
                {
                    LINE_ID = detalle.Count + (reader.IsDBNull(reader.GetOrdinal("LineId")) ? 1 : Convert.ToInt32(reader["LineId"])),
                    ITEMCODE = reader.IsDBNull(reader.GetOrdinal("ItemCode")) ? "" : reader["ItemCode"].ToString(),
                    ITEMNAME = reader.IsDBNull(reader.GetOrdinal("ItemName")) ? "" : reader["ItemName"].ToString(),
                    CODEBARS = "-",
                    QUANTITY = reader.IsDBNull(reader.GetOrdinal("Quantity")) ? 1 : Convert.ToInt32(reader["Quantity"]),
                    PRICE = 0m,
                    DSCT_PERCENT = 0m,
                    IGV_AFECT = "EXO",
                    LINE_TOTAL = 0m,
                    UOMENTRY = 0,
                    UGPENTRY = 0,
                    PRICE_UOM = 0m,
                    PRICE_BEF = 0m,
                    PRICE_LIST = "0",
                    WMS_GIF = "S",
                    WMS_DSC = 0m,
                    FORSALE = Enumerable.Range(0, reader.FieldCount).Any(i => string.Equals(reader.GetName(i), "StockDisponible", StringComparison.OrdinalIgnoreCase)) && !reader.IsDBNull(reader.GetOrdinal("StockDisponible"))
                        ? Convert.ToDecimal(reader["StockDisponible"])
                        : 0m,
                    UMD_NOMBRE = reader.IsDBNull(reader.GetOrdinal("Uom")) ? "UND" : reader["Uom"].ToString(),
                    UMD_FACTOR = 1m,
                    FECHA_VENCIMIENTO = "",
                    TIPO_CONTROLADO = "01",
                    ES_MERCH = true,
                    ID_ARTICULO_MERCH = reader.IsDBNull(reader.GetOrdinal("IdArticuloMerch")) ? 0 : Convert.ToInt32(reader["IdArticuloMerch"]),
                    OBSERVACION_MERCH = reader.IsDBNull(reader.GetOrdinal("Observacion")) ? "" : reader["Observacion"].ToString(),
                    LOTES = new List<VentaLoteCargadoDTO>()
                },
                TipoConexionSql.POS,
                CommandType.StoredProcedure,
                _sql.CreateParameter("@DOCENTRY", docEntry)
            );

            if (merchItems != null && merchItems.Count > 0)
            {
                detalle.AddRange(merchItems);
            }
        }
        catch (Exception exMerch)
        {
            Console.WriteLine($"[MERCH-CARGAR] Advertencia al listar merchandising para DocEntry {docEntry}: {exMerch.Message}");
        }

        header.DETALLE = detalle;
        return header;
    }

    public async Task<VentaCargarResponseDTO?> VerVenta(int docEntry)
    {
        var venta = await CargarVenta(docEntry);
        if (venta == null || venta.DETALLE == null || venta.DETALLE.Count == 0)
            return venta;

        try
        {
            var codigos = venta.DETALLE
                .Where(d => !d.ES_MERCH && !string.IsNullOrWhiteSpace(d.ITEMCODE))
                .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            var whsCode = venta.WHSCODE ?? "";

            var taskUmds = BuscarUmdsArticulosBatch(codigos);
            Func<string, Task<(string ItemCode, List<LoteDisponibleSapDTO> Lotes)>> obtenerLotesFn = async cod =>
            {
                try
                {
                    var lotes = await BuscarLotesArticulo(cod, whsCode);
                    return (ItemCode: cod, Lotes: lotes ?? new List<LoteDisponibleSapDTO>());
                }
                catch
                {
                    return (ItemCode: cod, Lotes: new List<LoteDisponibleSapDTO>());
                }
            };
            var tasksLotes = codigos.Select(obtenerLotesFn).ToList();

            await Task.WhenAll(taskUmds, Task.WhenAll(tasksLotes));

            var dictUmds = await taskUmds;
            var chunkLotes = await Task.WhenAll(tasksLotes);
            var dictLotes = chunkLotes.ToDictionary(x => x.ItemCode, x => x.Lotes, StringComparer.OrdinalIgnoreCase);


            foreach (var d in venta.DETALLE)
            {
                var itemCodeUpper = (d.ITEMCODE ?? "").Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(itemCodeUpper) && dictUmds.TryGetValue(itemCodeUpper, out var listUmds))
                {
                    var umd = listUmds.FirstOrDefault(u => u.CODIGO_UMD == d.UOMENTRY) ?? listUmds.FirstOrDefault();
                    if (umd != null)
                    {
                        d.UMD_NOMBRE = umd.NOMBRE;
                        d.UMD_FACTOR = umd.FACTOR;
                    }
                }
                if (string.IsNullOrWhiteSpace(d.UMD_NOMBRE))
                {
                    d.UMD_NOMBRE = "PZA";
                }

                if (dictLotes.TryGetValue(itemCodeUpper, out var listLotes) && listLotes.Count > 0)
                {
                    if (d.LOTES != null && d.LOTES.Count > 0)
                    {
                        var lotesCoincidentes = listLotes
                            .Where(l => d.LOTES.Any(dl =>
                                (!string.IsNullOrWhiteSpace(dl.DISTNUMBER) && string.Equals(dl.DISTNUMBER.Trim(), (l.DISTNUMBER ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ||
                                (!string.IsNullOrWhiteSpace(dl.SYSNUMBER) && string.Equals(dl.SYSNUMBER.Trim(), (l.SYSNUMBER ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                            ))
                            .Where(l => !string.IsNullOrWhiteSpace(l.FECHA_VENCIMIENTO))
                            .ToList();

                        if (lotesCoincidentes.Count > 0)
                        {
                            d.FECHA_VENCIMIENTO = lotesCoincidentes
                                .Select(l => l.FECHA_VENCIMIENTO)
                                .OrderBy(f => ConvertirFechaADateTime(f) ?? DateTime.MaxValue)
                                .FirstOrDefault();
                        }
                    }

                    if (string.IsNullOrWhiteSpace(d.FECHA_VENCIMIENTO))
                    {
                        d.FECHA_VENCIMIENTO = listLotes
                            .Where(l => !string.IsNullOrWhiteSpace(l.FECHA_VENCIMIENTO))
                            .Select(l => l.FECHA_VENCIMIENTO)
                            .OrderBy(f => ConvertirFechaADateTime(f) ?? DateTime.MaxValue)
                            .FirstOrDefault();
                    }
                }
            }

            var lineasSinFecha = venta.DETALLE
                .Where(d => !d.ES_MERCH && string.IsNullOrWhiteSpace(d.FECHA_VENCIMIENTO) && !string.IsNullOrWhiteSpace(d.ITEMCODE))
                .ToList();

            if (lineasSinFecha.Count > 0)
            {
                var codsSinFecha = lineasSinFecha
                    .Select(d => d.ITEMCODE!.Trim().ToUpperInvariant())
                    .Distinct()
                    .ToList();

                var dictObtn = await ObtenerFechasLotesObtn(codsSinFecha);
                foreach (var d in lineasSinFecha)
                {
                    var itemCodeUpper = (d.ITEMCODE ?? "").Trim().ToUpperInvariant();
                    if (dictObtn.TryGetValue(itemCodeUpper, out var listObtn) && listObtn.Count > 0)
                    {
                        if (d.LOTES != null && d.LOTES.Count > 0)
                        {
                            var match = listObtn.FirstOrDefault(lo => d.LOTES.Any(dl =>
                                (!string.IsNullOrWhiteSpace(dl.DISTNUMBER) && string.Equals(dl.DISTNUMBER.Trim(), (lo.DISTNUMBER ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ||
                                (!string.IsNullOrWhiteSpace(dl.SYSNUMBER) && string.Equals(dl.SYSNUMBER.Trim(), (lo.SYSNUMBER ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                            ));

                            if (match != null && !string.IsNullOrWhiteSpace(match.FECHA_VENCIMIENTO))
                            {
                                d.FECHA_VENCIMIENTO = match.FECHA_VENCIMIENTO;
                            }
                        }

                        if (string.IsNullOrWhiteSpace(d.FECHA_VENCIMIENTO))
                        {
                            d.FECHA_VENCIMIENTO = listObtn
                                .Where(lo => !string.IsNullOrWhiteSpace(lo.FECHA_VENCIMIENTO))
                                .Select(lo => lo.FECHA_VENCIMIENTO)
                                .OrderBy(f => ConvertirFechaADateTime(f) ?? DateTime.MaxValue)
                                .FirstOrDefault();
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PuntoVenta] Advertencia al enriquecer lotes/UMDs en VerVenta: {ex.Message}");
        }

        return venta;
    }

    private async Task<Dictionary<string, List<LoteDisponibleSapDTO>>> ObtenerFechasLotesObtn(List<string> codigos)
    {
        var resultado = new Dictionary<string, List<LoteDisponibleSapDTO>>(StringComparer.OrdinalIgnoreCase);
        if (codigos == null || codigos.Count == 0) return resultado;

        try
        {
            var chunks = codigos.Chunk(500).ToList();
            foreach (var chunk in chunks)
            {
                var cods = string.Join("','", chunk.Select(c => c.Replace("'", "''")));
                var sql = $@"
                    SELECT 
                        T0.""ItemCode"" AS ""ITEMCODE"",
                        CAST(T0.""AbsEntry"" AS VARCHAR(50)) AS ""SYSNUMBER"",
                        T0.""DistNumber"" AS ""DISTNUMBER"",
                        TO_VARCHAR(T0.""ExpDate"", 'DD/MM/YYYY') AS ""FECHA_VENCIMIENTO""
                    FROM ""{_hana.CompanyDB}"".""OBTN"" T0
                    WHERE T0.""ItemCode"" IN ('{cods}')
                      AND T0.""ExpDate"" IS NOT NULL
                    ORDER BY T0.""ExpDate"" ASC";

                var lista = await _hana.QueryListAsync(
                    sql,
                    reader =>
                    {
                        int ordItem = reader.GetOrdinal("ITEMCODE");
                        int ordSys = reader.GetOrdinal("SYSNUMBER");
                        int ordDist = reader.GetOrdinal("DISTNUMBER");
                        int ordExp = reader.GetOrdinal("FECHA_VENCIMIENTO");

                        var itemCode = reader.IsDBNull(ordItem) ? "" : reader.GetString(ordItem).Trim().ToUpperInvariant();
                        var lote = new LoteDisponibleSapDTO
                        {
                            SYSNUMBER = reader.IsDBNull(ordSys) ? null : reader.GetValue(ordSys).ToString(),
                            DISTNUMBER = reader.IsDBNull(ordDist) ? null : reader.GetString(ordDist),
                            FECHA_VENCIMIENTO = reader.IsDBNull(ordExp) ? null : reader.GetValue(ordExp).ToString()
                        };

                        return (ItemCode: itemCode, Lote: lote);
                    },
                    CommandType.Text
                );

                foreach (var (itemCode, lote) in lista)
                {
                    if (!string.IsNullOrEmpty(itemCode))
                    {
                        if (!resultado.TryGetValue(itemCode, out var list))
                        {
                            list = new List<LoteDisponibleSapDTO>();
                            resultado[itemCode] = list;
                        }
                        list.Add(lote);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PuntoVenta] Fallback en ObtenerFechasLotesObtn: {ex.Message}");
        }

        return resultado;
    }

    public async Task<List<LogImportadorDTO>> ListarLogImportador(int docEntry)
    {
        return await _sql.QueryListAsync(
            "SOPH_SP_LST_LOG_IMPORTADOR",
            MapLogImportador,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry)
        );
    }

    private static LogImportadorDTO MapLogImportador(DbDataReader reader)
    {
        int ordId = reader.GetOrdinal("ID");
        int ordOv = reader.GetOrdinal("OV");
        int ordDocEntry = reader.GetOrdinal("DOC_ENTRY");
        int ordFechaHora = reader.GetOrdinal("FECHA_HORA");
        int ordDescripcion = reader.GetOrdinal("DESCRIPCION");
        int ordTipoError = reader.GetOrdinal("TIPO_ERROR");
        int ordRucCliente = reader.GetOrdinal("RUC_CLIENTE");
        int ordNombreCliente = reader.GetOrdinal("NOMBRE_CLIENTE");
        int ordUsuarioCreacion = reader.GetOrdinal("USUARIO_CREACION");
        int ordMontoTotal = reader.GetOrdinal("MONTO_TOTAL");

        return new LogImportadorDTO
        {
            ID = reader.IsDBNull(ordId) ? null : reader.GetInt32(ordId),
            OV = reader.IsDBNull(ordOv) ? null : reader.GetString(ordOv),
            DOC_ENTRY = reader.IsDBNull(ordDocEntry) ? null : reader.GetInt32(ordDocEntry),
            FECHA_HORA = reader.IsDBNull(ordFechaHora) ? null : FormatearFechaHoraDocDate(reader.GetValue(ordFechaHora)),
            DESCRIPCION = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
            TIPO_ERROR = reader.IsDBNull(ordTipoError) ? null : reader.GetString(ordTipoError),
            RUC_CLIENTE = reader.IsDBNull(ordRucCliente) ? null : reader.GetString(ordRucCliente),
            NOMBRE_CLIENTE = reader.IsDBNull(ordNombreCliente) ? null : reader.GetString(ordNombreCliente),
            USUARIO_CREACION = reader.IsDBNull(ordUsuarioCreacion) ? null : reader.GetString(ordUsuarioCreacion),
            MONTO_TOTAL = reader.IsDBNull(ordMontoTotal) ? null : reader.GetDecimal(ordMontoTotal)
        };
    }

    private static string? FormatearFechaHoraDocDate(object? valor)
    {
        if (valor == null || valor == DBNull.Value) return null;
        if (valor is DateTime dt)
            return dt.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        if (DateTime.TryParse(valor.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtParsed))
            return dtParsed.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        if (DateTime.TryParse(valor.ToString(), out var dtDefault))
            return dtDefault.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        return valor.ToString();
    }

    private static VentaCargarResponseDTO MapVentaCargarHeader(DbDataReader reader)
    {
        int ordDocEntry = reader.GetOrdinal("DOCENTRY");
        int ordCardCode = reader.GetOrdinal("CARDCODE");
        int ordCardName = reader.GetOrdinal("CARDNAME");
        int ordLicTradNum = reader.GetOrdinal("LICTRADNUM");
        int ordSlpCode = reader.GetOrdinal("SLPCODE");
        int ordSlpName = reader.GetOrdinal("SLPNAME");
        int ordWhsCode = reader.GetOrdinal("WHSCODE");
        int ordDocDate = reader.GetOrdinal("DOCDATE");
        int ordComments = reader.GetOrdinal("COMMENTS");
        int ordImpDelivery = reader.GetOrdinal("IMP_DELIVERY");
        int ordImpDscto = reader.GetOrdinal("IMP_DSCTO");
        int ordImpNet = reader.GetOrdinal("IMP_NET");
        int ordPriceList = reader.GetOrdinal("PRICE_LIST");
        int ordDocType = reader.GetOrdinal("DOCTYPE");
        int ordPayForm = reader.GetOrdinal("PAYFORM");
        int ordPackingType = reader.GetOrdinal("PACKING_TYPE");
        int ordSendMode = reader.GetOrdinal("SEND_MODE");
        int ordDeliveryDate = reader.GetOrdinal("DELIVERY_DATE");
        int ordDeliveryTime = reader.GetOrdinal("DELIVERY_TIME");
        int ordDeliveryPoint = reader.GetOrdinal("DELIVERY_POINT");
        int ordDeliveryAddress = reader.GetOrdinal("DELIVERY_ADDRESS");
        int ordInvoicePlace = reader.GetOrdinal("INVOICE_PLACE");
        int ordInvoiceAddress = reader.GetOrdinal("INVOICE_ADDRESS");
        int ordDeliveryPlace = reader.GetOrdinal("DELIVERY_PLACE");
        int ordAgencyData = reader.GetOrdinal("AGENCY_DATA");
        int ordSendNdoc = reader.GetOrdinal("SEND_NDOC");
        int ordSendName = reader.GetOrdinal("SEND_NAME");
        int ordSendPhone = reader.GetOrdinal("SEND_PHONE");
        int ordSendPlace = reader.GetOrdinal("SEND_PLACE");
        int ordOrinTotal = reader.GetOrdinal("ORIN_TOTAL");
        int ordOrinRecord = reader.GetOrdinal("ORIN_RECORD");

        return new VentaCargarResponseDTO
        {
            DOCENTRY = reader.IsDBNull(ordDocEntry) ? 0 : reader.GetInt32(ordDocEntry),
            CARDCODE = reader.IsDBNull(ordCardCode) ? null : reader.GetString(ordCardCode),
            CARDNAME = reader.IsDBNull(ordCardName) ? null : reader.GetString(ordCardName),
            LICTRADNUM = reader.IsDBNull(ordLicTradNum) ? null : reader.GetString(ordLicTradNum),
            SLPCODE = reader.IsDBNull(ordSlpCode) ? 0 : reader.GetInt32(ordSlpCode),
            SLPNAME = reader.IsDBNull(ordSlpName) ? null : reader.GetString(ordSlpName),
            WHSCODE = reader.IsDBNull(ordWhsCode) ? null : reader.GetString(ordWhsCode),
            DOCDATE = reader.IsDBNull(ordDocDate) ? null : reader.GetValue(ordDocDate).ToString(),
            COMMENTS = reader.IsDBNull(ordComments) ? null : reader.GetString(ordComments),
            IMP_DELIVERY = reader.IsDBNull(ordImpDelivery) ? 0 : reader.GetDecimal(ordImpDelivery),
            IMP_DSCTO = reader.IsDBNull(ordImpDscto) ? 0 : reader.GetDecimal(ordImpDscto),
            IMP_NET = reader.IsDBNull(ordImpNet) ? 0 : reader.GetDecimal(ordImpNet),
            PRICE_LIST = TryGetString(reader, "PRICE_LIST"),
            DOCTYPE = TryGetString(reader, "DOCTYPE"),
            PAYFORM = TryGetString(reader, "PAYFORM"),
            PACKING_TYPE = TryGetString(reader, "PACKING_TYPE"),
            SEND_MODE = reader.IsDBNull(ordSendMode) ? null : reader.GetString(ordSendMode),
            DELIVERY_DATE = reader.IsDBNull(ordDeliveryDate) ? null : reader.GetValue(ordDeliveryDate).ToString(),
            DELIVERY_TIME = reader.IsDBNull(ordDeliveryTime) ? null : reader.GetString(ordDeliveryTime),
            DELIVERY_PLACE = reader.IsDBNull(ordDeliveryPlace) ? null : reader.GetString(ordDeliveryPlace),
            DELIVERY_ADDRESS = reader.IsDBNull(ordDeliveryAddress) ? null : reader.GetString(ordDeliveryAddress),
            INVOICE_PLACE = reader.IsDBNull(ordInvoicePlace) ? null : reader.GetString(ordInvoicePlace),
            INVOICE_ADDRESS = reader.IsDBNull(ordInvoiceAddress) ? null : reader.GetString(ordInvoiceAddress),
            DELIVERY_POINT = reader.IsDBNull(ordDeliveryPoint) ? null : reader.GetString(ordDeliveryPoint),
            AGENCY_DATA = reader.IsDBNull(ordAgencyData) ? null : reader.GetString(ordAgencyData),
            SEND_NDOC = reader.IsDBNull(ordSendNdoc) ? null : reader.GetString(ordSendNdoc),
            SEND_NAME = reader.IsDBNull(ordSendName) ? null : reader.GetString(ordSendName),
            SEND_PHONE = reader.IsDBNull(ordSendPhone) ? null : reader.GetString(ordSendPhone),
            SEND_PLACE = reader.IsDBNull(ordSendPlace) ? null : reader.GetString(ordSendPlace),
            ORIN_TOTAL = reader.IsDBNull(ordOrinTotal) ? 0 : reader.GetDecimal(ordOrinTotal),
            ORIN_RECORD = reader.IsDBNull(ordOrinRecord) ? null : reader.GetString(ordOrinRecord),
            NOTA_CREDITO = TryGetString(reader, "NOTA_CREDITO"),
            DOCSTATUS = TryGetString(reader, "DOCSTATUS"),
            SENDSTATUS = TryGetString(reader, "SENDSTATUS"),
            DOCENTRY_SAP = TryGetInt32(reader, "DOCENTRY_SAP"),
            MERCH = TryGetString(reader, "MERCH")
        };
    }

    private static string? TryGetString(DbDataReader reader, string columnName)
    {
        try
        {
            int ord = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ord) ? null : reader.GetString(ord)?.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static int? TryGetInt32(DbDataReader reader, string columnName)
    {
        try
        {
            int ord = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ord)) return null;
            var val = reader.GetValue(ord);
            return Convert.ToInt32(val);
        }
        catch
        {
            return null;
        }
    }

    private static VentaDetalleCargadoDTO MapVentaDetalleCargado(DbDataReader reader)
    {
        int ordLineId = reader.GetOrdinal("LINE_ID");
        int ordItemCode = reader.GetOrdinal("ITEMCODE");
        int ordItemName = reader.GetOrdinal("ITEMNAME");
        int ordCodebars = reader.GetOrdinal("CODEBARS");
        int ordQuantity = reader.GetOrdinal("QUANTITY");
        int ordPrice = reader.GetOrdinal("PRICE");
        int ordDsctPercent = reader.GetOrdinal("DSCT_PERCENT");
        int ordIgvAfect = reader.GetOrdinal("IGV_AFECT");
        int ordLineTotal = reader.GetOrdinal("LINE_TOTAL");
        int ordUomentry = reader.GetOrdinal("UOMENTRY");
        int ordUgpentry = reader.GetOrdinal("UGPENTRY");
        int ordPriceUom = reader.GetOrdinal("PRICE_UOM");
        int ordPriceBef = reader.GetOrdinal("PRICE_BEF");
        int ordPriceList = reader.GetOrdinal("PRICE_LIST");
        int ordWmsGif = reader.GetOrdinal("WMS_GIF");
        int ordWmsDsc = reader.GetOrdinal("WMS_DSC");
        int ordForSale = reader.GetOrdinal("FORSALE");

        return new VentaDetalleCargadoDTO
        {
            LINE_ID = reader.IsDBNull(ordLineId) ? 0 : reader.GetInt32(ordLineId),
            ITEMCODE = reader.IsDBNull(ordItemCode) ? null : reader.GetString(ordItemCode),
            ITEMNAME = reader.IsDBNull(ordItemName) ? null : reader.GetString(ordItemName),
            CODEBARS = reader.IsDBNull(ordCodebars) ? null : reader.GetString(ordCodebars),
            QUANTITY = reader.IsDBNull(ordQuantity) ? 0 : reader.GetInt32(ordQuantity),
            PRICE = reader.IsDBNull(ordPrice) ? 0 : reader.GetDecimal(ordPrice),
            DSCT_PERCENT = reader.IsDBNull(ordDsctPercent) ? 0 : reader.GetDecimal(ordDsctPercent),
            IGV_AFECT = TryGetString(reader, "IGV_AFECT") ?? TryGetString(reader, "IGV_AFEC"),
            LINE_TOTAL = reader.IsDBNull(ordLineTotal) ? 0 : reader.GetDecimal(ordLineTotal),
            UOMENTRY = reader.IsDBNull(ordUomentry) ? 0 : reader.GetInt32(ordUomentry),
            UGPENTRY = reader.IsDBNull(ordUgpentry) ? 0 : reader.GetInt32(ordUgpentry),
            PRICE_UOM = reader.IsDBNull(ordPriceUom) ? 0 : reader.GetDecimal(ordPriceUom),
            PRICE_BEF = reader.IsDBNull(ordPriceBef) ? 0 : reader.GetDecimal(ordPriceBef),
            PRICE_LIST = TryGetString(reader, "PRICE_LIST"),
            WMS_GIF = reader.IsDBNull(ordWmsGif) ? null : reader.GetString(ordWmsGif),
            WMS_DSC = reader.IsDBNull(ordWmsDsc) ? 0 : reader.GetDecimal(ordWmsDsc),
            FORSALE = reader.IsDBNull(ordForSale) ? 0 : reader.GetDecimal(ordForSale),
            TIPO_CONTROLADO = TryGetString(reader, "TIPO_CONTROLADO") ?? "01"
        };
    }

    private static VentaLoteCargadoDTO MapVentaLoteCargado(DbDataReader reader)
    {
        int ordLineHeader = reader.GetOrdinal("LINE_HEADER");
        int ordItemCode = reader.GetOrdinal("ITEMCODE");
        int ordQuantity = reader.GetOrdinal("QUANTITY");
        int ordSysnumber = reader.GetOrdinal("SYSNUMBER");
        int ordDistnumber = reader.GetOrdinal("DISTNUMBER");

        return new VentaLoteCargadoDTO
        {
            LINE_HEADER = reader.IsDBNull(ordLineHeader) ? 0 : reader.GetInt32(ordLineHeader),
            ITEMCODE = reader.IsDBNull(ordItemCode) ? null : reader.GetString(ordItemCode),
            QUANTITY = reader.IsDBNull(ordQuantity) ? 0 : reader.GetDecimal(ordQuantity),
            SYSNUMBER = reader.IsDBNull(ordSysnumber) ? null : reader.GetString(ordSysnumber),
            DISTNUMBER = reader.IsDBNull(ordDistnumber) ? null : reader.GetString(ordDistnumber)
        };
    }

    private async Task<DocumentoEstadoInfo> ObtenerEstadoDocumentoAtómico(
        SqlConnection con, SqlTransaction? tran, int docEntry)
    {
        const string sql = @"
            SELECT DOCENTRY, DOCSTATUS, SENDSTATUS, ISNULL(DOCENTRY_SAP, 0) AS DOCENTRY_SAP, ISNULL(WHSCODE, '') AS WHSCODE
            FROM T_SK_ODOCS WITH (UPDLOCK, ROWLOCK)
            WHERE DOCENTRY = @DOCENTRY";

        using var cmd = new SqlCommand(sql, con, tran);
        cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new DocumentoEstadoInfo
            {
                DocEntry = reader.GetInt32(0),
                DocStatus = (reader.IsDBNull(1) ? "" : reader.GetString(1)).Trim(),
                SendStatus = (reader.IsDBNull(2) ? "" : reader.GetString(2)).Trim(),
                DocEntrySap = reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3)),
                Almacen = reader.IsDBNull(4) ? "" : reader.GetString(4),
                Existe = true
            };
        }
        return new DocumentoEstadoInfo { Existe = false };
    }

    private static string ObtenerDescripcionEstado(DocumentoEstadoInfo estado)
    {
        if (estado.DocStatus == "U") return "PROCESADO/SAP";
        if (estado.DocStatus == "W") return "WMS/SAP";
        if (estado.DocStatus == "P") return "IMPRESO/SAP";
        if (estado.DocStatus == "C") return estado.SendStatus == "S" ? "CANCELADO/SAP" : "CANCELADO";
        if (estado.DocStatus == "L") return "ERROR/LOTE";
        if (estado.DocStatus == "Z") return "ANULADO/INTERMEDIA";
        if (estado.DocEntrySap > 0 || estado.SendStatus == "S") return "CREADO/SAP";
        if (estado.DocStatus == "E") return "BORRADOR";
        if (estado.DocStatus == "O") return "CREADO";
        return !string.IsNullOrWhiteSpace(estado.DocStatus) ? estado.DocStatus : "DESCONOCIDO";
    }

    private static string TruncarTexto(string? valor, int maxLength)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;
        var trimmed = valor.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed.Substring(0, maxLength);
    }

    public async Task<VentaCargarResponseDTO?> PrepararReaperturaVenta(int docEntry, string? docStatusEsperado = null)
    {
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        var estado = await ObtenerEstadoDocumentoAtómico(con, null, docEntry);
        if (!estado.Existe)
            return null;

        if (estado.DocStatus is "U")
        {
            throw new InvalidOperationException("EL DOCUMENTO EN ESTADO PROCESADO SAP NO SE PUEDE MODIFICAR.");
        }

        if (estado.DocStatus is "W")
        {
            throw new InvalidOperationException("EL DOCUMENTO SE ENCUENTRA EN ESTADO ENVIADO A WMS Y NO SE PUEDE MODIFICAR.");
        }

        if (estado.DocStatus is "C" && estado.SendStatus == "S")
        {
            throw new InvalidOperationException($"La orden N° {docEntry} ya se encuentra anulada.");
        }

        // Validación de concurrencia: si el estado en pantalla difiere del estado real en BD
        if (!string.IsNullOrWhiteSpace(docStatusEsperado) && !string.Equals(estado.DocStatus, docStatusEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string descActual = ObtenerDescripcionEstado(estado);
            throw new InvalidOperationException(
                $"El estado de la orden N° {docEntry} ha cambiado en segundo plano (Estado en pantalla: '{docStatusEsperado}', Estado actual en base de datos: '{descActual}'). Por favor actualice la pestaña Búsqueda para consultar el estado actual antes de modificar.");
        }

        // Manejo de sincronización con Importador de SAP:
        // Caso 1: Orden en cola de importador pero aún no creada en SAP (SENDSTATUS = 'N' y DOCENTRY_SAP = 0).
        // Se neutraliza de inmediato a Borrador ('E') para que el importador NO la inserte en SAP mientras se edita.
        if (estado.SendStatus == "N" && estado.DocEntrySap <= 0)
        {
            using var cmdFrenar = new SqlCommand(
                "UPDATE T_SK_ODOCS WITH (UPDLOCK, ROWLOCK) SET DOCSTATUS = 'E', SENDSTATUS = 'S' WHERE DOCENTRY = @DOCENTRY AND SENDSTATUS = 'N'", con);
            cmdFrenar.Parameters.AddWithValue("@DOCENTRY", docEntry);
            await cmdFrenar.ExecuteNonQueryAsync();
        }
        // Caso 2: Orden en tránsito de actualización/WMS/anulación con el importador (SENDSTATUS = 'N' y DOCENTRY_SAP > 0).
        else if (estado.SendStatus == "N" && estado.DocEntrySap > 0)
        {
            throw new InvalidOperationException(
                $"La orden N° {docEntry} está finalizando una sincronización con SAP en este momento. Por favor espere unos segundos e intente reabrirla nuevamente.");
        }
        // Caso 3: Orden ya sincronizada en SAP (DOCENTRY_SAP > 0 y SENDSTATUS == 'S' o estados O/P).
        // Se ejecuta SOPH_SP_CAN_SKODOCS para instruir al importador a que anule la orden previa en SAP.
        else if (estado.DocStatus is "O" or "P" || estado.SendStatus == "S" || estado.DocEntrySap > 0)
        {
            using var cmdCan = new SqlCommand("SOPH_SP_CAN_SKODOCS", con);
            cmdCan.CommandType = CommandType.StoredProcedure;
            var param = new SqlParameter("@DOCENTRY", SqlDbType.Int) { Direction = ParameterDirection.InputOutput, Value = docEntry };
            cmdCan.Parameters.Add(param);
            await cmdCan.ExecuteNonQueryAsync();
        }

        var venta = await CargarVenta(docEntry);
        return venta;
    }

    public async Task AnularVenta(int docEntry, bool puedeAnularEnviadoWms = true, string? docStatusEsperado = null)
    {
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        var estado = await ObtenerEstadoDocumentoAtómico(con, null, docEntry);
        if (!estado.Existe)
        {
            throw new InvalidOperationException($"La orden N° {docEntry} no existe.");
        }

        if (estado.DocStatus is "W" && !puedeAnularEnviadoWms)
        {
            throw new InvalidOperationException("No tiene permisos para anular órdenes en estado ENVIADO WMS.");
        }

        if (estado.DocStatus is "U")
        {
            throw new InvalidOperationException(
                "EL DOCUMENTO EN ESTADO PROCESADO SAP NO SE PUEDE ANULAR");
        }

        if (estado.DocStatus is "C" or "Z")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} ya se encuentra anulado.");
        }

        if (!string.IsNullOrWhiteSpace(docStatusEsperado) && !string.Equals(estado.DocStatus, docStatusEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string descActual = ObtenerDescripcionEstado(estado);
            throw new InvalidOperationException(
                $"El estado de la orden N° {docEntry} ha cambiado en segundo plano (Estado actual: '{descActual}'). Por favor actualice la pestaña Búsqueda.");
        }

        using var cmd = new SqlCommand("SOPH_SP_CAN_SKODOCS", con);
        cmd.CommandType = CommandType.StoredProcedure;
        var param = new SqlParameter("@DOCENTRY", SqlDbType.Int);
        param.Direction = ParameterDirection.InputOutput;
        param.Value = docEntry;
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync();

        // Revertir stock físico de merchandising en Almacén Nicolás Arriola si la orden tenía Merch
        try
        {
            using var cmdRevMerch = new SqlCommand("dbo.CBF_SP_PV_AFECTAR_STOCK_MERCH_VENTA", con);
            cmdRevMerch.CommandType = CommandType.StoredProcedure;
            cmdRevMerch.Parameters.AddWithValue("@ACCION", "REVERTIR");
            cmdRevMerch.Parameters.AddWithValue("@DOCENTRY", docEntry);
            cmdRevMerch.Parameters.AddWithValue("@USUARIO", "PVD_ANULACION");
            cmdRevMerch.Parameters.AddWithValue("@OBSERVACION", "Reversión por anulación de orden en PVD");
            await cmdRevMerch.ExecuteNonQueryAsync();
        }
        catch (Exception exMerch)
        {
            Console.WriteLine($"[MERCH-ANULAR] Advertencia al revertir stock de Merch para orden {docEntry}: {exMerch.Message}");
        }
    }


    public async Task TrasladarVenta(int docEntry, string? docStatusEsperado = null)
    {
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        var estado = await ObtenerEstadoDocumentoAtómico(con, null, docEntry);
        if (!estado.Existe)
        {
            throw new InvalidOperationException($"La orden N° {docEntry} no existe.");
        }

        if (estado.SendStatus == "S" || estado.DocEntrySap > 0)
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} ya fue trasladado a SAP previamente (DocEntry SAP: {estado.DocEntrySap}).");
        }

        if (estado.DocStatus is "E")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} está en estado BORRADOR. Primero debe completarlo y guardarlo como venta antes de trasladarlo.");
        }

        if (estado.DocStatus is "W")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} ya se encuentra en WMS/Almacén.");
        }

        if (estado.DocStatus is "C" or "U")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} se encuentra en estado '{estado.DocStatus}' y no se puede trasladar.");
        }

        if (!string.IsNullOrWhiteSpace(docStatusEsperado) && !string.Equals(estado.DocStatus, docStatusEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string descActual = ObtenerDescripcionEstado(estado);
            throw new InvalidOperationException(
                $"El estado de la orden N° {docEntry} ha cambiado en segundo plano (Estado actual: '{descActual}'). Por favor actualice la pestaña Búsqueda.");
        }

        using var cmd = new SqlCommand("SOPH_SP_DC_SKODOCS", con);
        cmd.CommandType = CommandType.StoredProcedure;
        var param = new SqlParameter("@DOCENTRY", SqlDbType.Int);
        param.Direction = ParameterDirection.InputOutput;
        param.Value = docEntry;
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task EnviarWMS(int docEntry, string? docStatusEsperado = null)
    {
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        var estado = await ObtenerEstadoDocumentoAtómico(con, null, docEntry);
        if (!estado.Existe)
        {
            throw new InvalidOperationException($"La orden N° {docEntry} no existe.");
        }

        if (estado.DocStatus is "W")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} ya se encuentra enviado a WMS.");
        }

        if (estado.DocStatus is "U")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} ya fue procesado en SAP.");
        }

        if (estado.DocStatus is "C" or "Z")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} se encuentra anulado.");
        }

        if (estado.DocStatus is "E")
        {
            throw new InvalidOperationException(
                $"El documento N° {docEntry} es un borrador y no puede enviarse a WMS.");
        }

        if (estado.SendStatus == "E")
        {
            throw new InvalidOperationException(
                $"La orden N° {docEntry} presentó un error al sincronizarse con SAP. Revise el log del importador para más detalles.");
        }

        // Si la orden aún no ha terminado de sincronizarse en SAP (SENDSTATUS == 'N' o DOCENTRY_SAP <= 0):
        if (estado.SendStatus == "N" || estado.DocEntrySap <= 0)
        {
            throw new InvalidOperationException(
                $"La orden N° {docEntry} se está sincronizando con SAP en este momento. Por favor espere unos segundos e intente nuevamente.");
        }

        if (!string.IsNullOrWhiteSpace(docStatusEsperado) && !string.Equals(estado.DocStatus, docStatusEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string descActual = ObtenerDescripcionEstado(estado);
            throw new InvalidOperationException(
                $"El estado de la orden N° {docEntry} ha cambiado en segundo plano (Estado actual: '{descActual}'). Por favor actualice la pestaña Búsqueda.");
        }

        using var cmd = new SqlCommand("SOPH_SP_WMS_SKODOCS", con);
        cmd.CommandType = CommandType.StoredProcedure;
        var param = new SqlParameter("@DOCENTRY", SqlDbType.Int);
        param.Direction = ParameterDirection.InputOutput;
        param.Value = docEntry;
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task MarcarImpreso(int docEntry)
    {
        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();
        using var cmd = new SqlCommand("SOPH_SP_PR_SKODOCS", con);
        cmd.CommandType = CommandType.StoredProcedure;
        var param = new SqlParameter("@DOCENTRY", SqlDbType.Int);
        param.Direction = ParameterDirection.InputOutput;
        param.Value = docEntry;
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<DataTable?> ObtenerReporteTicket(int docEntrySap)
    {
        var commandText = _hana.BuildProcedureCall("SOPH_SP_RPT_TICKET", 1);

        var resultado = await _hana.QueryDataTableAsync(
            commandText,
            CommandType.Text,
            _hana.CreateParameter("p1", docEntrySap)
        );

        if (resultado.Rows.Count == 0)
            return null;

        resultado.TableName = "DT_TICKET";

        return resultado;
    }

    public async Task<DataTable?> ObtenerReportePreliminarSap(int docEntrySap, int docEntryOwtr)
    {
        var commandText = _hana.BuildProcedureCall("SOPHOS_LYT_OV", 2);

        var resultado = await _hana.QueryDataTableAsync(
            commandText,
            CommandType.Text,
            _hana.CreateParameter("p1", docEntrySap),
            _hana.CreateParameter("p2", docEntryOwtr)
        );

        if (resultado.Rows.Count == 0)
            return null;

        resultado.TableName = "DT_OV";

        return resultado;
    }

    public async Task<DataTable?> ObtenerReportePreliminarPv(int docEntry)
    {
        var resultado = await _sql.QueryDataTableAsync(
            "SOPHOS_LYT_OV",
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DocEntry", docEntry),
            _sql.CreateParameter("@company", _hana.CompanyDB)
        );

        if (resultado.Rows.Count == 0)
            return null;

        resultado.TableName = "DT_PV";

        return resultado;
    }

    // ========== CLIENTES BLOQUEADOS ==========

    public async Task<List<ClienteBloqueadoDTO>> BuscarClientesBloqueados(ClienteBloqueadoFiltroDTO filtro)
    {
        var commandText = "SP_BUSCAR_CLIENTES_BLOQUEADOS";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapClienteBloqueado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@CARCODE", (object?)filtro.CARCODE ?? DBNull.Value),
            _sql.CreateParameter("@ESTADO", (object?)filtro.ESTADO ?? DBNull.Value)
        );

        // Enriquecer con datos del cliente desde SAP
        if (lista.Count > 0)
        {
            var codigos = lista.Select(x => x.CARCODE).Distinct().ToList();
            var clientesSap = new Dictionary<string, ClienteBusquedaSapDTO>();

            foreach (var codigo in codigos)
            {
                try
                {
                    var clientes = await BuscarCliente(codigo);
                    var match = clientes.FirstOrDefault(c =>
                        string.Equals(c.CODIGO_CLIENTE, codigo, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                        clientesSap[codigo] = match;
                }
                catch { /* Si falla SAP, deja vacío */ }
            }

            foreach (var item in lista)
            {
                if (clientesSap.TryGetValue(item.CARCODE ?? "", out var sap))
                {
                    item.CLIENTE = sap.CLIENTE;
                    item.RUC = sap.RUC;
                }
            }
        }

        return lista;
    }

    private static ClienteBloqueadoDTO MapClienteBloqueado(DbDataReader reader)
    {
        int ordId = reader.GetOrdinal("ID_CLIENTE_BLOQUEADO");
        int ordCarcode = reader.GetOrdinal("CARCODE");
        int ordMotivo = reader.GetOrdinal("MOTIVO_BLOQUEO");
        int ordEstado = reader.GetOrdinal("ESTADO");
        int ordUsuCre = reader.GetOrdinal("USUARIO_CREACION");
        int ordFechaCre = reader.GetOrdinal("FECHAHORA_CREACION");
        int ordUsuMod = reader.GetOrdinal("USUARIO_MODIFICACION");
        int ordFechaMod = reader.GetOrdinal("FECHAHORA_MODIFICACION");

        return new ClienteBloqueadoDTO
        {
            ID_CLIENTE_BLOQUEADO = reader.GetInt32(ordId),
            CARCODE = reader.IsDBNull(ordCarcode) ? null : reader.GetString(ordCarcode),
            MOTIVO_BLOQUEO = reader.IsDBNull(ordMotivo) ? null : reader.GetString(ordMotivo),
            ESTADO = reader.IsDBNull(ordEstado) ? 0 : Convert.ToInt32(reader.GetValue(ordEstado)),
            USUARIO_CREACION = reader.IsDBNull(ordUsuCre) ? null : reader.GetInt32(ordUsuCre),
            FECHAHORA_CREACION = reader.IsDBNull(ordFechaCre) ? null : reader.GetString(ordFechaCre),
            USUARIO_MODIFICACION = reader.IsDBNull(ordUsuMod) ? null : reader.GetInt32(ordUsuMod),
            FECHAHORA_MODIFICACION = reader.IsDBNull(ordFechaMod) ? null : reader.GetString(ordFechaMod)
        };
    }

    public async Task<ClienteBloqueadoDTO?> ObtenerClienteBloqueado(int id)
    {
        var commandText = "SP_BUSCAR_CLIENTES_BLOQUEADOS";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapClienteBloqueado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@CARCODE", DBNull.Value),
            _sql.CreateParameter("@ESTADO", DBNull.Value)
        );

        var item = lista.FirstOrDefault(x => x.ID_CLIENTE_BLOQUEADO == id);
        if (item == null) return null;

        // Enriquecer con datos SAP
        try
        {
            var clientes = await BuscarCliente(item.CARCODE ?? "");
            var match = clientes.FirstOrDefault(c =>
                string.Equals(c.CODIGO_CLIENTE, item.CARCODE, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                item.CLIENTE = match.CLIENTE;
                item.RUC = match.RUC;
            }
        }
        catch { /* Si falla SAP, deja vacío */ }

        return item;
    }

    public async Task<int> InsertarClienteBloqueado(ClienteBloqueadoGuardarDTO dto)
    {
        var commandText = "SP_INSERTAR_CLIENTE_BLOQUEADO";

        var resultado = await _sql.QuerySingleAsync(
            commandText,
            reader => reader.GetInt32(0),
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@CARCODE", dto.CARCODE),
            _sql.CreateParameter("@MOTIVO_BLOQUEO", dto.MOTIVO_BLOQUEO),
            _sql.CreateParameter("@ESTADO", dto.ESTADO > 0 ? dto.ESTADO : 1),
            _sql.CreateParameter("@USUARIO_CREACION", dto.USUARIO)
        );

        return resultado;
    }

    public async Task<int> ActualizarClienteBloqueado(ClienteBloqueadoGuardarDTO dto)
    {
        var commandText = "SP_ACTUALIZAR_CLIENTE_BLOQUEADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_CLIENTE_BLOQUEADO", dto.ID_CLIENTE_BLOQUEADO),
            _sql.CreateParameter("@MOTIVO_BLOQUEO", dto.MOTIVO_BLOQUEO),
            _sql.CreateParameter("@ESTADO", dto.ESTADO),
            _sql.CreateParameter("@USUARIO_MODIFICACION", dto.USUARIO)
        );
    }

    public async Task<int> EliminarClienteBloqueado(int id, int usuarioModificacion)
    {
        var commandText = "SP_ELIMINAR_CLIENTE_BLOQUEADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_CLIENTE_BLOQUEADO", id),
            _sql.CreateParameter("@USUARIO_MODIFICACION", usuarioModificacion)
        );
    }

    public async Task<ClienteBloqueadoDTO?> ValidarClienteBloqueado(string carcode)
    {
        if (string.IsNullOrWhiteSpace(carcode))
            return null;

        var codigo = carcode.Trim();
        var lista = await BuscarClientesBloqueados(new ClienteBloqueadoFiltroDTO { CARCODE = codigo, ESTADO = null });
        var coincidencias = lista.Where(x => string.Equals(x.CARCODE?.Trim(), codigo, StringComparison.OrdinalIgnoreCase));
        return coincidencias.FirstOrDefault(x => x.ESTADO == 1)
            ?? coincidencias.FirstOrDefault(x => x.ESTADO == 2);
    }

    public async Task<List<ClienteBusquedaSapDTO>> ObtenerDetalleClientesSap(List<string> codigos)
    {
        if (codigos is null || codigos.Count == 0)
            return new List<ClienteBusquedaSapDTO>();

        var distinctCodes = codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        var chunks = distinctCodes.Chunk(500).ToList();

        var tasks = chunks.Select(async chunk =>
        {
            var codigosConcatenados = string.Join(",", chunk);
            var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_CLIENTES_BLOQUEADOS_DETALLE", 1);

            return await _hana.QueryListAsync(
                commandText,
                MapClienteSapDetalle,
                CommandType.Text,
                _hana.CreateParameter("p1", codigosConcatenados)
            );
        });

        var results = await Task.WhenAll(tasks);
        return results.SelectMany(r => r).ToList();
    }

    private static ClienteBusquedaSapDTO MapClienteSapDetalle(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");
        int ordRuc = reader.GetOrdinal("RUC");

        return new ClienteBusquedaSapDTO
        {
            CODIGO_CLIENTE = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            CLIENTE = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre),
            RUC = reader.IsDBNull(ordRuc) ? null : reader.GetString(ordRuc)
        };
    }

    public async Task<List<ClienteBusquedaSapDTO>> ValidarRucsBatch(List<string> rucs)
    {
        if (rucs is null || rucs.Count == 0)
            return new List<ClienteBusquedaSapDTO>();

        var distinctRucs = rucs.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToList();
        var chunks = distinctRucs.Chunk(500).ToList();

        var tasks = chunks.Select(async chunk =>
        {
            var rucsConcatenados = string.Join(",", chunk);
            var commandText = _hana.BuildProcedureCall("CBF_SP_PV_VALIDAR_RUCS_CLIENTES", 1);

            return await _hana.QueryListAsync(
                commandText,
                MapClienteSapDetalle,
                CommandType.Text,
                _hana.CreateParameter("p1", rucsConcatenados)
            );
        });

        var results = await Task.WhenAll(tasks);
        return results.SelectMany(r => r).ToList();
    }

    // ========== ARTICULOS FRACCIONADOS ==========

    public async Task<List<ArticuloFraccionadoDTO>> BuscarArticulosFraccionados(ArticuloFraccionadoFiltroDTO filtro)
    {
        var commandText = "SP_BUSCAR_ARTICULOS_FRACCIONADOS";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapArticuloFraccionado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODE", (object?)filtro.ITEMCODE ?? DBNull.Value),
            _sql.CreateParameter("@ESTADO", (object?)filtro.ESTADO ?? DBNull.Value)
        );

        if (lista.Count > 0)
        {
            var codigos = lista.Select(x => x.ITEMCODE ?? "").Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
            var articulosSap = new Dictionary<string, ArticuloBusquedaSapDTO>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var sapList = await ObtenerDetalleArticulosSap(codigos);
                foreach (var sap in sapList)
                {
                    if (!string.IsNullOrWhiteSpace(sap.CODIGO))
                        articulosSap[sap.CODIGO] = sap;
                }
            }
            catch { /* Si falla SAP, deja vacío */ }

            foreach (var item in lista)
            {
                if (item.ITEMCODE != null && articulosSap.TryGetValue(item.ITEMCODE, out var sap))
                {
                    item.ARTICULO = sap.DESCRIPCION;
                }
            }
        }

        return lista;
    }

    private static ArticuloFraccionadoDTO MapArticuloFraccionado(DbDataReader reader)
    {
        int ordId = reader.GetOrdinal("ID_ARTICULO_FRACCIONADO");
        int ordItemcode = reader.GetOrdinal("ITEMCODE");
        int ordFraccionado = reader.GetOrdinal("FRACCIONADO");
        int ordMontoMinimo = -1;
        try { ordMontoMinimo = reader.GetOrdinal("MONTO_MINIMO"); } catch { }
        int ordEstado = reader.GetOrdinal("ESTADO");
        int ordUsuCre = reader.GetOrdinal("USUARIO_CREACION");
        int ordFechaCre = reader.GetOrdinal("FECHAHORA_CREACION");
        int ordUsuMod = reader.GetOrdinal("USUARIO_MODIFICACION");
        int ordFechaMod = reader.GetOrdinal("FECHAHORA_MODIFICACION");

        int fraccionadoVal = reader.IsDBNull(ordFraccionado) ? 0 : reader.GetInt32(ordFraccionado);
        int montoMinimoVal = (ordMontoMinimo != -1 && !reader.IsDBNull(ordMontoMinimo))
            ? reader.GetInt32(ordMontoMinimo)
            : fraccionadoVal;

        return new ArticuloFraccionadoDTO
        {
            ID_ARTICULO_FRACCIONADO = reader.GetInt32(ordId),
            ITEMCODE = reader.IsDBNull(ordItemcode) ? null : reader.GetString(ordItemcode),
            FRACCIONADO = fraccionadoVal,
            MONTO_MINIMO = montoMinimoVal,
            ESTADO = !reader.IsDBNull(ordEstado) && reader.GetBoolean(ordEstado),
            USUARIO_CREACION = reader.IsDBNull(ordUsuCre) ? null : reader.GetInt32(ordUsuCre),
            FECHAHORA_CREACION = reader.IsDBNull(ordFechaCre) ? null : reader.GetString(ordFechaCre),
            USUARIO_MODIFICACION = reader.IsDBNull(ordUsuMod) ? null : reader.GetInt32(ordUsuMod),
            FECHAHORA_MODIFICACION = reader.IsDBNull(ordFechaMod) ? null : reader.GetString(ordFechaMod)
        };
    }

    public async Task<ArticuloFraccionadoDTO?> ObtenerArticuloFraccionado(int id)
    {
        var commandText = "SP_BUSCAR_ARTICULOS_FRACCIONADOS";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapArticuloFraccionado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODE", DBNull.Value),
            _sql.CreateParameter("@ESTADO", DBNull.Value)
        );

        var item = lista.FirstOrDefault(x => x.ID_ARTICULO_FRACCIONADO == id);
        if (item == null) return null;

        try
        {
            var articulos = await BuscarArticulosPorCodigo(item.ITEMCODE ?? "", 0, "");
            var match = articulos.FirstOrDefault(a =>
                string.Equals(a.CODIGO, item.ITEMCODE, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                item.ARTICULO = match.DESCRIPCION;
            }
        }
        catch { /* Si falla SAP, deja vacío */ }

        return item;
    }

    public async Task<int> InsertarArticuloFraccionado(ArticuloFraccionadoGuardarDTO dto)
    {
        var commandText = "SP_INSERTAR_ARTICULO_FRACCIONADO";

        var resultado = await _sql.QuerySingleAsync(
            commandText,
            reader => reader.GetInt32(0),
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODE", dto.ITEMCODE),
            _sql.CreateParameter("@FRACCIONADO", dto.FRACCIONADO),
            _sql.CreateParameter("@MONTO_MINIMO", dto.MONTO_MINIMO <= 0 ? dto.FRACCIONADO : dto.MONTO_MINIMO),
            _sql.CreateParameter("@USUARIO_CREACION", dto.USUARIO)
        );

        return resultado;
    }

    public async Task<int> ActualizarArticuloFraccionado(ArticuloFraccionadoGuardarDTO dto)
    {
        var commandText = "SP_ACTUALIZAR_ARTICULO_FRACCIONADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_ARTICULO_FRACCIONADO", dto.ID_ARTICULO_FRACCIONADO),
            _sql.CreateParameter("@FRACCIONADO", dto.FRACCIONADO),
            _sql.CreateParameter("@MONTO_MINIMO", dto.MONTO_MINIMO <= 0 ? dto.FRACCIONADO : dto.MONTO_MINIMO),
            _sql.CreateParameter("@ESTADO", dto.ESTADO),
            _sql.CreateParameter("@USUARIO_MODIFICACION", dto.USUARIO)
        );
    }

    public async Task<int> EliminarArticuloFraccionado(int id, int usuarioModificacion)
    {
        var commandText = "SP_ELIMINAR_ARTICULO_FRACCIONADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_ARTICULO_FRACCIONADO", id),
            _sql.CreateParameter("@USUARIO_MODIFICACION", usuarioModificacion)
        );
    }

    public async Task<int> EliminarTodosArticulosFraccionados(int usuarioModificacion)
    {
        var commandText = "SP_ELIMINAR_TODOS_ARTICULOS_FRACCIONADOS";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@USUARIO_MODIFICACION", usuarioModificacion)
        );
    }

    public async Task<ArticuloFraccionadoDTO?> ValidarArticuloFraccionado(string itemcode)
    {
        var lista = await BuscarArticulosFraccionados(new ArticuloFraccionadoFiltroDTO { ITEMCODE = itemcode, ESTADO = true });
        return lista.FirstOrDefault();
    }

    public async Task<List<ArticuloBusquedaSapDTO>> ObtenerDetalleArticulosSap(List<string> codigos)
    {
        if (codigos is null || codigos.Count == 0)
            return new List<ArticuloBusquedaSapDTO>();

        var distinctCodes = codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        var chunks = distinctCodes.Chunk(500).ToList();

        var tasks = chunks.Select(async chunk =>
        {
            var codigosConcatenados = string.Join(",", chunk);
            var commandText = _hana.BuildProcedureCall("CBF_SP_PV_BUSCAR_ARTICULOS_FRACCIONADOS_DETALLE", 1);

            return await _hana.QueryListAsync(
                commandText,
                MapArticuloFraccionadoDetalle,
                CommandType.Text,
                _hana.CreateParameter("p1", codigosConcatenados)
            );
        });

        var results = await Task.WhenAll(tasks);
        return results.SelectMany(r => r).ToList();
    }

    private static ArticuloBusquedaSapDTO MapArticuloFraccionadoDetalle(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordNombre = reader.GetOrdinal("NOMBRE");

        return new ArticuloBusquedaSapDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            DESCRIPCION = reader.IsDBNull(ordNombre) ? null : reader.GetString(ordNombre)
        };
    }

    public async Task<List<ArticuloBusquedaSapDTO>> ValidarItemcodesBatch(List<string> itemcodes)
    {
        return await ObtenerDetalleArticulosSap(itemcodes);
    }

    public async Task<List<ArticuloFraccionadoDTO>> ValidarArticulosFraccionadosBatch(List<string> itemcodes)
    {
        if (itemcodes is null || itemcodes.Count == 0)
            return new List<ArticuloFraccionadoDTO>();

        var commandText = "SP_BUSCAR_ARTICULOS_FRACCIONADOS";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapArticuloFraccionado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODE", DBNull.Value),
            _sql.CreateParameter("@ESTADO", true)
        );

        return lista.Where(x => itemcodes.Contains(x.ITEMCODE ?? "", StringComparer.OrdinalIgnoreCase)).ToList();
    }

    public async Task<OrdenCondicionPagoSapDTO?> ObtenerOrdenCondicionPagoSap(int docEntrySap)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_OBTENER_ORDEN_CONDICION_PAGO", 1);
        var lista = await _hana.QueryListAsync(
            commandText,
            MapOrdenCondicionPagoSap,
            CommandType.Text,
            _hana.CreateParameter("p1", docEntrySap)
        );
        return lista.FirstOrDefault();
    }

    private static OrdenCondicionPagoSapDTO MapOrdenCondicionPagoSap(DbDataReader reader)
    {
        int ordDocEntry = reader.GetOrdinal("DocEntry");
        int ordDocNum = reader.GetOrdinal("DocNum");
        int ordDocStatus = reader.GetOrdinal("DocStatus");
        int ordCanceled = reader.GetOrdinal("CANCELED");
        int ordUSophEnwms = reader.GetOrdinal("U_SOPH_ENWMS");
        int ordCardCode = reader.GetOrdinal("CardCode");
        int ordCardName = reader.GetOrdinal("CardName");
        int ordLicTradNum = reader.GetOrdinal("LicTradNum");
        int ordEstadoSap = reader.GetOrdinal("ESTADO_SAP");
        int ordGroupNum = reader.GetOrdinal("GroupNum");
        int ordPymntGroup = reader.GetOrdinal("PymntGroup");

        return new OrdenCondicionPagoSapDTO
        {
            DocEntry = reader.IsDBNull(ordDocEntry) ? 0 : reader.GetInt32(ordDocEntry),
            DocNum = reader.IsDBNull(ordDocNum) ? 0 : reader.GetInt32(ordDocNum),
            DocStatus = reader.IsDBNull(ordDocStatus) ? null : reader.GetString(ordDocStatus),
            Canceled = reader.IsDBNull(ordCanceled) ? null : reader.GetString(ordCanceled),
            USophEnwms = reader.IsDBNull(ordUSophEnwms) ? null : reader.GetString(ordUSophEnwms),
            CardCode = reader.IsDBNull(ordCardCode) ? null : reader.GetString(ordCardCode),
            CardName = reader.IsDBNull(ordCardName) ? null : reader.GetString(ordCardName),
            LicTradNum = reader.IsDBNull(ordLicTradNum) ? null : reader.GetString(ordLicTradNum),
            EstadoSap = reader.IsDBNull(ordEstadoSap) ? null : reader.GetString(ordEstadoSap),
            GroupNum = reader.IsDBNull(ordGroupNum) ? 0 : Convert.ToInt32(reader.GetValue(ordGroupNum)),
            PymntGroup = reader.IsDBNull(ordPymntGroup) ? null : reader.GetString(ordPymntGroup)
        };
    }

    public async Task<object> ActualizarCondicionPago_ServiceLayer(int docEntryPv, int docEntrySap, int groupNumAnterior, string? condicionAnterior, int groupNumNuevo, string condicionNuevo, string usuario, int? docNumSap = null, string? motivo = null)
    {
        var logContext = new SapLogContext(
            modulo: "PUNTO_VENTA_COND_PAGO",
            usuario: string.IsNullOrWhiteSpace(usuario) ? "SISTEMA" : usuario.Trim(),
            docEntry: docEntrySap > 0 ? docEntrySap.ToString() : null,
            docNum: docNumSap?.ToString()
        );

        if (docEntrySap <= 0)
        {
            await FileLogger.Warning("Intento de actualización con DocEntry SAP inválido.", logContext);
            return new { success = false, message = "El DocEntry de la orden SAP es inválido." };
        }

        if (groupNumNuevo <= 0)
        {
            await FileLogger.Warning("Intento de actualización con GroupNum inválido.", logContext);
            return new { success = false, message = "Debe seleccionar una condición de pago válida." };
        }

        await FileLogger.Info($"[INICIO] Actualizar Condición Pago SAP -> DocEntry PV: {docEntryPv} | DocEntry SAP: {docEntrySap} | DocNum: {docNumSap} | Ant: {condicionAnterior} ({groupNumAnterior}) -> Nue: {condicionNuevo} ({groupNumNuevo}) | Usuario: {usuario}", logContext);

        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["PaymentGroupCode"] = groupNumNuevo
            };

            string endpoint = $"Orders({docEntrySap})";

            var (success, response) = await _sapClient.SendAsync(HttpMethod.Patch, endpoint, payload, logContext: logContext);

            if (success)
            {
                await FileLogger.Info($"[OK] Orden '{docEntrySap}' (DocNum: {docNumSap}) actualizada exitosamente en SAP con PaymentGroupCode={groupNumNuevo}.", logContext);

                // 1. Actualizar EXCLUSIVAMENTE el campo de condición de pago en Punto de Venta (T_SK_ODOCS)
                try
                {
                    int filasAfectadas = await ActualizarCondicionPagoPuntoVenta(docEntryPv, docEntrySap, groupNumNuevo, condicionNuevo);
                    await FileLogger.Info($"[OK-PV] PAYFORM actualizado en T_SK_ODOCS para DocEntry PV: {docEntryPv} / SAP: {docEntrySap}. Filas afectadas: {filasAfectadas}", logContext);
                }
                catch (Exception exPv)
                {
                    await FileLogger.Error($"Error al actualizar PAYFORM en T_SK_ODOCS para orden SAP '{docEntrySap}': {exPv.Message}", logContext);
                }

                // 2. Registrar historial de auditoría
                try
                {
                    await RegistrarHistorialCondicionPago(new BE_HistorialCondicionPago
                    {
                        DOCENTRY_PV = docEntryPv,
                        DOCENTRY_SAP = docEntrySap,
                        DOCNUM_SAP = docNumSap,
                        GROUPNUM_ANTERIOR = groupNumAnterior,
                        CONDICION_PAGO_ANTERIOR = condicionAnterior,
                        GROUPNUM_NUEVO = groupNumNuevo,
                        CONDICION_PAGO_NUEVO = condicionNuevo,
                        USUARIO = string.IsNullOrWhiteSpace(usuario) ? "SISTEMA" : usuario.Trim(),
                        MOTIVO = motivo
                    });
                }
                catch (Exception exHist)
                {
                    await FileLogger.Error($"Error al registrar historial en SQL Server para orden SAP '{docEntrySap}': {exHist.Message}", logContext);
                }

                return new
                {
                    success = true,
                    message = "Condición de pago actualizada correctamente en SAP y Punto de Venta."
                };
            }

            var (sapCode, sapMensaje) = SapResponseParser.ExtraerDetalleError(response);
            string detalleErrorLog = sapCode != 0 ? $"[ERROR SAP {sapCode}] {sapMensaje}" : $"[ERROR SAP] {sapMensaje}";

            await FileLogger.Error($"No se pudo actualizar orden '{docEntrySap}'. Detalle: {detalleErrorLog}", logContext);

            return new
            {
                success = false,
                message = SapResponseParser.FormatearMensajeError(sapCode, sapMensaje)
            };
        }
        catch (Exception ex)
        {
            await FileLogger.Exception(ex, logContext);
            return new
            {
                success = false,
                message = $"Excepción al comunicarse con Service Layer: {ex.Message}"
            };
        }
    }

    public async Task<int> RegistrarHistorialCondicionPago(BE_HistorialCondicionPago historial)
    {
        var commandText = "SP_INSERTAR_HISTORIAL_CAMBIO_CONDICION_PAGO";

        return await _sql.QuerySingleAsync(
            commandText,
            reader => reader.GetInt32(0),
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY_PV", historial.DOCENTRY_PV),
            _sql.CreateParameter("@DOCENTRY_SAP", historial.DOCENTRY_SAP),
            _sql.CreateParameter("@DOCNUM_SAP", (object?)historial.DOCNUM_SAP ?? DBNull.Value),
            _sql.CreateParameter("@GROUPNUM_ANTERIOR", historial.GROUPNUM_ANTERIOR),
            _sql.CreateParameter("@CONDICION_PAGO_ANTERIOR", (object?)historial.CONDICION_PAGO_ANTERIOR ?? DBNull.Value),
            _sql.CreateParameter("@GROUPNUM_NUEVO", historial.GROUPNUM_NUEVO),
            _sql.CreateParameter("@CONDICION_PAGO_NUEVO", historial.CONDICION_PAGO_NUEVO),
            _sql.CreateParameter("@USUARIO", historial.USUARIO),
            _sql.CreateParameter("@MOTIVO", (object?)historial.MOTIVO ?? DBNull.Value)
        );
    }

    public async Task<List<BE_HistorialCondicionPago>> ListarHistorialCondicionPago(int docEntryPv, int docEntrySap)
    {
        var commandText = "SP_LISTAR_HISTORIAL_CAMBIO_CONDICION_PAGO";

        return await _sql.QueryListAsync(
            commandText,
            MapHistorialCondicionPago,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY_PV", docEntryPv > 0 ? (object)docEntryPv : DBNull.Value),
            _sql.CreateParameter("@DOCENTRY_SAP", docEntrySap > 0 ? (object)docEntrySap : DBNull.Value)
        );
    }

    private static BE_HistorialCondicionPago MapHistorialCondicionPago(DbDataReader reader)
    {
        int ordId = reader.GetOrdinal("ID_HISTORIAL");
        int ordDocEntryPv = reader.GetOrdinal("DOCENTRY_PV");
        int ordDocEntrySap = reader.GetOrdinal("DOCENTRY_SAP");
        int ordDocNumSap = reader.GetOrdinal("DOCNUM_SAP");
        int ordGroupNumAnt = reader.GetOrdinal("GROUPNUM_ANTERIOR");
        int ordCondAnt = reader.GetOrdinal("CONDICION_PAGO_ANTERIOR");
        int ordGroupNumNue = reader.GetOrdinal("GROUPNUM_NUEVO");
        int ordCondNue = reader.GetOrdinal("CONDICION_PAGO_NUEVO");
        int ordUsuario = reader.GetOrdinal("USUARIO");
        int ordFechaReg = reader.GetOrdinal("FECHA_REGISTRO");
        int ordFechaRegTxt = reader.GetOrdinal("FECHA_REGISTRO_TEXTO");
        int ordMotivo = reader.GetOrdinal("MOTIVO");

        return new BE_HistorialCondicionPago
        {
            ID_HISTORIAL = reader.IsDBNull(ordId) ? 0 : reader.GetInt32(ordId),
            DOCENTRY_PV = reader.IsDBNull(ordDocEntryPv) ? 0 : reader.GetInt32(ordDocEntryPv),
            DOCENTRY_SAP = reader.IsDBNull(ordDocEntrySap) ? 0 : reader.GetInt32(ordDocEntrySap),
            DOCNUM_SAP = reader.IsDBNull(ordDocNumSap) ? null : reader.GetInt32(ordDocNumSap),
            GROUPNUM_ANTERIOR = reader.IsDBNull(ordGroupNumAnt) ? 0 : reader.GetInt32(ordGroupNumAnt),
            CONDICION_PAGO_ANTERIOR = reader.IsDBNull(ordCondAnt) ? null : reader.GetString(ordCondAnt),
            GROUPNUM_NUEVO = reader.IsDBNull(ordGroupNumNue) ? 0 : reader.GetInt32(ordGroupNumNue),
            CONDICION_PAGO_NUEVO = reader.IsDBNull(ordCondNue) ? null : reader.GetString(ordCondNue),
            USUARIO = reader.IsDBNull(ordUsuario) ? null : reader.GetString(ordUsuario),
            FECHA_REGISTRO = reader.IsDBNull(ordFechaReg) ? null : reader.GetDateTime(ordFechaReg),
            FECHA_REGISTRO_TEXTO = reader.IsDBNull(ordFechaRegTxt) ? null : reader.GetString(ordFechaRegTxt),
            MOTIVO = reader.IsDBNull(ordMotivo) ? null : reader.GetString(ordMotivo)
        };
    }

    public async Task<int> ActualizarCondicionPagoPuntoVenta(int docEntryPv, int docEntrySap, int groupNumNuevo, string? condicionNuevo = null)
    {
        if (docEntryPv <= 0 && docEntrySap <= 0) return 0;

        using var con = new SqlConnection(_cadenaSQLPOS);
        await con.OpenAsync();

        string valorPayform = groupNumNuevo > 0 ? groupNumNuevo.ToString() : (condicionNuevo?.Trim() ?? "");

        const string sql = @"
            UPDATE T_SK_ODOCS
            SET PAYFORM = @PAYFORM
            WHERE (DOCENTRY = @DOCENTRY_PV)";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@PAYFORM", string.IsNullOrWhiteSpace(valorPayform) ? (object)DBNull.Value : valorPayform);
        cmd.Parameters.AddWithValue("@DOCENTRY_PV", docEntryPv);

        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<ListaPrecioClienteItemDTO>> ObtenerListaPreciosClienteAsync(int priceList = 1, string? itemCode = null, bool incluirStockCero = false)
    {
        var commandText = _hana.BuildProcedureCall("CBF_SP_PV_EXPORTAR_LISTA_PRECIOS_CLIENTE", 3);
        return await _hana.QueryListAsync(
            commandText,
            MapListaPrecioClienteItem,
            CommandType.Text,
            _hana.CreateParameter("p1", priceList <= 0 ? 1 : priceList),
            _hana.CreateParameter("p2", string.IsNullOrWhiteSpace(itemCode) ? DBNull.Value : itemCode.Trim()),
            _hana.CreateParameter("p3", incluirStockCero ? 1 : 0)
        );
    }

    private static ListaPrecioClienteItemDTO MapListaPrecioClienteItem(DbDataReader reader)
    {
        int ordCodigo = reader.GetOrdinal("CODIGO");
        int ordDescripcion = reader.GetOrdinal("DESCRIPCION");
        int ordLaboratorio = reader.GetOrdinal("LABORATORIO");
        int ordPrincipioActivo = reader.GetOrdinal("PRINCIPIO_ACTIVO");
        int ordFechaVencimiento = reader.GetOrdinal("FECHA_VENCIMIENTO");
        int ordPrecioCaja = reader.GetOrdinal("PRECIO_CAJA");
        int ordStock = reader.GetOrdinal("STOCK");
        
        int ordCantidad = -1;
        try { ordCantidad = reader.GetOrdinal("CANTIDAD"); }
        catch { ordCantidad = reader.GetOrdinal("CANTIDAD_ESCALA"); }

        int ordPrecioEscala = reader.GetOrdinal("PRECIO_ESCALA");

        return new ListaPrecioClienteItemDTO
        {
            CODIGO = reader.IsDBNull(ordCodigo) ? null : reader.GetString(ordCodigo),
            DESCRIPCION = reader.IsDBNull(ordDescripcion) ? null : reader.GetString(ordDescripcion),
            LABORATORIO = reader.IsDBNull(ordLaboratorio) ? null : reader.GetString(ordLaboratorio),
            PRINCIPIO_ACTIVO = reader.IsDBNull(ordPrincipioActivo) ? null : reader.GetString(ordPrincipioActivo),
            FECHA_VENCIMIENTO = reader.IsDBNull(ordFechaVencimiento) ? null : reader.GetValue(ordFechaVencimiento).ToString(),
            PRECIO_CAJA = reader.IsDBNull(ordPrecioCaja) ? 0 : Convert.ToDecimal(reader.GetValue(ordPrecioCaja)),
            STOCK = reader.IsDBNull(ordStock) ? 0 : Convert.ToDecimal(reader.GetValue(ordStock)),
            CANTIDAD_ESCALA = (ordCantidad >= 0 && !reader.IsDBNull(ordCantidad)) ? Convert.ToDecimal(reader.GetValue(ordCantidad)) : 0,
            PRECIO_ESCALA = reader.IsDBNull(ordPrecioEscala) ? 0 : Convert.ToDecimal(reader.GetValue(ordPrecioEscala))
        };
    }

    #region DIGEMID (Persistencia, Archivos y Regularización - OWASP Top 10)

    private string ResolverRutaCarpetaDigemid()
    {
        var rutaConfig = _configuration["RutaImagenesDigemid"] ?? "img/Imagenes_DIGEMID";
        var rutaFisica = _configuration["RutaFisicaImagenesDigemid"];

        if (!string.IsNullOrWhiteSpace(rutaFisica))
        {
            if (!Directory.Exists(rutaFisica))
            {
                Directory.CreateDirectory(rutaFisica);
            }
            return rutaFisica;
        }

        var basePath = _env.ContentRootPath;
        var rutaCompleta = Path.Combine(basePath, "wwwroot", rutaConfig.Replace("/", Path.DirectorySeparatorChar.ToString()));
        if (!Directory.Exists(rutaCompleta))
        {
            Directory.CreateDirectory(rutaCompleta);
        }
        return rutaCompleta;
    }

    private string GuardarArchivoImagenDigemid(int docEntry, string ruc, DateTime fechaCaptura, string? base64Data)
    {
        if (docEntry <= 0) throw new ArgumentException("El DocEntry debe ser mayor a 0.", nameof(docEntry));

        var rucLimpio = Regex.Replace(ruc ?? "", @"[^\d]", "").Trim();
        if (rucLimpio.Length != 11) throw new ArgumentException("El RUC debe tener 11 dígitos numéricos.", nameof(ruc));

        var timestampStr = (fechaCaptura == default ? DateTime.Now : fechaCaptura).ToString("yyyyMMdd_HHmmss");
        var nombreArchivo = $"{docEntry}-{rucLimpio}-{timestampStr}.png";

        if (string.IsNullOrWhiteSpace(base64Data))
        {
            return nombreArchivo;
        }

        var rawBase64 = base64Data;
        if (rawBase64.Contains(","))
        {
            rawBase64 = rawBase64.Substring(rawBase64.IndexOf(",") + 1);
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(rawBase64.Trim());
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("El formato de la imagen en Base64 es inválido.");
        }

        // OWASP A08 / A05: Límite de tamaño 5MB
        if (bytes.Length > 5 * 1024 * 1024)
        {
            throw new InvalidOperationException("El tamaño de la imagen de DIGEMID no puede superar los 5 MB.");
        }

        // OWASP A08: Validación de Magic Bytes PNG (89 50 4E 47 0D 0A 1A 0A)
        if (bytes.Length < 8 ||
            bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47 ||
            bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
        {
            throw new InvalidOperationException("El archivo proporcionado no tiene una firma de imagen PNG válida.");
        }

        var rutaCarpeta = ResolverRutaCarpetaDigemid();
        var rutaCompleta = Path.Combine(rutaCarpeta, nombreArchivo);

        File.WriteAllBytes(rutaCompleta, bytes);

        return nombreArchivo;
    }

    public async Task<int> GuardarImagenDigemid(VentaDigemidDTO dto, string? usuario = null)
    {
        if (dto == null) return 0;

        string nombreArchivo = dto.NOMBRE_ARCHIVO;

        if (!string.IsNullOrWhiteSpace(dto.IMAGEN_BASE64))
        {
            nombreArchivo = GuardarArchivoImagenDigemid(dto.DOCENTRY, dto.LICTRADNUM, dto.FECHA_CAPTURA, dto.IMAGEN_BASE64);
        }
        else if (string.IsNullOrWhiteSpace(nombreArchivo))
        {
            var timestampStr = (dto.FECHA_CAPTURA == default ? DateTime.Now : dto.FECHA_CAPTURA).ToString("yyyyMMdd_HHmmss");
            nombreArchivo = $"{dto.DOCENTRY}-{dto.LICTRADNUM}-{timestampStr}.png";
        }

        var result = await _sql.QuerySingleAsync<int>(
            "SP_PV_GUARDAR_IMAGEN_DIGEMID",
            reader => reader.IsDBNull(0) ? 0 : Convert.ToInt32(reader.GetValue(0)),
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DocEntry", dto.DOCENTRY),
            _sql.CreateParameter("@DocEntrySap", (object?)dto.DOCENTRY_SAP ?? DBNull.Value),
            _sql.CreateParameter("@CardCode", dto.CARDCODE ?? ""),
            _sql.CreateParameter("@CardName", (object?)dto.CARDNAME ?? DBNull.Value),
            _sql.CreateParameter("@LicTradNum", dto.LICTRADNUM ?? ""),
            _sql.CreateParameter("@FechaConsulta", dto.FECHA_CONSULTA == default ? DateTime.Now : dto.FECHA_CONSULTA),
            _sql.CreateParameter("@FechaCaptura", dto.FECHA_CAPTURA == default ? DateTime.Now : dto.FECHA_CAPTURA),
            _sql.CreateParameter("@NombreArchivo", nombreArchivo),
            _sql.CreateParameter("@NombreOriginal", (object?)dto.NOMBRE_ORIGINAL ?? DBNull.Value),
            _sql.CreateParameter("@EstadoServicioDigemid", dto.ESTADO_SERVICIO_DIGEMID ?? "EXITOSO"),
            _sql.CreateParameter("@TieneDataDigemid", dto.TIENE_DATA_DIGEMID),
            _sql.CreateParameter("@EstablecimientoJson", (object?)dto.ESTABLECIMIENTO_JSON ?? DBNull.Value),
            _sql.CreateParameter("@RequiereRegularizacion", dto.REQUIERE_REGULARIZACION),
            _sql.CreateParameter("@Usuario", (object?)usuario ?? DBNull.Value)
        );

        return result;
    }

    public async Task<VentaDigemidDTO?> ObtenerImagenDigemidPorDocEntry(int docEntry)
    {
        return await _sql.QuerySingleOrDefaultAsync<VentaDigemidDTO>(
            "SP_PV_OBTENER_IMAGEN_DIGEMID_POR_DOCENTRY",
            MapVentaDigemid,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DocEntry", docEntry)
        );
    }

    private static VentaDigemidDTO MapVentaDigemid(DbDataReader reader)
    {
        return new VentaDigemidDTO
        {
            ID_DIGEMID_PV = reader.GetInt32(reader.GetOrdinal("ID_DIGEMID_PV")),
            DOCENTRY = reader.GetInt32(reader.GetOrdinal("DOCENTRY")),
            DOCENTRY_SAP = reader.IsDBNull(reader.GetOrdinal("DOCENTRY_SAP")) ? null : reader.GetInt32(reader.GetOrdinal("DOCENTRY_SAP")),
            CARDCODE = reader.GetString(reader.GetOrdinal("CARDCODE")),
            CARDNAME = reader.IsDBNull(reader.GetOrdinal("CARDNAME")) ? null : reader.GetString(reader.GetOrdinal("CARDNAME")),
            LICTRADNUM = reader.GetString(reader.GetOrdinal("LICTRADNUM")),
            FECHA_CONSULTA = reader.GetDateTime(reader.GetOrdinal("FECHA_CONSULTA")),
            FECHA_CAPTURA = reader.GetDateTime(reader.GetOrdinal("FECHA_CAPTURA")),
            NOMBRE_ARCHIVO = reader.GetString(reader.GetOrdinal("NOMBRE_ARCHIVO")),
            NOMBRE_ORIGINAL = reader.IsDBNull(reader.GetOrdinal("NOMBRE_ORIGINAL")) ? null : reader.GetString(reader.GetOrdinal("NOMBRE_ORIGINAL")),
            ESTADO_SERVICIO_DIGEMID = reader.GetString(reader.GetOrdinal("ESTADO_SERVICIO_DIGEMID")),
            TIENE_DATA_DIGEMID = reader.GetBoolean(reader.GetOrdinal("TIENE_DATA_DIGEMID")),
            ESTABLECIMIENTO_JSON = reader.IsDBNull(reader.GetOrdinal("ESTABLECIMIENTO_JSON")) ? null : reader.GetString(reader.GetOrdinal("ESTABLECIMIENTO_JSON")),
            REQUIERE_REGULARIZACION = reader.GetBoolean(reader.GetOrdinal("REQUIERE_REGULARIZACION")),
            FECHA_REGULARIZACION = reader.IsDBNull(reader.GetOrdinal("FECHA_REGULARIZACION")) ? null : reader.GetDateTime(reader.GetOrdinal("FECHA_REGULARIZACION")),
            USUARIO_REGULARIZACION = reader.IsDBNull(reader.GetOrdinal("USUARIO_REGULARIZACION")) ? null : reader.GetString(reader.GetOrdinal("USUARIO_REGULARIZACION")),
            ESTADO = reader.GetString(reader.GetOrdinal("ESTADO")),
            FECHA_CREACION = reader.IsDBNull(reader.GetOrdinal("FECHA_CREACION")) ? null : reader.GetDateTime(reader.GetOrdinal("FECHA_CREACION")),
            USUARIO_CREACION = reader.IsDBNull(reader.GetOrdinal("USUARIO_CREACION")) ? null : reader.GetString(reader.GetOrdinal("USUARIO_CREACION")),
            FECHA_MODIFICACION = reader.IsDBNull(reader.GetOrdinal("FECHA_MODIFICACION")) ? null : reader.GetDateTime(reader.GetOrdinal("FECHA_MODIFICACION")),
            USUARIO_MODIFICACION = reader.IsDBNull(reader.GetOrdinal("USUARIO_MODIFICACION")) ? null : reader.GetString(reader.GetOrdinal("USUARIO_MODIFICACION"))
        };
    }

    public async Task<(bool Exito, string Mensaje)> RegularizarImagenDigemid(VentaDigemidRegularizarRequestDTO request)
    {
        if (request == null || request.DOCENTRY <= 0)
        {
            return (false, "Parámetros de regularización inválidos.");
        }

        var nombreArchivo = GuardarArchivoImagenDigemid(
            request.DOCENTRY, 
            request.LICTRADNUM, 
            request.FECHA_CAPTURA == default ? DateTime.Now : request.FECHA_CAPTURA, 
            request.IMAGEN_BASE64
        );

        await _sql.ExecuteNonQueryAsync(
            "SP_PV_REGULARIZAR_IMAGEN_DIGEMID",
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DocEntry", request.DOCENTRY),
            _sql.CreateParameter("@FechaConsulta", request.FECHA_CONSULTA == default ? DateTime.Now : request.FECHA_CONSULTA),
            _sql.CreateParameter("@FechaCaptura", request.FECHA_CAPTURA == default ? DateTime.Now : request.FECHA_CAPTURA),
            _sql.CreateParameter("@NombreArchivo", nombreArchivo),
            _sql.CreateParameter("@NombreOriginal", (object?)nombreArchivo ?? DBNull.Value),
            _sql.CreateParameter("@EstadoServicioDigemid", request.ESTADO_SERVICIO_DIGEMID ?? "EXITOSO"),
            _sql.CreateParameter("@TieneDataDigemid", request.TIENE_DATA_DIGEMID),
            _sql.CreateParameter("@EstablecimientoJson", (object?)request.ESTABLECIMIENTO_JSON ?? DBNull.Value),
            _sql.CreateParameter("@Usuario", (object?)request.USUARIO ?? DBNull.Value),
            _sql.CreateParameter("@CardCode", (object?)request.CARDCODE ?? DBNull.Value),
            _sql.CreateParameter("@CardName", (object?)request.CARDNAME ?? DBNull.Value),
            _sql.CreateParameter("@LicTradNum", (object?)request.LICTRADNUM ?? DBNull.Value),
            _sql.CreateParameter("@DocEntrySap", (object?)request.DOCENTRY_SAP ?? DBNull.Value)
        );

        return (true, "Constancia DIGEMID regularizada exitosamente.");
    }

    public (byte[]? Bytes, string? ContentType) ObtenerArchivoImagenDigemid(string nombreArchivo)
    {
        if (string.IsNullOrWhiteSpace(nombreArchivo)) return (null, null);

        // OWASP Path Traversal prevention: sanitizar nombre base
        var sanitized = Path.GetFileName(nombreArchivo);
        if (!sanitized.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return (null, null);

        var rutaCarpeta = ResolverRutaCarpetaDigemid();
        var rutaCompleta = Path.Combine(rutaCarpeta, sanitized);

        if (!File.Exists(rutaCompleta)) return (null, null);

        var bytes = File.ReadAllBytes(rutaCompleta);
        return (bytes, "image/png");
    }

    #endregion

    #region Gestión de Estado de Notas de Crédito (Activar / Inactivar)

    public async Task<string?> ObtenerOrinRecordOrden(int docEntry)
    {
        var header = await _sql.QuerySingleOrDefaultAsync(
            "SOPH_SP_LST_SKDOCS",
            MapVentaCargarHeader,
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry),
            _sql.CreateParameter("@DOCDATE", DBNull.Value),
            _sql.CreateParameter("@DOCDATEE", DBNull.Value),
            _sql.CreateParameter("@CONDITION", ""),
            _sql.CreateParameter("@PROCEED", "F")
        );

        return header?.ORIN_RECORD;
    }

    private sealed class OrdenEstadoNcDTO
    {
        public string OrinRecord { get; set; } = "";
        public string DocStatus { get; set; } = "";
        public string SendStatus { get; set; } = "";
        public string NotaCredito { get; set; } = "";
        public string DocNumSap { get; set; } = "";
        public string CardCode { get; set; } = "";
        public string DocDate { get; set; } = "";
    }

    public async Task<(string? OrinRecord, string? DocStatus, string? EstadoEnvio, bool EsModificable, List<NotaCreditoOrdenItemDTO> Items)> ObtenerDatosNotasCreditoOrden(int docEntry)
    {
        const string sql = @"
            SELECT ISNULL(ORIN_RECORD, '') AS ORIN_RECORD,
                   ISNULL(DOCSTATUS, '') AS DOCSTATUS,
                   ISNULL(SENDSTATUS, '') AS SENDSTATUS,
                   ISNULL(CARDCODE, '') AS CARDCODE
            FROM T_SK_ODOCS WITH (NOLOCK)
            WHERE DOCENTRY = @DOCENTRY";

        var datos = await _sql.QuerySingleOrDefaultAsync(
            sql,
            reader => new OrdenEstadoNcDTO
            {
                OrinRecord = reader.GetString(0),
                DocStatus = reader.GetString(1).Trim().ToUpperInvariant(),
                SendStatus = reader.GetString(2).Trim().ToUpperInvariant(),
                CardCode = reader.GetString(3).Trim()
            },
            TipoConexionSql.POS,
            CommandType.Text,
            _sql.CreateParameter("@DOCENTRY", docEntry)
        );

        if (datos == null)
        {
            return (null, null, null, false, new List<NotaCreditoOrdenItemDTO>());
        }

        string docStatus = datos.DocStatus;
        string sendStatus = datos.SendStatus;

        // Calcular estado legible alineado a SOPH_SP_LST_SKDOCS y Punto de Venta
        string estadoEnvio = docStatus switch
        {
            "O" when sendStatus == "S" => "CREADO SAP",
            "O" => "CREADO",
            "W" => "ENVIADO WMS",
            "C" when sendStatus == "S" => "CANCELADO SAP",
            "C" => "CANCELADO",
            "Z" => "ANULADO/INTERMEDIA",
            "E" => "BORRADOR",
            "P" => "IMPRESO/SAP",
            "L" => "ERROR/LOTE",
            _ => !string.IsNullOrEmpty(docStatus) ? docStatus : "DESCONOCIDO"
        };

        // Regla: Solamente debe poder modificarse si el estado es CREADO, CREADO SAP o ENVIADO WMS.
        // Si el estado es CANCELADO / CANCELADO SAP (o cualquier otro fuera de los permitidos), es solo lectura.
        bool esCancelado = docStatus is "C" or "Z";
        bool esPermitido = docStatus is "O" or "W";
        bool esModificable = !esCancelado && esPermitido;

        var items = new List<NotaCreditoOrdenItemDTO>();
        var rawRecord = !string.IsNullOrWhiteSpace(datos.OrinRecord) ? datos.OrinRecord : string.Empty;

        if (!string.IsNullOrWhiteSpace(rawRecord))
        {
            var tokens = rawRecord.Split(';', StringSplitOptions.RemoveEmptyEntries);
            int idx = 0;
            foreach (var t in tokens)
            {
                var trimmed = t.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed.Contains('|'))
                {
                    // Formato nuevo: ESTADO|DOCENTRY|SALDO|NUMATCARD
                    var parts = trimmed.Split('|');
                    var estado = (parts[0] ?? "1").Trim();
                    int.TryParse(parts.Length > 1 ? parts[1].Trim() : "0", out int deSap);
                    decimal.TryParse(parts.Length > 2 ? parts[2].Trim().Replace(',', '.') : "0", NumberStyles.Any, CultureInfo.InvariantCulture, out decimal monto);
                    string numAtCard = parts.Length > 3 ? parts[3].Trim() : string.Empty;

                    items.Add(new NotaCreditoOrdenItemDTO
                    {
                        Index = idx++,
                        Estado = estado == "0" ? "0" : "1",
                        DocEntrySap = deSap,
                        DocNum = 0,
                        NumAtCard = numAtCard,
                        Monto = monto,
                        EsFormatoAntiguo = false,
                        PermiteModificar = esModificable
                    });
                }
                else if (trimmed.Contains('.'))
                {
                    // Formato antiguo: DOCNUM.SALDO (o DOCNUM.SALDO.DECIMAL)
                    var firstDot = trimmed.IndexOf('.');
                    if (firstDot > 0 && firstDot < trimmed.Length - 1)
                    {
                        int.TryParse(trimmed.Substring(0, firstDot).Trim(), out int docNum);
                        decimal.TryParse(trimmed.Substring(firstDot + 1).Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal monto);

                        items.Add(new NotaCreditoOrdenItemDTO
                        {
                            Index = idx++,
                            Estado = "1",
                            DocEntrySap = 0,
                            DocNum = docNum,
                            NumAtCard = string.Format("NC {0}", docNum),
                            Monto = monto,
                            EsFormatoAntiguo = true,
                            PermiteModificar = esModificable
                        });
                    }
                }
                else if (int.TryParse(trimmed, out int docNumSolo) && docNumSolo > 0)
                {
                    // Formato antiguo: solo DOCNUM sin saldo
                    items.Add(new NotaCreditoOrdenItemDTO
                    {
                        Index = idx++,
                        Estado = "1",
                        DocEntrySap = 0,
                        DocNum = docNumSolo,
                        NumAtCard = string.Format("NC {0}", docNumSolo),
                        Monto = 0m,
                        EsFormatoAntiguo = true,
                        PermiteModificar = esModificable
                    });
                }
            }

            // Enriquecer datos con SAP HANA para obtener DocEntry real, NumAtCard real y verificar si está cerrada en SAP
            if (items.Count > 0)
            {
                try
                {
                    var docEntriesBuscar = items.Where(i => i.DocEntrySap > 0).Select(i => i.DocEntrySap).Distinct().ToList();
                    var docNumsBuscar = items.Where(i => i.DocNum > 0).Select(i => i.DocNum).Distinct().ToList();

                    if (docEntriesBuscar.Count > 0 || docNumsBuscar.Count > 0)
                    {
                        var conditions = new List<string>();
                        if (docEntriesBuscar.Count > 0)
                            conditions.Add(string.Format("T0.\"DocEntry\" IN ({0})", string.Join(",", docEntriesBuscar)));
                        if (docNumsBuscar.Count > 0)
                            conditions.Add(string.Format("T0.\"DocNum\" IN ({0})", string.Join(",", docNumsBuscar)));

                        string sqlHana = string.Format(
                            @"SELECT T0.""DocEntry"" AS ""DOCENTRY"",
                                     COALESCE(NULLIF(TRIM(T0.""NumAtCard""), ''), TO_VARCHAR(T0.""DocNum"")) AS ""NUMATCARD"",
                                     T0.""DocNum"" AS ""DOCNUM"",
                                     ROUND(T0.""DocTotal"", 2) AS ""TOTAL"",
                                     T0.""DocStatus"" AS ""DOCSTATUS"",
                                     T0.""CardCode"" AS ""CARDCODE""
                              FROM ""{0}"".""ORIN"" T0
                              WHERE {1}",
                            _hana.CompanyDB,
                            string.Join(" OR ", conditions)
                        );

                        var ncsHana = await _hana.QueryListAsync(
                            sqlHana,
                            reader => new
                            {
                                DocEntry = reader.GetInt32(0),
                                NumAtCard = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                DocNum = reader.GetInt32(2),
                                Total = reader.GetDecimal(3),
                                DocStatus = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                                CardCode = reader.IsDBNull(5) ? string.Empty : reader.GetString(5)
                            },
                            CommandType.Text
                        );

                        foreach (var it in items)
                        {
                            // 1. Prioridad: Match por DocEntry exacto
                            var match = ncsHana.FirstOrDefault(h => it.DocEntrySap > 0 && h.DocEntry == it.DocEntrySap);

                            // 2. Prioridad: Match por DocNum y CardCode de la orden
                            if (match == null && it.DocNum > 0)
                            {
                                match = ncsHana.FirstOrDefault(h =>
                                    h.DocNum == it.DocNum &&
                                    (!string.IsNullOrEmpty(datos.CardCode) && h.CardCode == datos.CardCode)
                                );
                            }

                            // 3. Prioridad: Match por DocNum y Monto coincidente
                            if (match == null && it.DocNum > 0)
                            {
                                match = ncsHana.FirstOrDefault(h =>
                                    h.DocNum == it.DocNum &&
                                    (it.Monto > 0 && Math.Abs(h.Total - it.Monto) < 0.05m)
                                );
                            }

                            // 4. Prioridad: Primer match disponible por DocNum
                            if (match == null && it.DocNum > 0)
                            {
                                match = ncsHana.FirstOrDefault(h => h.DocNum == it.DocNum);
                            }

                            if (match != null)
                            {
                                it.DocEntrySap = match.DocEntry;
                                it.DocNum = match.DocNum;
                                if (!string.IsNullOrEmpty(match.NumAtCard))
                                    it.NumAtCard = match.NumAtCard;
                                if (it.Monto <= 0 && match.Total > 0)
                                    it.Monto = match.Total;

                                it.EsCerradaSap = match.DocStatus == "C";
                                if (it.EsCerradaSap)
                                {
                                    it.PermiteModificar = false;
                                }
                            }
                            else
                            {
                                if (it.DocEntrySap <= 0 && it.DocNum > 0)
                                    it.DocEntrySap = it.DocNum;
                                if (string.IsNullOrEmpty(it.NumAtCard) && it.DocNum > 0)
                                    it.NumAtCard = string.Format("NC {0}", it.DocNum);
                            }
                        }
                    }
                }
                catch (Exception exHana)
                {
                    Console.WriteLine(string.Format("[ObtenerDatosNotasCreditoOrden] Error al enriquecer con SAP HANA: {0}", exHana.Message));
                    foreach (var it in items)
                    {
                        if (it.DocEntrySap <= 0 && it.DocNum > 0) it.DocEntrySap = it.DocNum;
                        if (string.IsNullOrEmpty(it.NumAtCard) && it.DocNum > 0) it.NumAtCard = string.Format("NC {0}", it.DocNum);
                    }
                }
            }
        }

        return (datos.OrinRecord, docStatus, estadoEnvio, esModificable, items);
    }

    public async Task<bool> ActualizarEstadoNotasCredito(int docEntry, string orinRecord)
    {
        // 1. Validar estado actual de la orden en T_SK_ODOCS
        const string sqlValidar = @"
            SELECT ISNULL(ORIN_RECORD, '') AS ORIN_RECORD,
                   ISNULL(DOCSTATUS, '') AS DOCSTATUS,
                   ISNULL(SENDSTATUS, '') AS SENDSTATUS
            FROM T_SK_ODOCS WITH (NOLOCK)
            WHERE DOCENTRY = @DOCENTRY";

        var datosOrden = await _sql.QuerySingleOrDefaultAsync(
            sqlValidar,
            reader => new OrdenEstadoNcDTO
            {
                OrinRecord = reader.GetString(0),
                DocStatus = reader.GetString(1).Trim().ToUpperInvariant(),
                SendStatus = reader.GetString(2).Trim().ToUpperInvariant()
            },
            TipoConexionSql.POS,
            CommandType.Text,
            _sql.CreateParameter("@DOCENTRY", docEntry)
        );

        if (datosOrden == null)
        {
            throw new InvalidOperationException($"No se encontró la orden de venta N° {docEntry}.");
        }

        string docStatus = datosOrden.DocStatus;
        string sendStatus = datosOrden.SendStatus;

        bool esCancelado = docStatus is "C" or "Z";
        if (esCancelado)
        {
            string motivo = (docStatus == "C" && sendStatus == "S") ? "CANCELADO SAP" : "CANCELADO";
            throw new InvalidOperationException($"No se pueden modificar notas de crédito de la orden N° {docEntry} porque se encuentra en estado {motivo}. Solamente está disponible para ver y cerrar.");
        }

        bool esPermitido = docStatus is "O" or "W";
        if (!esPermitido)
        {
            throw new InvalidOperationException("Solo se permite modificar notas de crédito en órdenes con estado CREADO, CREADO SAP o ENVIADO WMS.");
        }

        // 2. Ejecutar actualización exclusiva de ORIN_RECORD
        var dt = await _sql.QueryDataTableAsync(
            "dbo.CBF_SP_PV_ACTUALIZAR_ESTADO_NC_SKODOCS",
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@DOCENTRY", docEntry),
            _sql.CreateParameter("@ORIN_RECORD", orinRecord ?? "")
        );

        if (dt != null && dt.Rows.Count > 0 && dt.Columns.Contains("FILAS_AFECTADAS"))
        {
            var filas = Convert.ToInt32(dt.Rows[0]["FILAS_AFECTADAS"]);
            return filas > 0;
        }

        return false;
    }

    #endregion

    #region Merchandising PVD (Almacén Nicolás Arriola - Modal de Venta)

    public async Task<List<MerchArticuloVentaDTO>> BuscarArticulosMerch(string? filtro = null)
    {
        var lista = await _sql.QueryListAsync(
            "dbo.CBF_SP_PV_BUSCAR_ARTICULOS_MERCH",
            reader => new MerchArticuloVentaDTO
            {
                IdArticulo = Convert.ToInt32(reader["IdArticulo"]),
                Codigo = reader["Codigo"]?.ToString() ?? "",
                Nombre = reader["Nombre"]?.ToString() ?? "",
                Descripcion = reader["Descripcion"]?.ToString() ?? "",
                Categoria = reader["Categoria"]?.ToString() ?? "",
                UnidadMedida = reader["UnidadMedida"]?.ToString() ?? "UND",
                StockDisponible = reader.IsDBNull(reader.GetOrdinal("StockDisponible")) ? 0 : Convert.ToInt32(reader["StockDisponible"]),
                IdSede = reader.IsDBNull(reader.GetOrdinal("IdSede")) ? 2 : Convert.ToInt32(reader["IdSede"]),
                RutaImagen = reader["RutaImagen"]?.ToString() ?? ""
            },
            TipoConexionSql.POS,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@FILTRO", string.IsNullOrWhiteSpace(filtro) ? (object)DBNull.Value : filtro.Trim())
        );

        Console.WriteLine($"[MERCH-PVD] BuscarArticulosMerch con filtro='{filtro}' retornó {lista.Count} artículos.");
        return lista;
    }

    private async Task InsertarDetallesMerchBatch(SqlConnection con, SqlTransaction tran, int docEntry, List<VentaDetalleDTO> detallesMerch)
    {
        if (detallesMerch == null || detallesMerch.Count == 0) return;

        foreach (var m in detallesMerch)
        {
            int idArticuloMerch = m.ID_ARTICULO_MERCH ?? 0;

            // Auto-recuperación defensiva: Si ID_ARTICULO_MERCH viene en 0 o nulo (ej. borrador local antiguo),
            // lo resolvemos directamente en BD desde [CBF].[dbo].[MERCH_ARTICULO] usando el código ITEMCODE
            if (idArticuloMerch <= 0 && !string.IsNullOrWhiteSpace(m.ITEMCODE))
            {
                using var cmdBuscar = new SqlCommand(@"
                    SELECT TOP 1 ID_ARTICULO 
                    FROM [CBF].[dbo].[MERCH_ARTICULO] WITH (NOLOCK) 
                    WHERE CODIGO = @CODIGO", con, tran);
                cmdBuscar.Parameters.AddWithValue("@CODIGO", m.ITEMCODE.Trim());
                var resId = await cmdBuscar.ExecuteScalarAsync();
                if (resId != null && resId != DBNull.Value && int.TryParse(resId.ToString(), out int idRes) && idRes > 0)
                {
                    idArticuloMerch = idRes;
                    m.ID_ARTICULO_MERCH = idRes;
                }
            }

            if (idArticuloMerch <= 0)
            {
                throw new InvalidOperationException($"El artículo de merchandising '{m.ITEMCODE}' no existe en el catálogo maestro de Intranet (CBF.dbo.MERCH_ARTICULO) o su identificador es inválido.");
            }

            using var cmd = new SqlCommand(@"
                INSERT INTO dbo.T_SK_DOCS_MERCH 
                (DOCENTRY, LINE_ID, ID_ARTICULO_MERCH, ITEMCODE, ITEMNAME, QUANTITY, PRICE, LINE_TOTAL, FORSALE, UOM, OBSERVACION, USUARIO_REGISTRO)
                VALUES 
                (@DOCENTRY, @LINE_ID, @ID_ARTICULO_MERCH, @ITEMCODE, @ITEMNAME, @QUANTITY, 0, 0, @FORSALE, @UOM, @OBSERVACION, @USUARIO_REGISTRO)", con, tran);

            cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
            cmd.Parameters.AddWithValue("@LINE_ID", m.LINE_ID);
            cmd.Parameters.AddWithValue("@ID_ARTICULO_MERCH", idArticuloMerch);
            cmd.Parameters.AddWithValue("@ITEMCODE", (object?)m.ITEMCODE ?? "");
            cmd.Parameters.AddWithValue("@ITEMNAME", (object?)m.ITEMNAME ?? "");
            cmd.Parameters.AddWithValue("@QUANTITY", m.QUANTITY > 0 ? m.QUANTITY : 1);
            cmd.Parameters.AddWithValue("@FORSALE", m.FORSALE);
            cmd.Parameters.AddWithValue("@UOM", string.IsNullOrWhiteSpace(m.UMD_NOMBRE) ? "UND" : m.UMD_NOMBRE);
            cmd.Parameters.AddWithValue("@OBSERVACION", (object?)m.OBSERVACION_MERCH ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@USUARIO_REGISTRO", "PVD");

            await cmd.ExecuteNonQueryAsync();
        }
    }

    private async Task AfectarStockMerch(SqlConnection con, SqlTransaction tran, string accion, int docEntry, string usuario, string observacion)
    {
        using var cmd = new SqlCommand("dbo.CBF_SP_PV_AFECTAR_STOCK_MERCH_VENTA", con, tran);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.AddWithValue("@ACCION", accion);
        cmd.Parameters.AddWithValue("@DOCENTRY", docEntry);
        cmd.Parameters.AddWithValue("@USUARIO", usuario);
        cmd.Parameters.AddWithValue("@OBSERVACION", observacion);
        await cmd.ExecuteNonQueryAsync();
    }

    #endregion

    // ========== PRODUCTOS VENTAS CONTADO ==========

    public async Task<List<ProductoVentaContadoDTO>> BuscarProductosVentaContado(ProductoVentaContadoFiltroDTO filtro)
    {
        var commandText = "SP_BUSCAR_PRODUCTOS_VENTA_CONTADO";

        return await _sql.QueryListAsync(
            commandText,
            MapProductoVentaContado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@CRITERIO", string.IsNullOrWhiteSpace(filtro.CRITERIO) ? DBNull.Value : filtro.CRITERIO.Trim()),
            _sql.CreateParameter("@ESTADO", (object?)filtro.ESTADO ?? DBNull.Value)
        );
    }

    public async Task<ProductoVentaContadoDTO?> ObtenerProductoVentaContado(int id)
    {
        var commandText = "SP_OBTENER_PRODUCTO_VENTA_CONTADO";

        var lista = await _sql.QueryListAsync(
            commandText,
            MapProductoVentaContado,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_PRODUCTO_VENTA_CONTADO", id)
        );

        return lista.FirstOrDefault();
    }

    public async Task<int> InsertarProductoVentaContado(ProductoVentaContadoGuardarDTO dto)
    {
        var commandText = "SP_INSERTAR_PRODUCTO_VENTA_CONTADO";

        return await _sql.QuerySingleAsync(
            commandText,
            reader => reader.GetInt32(0),
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODE", dto.ITEMCODE.Trim()),
            _sql.CreateParameter("@DESCRIPCION_SAP", string.IsNullOrWhiteSpace(dto.DESCRIPCION_SAP) ? DBNull.Value : dto.DESCRIPCION_SAP.Trim()),
            _sql.CreateParameter("@USUARIO_CREACION", dto.USUARIO > 0 ? dto.USUARIO : DBNull.Value)
        );
    }

    public async Task<int> ActualizarProductoVentaContado(ProductoVentaContadoGuardarDTO dto)
    {
        var commandText = "SP_ACTUALIZAR_PRODUCTO_VENTA_CONTADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_PRODUCTO_VENTA_CONTADO", dto.ID_PRODUCTO_VENTA_CONTADO),
            _sql.CreateParameter("@ESTADO", dto.ESTADO),
            _sql.CreateParameter("@USUARIO_MODIFICACION", dto.USUARIO > 0 ? dto.USUARIO : DBNull.Value)
        );
    }

    public async Task<int> EliminarProductoVentaContado(int id, int usuarioModificacion)
    {
        var commandText = "SP_ELIMINAR_PRODUCTO_VENTA_CONTADO";

        return await _sql.ExecuteNonQueryAsync(
            commandText,
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ID_PRODUCTO_VENTA_CONTADO", id),
            _sql.CreateParameter("@USUARIO_MODIFICACION", usuarioModificacion > 0 ? usuarioModificacion : DBNull.Value)
        );
    }

    public async Task<List<ProductoVentaContadoDTO>> ValidarProductosVentaContadoBatch(List<string> itemcodes)
    {
        var codigos = (itemcodes ?? new List<string>())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (codigos.Count == 0)
            return new List<ProductoVentaContadoDTO>();

        var commandText = "SP_VALIDAR_PRODUCTOS_VENTA_CONTADO";
        var csv = string.Join(",", codigos);

        return await _sql.QueryListAsync(
            commandText,
            reader =>
            {
                int ordId = reader.GetOrdinal("ID_PRODUCTO_VENTA_CONTADO");
                int ordItem = reader.GetOrdinal("ITEMCODE");
                int ordArt = reader.GetOrdinal("ARTICULO");

                return new ProductoVentaContadoDTO
                {
                    ID_PRODUCTO_VENTA_CONTADO = reader.GetInt32(ordId),
                    ITEMCODE = reader.IsDBNull(ordItem) ? null : reader.GetString(ordItem),
                    ARTICULO = reader.IsDBNull(ordArt) ? null : reader.GetString(ordArt),
                    ESTADO = true
                };
            },
            TipoConexionSql.Produccion,
            CommandType.StoredProcedure,
            _sql.CreateParameter("@ITEMCODES", csv)
        );
    }

    private static ProductoVentaContadoDTO MapProductoVentaContado(DbDataReader reader)
    {
        int ordId = reader.GetOrdinal("ID_PRODUCTO_VENTA_CONTADO");
        int ordItemcode = reader.GetOrdinal("ITEMCODE");
        int ordArticulo = reader.GetOrdinal("ARTICULO");
        int ordEstado = reader.GetOrdinal("ESTADO");
        int ordUsuCre = reader.GetOrdinal("USUARIO_CREACION");
        int ordFechaCre = reader.GetOrdinal("FECHAHORA_CREACION");
        int ordUsuMod = reader.GetOrdinal("USUARIO_MODIFICACION");
        int ordFechaMod = reader.GetOrdinal("FECHAHORA_MODIFICACION");

        return new ProductoVentaContadoDTO
        {
            ID_PRODUCTO_VENTA_CONTADO = reader.GetInt32(ordId),
            ITEMCODE = reader.IsDBNull(ordItemcode) ? null : reader.GetString(ordItemcode),
            ARTICULO = reader.IsDBNull(ordArticulo) ? null : reader.GetString(ordArticulo),
            ESTADO = !reader.IsDBNull(ordEstado) && reader.GetBoolean(ordEstado),
            USUARIO_CREACION = reader.IsDBNull(ordUsuCre) ? null : reader.GetInt32(ordUsuCre),
            FECHAHORA_CREACION = reader.IsDBNull(ordFechaCre) ? null : reader.GetString(ordFechaCre),
            USUARIO_MODIFICACION = reader.IsDBNull(ordUsuMod) ? null : reader.GetInt32(ordUsuMod),
            FECHAHORA_MODIFICACION = reader.IsDBNull(ordFechaMod) ? null : reader.GetString(ordFechaMod)
        };
    }
}

