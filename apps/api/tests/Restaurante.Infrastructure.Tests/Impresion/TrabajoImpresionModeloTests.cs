using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurante.Domain.Impresion;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Impresion;

/// <summary>Mapeo de los trabajos de impresión (030); sólo lee el modelo, no abre conexión.</summary>
public sealed class TrabajoImpresionModeloTests
{
    private static IEntityType Entidad()
    {
        using var ctx = new RestauranteDbContextFactory().CreateDbContext([]);
        return ctx.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TrabajoImpresion))!;
    }

    private static IIndex Indice(string nombre) =>
        Assert.Single(Entidad().GetIndexes(), i => i.GetDatabaseName() == nombre);

    [Fact(DisplayName = "030/RF-10: las columnas es_reimpresion (false por omisión) y solicitado_por_usuario_id están mapeadas")]
    public void Las_columnas_de_reimpresion_estan_mapeadas()
    {
        var entidad = Entidad();
        var esReimpresion = entidad.FindProperty(nameof(TrabajoImpresion.EsReimpresion))!;
        var solicitadoPor = entidad.FindProperty(nameof(TrabajoImpresion.SolicitadoPorUsuarioId))!;

        Assert.Equal("es_reimpresion", esReimpresion.GetColumnName());
        Assert.Equal(false, esReimpresion.GetDefaultValue());
        Assert.Equal("solicitado_por_usuario_id", solicitadoPor.GetColumnName());
        Assert.True(solicitadoPor.IsNullable);
    }

    [Fact(DisplayName = "030/RF-10: el índice de un trabajo por pedido y estación sólo cuenta los originales")]
    public void El_indice_de_originales_excluye_las_reimpresiones()
    {
        var indice = Indice("ix_trabajos_impresion_pedido_estacion");

        Assert.True(indice.IsUnique);
        Assert.Equal("es_reimpresion = false", indice.GetFilter());
    }

    [Fact(DisplayName = "030/RF-09: hay como mucho un trabajo esperando por pedido y estación")]
    public void El_indice_de_espera_es_unico_por_pedido_y_estacion()
    {
        var indice = Indice("ix_trabajos_impresion_pedido_estacion_esperando");

        Assert.True(indice.IsUnique);
        Assert.Equal("estado IN ('Pendiente', 'Enviado', 'Fallido')", indice.GetFilter());
        Assert.Equal(
            [nameof(TrabajoImpresion.PedidoId), nameof(TrabajoImpresion.Estacion)],
            indice.Properties.Select(p => p.Name));
    }
}
