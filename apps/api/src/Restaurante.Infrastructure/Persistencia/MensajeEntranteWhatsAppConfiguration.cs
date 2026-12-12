using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class MensajeEntranteWhatsAppConfiguration : IEntityTypeConfiguration<MensajeEntranteWhatsApp>
{
    public const string IndiceIdWhatsApp = "ix_mensajes_entrantes_whatsapp_id_whatsapp";

    public void Configure(EntityTypeBuilder<MensajeEntranteWhatsApp> builder)
    {
        builder.ToTable("mensajes_entrantes_whatsapp");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(m => m.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(m => m.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(m => m.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(m => m.IdWhatsApp).HasColumnName("id_whatsapp").HasMaxLength(128).IsRequired();
        builder.Property(m => m.Telefono).HasColumnName("telefono").HasMaxLength(13).IsRequired();
        builder.Property(m => m.FechaEnvio).HasColumnName("fecha_envio").IsRequired();
        builder.Property(m => m.RecibidoEn).HasColumnName("recibido_en").IsRequired();
        builder.Property(m => m.Tipo).HasColumnName("tipo").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(m => m.Texto).HasColumnName("texto").HasMaxLength(4096);
        builder.Property(m => m.IdRespuesta).HasColumnName("id_respuesta").HasMaxLength(200);
        builder.Property(m => m.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(m => m.Intentos).HasColumnName("intentos").IsRequired();
        builder.Property(m => m.ProcesadoEn).HasColumnName("procesado_en");
        builder.Property<uint>("xmin").IsRowVersion();

        // 023/RF-04: Meta reenvía lotes; el id de WhatsApp descarta los repetidos.
        builder.HasIndex(m => m.IdWhatsApp).IsUnique().HasDatabaseName(IndiceIdWhatsApp);
        builder.HasIndex(m => new { m.Estado, m.SucursalId, m.Telefono, m.FechaEnvio })
            .HasDatabaseName("ix_mensajes_entrantes_whatsapp_estado");
    }
}
