using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class VarianteAgotadaConfiguration : IEntityTypeConfiguration<VarianteAgotada>
{
    public const string ClavePrimaria = "pk_variantes_agotadas";

    public void Configure(EntityTypeBuilder<VarianteAgotada> builder)
    {
        builder.ToTable("variantes_agotadas");
        builder.HasKey(m => new { m.SucursalId, m.VarianteId }).HasName(ClavePrimaria);
        builder.Property(m => m.SucursalId).HasColumnName("sucursal_id");
        builder.Property(m => m.VarianteId).HasColumnName("variante_id");
        builder.Property(m => m.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(m => m.MarcadoEn).HasColumnName("marcado_en").IsRequired();
        builder.Property(m => m.MarcadoPor).HasColumnName("marcado_por").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(m => m.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(m => m.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Variante>().WithMany().HasForeignKey(m => m.VarianteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(m => m.MarcadoPor).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.VarianteId).HasDatabaseName("ix_variantes_agotadas_variante");
    }
}
