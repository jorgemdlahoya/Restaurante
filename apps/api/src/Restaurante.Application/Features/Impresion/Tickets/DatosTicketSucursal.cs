namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Datos de la sucursal que se imprimen en el ticket: nombre y zona horaria IANA para la fecha.</summary>
public sealed record DatosTicketSucursal(string Nombre, string ZonaHoraria);
