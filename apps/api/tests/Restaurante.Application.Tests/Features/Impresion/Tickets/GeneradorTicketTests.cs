using System.Reflection;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Impresion.Tickets;

/// <summary>Armado del ticket de Cocina y de Mostrador (022/RF-02, RF-05..RF-10).</summary>
public class GeneradorTicketTests
{
    private static readonly DatosTicketSucursal Sucursal = new("SUCURSAL CENTRO", "America/Mexico_City");
    private static readonly DateTimeOffset Creado = new(2026, 12, 11, 20, 35, 0, TimeSpan.Zero);

    private static LineaValidada Linea(
        string platillo, string variante, decimal precio, int cantidad, params string[] opciones)
    {
        var v = new VarianteOfrecida(
            Guid.NewGuid(), Guid.NewGuid(), platillo, variante, true, precio, Array.Empty<GrupoOfrecido>());
        var ops = opciones.Select(o => new OpcionOfrecida(Guid.NewGuid(), "Extras", o, 0m)).ToList();
        return new LineaValidada(v, ops, cantidad, precio);
    }

    private static Pedido Armado(
        IReadOnlyList<LineaValidada> lineas, string nombre = "Ana López",
        CanalPedido canal = CanalPedido.Web, DateTimeOffset? creado = null) =>
        Pedido.Crear(
            Guid.NewGuid(), Guid.NewGuid(), 12, new DateOnly(2026, 12, 11), canal, nombre, "+525512345678", lineas,
            Guid.NewGuid(), creado ?? Creado);

    private static Pedido PedidoReferencia() => Armado(
    [
        Linea("Tacos al pastor", "Orden de 5", 45m, 2, "Extra queso"),
        Linea("Agua de horchata con canela de la casa", "Grande", 25m, 1),
    ]);

    private static string Texto(Pedido p, EstacionImpresion e, AnchoPapel a) =>
        GeneradorTicket.Armar(p, Sucursal, e, a).ComoTexto();

    [Fact(DisplayName = "022/RF-09: el ticket de Mostrador de 58 mm coincide con la instantánea de referencia")]
    public void Mostrador_58_instantanea()
    {
        const string esperado =
            "        SUCURSAL CENTRO\n" +
            "           MOSTRADOR\n" +
            "   ORDEN #12\n" +
            "Web · 11/12/2026 14:35\n" +
            "Cliente: Ana López\n" +
            "--------------------------------\n" +
            "2 Tacos al pastor         $90.00\n" +
            "  Orden de 5\n" +
            "  + Extra queso\n" +
            "1 Agua de horchata con    $25.00\n" +
            "  canela de la casa\n" +
            "  Grande\n" +
            "--------------------------------\n" +
            "TOTAL                    $115.00\n" +
            "IVA incluido: $15.86\n" +
            "Pago al recoger en caja";

        Assert.Equal(esperado, Texto(PedidoReferencia(), EstacionImpresion.Mostrador, AnchoPapel.Mm58));
    }

    [Fact(DisplayName = "022/RF-08: el ticket de Cocina de 58 mm coincide con la instantánea de referencia y no contiene \"$\"")]
    public void Cocina_58_instantanea()
    {
        const string esperado =
            "        SUCURSAL CENTRO\n" +
            "             COCINA\n" +
            "   ORDEN #12\n" +
            "Web · 11/12/2026 14:35\n" +
            "Cliente: Ana López\n" +
            "--------------------------------\n" +
            "2 Tacos al pastor\n" +
            "  Orden de 5\n" +
            "  + Extra queso\n" +
            "1 Agua de horchata con canela de\n" +
            "  la casa\n" +
            "  Grande";

        var texto = Texto(PedidoReferencia(), EstacionImpresion.Cocina, AnchoPapel.Mm58);

        Assert.Equal(esperado, texto);
        Assert.DoesNotContain("$", texto);
    }

