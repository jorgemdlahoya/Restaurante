namespace Restaurante.Application.Abstracciones;

/// <summary>Genera y verifica códigos de vinculación de impresoras. El código nunca se guarda: sólo su huella.</summary>
public interface IGeneradorCodigoVinculacion
{
    /// <summary>Código aleatorio (base64url, 43 caracteres) y su huella SHA-256 en hexadecimal minúsculo.</summary>
    (string Codigo, string Huella) Generar();

    /// <summary>Huella SHA-256 (hexadecimal minúsculo, 64 caracteres) de un código presentado.</summary>
    string Huella(string codigo);
}
