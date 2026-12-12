using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class MensajeBuzonWhatsAppConfiguration : IEntityTypeConfiguration<MensajeBuzonWhatsApp>
{
    public void Configure(EntityTypeBuilder<MensajeBuzonWhatsApp> builder)
    {
        builder.ToTable("mensajes_salientes_whatsapp");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(m => m.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(m => m.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(m => m.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(m => m.Telefono).HasColumnName("telefono").HasMaxLength(13).IsRequired();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.Tipo).HasColumnName("tipo").HasMaxLength(10).IsRequired();
        builder.Property(m => m.Contenido).HasColumnName("contenido").HasColumnType("jsonb").IsRequired();

        builder.HasIndex(m => new { m.Telefono, m.CreadoEn }).HasDatabaseName("ix_mensajes_salientes_whatsapp_telefono");
        builder.HasIndex(m => m.CreadoEn).HasDatabaseName("ix_mensajes_salientes_whatsapp_creado_en");
    }
}
