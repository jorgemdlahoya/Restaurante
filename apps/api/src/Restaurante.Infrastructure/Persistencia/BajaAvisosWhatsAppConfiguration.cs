using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class BajaAvisosWhatsAppConfiguration : IEntityTypeConfiguration<BajaAvisosWhatsApp>
{
    public void Configure(EntityTypeBuilder<BajaAvisosWhatsApp> builder)
    {
        builder.ToTable("bajas_avisos_whatsapp");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(b => b.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(b => b.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(b => b.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(b => b.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(b => b.Telefono).HasColumnName("telefono").HasMaxLength(13).IsRequired();
        builder.Property(b => b.DadaDeBajaEn).HasColumnName("dada_de_baja_en").IsRequired();

        builder.HasIndex(b => new { b.SucursalId, b.Telefono }).IsUnique()
            .HasDatabaseName("ix_bajas_avisos_whatsapp_sucursal_telefono");
    }
}
