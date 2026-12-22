using System.Globalization;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Arma el ticket de Cocina (sin precios) o de Mostrador (con cuenta) de un pedido (022/RF-02, RF-05..RF-10).</summary>
public static class GeneradorTicket
{
    private const int Sangria = 2;
    private const int AnchoPrecioMinimo = 8;
    private const string Separador = " · ";

    /// <remarks>
    /// Con <paramref name="reimpresionEn"/> añade «REIMPRESIÓN dd/MM/yyyy HH:mm», en la hora de la sucursal, bajo la
    /// estación (030/RF-18); sin él, el ticket es el original (030/RF-19).
    /// </remarks>
    public static Ticket Armar(
        Pedido pedido, DatosTicketSucursal sucursal, EstacionImpresion estacion, AnchoPapel ancho,
        DateTimeOffset? reimpresionEn = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(sucursal);

        if (estacion is not (EstacionImpresion.Cocina or EstacionImpresion.Mostrador))
            throw new ArgumentOutOfRangeException(nameof(estacion), estacion, "Un ticket es de una sola estación.");

        var columnas = ancho switch
        {
            AnchoPapel.Mm58 => 32,
            AnchoPapel.Mm80 => 48,
            _ => throw new ArgumentOutOfRangeException(nameof(ancho), ancho, null),
        };

        var conPrecios = estacion == EstacionImpresion.Mostrador;
        var lineas = pedido.Lineas.OrderBy(l => l.Orden).ToList();
        var anchoPrecio = conPrecios ? AnchoColumnaPrecio(pedido, lineas) : 0;

        var renglones = new List<RenglonTicket>();

        void Izquierda(IEnumerable<string> textos) =>
            renglones.AddRange(textos.Select(t => new RenglonTicket(t)));

        // Texto con sangría de 2; las continuaciones quedan con 2 más para alinearse bajo el texto.
        IEnumerable<string> Sangrado(string texto, string prefijo = "")
        {
            var partes = MaquetadorColumnas.Envolver(prefijo + texto, columnas - Sangria);
            return partes.Select(p => new string(' ', Sangria) + p);
        }

        // Encabezado (RF-05).
        foreach (var parte in MaquetadorColumnas.Envolver(TextoImprimible.Sanear(sucursal.Nombre), columnas))
            renglones.Add(new RenglonTicket(parte.Trim(), AlineacionRenglon.Centro));
        renglones.Add(new RenglonTicket(conPrecios ? "MOSTRADOR" : "COCINA", AlineacionRenglon.Centro));
        if (reimpresionEn is { } instante)
            renglones.Add(new RenglonTicket("REIMPRESIÓN " + FechaLocal(instante, sucursal), AlineacionRenglon.Centro));
        renglones.Add(new RenglonTicket(
            "ORDEN #" + pedido.Numero.ToString(CultureInfo.InvariantCulture),
            AlineacionRenglon.Centro, EstiloRenglon.DobleTamano));
        renglones.Add(new RenglonTicket(CanalYFecha(pedido, sucursal)));
        Izquierda(MaquetadorColumnas.Envolver("Cliente: " + TextoImprimible.Sanear(pedido.NombreCliente), columnas));
        var guiones = new string('-', columnas);
        renglones.Add(new RenglonTicket(guiones));

        // Líneas (RF-06, RF-07, RF-09).
        foreach (var linea in lineas)
        {
            var texto = linea.Cantidad.ToString(CultureInfo.InvariantCulture) + " " + TextoImprimible.Sanear(linea.NombrePlatillo);
            Izquierda(conPrecios
                ? MaquetadorColumnas.ConPrecio(texto, FormatoMonto.Formatear(linea.Subtotal), columnas, anchoPrecio)
                : MaquetadorColumnas.Envolver(texto, columnas));

            if (!string.IsNullOrWhiteSpace(linea.NombreVariante) && linea.NombreVariante != Variante.NombreRegular)
                Izquierda(Sangrado(TextoImprimible.Sanear(linea.NombreVariante)));

            foreach (var opcion in linea.Opciones.OrderBy(o => o.Orden))
                Izquierda(Sangrado(TextoImprimible.Sanear(opcion.NombreOpcion), "+ "));
        }

        // Cierre del Mostrador (RF-10).
        if (conPrecios)
        {
            renglones.Add(new RenglonTicket(guiones));
            Izquierda(MaquetadorColumnas.ConPrecio(
                "TOTAL", FormatoMonto.Formatear(pedido.Total), columnas, anchoPrecio));
            Izquierda(MaquetadorColumnas.Envolver(
                "IVA incluido: " + FormatoMonto.Formatear(FormatoMonto.IvaIncluido(pedido.Total)), columnas));
            renglones.Add(new RenglonTicket("Pago al recoger en caja"));
        }

        return new Ticket(columnas, renglones);
    }

    /// <summary>Largo del monto formateado más largo del ticket (líneas y total), con un mínimo de 8.</summary>
    private static int AnchoColumnaPrecio(Pedido pedido, IEnumerable<LineaPedido> lineas) =>
        Math.Max(
            AnchoPrecioMinimo,
            lineas.Select(l => l.Subtotal).Append(pedido.Total).Max(m => FormatoMonto.Formatear(m).Length));

    private static string CanalYFecha(Pedido pedido, DatosTicketSucursal sucursal)
    {
        var canal = pedido.Canal == CanalPedido.WhatsAppBot ? "WhatsApp" : "Web";
        return canal + Separador + FechaLocal(pedido.CreadoEn, sucursal);
    }

    private static string FechaLocal(DateTimeOffset instante, DatosTicketSucursal sucursal)
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var local = TimeZoneInfo.ConvertTime(instante, zona);
        return local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }
}
