using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class OpcionModificadorConfiguration : IEntityTypeConfiguration<OpcionModificador>
{
    public const string IndiceNombre = "ix_opciones_modificador_grupo_nombre";

    public void Configure(EntityTypeBuilder<OpcionModificador> builder)
    {
        builder.ToTable("opciones_modificador", t =>
        {
            t.HasCheckConstraint("ck_opciones_modificador_precio_extra", "precio_extra >= 0 and precio_extra <= 99999.99");
            t.HasCheckConstraint("ck_opciones_modificador_orden", "orden >= 1");
        });
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(o => o.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(o => o.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.HasOne<GrupoModificadores>().WithMany().HasForeignKey(o => o.GrupoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(o => o.Nombre).HasColumnName("nombre").HasMaxLength(OpcionModificador.LongitudMaximaNombre).IsRequired();
        builder.Property(o => o.NombreNormalizado).HasColumnName("nombre_normalizado")
            .HasMaxLength(OpcionModificador.LongitudMaximaNombre).IsRequired();
        builder.Property(o => o.PrecioExtra).HasColumnName("precio_extra").HasColumnType("numeric(10,2)").IsRequired();
        builder.Property(o => o.Orden).HasColumnName("orden").IsRequired();
        builder.Property(o => o.Activa).HasColumnName("activa").IsRequired();
        builder.Property(o => o.CreadaEn).HasColumnName("creada_en").IsRequired();
        builder.Property(o => o.EliminadaEn).HasColumnName("eliminada_en").IsRequired(false);

        // Único parcial: una opción eliminada libera su nombre dentro del grupo.
        builder.HasIndex(o => new { o.GrupoId, o.NombreNormalizado }).IsUnique()
            .HasFilter("eliminada_en IS NULL").HasDatabaseName(IndiceNombre);
        builder.HasIndex(o => new { o.GrupoId, o.Orden, o.Nombre })
            .HasDatabaseName("ix_opciones_modificador_grupo_orden_nombre");
    }
}
