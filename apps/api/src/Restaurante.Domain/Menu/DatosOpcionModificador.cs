namespace Restaurante.Domain.Menu;

/// <summary>Datos editables de una opción de modificador (el grupo se pasa aparte).</summary>
public sealed record DatosOpcionModificador(string Nombre, decimal PrecioExtra, int Orden);
