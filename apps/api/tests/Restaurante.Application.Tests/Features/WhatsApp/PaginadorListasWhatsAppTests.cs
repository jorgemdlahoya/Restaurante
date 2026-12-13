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
}
