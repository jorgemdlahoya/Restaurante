using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class DispositivoImpresionConfiguration : IEntityTypeConfiguration<DispositivoImpresion>
{
    public void Configure(EntityTypeBuilder<DispositivoImpresion> builder)
    {
        builder.ToTable("dispositivos_impresion");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(d => d.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(d => d.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(d => d.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(d => d.Nombre).HasColumnName("nombre").HasMaxLength(DispositivoImpresion.LongitudMaximaNombre)
            .IsRequired();
        builder.Property(d => d.Ancho).HasColumnName("ancho").HasConversion<short>().IsRequired();
        builder.Property(d => d.Estaciones).HasColumnName("estaciones").HasConversion<short>().IsRequired();
        // Sólo la huella SHA-256 (hex minúsculo); el código nunca se guarda (021/RF-05, RF-07).
        builder.Property(d => d.HuellaCodigo).HasColumnName("huella_codigo").HasColumnType("char(64)").IsRequired();
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        // Borrado lógico: misma convención que el resto de entidades IEliminable (columna `eliminada_en`, convención del proyecto).
        builder.Property(d => d.EliminadaEn).HasColumnName("eliminada_en").IsRequired(false);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(d => d.HuellaCodigo).IsUnique().HasDatabaseName("ix_dispositivos_impresion_huella_codigo");
        builder.HasIndex(d => new { d.SucursalId, d.EliminadaEn }).HasDatabaseName("ix_dispositivos_impresion_sucursal");
    }
}
