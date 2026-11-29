using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Menu;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class VarianteConfiguration : IEntityTypeConfiguration<Variante>
{
    public void Configure(EntityTypeBuilder<Variante> builder)
    {
        builder.ToTable("variantes", t => t.HasCheckConstraint(
            "ck_variantes_precio", "precio >= 0 and precio <= 99999.99"));
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(v => v.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(v => v.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(v => v.PlatilloId).HasColumnName("platillo_id").IsRequired();
        builder.HasOne<Platillo>().WithMany().HasForeignKey(v => v.PlatilloId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(v => v.Nombre).HasColumnName("nombre").HasMaxLength(Variante.LongitudMaximaNombre).IsRequired();
        builder.Property(v => v.NombreNormalizado).HasColumnName("nombre_normalizado")
            .HasMaxLength(Variante.LongitudMaximaNombre).IsRequired();
        builder.Property(v => v.Precio).HasColumnName("precio").HasColumnType("numeric(10,2)").IsRequired();
        builder.Property(v => v.Sku).HasColumnName("sku").HasMaxLength(40).IsRequired(false);
        builder.Property(v => v.SkuNormalizado).HasColumnName("sku_normalizado").HasMaxLength(40).IsRequired(false);
        builder.Property(v => v.Activa).HasColumnName("activa").IsRequired();
        builder.Property(v => v.CreadaEn).HasColumnName("creada_en").IsRequired();
        builder.Property(v => v.EliminadaEn).HasColumnName("eliminada_en").IsRequired(false);

        // Únicos parciales: una variante eliminada libera su nombre y su SKU.
        builder.HasIndex(v => new { v.PlatilloId, v.NombreNormalizado }).IsUnique()
            .HasFilter("eliminada_en IS NULL").HasDatabaseName("ix_variantes_platillo_nombre");
        builder.HasIndex(v => new { v.RestauranteId, v.SkuNormalizado }).IsUnique()
            .HasFilter("eliminada_en IS NULL AND sku IS NOT NULL").HasDatabaseName("ix_variantes_restaurante_sku");
        builder.HasIndex(v => new { v.PlatilloId, v.Precio, v.Nombre })
            .HasDatabaseName("ix_variantes_platillo_precio_nombre");
    }
}
