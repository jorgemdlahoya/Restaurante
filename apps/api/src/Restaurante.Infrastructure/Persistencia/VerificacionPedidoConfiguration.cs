using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class VerificacionPedidoConfiguration : IEntityTypeConfiguration<VerificacionPedido>
{
    /// <summary>Índice único de una verificación por pedido; su violación es un alta concurrente (016/RNF-02).</summary>
    public const string IndicePedido = "ix_verificaciones_pedido_pedido";

    public void Configure(EntityTypeBuilder<VerificacionPedido> builder)
    {
        builder.ToTable("verificaciones_pedido");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(v => v.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(v => v.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.Property(v => v.PedidoId).HasColumnName("pedido_id").IsRequired();
        builder.Property(v => v.HashCodigo).HasColumnName("hash_codigo").IsRequired();
        builder.Property(v => v.Sal).HasColumnName("sal").IsRequired();
        builder.Property(v => v.GeneradoEn).HasColumnName("generado_en").IsRequired();
        builder.Property(v => v.VenceEn).HasColumnName("vence_en").IsRequired();
        builder.Property(v => v.IntentosRestantes).HasColumnName("intentos_restantes").IsRequired();
        builder.Property(v => v.ReenviosRestantes).HasColumnName("reenvios_restantes").IsRequired();
        builder.Property(v => v.UltimoEnvioFallido).HasColumnName("ultimo_envio_fallido").IsRequired();

        // 016/RNF-02: xmin (columna de sistema de PostgreSQL) como token de concurrencia; no crea columna.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(v => v.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(v => v.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Pedido>().WithOne().HasForeignKey<VerificacionPedido>(v => v.PedidoId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(v => v.PedidoId).IsUnique().HasDatabaseName(IndicePedido);
    }
}
