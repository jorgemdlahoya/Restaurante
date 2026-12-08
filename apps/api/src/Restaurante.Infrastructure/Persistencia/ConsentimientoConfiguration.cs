using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class ConsentimientoConfiguration : IEntityTypeConfiguration<Consentimiento>
{
    public void Configure(EntityTypeBuilder<Consentimiento> builder)
    {
        builder.ToTable("consentimientos");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(c => c.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.Property(c => c.PedidoId).HasColumnName("pedido_id").IsRequired();
        builder.Property(c => c.Telefono).HasColumnName("telefono").HasMaxLength(16).IsRequired();
        builder.Property(c => c.OtorgadoEn).HasColumnName("aceptado_en").IsRequired();
        builder.Property(c => c.VersionAviso).HasColumnName("version_aviso").HasMaxLength(64).IsRequired();
        builder.Property(c => c.Canal).HasColumnName("canal").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(c => c.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Pedido>().WithMany().HasForeignKey(c => c.PedidoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => c.PedidoId).HasDatabaseName("ix_consentimientos_pedido");
    }
}
