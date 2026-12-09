using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class EnvioCodigoConfiguration : IEntityTypeConfiguration<EnvioCodigo>
{
    public void Configure(EntityTypeBuilder<EnvioCodigo> builder)
    {
        builder.ToTable("envios_codigo");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(e => e.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.Property(e => e.PedidoId).HasColumnName("pedido_id").IsRequired();
        builder.Property(e => e.Telefono).HasColumnName("telefono").HasMaxLength(16).IsRequired();
        builder.Property(e => e.EnviadoEn).HasColumnName("enviado_en").IsRequired();
        builder.Property(e => e.Exito).HasColumnName("exito").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(e => e.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Pedido>().WithMany().HasForeignKey(e => e.PedidoId).OnDelete(DeleteBehavior.Cascade);

        // 016/RF-11: el límite por teléfono cuenta por restaurante, teléfono y ventana de tiempo.
        builder.HasIndex(e => new { e.RestauranteId, e.Telefono, e.EnviadoEn })
            .HasDatabaseName("ix_envios_codigo_restaurante_telefono_enviado");
    }
}
