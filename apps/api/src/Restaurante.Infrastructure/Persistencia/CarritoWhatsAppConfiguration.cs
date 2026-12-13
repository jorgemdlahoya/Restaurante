using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class CarritoWhatsAppConfiguration : IEntityTypeConfiguration<CarritoWhatsApp>
{
    public void Configure(EntityTypeBuilder<CarritoWhatsApp> builder)
    {
        builder.ToTable("carritos_whatsapp");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(c => c.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(c => c.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(c => c.Telefono).HasColumnName("telefono").HasMaxLength(13).IsRequired();
        builder.Property(c => c.UltimoCambio).HasColumnName("ultimo_cambio").IsRequired();
        builder.Property(c => c.UltimoMensajeAplicado).HasColumnName("ultimo_mensaje_aplicado").HasMaxLength(128);

        // 025: estado del cierre del pedido.
        builder.Property(c => c.PasoCierre).HasColumnName("paso_cierre").HasConversion<short>().HasDefaultValue(PasoCierreWhatsApp.Ninguno)
            .IsRequired();
        builder.Property(c => c.NombreCliente).HasColumnName("nombre_cliente").HasMaxLength(80);
        builder.Property(c => c.VersionResumen).HasColumnName("version_resumen").HasDefaultValue(0).IsRequired();

        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasMany(c => c.Lineas).WithOne().HasForeignKey(l => l.CarritoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(c => new { c.SucursalId, c.Telefono }).IsUnique()
            .HasDatabaseName("ix_carritos_whatsapp_sucursal_telefono");
        builder.HasIndex(c => c.UltimoCambio).HasDatabaseName("ix_carritos_whatsapp_ultimo_cambio");
    }
}
