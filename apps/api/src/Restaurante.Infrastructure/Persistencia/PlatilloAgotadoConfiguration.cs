using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class PlatilloAgotadoConfiguration : IEntityTypeConfiguration<PlatilloAgotado>
{
    public const string ClavePrimaria = "pk_platillos_agotados";

    public void Configure(EntityTypeBuilder<PlatilloAgotado> builder)
    {
        builder.ToTable("platillos_agotados");
        builder.HasKey(m => new { m.SucursalId, m.PlatilloId }).HasName(ClavePrimaria);
        builder.Property(m => m.SucursalId).HasColumnName("sucursal_id");
        builder.Property(m => m.PlatilloId).HasColumnName("platillo_id");
        builder.Property(m => m.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(m => m.MarcadoEn).HasColumnName("marcado_en").IsRequired();
        builder.Property(m => m.MarcadoPor).HasColumnName("marcado_por").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(m => m.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(m => m.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Platillo>().WithMany().HasForeignKey(m => m.PlatilloId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(m => m.MarcadoPor).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.PlatilloId).HasDatabaseName("ix_platillos_agotados_platillo");
    }
}
