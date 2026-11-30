namespace Restaurante.Application.Features.GruposModificadores;

public static class MensajesGrupo
{
    public const string NombreRepetido = "Ya existe un grupo con ese nombre";
    public const string NoEncontrado = "Grupo no encontrado";
    public const string VinculoNoEncontrado = "Vínculo no encontrado";
    public const string EnUso = "El grupo está en uso: desvincúlalo primero o desactívalo";
    public const string YaVinculado = "El grupo ya está vinculado";
    public const string YaEnPlatillo = "El grupo ya aplica a todo el platillo";
}
