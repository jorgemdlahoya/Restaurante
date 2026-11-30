using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class GrupoVarianteConfiguration : IEntityTypeConfiguration<GrupoVariante>
{
    public const string ClavePrimaria = "pk_grupos_variante";

    public void Configure(EntityTypeBuilder<GrupoVariante> builder)
    {
        builder.ToTable("grupos_variante");
        builder.HasKey(v => new { v.GrupoId, v.VarianteId }).HasName(ClavePrimaria);
        builder.Property(v => v.GrupoId).HasColumnName("grupo_id");
        builder.Property(v => v.VarianteId).HasColumnName("variante_id");
        builder.Property(v => v.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(v => v.VinculadoEn).HasColumnName("vinculado_en").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(v => v.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GrupoModificadores>().WithMany().HasForeignKey(v => v.GrupoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Variante>().WithMany().HasForeignKey(v => v.VarianteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.VarianteId, v.VinculadoEn }).HasDatabaseName("ix_grupos_variante_variante");
    }
}
