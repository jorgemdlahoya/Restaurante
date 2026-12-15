using Microsoft.EntityFrameworkCore;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Persistencia de la bandeja, conversaciones, bajas de avisos y buzón de WhatsApp (023).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class RepositoriosWhatsAppTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private const string OtroCliente = "+525587654321";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static MensajeEntranteWhatsApp Mensaje(
        Guid r, Guid s, string id, string telefono = Cliente, DateTimeOffset? envio = null, DateTimeOffset? recibido = null) =>
        MensajeEntranteWhatsApp.Crear(
            r, s, id, telefono, envio ?? Ahora, TipoMensajeEntrante.Texto, "hola", null, recibido ?? Ahora);

    private static async Task GuardarMensajeAsync(string cadena, MensajeEntranteWhatsApp mensaje)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, mensaje.RestauranteId, mensaje.SucursalId);
        var repo = new BandejaWhatsAppRepository(ctx);
        repo.Agregar(mensaje);
        Assert.True(await repo.GuardarCambiosAsync(Ct));
    }

    [Fact(DisplayName = "023/RF-04: guardar dos mensajes con el mismo id_whatsapp: el segundo GuardarCambiosAsync devuelve false y queda uno")]
    public async Task Id_repetido_devuelve_false_y_queda_uno()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf04");
        await GuardarMensajeAsync(cadena, Mensaje(r, s, "wamid.A"));

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new BandejaWhatsAppRepository(ctx);
            repo.Agregar(Mensaje(r, s, "wamid.A"));
            Assert.False(await repo.GuardarCambiosAsync(Ct));

            // El contexto queda limpio: un mensaje nuevo se guarda sin arrastrar el rechazado.
            repo.Agregar(Mensaje(r, s, "wamid.B"));
            Assert.True(await repo.GuardarCambiosAsync(Ct));
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var ids = lectura.MensajesEntrantesWhatsApp.Select(m => m.IdWhatsApp).OrderBy(i => i).ToList();
        Assert.Equal(["wamid.A", "wamid.B"], ids);
    }

    [Fact(DisplayName = "023/RF-04: ExisteAsync encuentra un id ya guardado de otro restaurante")]
    public async Task ExisteAsync_encuentra_el_id_de_otro_restaurante()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-ex1");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "wa-ex2");
        await GuardarMensajeAsync(cadena, Mensaje(r1, s1, "wamid.X"));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r2, s2);
        var repo = new BandejaWhatsAppRepository(ctx);
        Assert.True(await repo.ExisteAsync("wamid.X", Ct));
        Assert.False(await repo.ExisteAsync("wamid.Y", Ct));
    }

    [Fact(DisplayName = "023/RF-05: ObtenerPorPhoneNumberIdAsync encuentra la sucursal sin contexto de restaurante y devuelve null para un id desconocido")]
    public async Task Obtiene_la_sucursal_por_phone_number_id_sin_contexto()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "wa-rf05");
        Guid sucursalId;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var sucursal = Sucursal.Crear(
                r,
                "centro",
                new DatosSucursal("Centro", "Calle 1", "+525511111111", "+525500005555", "998877", "C", ZonasHorarias.PorDefecto),
                Ahora);
            sucursal.Desactivar();
            sucursalId = sucursal.Id;
            var repo = new SucursalRepository(ctx);
            repo.Agregar(sucursal, HorarioDia.SemanaCerrada(r, sucursal.Id));
            await repo.GuardarCambiosAsync(Ct);
        }

        await using var sinContexto = PostgresFixture.CrearContexto(cadena);
        var repoSinContexto = new SucursalRepository(sinContexto);
        var encontrada = await repoSinContexto.ObtenerPorPhoneNumberIdAsync("998877", Ct);
        Assert.NotNull(encontrada);
        Assert.Equal(r, encontrada.RestauranteId);
        Assert.Equal(sucursalId, encontrada.SucursalId);
        Assert.Null(await repoSinContexto.ObtenerPorPhoneNumberIdAsync("111", Ct));
    }

    [Fact(DisplayName = "023/RF-07: ListarPendientesAsync devuelve sólo Pendiente, de todos los restaurantes, en el orden indicado")]
    public async Task Lista_solo_pendientes_de_todos_los_restaurantes_en_orden()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf07a");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf07b");
        var (primera, segunda) = s1.CompareTo(s2) < 0 ? ((r1, s1), (r2, s2)) : ((r2, s2), (r1, s1));

        // Orden esperado: sucursal, teléfono, fecha de envío, recepción.
        var m1 = Mensaje(primera.Item1, primera.Item2, "o1", Cliente, Ahora, Ahora);
        var m2 = Mensaje(primera.Item1, primera.Item2, "o2", Cliente, Ahora.AddSeconds(5), Ahora);
        var m3 = Mensaje(primera.Item1, primera.Item2, "o3", Cliente, Ahora.AddSeconds(5), Ahora.AddSeconds(1));
        var m4 = Mensaje(primera.Item1, primera.Item2, "o4", OtroCliente, Ahora, Ahora);
        var m5 = Mensaje(segunda.Item1, segunda.Item2, "o5", Cliente, Ahora, Ahora);
        var procesado = Mensaje(primera.Item1, primera.Item2, "x-proc");
        procesado.MarcarProcesado(Ahora);
        var fallido = Mensaje(primera.Item1, primera.Item2, "x-fallo");
        for (var i = 0; i < MensajeEntranteWhatsApp.MaxIntentos; i++)
        {
            fallido.RegistrarFallo(Ahora);
        }

        // Se insertan desordenados.
        foreach (var m in new[] { m5, m3, procesado, m1, fallido, m4, m2 })
        {
            await GuardarMensajeAsync(cadena, m);
        }

        await using var ctx = PostgresFixture.CrearContexto(cadena);
        var pendientes = await new BandejaWhatsAppRepository(ctx).ListarPendientesAsync(50, Ct);

        // Telefonos: "+525512345678" < "+525587654321".
        Assert.Equal(["o1", "o2", "o3", "o4", "o5"], pendientes.Select(m => m.IdWhatsApp));
        Assert.Equal(["o1", "o2"], (await new BandejaWhatsAppRepository(ctx).ListarPendientesAsync(2, Ct)).Select(m => m.IdWhatsApp));
    }

    [Fact(DisplayName = "023/RF-07: RegistrarFalloAsync sin contexto cuenta el intento y marca Fallido al tercero")]
    public async Task RegistrarFalloAsync_cuenta_intentos_sin_filtros()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-fallo");
        var mensaje = Mensaje(r, s, "wamid.F");
        await GuardarMensajeAsync(cadena, mensaje);

        for (var i = 0; i < 4; i++)
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena);
            await new BandejaWhatsAppRepository(ctx).RegistrarFalloAsync(mensaje.Id, Ahora, Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var guardado = await new BandejaWhatsAppRepository(lectura).ObtenerAsync(mensaje.Id, Ct);
        Assert.NotNull(guardado);
        Assert.Equal(EstadoMensajeEntrante.Fallido, guardado.Estado);
        Assert.Equal(MensajeEntranteWhatsApp.MaxIntentos, guardado.Intentos);
    }

    [Fact(DisplayName = "023/RF-20: DarDeBajaAsync dos veces deja una fila; QuitarAsync + guardar la borra; otra sucursal no se ve afectada")]
    public async Task Baja_es_idempotente_y_se_quita_por_sucursal()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf20a");
        var s2 = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "sur");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s1))
        {
            var repo = new BajaAvisosRepository(ctx);
            await repo.DarDeBajaAsync(r, s1, Cliente, Ahora, Ct);
            await repo.DarDeBajaAsync(r, s1, Cliente, Ahora, Ct);
            await repo.DarDeBajaAsync(r, s2, Cliente, Ahora, Ct);
            await ctx.SaveChangesAsync(Ct);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s1))
        {
            Assert.Equal(2, ctx.BajasAvisosWhatsApp.IgnoreQueryFilters().Count());
            var repo = new BajaAvisosRepository(ctx);
            Assert.True(await repo.EstaDadoDeBajaAsync(s1, Cliente, Ct));
            await repo.QuitarAsync(s1, Cliente, Ct);
            await repo.QuitarAsync(s1, OtroCliente, Ct);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s1);
        var repoLectura = new BajaAvisosRepository(lectura);
        Assert.False(await repoLectura.EstaDadoDeBajaAsync(s1, Cliente, Ct));

        // El filtro global de sucursal acota cada contexto: la baja de la otra sucursal sigue en pie.
        await using var lecturaOtra = PostgresFixture.CrearContexto(cadena, r, s2);
        Assert.True(await new BajaAvisosRepository(lecturaOtra).EstaDadoDeBajaAsync(s2, Cliente, Ct));
    }

    [Fact(DisplayName = "023/RF-20: EstaDadoDeBajaAsync no ve las bajas de otro restaurante")]
    public async Task Baja_no_cruza_restaurantes()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf20b");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf20c");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r1, s1))
        {
            await new BajaAvisosRepository(ctx).DarDeBajaAsync(r1, s1, Cliente, Ahora, Ct);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var otro = PostgresFixture.CrearContexto(cadena, r2, s2);
        var repo = new BajaAvisosRepository(otro);
        Assert.False(await repo.EstaDadoDeBajaAsync(s1, Cliente, Ct));
        Assert.False(await repo.EstaDadoDeBajaAsync(s2, Cliente, Ct));
    }

    [Fact(DisplayName = "023/RF-14: la conversación se guarda y se obtiene por teléfono en la sucursal del contexto")]
    public async Task Conversacion_se_obtiene_por_telefono_en_su_sucursal()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf14");
        var s2 = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "sur");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s1))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            repo.Agregar(ConversacionWhatsApp.Iniciar(r, s1, Cliente, Ahora));
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s1))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            var conversacion = await repo.ObtenerAsync(Cliente, Ct);
            Assert.NotNull(conversacion);
            Assert.Null(await repo.ObtenerAsync(OtroCliente, Ct));
            var categoria = Guid.NewGuid();
            conversacion.Registrar(Ahora.AddMinutes(1), categoria);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s2))
        {
            Assert.Null(await new ConversacionWhatsAppRepository(ctx).ObtenerAsync(Cliente, Ct));
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s1);
        var guardada = await new ConversacionWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(guardada);
        Assert.NotNull(guardada.CategoriaId);
        Assert.Equal(Ahora.AddMinutes(1), guardada.UltimaActividad);
    }

    [Fact(DisplayName = "026/RNF-02: la conversación guarda y relee GrupoEnCurso y OpcionesElegidas en orden")]
    public async Task Conversacion_guarda_y_relee_la_eleccion_en_orden()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-026-rnf02");
        var variante = Guid.NewGuid();
        var grupo = Guid.NewGuid();
        var opciones = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var ordenadas = opciones.OrderByDescending(o => o).ToArray();

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            var conversacion = ConversacionWhatsApp.Iniciar(r, s, Cliente, Ahora);
            conversacion.EmpezarEleccion(variante, grupo);
            foreach (var o in ordenadas) conversacion.ElegirOpcion(o);
            repo.Agregar(conversacion);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var lectura = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var guardada = await new ConversacionWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
            Assert.NotNull(guardada);
            Assert.Equal(variante, guardada.VarianteEnEspera);
            Assert.Equal(grupo, guardada.GrupoEnCurso);
            Assert.Equal(ordenadas, guardada.OpcionesElegidas);
            guardada.EsperarCantidad(variante);
            await lectura.SaveChangesAsync(Ct);
        }

        await using var final = PostgresFixture.CrearContexto(cadena, r, s);
        var releida = await new ConversacionWhatsAppRepository(final).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(releida);
        Assert.Null(releida.GrupoEnCurso);
        Assert.Equal(ordenadas, releida.OpcionesElegidas);
    }

    [Fact(DisplayName = "027/RNF-04 (integración): la conversación guarda y relee LineaEnEspera")]
    public async Task Conversacion_guarda_y_relee_LineaEnEspera()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-027-rnf04");
        var linea = Guid.NewGuid();

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            var conversacion = ConversacionWhatsApp.Iniciar(r, s, Cliente, Ahora);
            conversacion.EsperarCantidadDeLinea(linea);
            repo.Agregar(conversacion);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var lectura = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var guardada = await new ConversacionWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
            Assert.NotNull(guardada);
            Assert.Equal(linea, guardada.LineaEnEspera);
            guardada.DejarDeEsperar();
            await lectura.SaveChangesAsync(Ct);
        }

        await using var final = PostgresFixture.CrearContexto(cadena, r, s);
        var releida = await new ConversacionWhatsAppRepository(final).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(releida);
        Assert.Null(releida.LineaEnEspera);
    }

    [Fact(DisplayName = "023/RF-26: PurgarAnterioresAsync borra sólo los mensajes del buzón anteriores al límite")]
    public async Task Purga_solo_los_anteriores_al_limite()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf26a");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf26b");
        var limite = Ahora;

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r1, s1))
        {
            var repo = new BuzonWhatsAppRepository(ctx);
            repo.Agregar(Buzon(r1, s1, Ahora.AddHours(-25)));
            repo.Agregar(Buzon(r1, s1, Ahora.AddMinutes(-1)));
            repo.Agregar(Buzon(r1, s1, limite));
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r2, s2))
        {
            var repo = new BuzonWhatsAppRepository(ctx);
            repo.Agregar(Buzon(r2, s2, Ahora.AddDays(-3)));
            repo.Agregar(Buzon(r2, s2, Ahora.AddHours(1)));
            await repo.GuardarCambiosAsync(Ct);
        }

        await using var sinContexto = PostgresFixture.CrearContexto(cadena);
        var purgados = await new BuzonWhatsAppRepository(sinContexto).PurgarAnterioresAsync(limite, Ct);
        Assert.Equal(3, purgados);

        var restantes = await new BuzonWhatsAppRepository(sinContexto).ListarPorTelefonoAsync(Cliente, Ct);
        Assert.Equal([limite, Ahora.AddHours(1)], restantes.Select(m => m.CreadoEn));
    }

    [Fact(DisplayName = "023/RF-24: ListarPorTelefonoAsync devuelve sólo los del teléfono, del más antiguo al más reciente")]
    public async Task Lista_por_telefono_en_orden_cronologico()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf24");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new BuzonWhatsAppRepository(ctx);
            repo.Agregar(Buzon(r, s, Ahora.AddMinutes(3), "list"));
            repo.Agregar(Buzon(r, s, Ahora.AddMinutes(1), "text"));
            repo.Agregar(Buzon(r, s, Ahora.AddMinutes(2), "button"));
            repo.Agregar(Buzon(r, s, Ahora, "text", OtroCliente));
            await repo.GuardarCambiosAsync(Ct);
        }

        // Sin filtros: un contexto sin restaurante ni sucursal también lo ve.
        await using var sinContexto = PostgresFixture.CrearContexto(cadena);
        var mensajes = await new BuzonWhatsAppRepository(sinContexto).ListarPorTelefonoAsync(Cliente, Ct);

        Assert.Equal(["text", "button", "list"], mensajes.Select(m => m.Tipo));
        Assert.All(mensajes, m => Assert.Equal(Cliente, m.Telefono));
        Assert.Contains("\"body\"", mensajes[0].Contenido);
    }

    private static MensajeBuzonWhatsApp Buzon(
        Guid r, Guid s, DateTimeOffset creado, string tipo = "text", string telefono = Cliente) =>
        MensajeBuzonWhatsApp.Crear(r, s, telefono, tipo, "{\"body\":\"hola\"}", creado);
}
