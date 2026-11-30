using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class GrupoModificadoresConfiguration : IEntityTypeConfiguration<GrupoModificadores>
{
    public const string IndiceNombre = "ix_grupos_modificadores_restaurante_nombre";

    public void Configure(EntityTypeBuilder<GrupoModificadores> builder)
    {
        builder.ToTable("grupos_modificadores", t => t.HasCheckConstraint(
            "ck_grupos_modificadores_regla", "minimo >= 0 and maximo between 1 and 10 and minimo <= maximo"));
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(g => g.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(g => g.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(g => g.Nombre).HasColumnName("nombre").HasMaxLength(GrupoModificadores.LongitudMaximaNombre).IsRequired();
        builder.Property(g => g.NombreNormalizado).HasColumnName("nombre_normalizado")
            .HasMaxLength(GrupoModificadores.LongitudMaximaNombre).IsRequired();
        builder.Property(g => g.Minimo).HasColumnName("minimo").IsRequired();
        builder.Property(g => g.Maximo).HasColumnName("maximo").IsRequired();
        builder.Property(g => g.Activo).HasColumnName("activo").IsRequired();
        builder.Property(g => g.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(g => g.EliminadaEn).HasColumnName("eliminada_en").IsRequired(false);
        builder.Ignore(g => g.EsObligatorio);

        // Único parcial: un grupo eliminado libera su nombre.
        builder.HasIndex(g => new { g.RestauranteId, g.NombreNormalizado }).IsUnique()
            .HasFilter("eliminada_en IS NULL").HasDatabaseName(IndiceNombre);
    }
}
