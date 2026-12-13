using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Infrastructure.Persistencia;

public sealed class RestauranteDbContext(
    DbContextOptions<RestauranteDbContext> options,
    IContextoRestaurante contexto,
    IContextoSucursal contextoSucursal) : DbContext(options)
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<RestauranteEntidad> Restaurantes => Set<RestauranteEntidad>();
    public DbSet<LogoRestaurante> Logos => Set<LogoRestaurante>();
    public DbSet<UsuarioSucursal> UsuariosSucursales => Set<UsuarioSucursal>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<HorarioDia> Horarios => Set<HorarioDia>();
    public DbSet<CierreTemporal> CierresTemporales => Set<CierreTemporal>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Platillo> Platillos => Set<Platillo>();
    public DbSet<Variante> Variantes => Set<Variante>();
    public DbSet<GrupoModificadores> GruposModificadores => Set<GrupoModificadores>();
    public DbSet<GrupoPlatillo> GruposPlatillo => Set<GrupoPlatillo>();
    public DbSet<GrupoVariante> GruposVariante => Set<GrupoVariante>();
    public DbSet<OpcionModificador> OpcionesModificador => Set<OpcionModificador>();
    public DbSet<PlatilloAgotado> PlatillosAgotados => Set<PlatilloAgotado>();
    public DbSet<VarianteAgotada> VariantesAgotadas => Set<VarianteAgotada>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<Consentimiento> Consentimientos => Set<Consentimiento>();
    public DbSet<VerificacionPedido> VerificacionesPedido => Set<VerificacionPedido>();
    public DbSet<EnvioCodigo> EnviosCodigo => Set<EnvioCodigo>();
    public DbSet<DispositivoImpresion> DispositivosImpresion => Set<DispositivoImpresion>();
    public DbSet<TrabajoImpresion> TrabajosImpresion => Set<TrabajoImpresion>();
    public DbSet<MensajeEntranteWhatsApp> MensajesEntrantesWhatsApp => Set<MensajeEntranteWhatsApp>();
    public DbSet<ConversacionWhatsApp> ConversacionesWhatsApp => Set<ConversacionWhatsApp>();
    public DbSet<CarritoWhatsApp> CarritosWhatsApp => Set<CarritoWhatsApp>();
    public DbSet<BajaAvisosWhatsApp> BajasAvisosWhatsApp => Set<BajaAvisosWhatsApp>();
    public DbSet<MensajeBuzonWhatsApp> MensajesBuzonWhatsApp => Set<MensajeBuzonWhatsApp>();

    /// <summary>
    /// Propiedad de instancia: EF la parametriza en cada consulta con el valor de este contexto,
    /// así el modelo cacheado sirve para todos los restaurantes. Interna para las consultas que quitan el filtro
    /// de sucursal pero siguen acotadas al restaurante (016/RF-11).
    /// </summary>
    internal Guid? RestauranteActualId => contexto.RestauranteId;

    /// <summary>Igual que <see cref="RestauranteActualId"/>, para la sucursal (filtro de <c>IEntidadDeSucursal</c>).</summary>
    internal Guid? SucursalContextoId => contextoSucursal.SucursalId;

    private Guid? SucursalActualId => contextoSucursal.SucursalId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RestauranteDbContext).Assembly);

        // Filtro global (RF-12): cada contexto sólo ve los usuarios de su restaurante; con contexto nulo,
        // sólo los de plataforma (la semántica nula de C# traduce null == null como verdadero).
        modelBuilder.Entity<Usuario>().HasQueryFilter(u => u.RestauranteId == RestauranteActualId);

        // 003/RF-15, RF-16: entidades de restaurante y de sucursal, por convención.
        FiltrosGlobales.Aplicar(modelBuilder, this);
    }
}
