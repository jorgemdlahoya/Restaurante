namespace Restaurante.Domain.Menu;

/// <summary>Datos editables de un grupo de modificadores (el restaurante se pasa aparte).</summary>
public sealed record DatosGrupoModificadores(string Nombre, int Minimo, int Maximo);
