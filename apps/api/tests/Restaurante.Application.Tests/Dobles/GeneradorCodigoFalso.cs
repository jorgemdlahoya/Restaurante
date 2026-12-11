using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Generador determinista: códigos "codigo-1", "codigo-2"… con huella "huella-de-{codigo}".</summary>
public sealed class GeneradorCodigoFalso : IGeneradorCodigoVinculacion
{
    private int _contador;

    public (string Codigo, string Huella) Generar()
    {
        var codigo = $"codigo-{++_contador}";
        return (codigo, Huella(codigo));
    }

    public string Huella(string codigo) => $"huella-de-{codigo}";
}
