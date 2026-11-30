using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class GrupoPlatilloConfiguration : IEntityTypeConfiguration<GrupoPlatillo>
{
    public const string ClavePrimaria = "pk_grupos_platillo";

    public void Configure(EntityTypeBuilder<GrupoPlatillo> builder)
    {
        builder.ToTable("grupos_platillo");
        builder.HasKey(v => new { v.GrupoId, v.PlatilloId }).HasName(ClavePrimaria);
        builder.Property(v => v.GrupoId).HasColumnName("grupo_id");
        builder.Property(v => v.PlatilloId).HasColumnName("platillo_id");
        builder.Property(v => v.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(v => v.VinculadoEn).HasColumnName("vinculado_en").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(v => v.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GrupoModificadores>().WithMany().HasForeignKey(v => v.GrupoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Platillo>().WithMany().HasForeignKey(v => v.PlatilloId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.PlatilloId, v.VinculadoEn }).HasDatabaseName("ix_grupos_platillo_platillo");
    }
}
