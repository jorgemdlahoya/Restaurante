using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class ConversacionWhatsAppConfiguration : IEntityTypeConfiguration<ConversacionWhatsApp>
{
    public void Configure(EntityTypeBuilder<ConversacionWhatsApp> builder)
    {
        builder.ToTable("conversaciones_whatsapp");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(c => c.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(c => c.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(c => c.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(c => c.Telefono).HasColumnName("telefono").HasMaxLength(13).IsRequired();
        // La categoría puede dejar de existir: sin clave foránea.
        builder.Property(c => c.CategoriaId).HasColumnName("categoria_id");
        // La variante puede dejar de existir: sin clave foránea.
        builder.Property(c => c.VarianteEnEspera).HasColumnName("variante_en_espera");
        // 027: la línea puede dejar de existir: sin clave foránea.
        builder.Property(c => c.LineaEnEspera).HasColumnName("linea_en_espera");
        // 026: elección de opciones en curso; el grupo puede dejar de existir: sin clave foránea.
        builder.Property(c => c.GrupoEnCurso).HasColumnName("grupo_en_curso");
        var elegidas = builder.Property(c => c.OpcionesElegidas).HasColumnName("opciones_elegidas")
            .HasColumnType("uuid[]").HasDefaultValueSql("'{}'").IsRequired();
        elegidas.HasConversion(
            v => v.ToArray(),
            v => v.ToList(),
            new ValueComparer<IReadOnlyList<Guid>>(
                (a, b) => a!.SequenceEqual(b!),
                v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g)),
                v => v.ToList()));
        builder.Property(c => c.UltimaActividad).HasColumnName("ultima_actividad").IsRequired();
        builder.Property(c => c.Terminada).HasColumnName("terminada").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(c => new { c.SucursalId, c.Telefono }).IsUnique()
            .HasDatabaseName("ix_conversaciones_whatsapp_sucursal_telefono");
    }
}
