using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class LineaCarritoWhatsAppConfiguration : IEntityTypeConfiguration<LineaCarritoWhatsApp>
{
    public void Configure(EntityTypeBuilder<LineaCarritoWhatsApp> builder)
    {
        builder.ToTable("lineas_carrito_whatsapp", t =>
            t.HasCheckConstraint("ck_lineas_carrito_whatsapp_cantidad", "cantidad between 1 and 99"));
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.CarritoId).HasColumnName("carrito_id").IsRequired();
        // La variante puede dejar de existir (la línea se muestra «ya no disponible»): sin clave foránea.
        builder.Property(l => l.VarianteId).HasColumnName("variante_id").IsRequired();
        builder.Property(l => l.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(l => l.Orden).HasColumnName("orden").IsRequired();
        // 025: precio unitario que vio el cliente en el resumen final.
        builder.Property(l => l.PrecioMostrado).HasColumnName("precio_mostrado").HasColumnType("numeric(10,2)");

        var opciones = builder.Property(l => l.OpcionIds).HasColumnName("opcion_ids").HasColumnType("uuid[]")
            .HasDefaultValueSql("'{}'").IsRequired();
        opciones.HasConversion(
            v => v.ToArray(),
            v => v.ToList(),
            new ValueComparer<IReadOnlyList<Guid>>(
                (a, b) => a!.SequenceEqual(b!),
                v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g)),
                v => v.ToList()));
    }
}
