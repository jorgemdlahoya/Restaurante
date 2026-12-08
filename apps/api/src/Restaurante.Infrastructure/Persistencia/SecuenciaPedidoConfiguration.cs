using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Último número de pedido entregado por sucursal y día local; sólo se escribe con SQL en <c>PedidoRepository</c>.</summary>
internal sealed class SecuenciaPedido
{
    public Guid SucursalId { get; set; }
    public DateOnly FechaLocal { get; set; }
    public int UltimoNumero { get; set; }
}

internal sealed class SecuenciaPedidoConfiguration : IEntityTypeConfiguration<SecuenciaPedido>
{
    public void Configure(EntityTypeBuilder<SecuenciaPedido> builder)
    {
        builder.ToTable("secuencias_pedido");
        builder.HasKey(s => new { s.SucursalId, s.FechaLocal }).HasName("pk_secuencias_pedido");
        builder.Property(s => s.SucursalId).HasColumnName("sucursal_id");
        builder.Property(s => s.FechaLocal).HasColumnName("fecha_local");
        builder.Property(s => s.UltimoNumero).HasColumnName("ultimo_numero").IsRequired();
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(s => s.SucursalId).OnDelete(DeleteBehavior.Restrict);
    }
}
