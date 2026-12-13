using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class PedidoConfiguration : IEntityTypeConfiguration<Pedido>
{
    public const string IndiceClave = "ix_pedidos_sucursal_clave";

    public void Configure(EntityTypeBuilder<Pedido> builder)
    {
        builder.ToTable("pedidos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.RestauranteId).HasColumnName("restaurante_id").IsRequired();
        builder.Property(p => p.SucursalId).HasColumnName("sucursal_id").IsRequired();
        builder.HasOne<RestauranteEntidad>().WithMany().HasForeignKey(p => p.RestauranteId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(p => p.SucursalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.Property(p => p.FechaLocal).HasColumnName("fecha_local").IsRequired();
        builder.Property(p => p.Canal).HasColumnName("canal").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(p => p.NombreCliente).HasColumnName("nombre_cliente").HasMaxLength(80).IsRequired();
        builder.Property(p => p.TelefonoCliente).HasColumnName("telefono_cliente").HasMaxLength(16).IsRequired();
        builder.Property(p => p.Total).HasColumnName("total").HasColumnType("numeric(10,2)").IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ClaveIdempotencia).HasColumnName("clave_idempotencia").IsRequired();

        // 017: pago en caja; el índice sirve al tablero (pedidos activos por sucursal y estado).
        builder.Property(p => p.Pagado).HasColumnName("pagado").HasDefaultValue(false).IsRequired();
        builder.Property(p => p.PagadoEn).HasColumnName("pagado_en");
        builder.HasIndex(p => new { p.SucursalId, p.Estado }).HasDatabaseName("ix_pedidos_sucursal_estado");

        // 018: cancelación; el usuario no lleva clave foránea (nulo cuando cancela el cliente).
        builder.Property(p => p.CanceladoEn).HasColumnName("cancelado_en");
        builder.Property(p => p.CanceladoPorUsuarioId).HasColumnName("cancelado_por_usuario_id");
        builder.Property(p => p.MotivoCancelacion).HasColumnName("motivo_cancelacion").HasMaxLength(Pedido.MaxMotivoCancelacion);

        // 020: marca de aviso de orden lista fallido.
        builder.Property(p => p.AvisoListaFallido).HasColumnName("aviso_lista_fallido").HasDefaultValue(false).IsRequired();

        // 016: la carrera confirmar/expirar se resuelve con concurrencia optimista sobre xmin (columna de sistema).
        builder.Property<uint>("xmin").IsRowVersion();

        // 025: límite por hora y nombre recordado, ambos por teléfono.
        builder.HasIndex(p => new { p.SucursalId, p.TelefonoCliente, p.Canal, p.CreadoEn })
            .HasDatabaseName("ix_pedidos_sucursal_telefono_canal_creado");
        builder.HasIndex(p => new { p.RestauranteId, p.TelefonoCliente, p.CreadoEn })
            .HasDatabaseName("ix_pedidos_restaurante_telefono_creado");

        builder.HasIndex(p => new { p.SucursalId, p.ClaveIdempotencia }).IsUnique().HasDatabaseName(IndiceClave);
        builder.HasIndex(p => new { p.SucursalId, p.FechaLocal, p.Numero }).IsUnique()
            .HasDatabaseName("ix_pedidos_sucursal_fecha_numero");

        // Las líneas viven en una lista privada: acceso por el campo de respaldo. No tienen Id propio en el dominio:
        // la clave "id" es una propiedad sombra generada por EF.
        builder.OwnsMany(p => p.Lineas, lineas =>
        {
            lineas.ToTable("lineas_pedido", t => t.HasCheckConstraint("ck_lineas_pedido_cantidad", "cantidad between 1 and 99"));
            lineas.WithOwner().HasForeignKey("pedido_id");
            lineas.Property<Guid>("id").HasColumnName("id").ValueGeneratedOnAdd();
            lineas.HasKey("id");
            lineas.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            lineas.Property(l => l.PlatilloId).HasColumnName("platillo_id").IsRequired();
            lineas.Property(l => l.VarianteId).HasColumnName("variante_id").IsRequired();
            lineas.Property(l => l.NombrePlatillo).HasColumnName("nombre_platillo").IsRequired();
            lineas.Property(l => l.NombreVariante).HasColumnName("nombre_variante").IsRequired();
            lineas.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(10,2)").IsRequired();
            lineas.Property(l => l.Cantidad).HasColumnName("cantidad").IsRequired();
            lineas.Property(l => l.Subtotal).HasColumnName("subtotal").HasColumnType("numeric(10,2)").IsRequired();
            lineas.OwnsMany(l => l.Opciones, opciones =>
            {
                opciones.ToTable("opciones_linea_pedido");
                opciones.WithOwner().HasForeignKey("linea_id");
                opciones.Property<Guid>("id").HasColumnName("id").ValueGeneratedOnAdd();
                opciones.HasKey("id");
                opciones.Property(o => o.Orden).HasColumnName("orden").IsRequired();
                opciones.Property(o => o.OpcionId).HasColumnName("opcion_id").IsRequired();
                opciones.Property(o => o.NombreGrupo).HasColumnName("nombre_grupo").IsRequired();
                opciones.Property(o => o.NombreOpcion).HasColumnName("nombre_opcion").IsRequired();
                opciones.Property(o => o.PrecioExtra).HasColumnName("precio_extra").HasColumnType("numeric(10,2)").IsRequired();
            });
            lineas.Navigation(l => l.Opciones).HasField("_opciones").UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        builder.Navigation(p => p.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
