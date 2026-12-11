namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Alineación de un renglón del ticket.</summary>
public enum AlineacionRenglon
{
    Izquierda,
    Centro,
}

/// <summary>Estilo de un renglón del ticket (doble tamaño = doble alto y ancho).</summary>
public enum EstiloRenglon
{
    Normal,
    DobleTamano,
}

/// <summary>Un renglón de texto del ticket, ya maquetado al ancho del papel.</summary>
public sealed record RenglonTicket(
    string Texto,
    AlineacionRenglon Alineacion = AlineacionRenglon.Izquierda,
    EstiloRenglon Estilo = EstiloRenglon.Normal);

/// <summary>Ticket de impresión: renglones ordenados para un papel de <see cref="Columnas"/> columnas.</summary>
public sealed class Ticket(int columnas, IReadOnlyList<RenglonTicket> renglones)
{
    public int Columnas { get; } = columnas;

    public IReadOnlyList<RenglonTicket> Renglones { get; } = renglones;

    /// <summary>
    /// Texto legible del ticket: renglones unidos con LF; los centrados llevan a la izquierda los espacios con que la
    /// impresora los centra y ningún renglón termina en espacios.
    /// </summary>
    public string ComoTexto() => string.Join('\n', Renglones.Select(Renderizar));

    private string Renderizar(RenglonTicket renglon)
    {
        var texto = renglon.Texto.TrimEnd();
        if (renglon.Alineacion != AlineacionRenglon.Centro)
            return texto;

        var ancho = renglon.Estilo == EstiloRenglon.DobleTamano ? Columnas / 2 : Columnas;
        var sangria = Math.Max(0, (ancho - texto.Length) / 2);
        return new string(' ', sangria) + texto;
    }
}
