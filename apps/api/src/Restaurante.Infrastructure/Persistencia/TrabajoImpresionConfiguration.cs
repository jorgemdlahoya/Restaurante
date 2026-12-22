using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class TrabajoImpresionConfiguration : IEntityTypeConfiguration<TrabajoImpresion>
{
    public const string IndicePedidoEstacion = "ix_trabajos_impresion_pedido_estacion";
    public const string IndicePedidoEstacionEsperando = "ix_trabajos_impresion_pedido_estacion_esperando";

    public void Configure(EntityTypeBuilder<TrabajoImpresion> builder)
    {
        builder.ToTable("trabajos_impresion");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(t => t.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.Property(t => t.PedidoId).HasColumnName("pedido_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(t => t.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(t => t.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Pedido>().WithMany().HasForeignKey(t => t.PedidoId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(t => t.NumeroOrden).HasColumnName("numero_orden").IsRequired();
        builder.Property(t => t.Estacion).HasColumnName("estacion").HasConversion<short>().IsRequired();
        builder.Property(t => t.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(t => t.Intentos).HasColumnName("intentos").IsRequired();
        // El dispositivo puede darse de baja: no lleva clave foránea.
        builder.Property(t => t.DispositivoId).HasColumnName("dispositivo_id");
        builder.Property(t => t.ReclamadoEn).HasColumnName("reclamado_en");
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Property(t => t.EsReimpresion).HasColumnName("es_reimpresion").HasDefaultValue(false).IsRequired();
        // Sin clave foránea: es un dato de auditoría (030/RF-20).
        builder.Property(t => t.SolicitadoPorUsuarioId).HasColumnName("solicitado_por_usuario_id");
        // 021/RF-16, RNF-01: el reclamo concurrente se resuelve con concurrencia optimista sobre xmin.
        builder.Property<uint>("xmin").IsRowVersion();

        // Dos índices sobre las mismas columnas: sólo se distinguen si cada uno lleva nombre de modelo.
        // 030/RF-10: un único original por pedido y estación; las reimpresiones no cuentan.
        builder.HasIndex(t => new { t.PedidoId, t.Estacion }, IndicePedidoEstacion).IsUnique()
            .HasFilter("es_reimpresion = false").HasDatabaseName(IndicePedidoEstacion);
        // 030/RF-09: como mucho un trabajo sin terminar por pedido y estación, aunque lleguen dos peticiones a la vez.
        builder.HasIndex(t => new { t.PedidoId, t.Estacion }, IndicePedidoEstacionEsperando).IsUnique()
            .HasFilter("estado IN ('Pendiente', 'Enviado', 'Fallido')").HasDatabaseName(IndicePedidoEstacionEsperando);
        builder.HasIndex(t => new { t.SucursalId, t.Estado, t.CreadoEn }).HasDatabaseName("ix_trabajos_impresion_sucursal_estado");
    }
}