    [Theory(DisplayName = "022/RF-02: en 80 mm ningún renglón supera 48 columnas y el de 58 mm ninguno supera 32")]
    [InlineData(AnchoPapel.Mm58, 32, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm58, 32, EstacionImpresion.Cocina)]
    [InlineData(AnchoPapel.Mm80, 48, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm80, 48, EstacionImpresion.Cocina)]
    public void Ningun_renglon_supera_el_ancho(AnchoPapel ancho, int columnas, EstacionImpresion estacion)
    {
        var largo = string.Join(' ', Enumerable.Repeat("Pozole", 12)) + " Supercalifragilisticoespialidosoextraordinario";
        var pedido = Armado(
        [
            Linea(largo, "Variante muy larga " + largo, 1234.5m, 3, largo, "Extra"),
            Linea("Taco", "Regular", 20m, 1),
        ], string.Join(' ', Enumerable.Repeat("Maria", 13)));

        var ticket = GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho);

        Assert.Equal(columnas, ticket.Columnas);
        Assert.All(ticket.Renglones, r =>
        {
            var cuenta = r.Estilo == EstiloRenglon.DobleTamano ? r.Texto.Length * 2 : r.Texto.Length;
            Assert.True(cuenta <= columnas, r.Texto);
        });
    }

    [Fact(DisplayName = "022/RF-05: un pedido de WhatsApp creado 2026-12-12T03:10:00Z muestra \"WhatsApp · 11/12/2026 21:10\"")]
    public void Canal_y_fecha_local()
    {
        var pedido = Armado([Linea("Taco", "Regular", 20m, 1)], canal: CanalPedido.WhatsAppBot,
            creado: new DateTimeOffset(2026, 12, 12, 3, 10, 0, TimeSpan.Zero));

        var renglones = Texto(pedido, EstacionImpresion.Cocina, AnchoPapel.Mm58).Split('\n');

        Assert.Contains("WhatsApp · 11/12/2026 21:10", renglones);
    }

    [Fact(DisplayName = "022/RF-06: la variante Regular no se imprime y líneas y opciones entregadas en desorden salen por su Orden")]
    public void Regular_omitida_y_orden()
    {
        var pedido = Armado(
        [
            Linea("Primero", "Regular", 10m, 1, "Opcion A", "Opcion B"),
            Linea("Segundo", "Grande", 20m, 1),
        ]);
        Invertir(pedido, "_lineas");
        Invertir(pedido.Lineas.First(l => l.Orden == 1), "_opciones");

        var texto = Texto(pedido, EstacionImpresion.Cocina, AnchoPapel.Mm58);

        Assert.DoesNotContain("Regular", texto);
        Assert.True(texto.IndexOf("Primero", StringComparison.Ordinal) < texto.IndexOf("Segundo", StringComparison.Ordinal));
        Assert.True(texto.IndexOf("+ Opcion A", StringComparison.Ordinal) < texto.IndexOf("+ Opcion B", StringComparison.Ordinal));
        Assert.Contains("  Grande", texto);

        static void Invertir(object entidad, string campo)
        {
            var lista = (System.Collections.IList)entidad.GetType()
                .GetField(campo, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(entidad)!;
            var copia = lista.Cast<object>().Reverse().ToList();
            lista.Clear();
            foreach (var x in copia)
                lista.Add(x);
        }
    }

    [Fact(DisplayName = "022/RF-10: con un total de $12,345.00 la columna de precio se ensancha y TOTAL, IVA y líneas quedan alineados sin exceder 32")]
    public void Monto_grande_ensancha_columna()
    {
        var pedido = Armado([Linea("Tacos", "Regular", 12345m, 1), Linea("Agua", "Regular", 5m, 1)]);
        var renglones = Texto(pedido, EstacionImpresion.Mostrador, AnchoPapel.Mm58).Split('\n');

        Assert.All(renglones, r => Assert.True(r.Length <= 32, r));
        Assert.Contains("1 Tacos".PadRight(22) + "$12,345.00", renglones);
        Assert.Contains("1 Agua".PadRight(22) + "     $5.00", renglones);
        Assert.Contains("TOTAL".PadRight(22) + "$12,350.00", renglones);
        Assert.Contains("IVA incluido: $1,703.45", renglones);
    }

    [Fact(DisplayName = "022/RF-07: un nombre de cliente de 80 caracteres continúa en renglones con sangría de 2")]
    public void Cliente_largo_con_sangria()
    {
        var nombre = string.Join(' ', Enumerable.Repeat("Maria", 16))[..80].TrimEnd();
        var pedido = Armado([Linea("Taco", "Regular", 20m, 1)], nombre);

        var renglones = Texto(pedido, EstacionImpresion.Cocina, AnchoPapel.Mm58).Split('\n');
        var inicio = Array.FindIndex(renglones, r => r.StartsWith("Cliente: ", StringComparison.Ordinal));
        var fin = Array.FindIndex(renglones, r => r.StartsWith("---", StringComparison.Ordinal));

        Assert.True(fin - inicio > 1);
        Assert.All(renglones[(inicio + 1)..fin], r => Assert.StartsWith("  ", r));
        Assert.All(renglones[inicio..fin], r => Assert.True(r.Length <= 32, r));
        Assert.Equal("Cliente: " + nombre, string.Join(' ', renglones[inicio..fin].Select(r => r.Trim())));
    }

    [Fact(DisplayName = "022/RF-09: un platillo con emoji y otro con acento NFD dejan su precio terminando en la columna 32")]
    public void Precio_alineado_con_emoji_y_NFD()
    {
        var pedido = Armado(
        [
            Linea("Tacos 🌮", "Regular", 45m, 2),
            Linea("Café de olla", "Regular", 25m, 1),
            Linea("Agua", "Regular", 15m, 1),
        ]);

        var renglones = Texto(pedido, EstacionImpresion.Mostrador, AnchoPapel.Mm58).Split('\n');

        Assert.All(renglones, r => Assert.True(r.Length <= 32, r));
        var conPrecio = renglones
            .Where(r => (r.Length > 0 && char.IsDigit(r[0])) || r.StartsWith("TOTAL", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(4, conPrecio.Count);
        Assert.All(conPrecio, r =>
        {
            Assert.Equal(32, r.Length);
            Assert.Equal(32, TextoImprimible.Codificar(r).Length); // columnas impresas = Length
            Assert.Matches(@"\$[\d,]+\.\d\d$", r);
        });
        Assert.Contains(renglones, r => r.StartsWith("2 Tacos ? ", StringComparison.Ordinal));
        Assert.Contains(renglones, r => r.StartsWith("1 Café de olla ", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "022/RNF-03: el ticket de Mostrador y el de Cocina de 80 mm coinciden con su instantánea")]
    public void Instantanea_80mm()
    {
        const string mostrador =
            "                SUCURSAL CENTRO\n" +
            "                   MOSTRADOR\n" +
            "       ORDEN #12\n" +
            "Web · 11/12/2026 14:35\n" +
            "Cliente: Ana López\n" +
            "------------------------------------------------\n" +
            "2 Tacos al pastor                         $90.00\n" +
            "  Orden de 5\n" +
            "  + Extra queso\n" +
            "1 Agua de horchata con canela de la       $25.00\n" +
            "  casa\n" +
            "  Grande\n" +
            "------------------------------------------------\n" +
            "TOTAL                                    $115.00\n" +
            "IVA incluido: $15.86\n" +
            "Pago al recoger en caja";

        const string cocina =
            "                SUCURSAL CENTRO\n" +
            "                     COCINA\n" +
            "       ORDEN #12\n" +
            "Web · 11/12/2026 14:35\n" +
            "Cliente: Ana López\n" +
            "------------------------------------------------\n" +
            "2 Tacos al pastor\n" +
            "  Orden de 5\n" +
            "  + Extra queso\n" +
            "1 Agua de horchata con canela de la casa\n" +
            "  Grande";

        Assert.Equal(mostrador, Texto(PedidoReferencia(), EstacionImpresion.Mostrador, AnchoPapel.Mm80));
        var textoCocina = Texto(PedidoReferencia(), EstacionImpresion.Cocina, AnchoPapel.Mm80);
        Assert.Equal(cocina, textoCocina);
        Assert.DoesNotContain("$", textoCocina);
    }

    /// <summary>2026-12-22 19:50 en America/Mexico_City, ya día 23 en UTC.</summary>
    private static readonly DateTimeOffset Reimpreso = new(2026, 12, 23, 1, 50, 0, TimeSpan.Zero);

    private static void AssertLeyendaDespuesDe(Ticket ticket, string estacion, string leyenda)
    {
        var renglones = ticket.Renglones.ToList();
        var indice = renglones.FindIndex(r => r.Texto == estacion) + 1;

        Assert.True(indice > 0);
        Assert.Equal(leyenda, renglones[indice].Texto);
        Assert.Equal(AlineacionRenglon.Centro, renglones[indice].Alineacion);
        Assert.Single(renglones, r => r.Texto.StartsWith("REIMPRESI", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "030/RF-18: con reimpresionEn la línea REIMPRESIÓN 22/12/2026 19:50 va centrada justo después de COCINA")]
    public void Reimpresion_en_Cocina_58()
    {
        var ticket = GeneradorTicket.Armar(
            PedidoReferencia(), Sucursal, EstacionImpresion.Cocina, AnchoPapel.Mm58, Reimpreso);

        AssertLeyendaDespuesDe(ticket, "COCINA", "REIMPRESIÓN 22/12/2026 19:50");
    }

    [Fact(DisplayName = "030/RF-18: la misma línea en Mostrador de 80 mm, justo después de MOSTRADOR")]
    public void Reimpresion_en_Mostrador_80()
    {
        var ticket = GeneradorTicket.Armar(
            PedidoReferencia(), Sucursal, EstacionImpresion.Mostrador, AnchoPapel.Mm80, Reimpreso);

        AssertLeyendaDespuesDe(ticket, "MOSTRADOR", "REIMPRESIÓN 22/12/2026 19:50");
    }

    [Fact(DisplayName = "030/RF-18: la hora es la de la reimpresión, no la del pedido")]
    public void Reimpresion_usa_su_propia_hora()
    {
        var pedido = Armado([Linea("Taco", "Regular", 20m, 1)], creado: Reimpreso.AddDays(-1).AddHours(-2));

        var ticket = GeneradorTicket.Armar(pedido, Sucursal, EstacionImpresion.Cocina, AnchoPapel.Mm58, Reimpreso);

        AssertLeyendaDespuesDe(ticket, "COCINA", "REIMPRESIÓN 22/12/2026 19:50");
        Assert.Contains(ticket.Renglones, r => r.Texto == "Web · 21/12/2026 17:50");
    }

    [Theory(DisplayName = "030/RF-19: sin reimpresionEn los renglones son idénticos a los de hoy")]
    [InlineData(AnchoPapel.Mm58, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm58, EstacionImpresion.Cocina)]
    [InlineData(AnchoPapel.Mm80, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm80, EstacionImpresion.Cocina)]
    public void Original_sin_leyenda(AnchoPapel ancho, EstacionImpresion estacion)
    {
        var pedido = PedidoReferencia();

        var hoy = GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho).Renglones;
        var original = GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho, reimpresionEn: null).Renglones;
        var reimpresion = GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho, Reimpreso).Renglones;

        Assert.Equal(hoy, original);
        Assert.DoesNotContain(original, r => r.Texto.StartsWith("REIMPRESI", StringComparison.Ordinal));
        // La leyenda es la única diferencia con la reimpresión.
        Assert.Equal(original, reimpresion.Where(r => !r.Texto.StartsWith("REIMPRESI", StringComparison.Ordinal)));
    }

    [Theory(DisplayName = "022/RNF-03: armar y codificar dos veces el mismo pedido da los mismos bytes")]
    [InlineData(AnchoPapel.Mm58, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm58, EstacionImpresion.Cocina)]
    [InlineData(AnchoPapel.Mm80, EstacionImpresion.Mostrador)]
    [InlineData(AnchoPapel.Mm80, EstacionImpresion.Cocina)]
    public void Determinista(AnchoPapel ancho, EstacionImpresion estacion)
    {
        var pedido = PedidoReferencia();

        var primero = CodificadorEscPos.Codificar(GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho));
        var segundo = CodificadorEscPos.Codificar(GeneradorTicket.Armar(pedido, Sucursal, estacion, ancho));

        Assert.NotEmpty(primero);
        Assert.Equal(primero, segundo);
    }
}
