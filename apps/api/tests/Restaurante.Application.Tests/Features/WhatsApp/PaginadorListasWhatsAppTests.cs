using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class PaginadorListasWhatsAppTests
{
    private const string Mas = "Ver más ▸";
    private const string Inicio = "⬅ Volver al inicio";
    private const string VolverCats = "⬅ Volver a categorías";

    private static List<(Guid Id, string Titulo, string? Descripcion)> Items(int n) =>
        Enumerable.Range(1, n).Select(i => (Guid.NewGuid(), $"Item {i}", (string?)$"Desc {i}")).ToList();

    /// <summary>Resumen de cada página: «9+Ver más» → (9, ["Ver más ▸"]).</summary>
    private static string Forma(IReadOnlyList<FilaLista> filas, string prefijoItem)
    {
        var items = filas.Count(f => f.Id.StartsWith(prefijoItem, StringComparison.Ordinal) && !f.Id.StartsWith("cats:") && !f.Id.StartsWith("plas:"));
        var nav = filas.Where(f => f.Titulo == Mas || f.Titulo == Inicio || f.Titulo == VolverCats).Select(f => f.Titulo);
        return $"{items}|{string.Join("+", nav)}";
    }

    private static string[] FormasCategorias(int total, int paginas)
    {
        var cats = Items(total);
        return Enumerable.Range(1, paginas).Select(p => Forma(PaginadorListasWhatsApp.Categorias(cats, p), "cat:")).ToArray();
    }

    private static string[] FormasPlatillos(int total, int paginas)
    {
        var plas = Items(total);
        var cat = Guid.NewGuid();
        return Enumerable.Range(1, paginas).Select(p => Forma(PaginadorListasWhatsApp.Platillos(cat, plas, p), "pla:")).ToArray();
    }

    [Fact(DisplayName = "023/RF-10: 10 categorías caben sin filas de navegación")]
    public void Diez_categorias_sin_navegacion()
    {
        var filas = PaginadorListasWhatsApp.Categorias(Items(10), 1);

        Assert.Equal(10, filas.Count);
        Assert.All(filas, f => Assert.StartsWith("cat:", f.Id));
        Assert.Equal(new[] { "10|" }, FormasCategorias(10, 1));
    }

    [Fact(DisplayName = "023/RF-10: 11 → página 1 con 9 + Ver más ▸ y página 2 con 2 + ⬅ Volver al inicio")]
    public void Once_categorias()
    {
        Assert.Equal(new[] { $"9|{Mas}", $"2|{Inicio}" }, FormasCategorias(11, 2));
    }

    [Fact(DisplayName = "023/RF-10: 18 → 9+Ver más / 9+Volver")]
    public void Dieciocho_categorias()
    {
        Assert.Equal(new[] { $"9|{Mas}", $"9|{Inicio}" }, FormasCategorias(18, 2));
    }

    [Fact(DisplayName = "023/RF-10: 19 → 9+Ver más / 8+Ver más+Volver / 2+Volver")]
    public void Diecinueve_categorias()
    {
        Assert.Equal(
            new[] { $"9|{Mas}", $"8|{Mas}+{Inicio}", $"2|{Inicio}" },
            FormasCategorias(19, 3));
    }

    [Fact(DisplayName = "023/RF-10: 25 categorías")]
    public void Veinticinco_categorias()
    {
        Assert.Equal(
            new[] { $"9|{Mas}", $"8|{Mas}+{Inicio}", $"8|{Inicio}" },
            FormasCategorias(25, 3));
    }

    [Fact(DisplayName = "023/RF-10: los ids de navegación de categorías apuntan a la página siguiente y al inicio, sin descripción")]
    public void Ids_de_navegacion_de_categorias()
    {
        var cats = Items(19);

        var p1 = PaginadorListasWhatsApp.Categorias(cats, 1);
        Assert.Equal("cats:2", p1[^1].Id);
        Assert.Null(p1[^1].Descripcion);

        var p2 = PaginadorListasWhatsApp.Categorias(cats, 2);
        Assert.Equal("cats:3", p2[^2].Id);
        Assert.Equal("cats:1", p2[^1].Id);
        Assert.Null(p2[^1].Descripcion);

        Assert.Equal($"cat:{cats[0].Id:N}", p1[0].Id);
        Assert.Equal($"cat:{cats[9].Id:N}", p2[0].Id);
    }

    [Fact(DisplayName = "023/RF-10: una página fuera de rango devuelve la última")]
    public void Pagina_fuera_de_rango()
    {
        var cats = Items(19);
        var ultima = PaginadorListasWhatsApp.Categorias(cats, 3);

        Assert.Equal(ultima.Select(f => f.Id), PaginadorListasWhatsApp.Categorias(cats, 99).Select(f => f.Id));
        Assert.Equal(PaginadorListasWhatsApp.Categorias(cats, 1).Select(f => f.Id), PaginadorListasWhatsApp.Categorias(cats, 0).Select(f => f.Id));
        Assert.Equal(PaginadorListasWhatsApp.Categorias(cats, 1).Select(f => f.Id), PaginadorListasWhatsApp.Categorias(cats, -4).Select(f => f.Id));
    }

    [Fact(DisplayName = "023/RF-16: 9 platillos → 9 + ⬅ Volver a categorías")]
    public void Nueve_platillos()
    {
        Assert.Equal(new[] { $"9|{VolverCats}" }, FormasPlatillos(9, 1));
    }

    [Fact(DisplayName = "023/RF-16: 10 → 8 + Ver más ▸ + Volver / 2 + Volver")]
    public void Diez_platillos()
    {
        Assert.Equal(new[] { $"8|{Mas}+{VolverCats}", $"2|{VolverCats}" }, FormasPlatillos(10, 2));
    }

    [Fact(DisplayName = "023/RF-16: 17 y 18 platillos")]
    public void Diecisiete_y_dieciocho_platillos()
    {
        Assert.Equal(new[] { $"8|{Mas}+{VolverCats}", $"9|{VolverCats}" }, FormasPlatillos(17, 2));
        Assert.Equal(
            new[] { $"8|{Mas}+{VolverCats}", $"8|{Mas}+{VolverCats}", $"2|{VolverCats}" },
            FormasPlatillos(18, 3));
    }

    [Fact(DisplayName = "023/RF-16: los ids de navegación de platillos apuntan a la página siguiente y a las categorías")]
    public void Ids_de_navegacion_de_platillos()
    {
        var plas = Items(18);
        var cat = Guid.NewGuid();

        var p1 = PaginadorListasWhatsApp.Platillos(cat, plas, 1);
        Assert.Equal($"plas:{cat:N}:2", p1[^2].Id);
        Assert.Equal("volver:cats", p1[^1].Id);
        Assert.Null(p1[^2].Descripcion);
        Assert.Null(p1[^1].Descripcion);
        Assert.Equal($"pla:{plas[0].Id:N}", p1[0].Id);

        var p2 = PaginadorListasWhatsApp.Platillos(cat, plas, 2);
        Assert.Equal($"plas:{cat:N}:3", p2[^2].Id);
        Assert.Equal($"pla:{plas[8].Id:N}", p2[0].Id);
    }

    [Fact(DisplayName = "023/RF-19: ninguna página pasa de 10 filas ni de los límites de título y descripción")]
    public void Ninguna_pagina_pasa_de_10_filas()
    {
        for (var total = 1; total <= 60; total++)
        {
            var cats = Enumerable.Range(1, total)
                .Select(i => (Guid.NewGuid(), new string('t', 40) + i, (string?)new string('d', 150))).ToList();
            var cat = Guid.NewGuid();
            for (var pagina = 1; pagina <= 8; pagina++)
            {
                foreach (var filas in new[]
                {
                    PaginadorListasWhatsApp.Categorias(cats, pagina),
                    PaginadorListasWhatsApp.Platillos(cat, cats, pagina),
                })
                {
                    Assert.InRange(filas.Count, 1, 10);
                    Assert.All(filas, f =>
                    {
                        Assert.True(f.Titulo.Length <= 24);
                        Assert.True((f.Descripcion?.Length ?? 0) <= 72);
                        Assert.True(f.Id.Length <= 200);
                    });
                }
            }
        }
    }

    [Fact(DisplayName = "023/RF-16: los ids generados se leen de vuelta con TryLeerId; un id mal formado da false")]
    public void TryLeerId_ida_y_vuelta()
    {
        var cats = Items(19);
        var cat = Guid.NewGuid();
        var plas = Items(18);

        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.Categorias(cats, 1)[0].Id, out var s1));
        Assert.Equal(new SeleccionLista.Categoria(cats[0].Id), s1);

        Assert.True(PaginadorListasWhatsApp.TryLeerId("cats:3", out var s2));
        Assert.Equal(new SeleccionLista.PaginaCategorias(3), s2);

        var filasPla = PaginadorListasWhatsApp.Platillos(cat, plas, 1);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(filasPla[0].Id, out var s3));
        Assert.Equal(new SeleccionLista.Platillo(plas[0].Id), s3);

        Assert.True(PaginadorListasWhatsApp.TryLeerId(filasPla[^2].Id, out var s4));
        Assert.Equal(new SeleccionLista.PaginaPlatillos(cat, 2), s4);

        Assert.True(PaginadorListasWhatsApp.TryLeerId(filasPla[^1].Id, out var s5));
        Assert.IsType<SeleccionLista.VolverCategorias>(s5);

        foreach (var malo in new[]
        {
            "", "hola", "cat:", "cat:xyz", $"cat:{Guid.NewGuid():D}", "cats:", "cats:0", "cats:-1", "cats:abc",
            "pla:123", "plas:", $"plas:{Guid.NewGuid():N}", $"plas:{Guid.NewGuid():N}:0", "plas:xx:1", "volver:otra",
            "CAT:" + Guid.NewGuid().ToString("N"),
        })
        {
            Assert.False(PaginadorListasWhatsApp.TryLeerId(malo, out var sel), malo);
            Assert.Null(sel);
        }
    }

    [Fact(DisplayName = "024/RF-05: los ids agr:, var:, cant:{id}:3, carrito y terminar se leen; los mal formados no")]
    public void TryLeerId_carrito()
    {
        var id = Guid.NewGuid();

        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdAgregar(id), out var s1));
        Assert.Equal(new SeleccionLista.Agregar(id), s1);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdVariante(id), out var s2));
        Assert.Equal(new SeleccionLista.Variante(id), s2);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdCantidad(id, 3), out var s3));
        Assert.Equal(new SeleccionLista.CantidadElegida(id, 3), s3);
        Assert.True(PaginadorListasWhatsApp.TryLeerId("carrito", out var s4));
        Assert.IsType<SeleccionLista.VerCarrito>(s4);
        Assert.True(PaginadorListasWhatsApp.TryLeerId("terminar", out var s5));
        Assert.IsType<SeleccionLista.Terminar>(s5);
        Assert.Equal($"cant:{id:N}:3", PaginadorListasWhatsApp.IdCantidad(id, 3));

        foreach (var malo in new[]
        {
            $"cant:{id:N}:0", $"cant:{id:N}:100", $"cant:{id:N}:abc", $"cant:{id:N}:-1", $"cant:{id:N}", "agr:xyz", "var:", "carrito:1",
        })
        {
            Assert.False(PaginadorListasWhatsApp.TryLeerId(malo, out var sel), malo);
            Assert.Null(sel);
        }
    }

    [Fact(DisplayName = "025/RF-02: el id usar-nombre se lee como UsarNombre")]
    public void TryLeerId_usarNombre()
    {
        Assert.Equal("usar-nombre", PaginadorListasWhatsApp.IdUsarNombre);
        Assert.True(PaginadorListasWhatsApp.TryLeerId("usar-nombre", out var sel));
        Assert.IsType<SeleccionLista.UsarNombre>(sel);
    }

    [Fact(DisplayName = "025/RF-07: IdConfirmar(id, 3) produce confirmar:{N}:3 y se lee como Confirmar(id, 3)")]
    public void TryLeerId_confirmar()
    {
        var id = Guid.NewGuid();

        Assert.Equal($"confirmar:{id:N}:3", PaginadorListasWhatsApp.IdConfirmar(id, 3));
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdConfirmar(id, 3), out var sel));
        Assert.Equal(new SeleccionLista.Confirmar(id, 3), sel);
    }

    [Fact(DisplayName = "025/RF-11: confirmar con versión 0, negativa, no numérica, ausente, guid inválido o segmentos de más no se reconoce")]
    public void TryLeerId_confirmarMalFormado()
    {
        var id = Guid.NewGuid();

        foreach (var malo in new[]
        {
            $"confirmar:{id:N}:0", $"confirmar:{id:N}:-1", $"confirmar:{id:N}:+1", $"confirmar:{id:N}:x", $"confirmar:{id:N}",
            "confirmar:xyz:1", $"confirmar:{id:N}:1:2", $"confirmar:{id:N}:", "usar-nombre:1",
        })
        {
            Assert.False(PaginadorListasWhatsApp.TryLeerId(malo, out var sel), malo);
            Assert.Null(sel);
        }
    }

    [Fact(DisplayName = "025/RF-10: el mismo id leído dos veces da el mismo valor")]
    public void TryLeerId_sinEstado()
    {
        var id = PaginadorListasWhatsApp.IdConfirmar(Guid.NewGuid(), 2);

        Assert.True(PaginadorListasWhatsApp.TryLeerId(id, out var primera));
        Assert.True(PaginadorListasWhatsApp.TryLeerId(id, out var segunda));
        Assert.Equal(primera, segunda);
    }

    private static readonly Guid Grupo = Guid.NewGuid();

    private static List<(Guid Id, string Titulo, string? Descripcion)> Opciones(int n) =>
        Enumerable.Range(1, n).Select(i => (Guid.NewGuid(), $"Opción {i}", (string?)null)).ToList();

    [Fact(DisplayName = "026/RF-04: con 3 opciones y sin control, 3 filas opc:{id}")]
    public void Opciones_sinControl()
    {
        var opciones = Opciones(3);

        var filas = PaginadorListasWhatsApp.Opciones(Grupo, opciones, listo: false, ninguno: false, rehacer: false, pagina: 1);

        Assert.Equal(3, filas.Count);
        Assert.Equal(opciones.Select(o => PaginadorListasWhatsApp.IdOpcion(o.Id)), filas.Select(f => f.Id));
        Assert.All(filas, f => Assert.StartsWith("opc:", f.Id));
        Assert.Equal($"opc:{opciones[0].Id:N}", filas[0].Id);
    }

    [Fact(DisplayName = "026/RF-06: listo añade \"✅ Listo\" y ninguno añade \"Ninguno\", ambos con id opc-listo:{grupoId}, tras las opciones")]
    public void Opciones_listoYNinguno()
    {
        var opciones = Opciones(2);

        var conListo = PaginadorListasWhatsApp.Opciones(Grupo, opciones, listo: true, ninguno: false, rehacer: false, pagina: 1);
        var conNinguno = PaginadorListasWhatsApp.Opciones(Grupo, opciones, listo: false, ninguno: true, rehacer: false, pagina: 1);

        Assert.Equal(3, conListo.Count);
        Assert.Equal(new FilaLista($"opc-listo:{Grupo:N}", "✅ Listo", null), conListo[2]);
        Assert.Equal(3, conNinguno.Count);
        Assert.Equal(new FilaLista($"opc-listo:{Grupo:N}", "Ninguno", null), conNinguno[2]);
    }

    [Fact(DisplayName = "026/RF-08: rehacer añade \"↩️ Volver a elegir\" (opc-rehacer:{grupoId}) tras Listo")]
    public void Opciones_rehacer()
    {
        var filas = PaginadorListasWhatsApp.Opciones(Grupo, Opciones(2), listo: true, ninguno: false, rehacer: true, pagina: 1);

        Assert.Equal(new[] { $"opc-listo:{Grupo:N}", $"opc-rehacer:{Grupo:N}" }, filas.Skip(2).Select(f => f.Id));
        Assert.Equal("↩️ Volver a elegir", filas[3].Titulo);
    }

    [Fact(DisplayName = "026/RF-09: 12 opciones con Listo y Volver a elegir → página 1 con 7 opciones + controles + \"Ver más ▸\" (opcs:{grupoId}:2); página 2 con las 5 restantes + controles + \"⬅ Volver al inicio\" (opcs:{grupoId}:1); nunca más de 10 filas")]
    public void Opciones_paginas()
    {
        var opciones = Opciones(12);

        var primera = PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, 1);
        var segunda = PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, 2);

        Assert.Equal(10, primera.Count);
        Assert.Equal(opciones.Take(7).Select(o => PaginadorListasWhatsApp.IdOpcion(o.Id)), primera.Take(7).Select(f => f.Id));
        Assert.Equal(
            new[] { $"opc-listo:{Grupo:N}", $"opc-rehacer:{Grupo:N}", $"opcs:{Grupo:N}:2" }, primera.Skip(7).Select(f => f.Id));
        Assert.Equal(Mas, primera[9].Titulo);

        Assert.Equal(8, segunda.Count);
        Assert.Equal(opciones.Skip(7).Select(o => PaginadorListasWhatsApp.IdOpcion(o.Id)), segunda.Take(5).Select(f => f.Id));
        Assert.Equal(
            new[] { $"opc-listo:{Grupo:N}", $"opc-rehacer:{Grupo:N}", $"opcs:{Grupo:N}:1" }, segunda.Skip(5).Select(f => f.Id));
        Assert.Equal(Inicio, segunda[7].Titulo);

        // Fuera de rango se ajusta; nunca más de 10 filas con ninguna combinación.
        Assert.Equal(segunda, PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, 99));
        Assert.Equal(primera, PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, 0));
        foreach (var total in new[] { 1, 8, 9, 10, 11, 17, 18, 19, 30 })
        {
            foreach (var (listo, rehacer) in new[] { (false, false), (true, false), (true, true) })
            {
                var lista = Opciones(total);
                var paginas = 1;
                while (PaginadorListasWhatsApp.Opciones(Grupo, lista, listo, false, rehacer, paginas).Any(f => f.Titulo == Mas))
                {
                    paginas++;
                }

                var ids = new List<string>();
                for (var p = 1; p <= paginas; p++)
                {
                    var filas = PaginadorListasWhatsApp.Opciones(Grupo, lista, listo, false, rehacer, p);
                    Assert.True(filas.Count <= 10);
                    ids.AddRange(filas.Where(f => f.Id.StartsWith("opc:", StringComparison.Ordinal)).Select(f => f.Id));
                }

                Assert.Equal(lista.Select(o => PaginadorListasWhatsApp.IdOpcion(o.Id)), ids);
            }
        }
    }

    [Fact(DisplayName = "026/RF-09: TryLeerId lee opc-listo:{N}, opc-rehacer:{N} y opcs:{N}:{n}; rechaza opc-listo, opc-rehacer y opcs:{n} sin grupo, opcs:{N}:0 y guid inválido")]
    public void TryLeerId_opciones()
    {
        var id = Guid.NewGuid();

        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdOpcion(id), out var opcion));
        Assert.Equal(new SeleccionLista.Opcion(id), opcion);
        Assert.True(PaginadorListasWhatsApp.TryLeerId($"opc-listo:{id:N}", out var listo));
        Assert.Equal(new SeleccionLista.Listo(id), listo);
        Assert.True(PaginadorListasWhatsApp.TryLeerId($"opc-rehacer:{id:N}", out var rehacer));
        Assert.Equal(new SeleccionLista.VolverAElegir(id), rehacer);
        Assert.True(PaginadorListasWhatsApp.TryLeerId($"opcs:{id:N}:3", out var pagina));
        Assert.Equal(new SeleccionLista.PaginaOpciones(id, 3), pagina);

        Assert.Equal($"opc-listo:{id:N}", PaginadorListasWhatsApp.IdListo(id));
        Assert.Equal($"opc-rehacer:{id:N}", PaginadorListasWhatsApp.IdRehacer(id));
        Assert.Equal($"opcs:{id:N}:3", PaginadorListasWhatsApp.IdPaginaOpciones(id, 3));

        foreach (var malo in new[]
                 {
                     "opc-listo", "opc-rehacer", "opcs:3", "opcs:1", $"opcs:{id:N}:0", $"opcs:{id:N}:x", $"opcs:{id:N}:-1",
                     $"opcs:{id:N}", "opcs:", "opc:xyz", "opc:", $"opc:{id}", "opc-listo:xyz", "opc-rehacer:xyz",
                     $"opc-listo:{id}", $"opc-rehacer:{id}", $"opcs:{id}:2", "opcs:xyz:2", "opc-listo:", $"opc-listo:{id:N}:1",
                 })
        {
            Assert.False(PaginadorListasWhatsApp.TryLeerId(malo, out var sel), malo);
            Assert.Null(sel);
        }
    }

    [Fact(DisplayName = "026/RF-09: las filas de control de la lista de un grupo llevan su grupoId en todas las páginas")]
    public void Opciones_controlesLlevanElGrupo()
    {
        var opciones = Opciones(20);
        var paginas = 1;
        while (PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, paginas).Any(f => f.Titulo == Mas))
        {
            paginas++;
        }

        Assert.True(paginas >= 3);
        for (var p = 1; p <= paginas; p++)
        {
            var controles = PaginadorListasWhatsApp.Opciones(Grupo, opciones, true, false, true, p)
                .Where(f => !f.Id.StartsWith("opc:", StringComparison.Ordinal)).ToList();

            Assert.All(controles, f => Assert.Contains(Grupo.ToString("N"), f.Id));
            Assert.Contains(controles, f => f.Id == PaginadorListasWhatsApp.IdListo(Grupo));
            Assert.Contains(controles, f => f.Id == PaginadorListasWhatsApp.IdRehacer(Grupo));
        }

        var ninguno = PaginadorListasWhatsApp.Opciones(Grupo, Opciones(2), false, true, false, 1);
        Assert.Equal(PaginadorListasWhatsApp.IdListo(Grupo), ninguno.Single(f => f.Titulo == "Ninguno").Id);
    }

    [Fact(DisplayName = "027/RF-03: cada Id… se lee de vuelta con TryLeerId en su SeleccionLista con el mismo Guid")]
    public void Ids_de_edicion_se_leen_de_vuelta()
    {
        var id = Guid.NewGuid();

        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdEditarCarrito, out var editar));
        Assert.IsType<SeleccionLista.EditarCarrito>(editar);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdPaginaLineas(3), out var pagina));
        Assert.Equal(new SeleccionLista.PaginaLineas(3), pagina);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdLinea(id), out var linea));
        Assert.Equal(new SeleccionLista.Linea(id), linea);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdQuitarLinea(id), out var quitar));
        Assert.Equal(new SeleccionLista.QuitarLinea(id), quitar);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdCambiarCantidadLinea(id), out var cambiar));
        Assert.Equal(new SeleccionLista.CambiarCantidadLinea(id), cambiar);
        Assert.True(PaginadorListasWhatsApp.TryLeerId(PaginadorListasWhatsApp.IdConfirmarQuitarLinea(id), out var sqt));
        Assert.Equal(new SeleccionLista.ConfirmarQuitarLinea(id), sqt);
    }

    [Fact(DisplayName = "027/RF-06: qtl:{id} se lee como QuitarLinea")]
    public void Qtl_es_quitar_linea()
    {
        var id = Guid.NewGuid();

        Assert.True(PaginadorListasWhatsApp.TryLeerId($"qtl:{id:N}", out var seleccion));
        Assert.Equal(new SeleccionLista.QuitarLinea(id), seleccion);
    }

    [Fact(DisplayName = "027/RF-07: cql:{id} se lee como CambiarCantidadLinea")]
    public void Cql_es_cambiar_cantidad_linea()
    {
        var id = Guid.NewGuid();

        Assert.True(PaginadorListasWhatsApp.TryLeerId($"cql:{id:N}", out var seleccion));
        Assert.Equal(new SeleccionLista.CambiarCantidadLinea(id), seleccion);
    }

    [Theory(DisplayName = "027/RF-05: edl:, qtl:, cql: y sqt: con un Guid malformado, edls:0 y edls:x no se reconocen")]
    [InlineData("edl:xyz")]
    [InlineData("qtl:xyz")]
    [InlineData("cql:xyz")]
    [InlineData("sqt:xyz")]
    [InlineData("edl:00000000-0000-0000-0000-000000000001")]
    [InlineData("qtl:")]
    [InlineData("edls:0")]
    [InlineData("edls:x")]
    [InlineData("edls:-1")]
    public void Ids_de_edicion_malformados_no_se_reconocen(string id)
    {
        Assert.False(PaginadorListasWhatsApp.TryLeerId(id, out var seleccion));
        Assert.Null(seleccion);
    }

    [Fact(DisplayName = "027/RF-04: 5 líneas → una página de 5 filas sin navegación")]
    public void Cinco_lineas_sin_navegacion()
    {
        var lineas = Items(5);

        var filas = PaginadorListasWhatsApp.Lineas(lineas, 1);

        Assert.Equal(lineas.Select(l => PaginadorListasWhatsApp.IdLinea(l.Id)), filas.Select(f => f.Id));
    }

    [Fact(DisplayName = "027/RF-04: 20 líneas → página 1 con 9 líneas + \"Ver más ▸\" (edls:2); página 2 con las líneas siguientes, sus ids edl: y \"⬅ Volver al inicio\" (edls:1); ninguna página pasa de 10 filas")]
    public void Veinte_lineas_se_reparten_en_paginas()
    {
        var lineas = Items(20);

        var p1 = PaginadorListasWhatsApp.Lineas(lineas, 1);
        var p2 = PaginadorListasWhatsApp.Lineas(lineas, 2);
        var p3 = PaginadorListasWhatsApp.Lineas(lineas, 3);

        Assert.Equal(lineas.Take(9).Select(l => PaginadorListasWhatsApp.IdLinea(l.Id)), p1.Take(9).Select(f => f.Id));
        Assert.Equal(new FilaLista("edls:2", Mas, null), p1[9]);
        Assert.Equal(lineas.Skip(9).Take(8).Select(l => PaginadorListasWhatsApp.IdLinea(l.Id)), p2.Take(8).Select(f => f.Id));
        Assert.Equal(new FilaLista("edls:3", Mas, null), p2[8]);
        Assert.Equal(new FilaLista("edls:1", Inicio, null), p2[9]);
        Assert.Equal(lineas.Skip(17).Select(l => PaginadorListasWhatsApp.IdLinea(l.Id)), p3.Take(3).Select(f => f.Id));
        Assert.Equal(new FilaLista("edls:1", Inicio, null), p3[3]);
        Assert.All(new[] { p1, p2, p3 }, p => Assert.True(p.Count <= 10));
    }
}
