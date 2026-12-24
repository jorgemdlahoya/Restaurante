#!/usr/bin/env python3
"""Carga el menú de El Rinconcito de la CDMX usando la API del sistema.

Uso (en el servidor):
    python3 scripts/cargar_menu_rinconsito.py --usuario ADMIN_DEL_RESTAURANTE

La contraseña se pide al ejecutar. Se puede repetir sin duplicar nada: lo que ya existe
(por nombre) se deja como está, incluidos los precios cambiados desde el portal.
"""
import argparse
import getpass
import json
import os
import sys
import urllib.error
import urllib.request

# ------------------------------------------------------------------ Menú

PIEZA = ["Lechuga", "Crema", "Queso rallado"]
TAQUERO = ["Cebolla", "Cilantro"]

# Antojitos con un precio por guiso (quesadillas y gorditas comparten lista).
GUISOS_QUESADILLA = [
    ("Chicharrón", 45), ("Tinga de Res", 45), ("Frijoles", 45), ("Suadero", 50),
    ("Longaniza", 50), ("Tinga de Pollo", 45), ("Picadillo", 45),
    ("Papa con Chorizo", 45), ("Queso", 45), ("Bistec", 50), ("Campechanas", 55),
]

CAMPECHANA = ["Suadero con longaniza", "Bistec con longaniza"]


def guisos(*nombres):
    """Opciones sin costo para elegir guiso."""
    return [(n, 0) for n in nombres]


GUISOS_GRANDE = guisos("Suadero", "Bistec", "Longaniza", "Al Pastor",
                       "Campechano con suadero", "Campechano con bistec")

# Grupos de modificadores: nombre -> (mínimo, máximo, [(opción, costo extra)])
GRUPOS = {
    "Preparación": (1, 1, guisos("Al comal", "Fritas")),
    "Campechana": (1, 1, guisos(*CAMPECHANA)),
    "Campechano": (1, 1, guisos(*CAMPECHANA)),
    "Queso en gordita": (0, 1, [("Con queso", 5)]),
    "Queso en sope": (0, 1, [("Con queso", 5)]),
    "Queso en huarache": (0, 1, [("Con queso", 10)]),
    "Guisos del sope": (2, 2, guisos(
        "Chicharrón", "Tinga de Pollo", "Tinga de Res", "Picadillo", "Pancita",
        "Papa con Chorizo", "Queso", "Suadero", "Bistec", "Longaniza", "Al Pastor")),
    "Guisos del huarache": (2, 2, guisos(
        "Chicharrón", "Tinga de Res", "Tinga de Pollo", "Picadillo", "Queso",
        "Bistec", "Suadero", "Longaniza", "Al Pastor", "Huevo revuelto")),
    "Guiso de taco": (1, 1, guisos(
        "Suadero", "Bistec", "Longaniza", "Al Pastor", "Tripa de Res",
        "Campechano con suadero", "Campechano con bistec")),
    "Guiso de taco grande": (1, 1, GUISOS_GRANDE),
    "Guiso de torta": (1, 1, GUISOS_GRANDE),
    "Extras de taco": (0, 1, guisos("Cebollitas asadas")),
    "Guiso de tlacoyo": (0, 1, [(n, 10) for n in (
        "Suadero", "Bistec", "Longaniza", "Al Pastor", "Tinga de Pollo",
        "Tinga de Res", "Picadillo")]),
}


def platillo(nombre, variantes, *, corto=None, descripcion=None, ingredientes=(),
             grupos=(), grupos_variante=None):
    return {"nombre": nombre, "corto": corto, "descripcion": descripcion,
            "ingredientes": list(ingredientes), "variantes": variantes,
            "grupos": list(grupos), "grupos_variante": grupos_variante or {}}


# (categoría, nombre corto, [platillos])
MENU = [
    ("Quesadillas", None, [platillo(
        "Quesadilla", GUISOS_QUESADILLA,
        descripcion="Frita o al comal. Además del guiso, todas llevan queso.",
        ingredientes=PIEZA, grupos=["Preparación"],
        grupos_variante={"Campechanas": "Campechana"})]),
    ("Gorditas", None, [platillo(
        "Gordita", GUISOS_QUESADILLA,
        descripcion="Frita o al comal.",
        ingredientes=PIEZA, grupos=["Preparación", "Queso en gordita"],
        grupos_variante={"Campechanas": "Campechana"})]),
    ("Sopes", None, [platillo(
        "Sope", [("Sencillo", 45), ("Chicharrón", 50), ("Tinga de Pollo", 50),
                 ("Tinga de Res", 50), ("Picadillo", 50), ("Pancita", 50),
                 ("Papa con Chorizo", 50), ("Queso", 50), ("Suadero", 60),
                 ("Bistec", 60), ("Longaniza", 60), ("Al Pastor", 60),
                 ("Campechanos", 65), ("Combinados", 65)],
        descripcion="Combinados: 2 guisos a elegir.",
        ingredientes=PIEZA, grupos=["Queso en sope"],
        grupos_variante={"Campechanos": "Campechano", "Combinados": "Guisos del sope"})]),
    ("Tacos (Tortilla Taquera)", "Tacos taqueros", [platillo(
        "Tacos taqueros", [("Por taco", 20), ("Orden de 5", 90)],
        ingredientes=TAQUERO, grupos=["Guiso de taco", "Extras de taco"])]),
    ("Tacos (Tortilla Grande)", "Tacos grandes", [platillo(
        "Taco grande", [("Sencillo", 50), ("Con queso", 55)],
        ingredientes=TAQUERO, grupos=["Guiso de taco grande"])]),
    ("Tlacoyos (Masa Azul)", "Tlacoyos", [platillo(
        "Tlacoyo", [("Frijoles", 45), ("Chicharrón", 45)],
        descripcion="De masa azul. Con algún guiso extra, $10 más.",
        ingredientes=PIEZA, grupos=["Guiso de tlacoyo"])]),
    ("Tostadas", None, [platillo(
        "Tostada", [("Tinga de Pollo", 50), ("Tinga de Res", 50), ("Picadillo", 50),
                    ("Pata de Res", 60)],
        descripcion="Pata de res: pregunte si tenemos.", ingredientes=PIEZA)]),
    ("Huaraches", None, [platillo(
        "Huarache", [("Sencillo", 60), ("Huevo Revuelto (2)", 75), ("Chicharrón", 90),
                     ("Tinga de Res", 90), ("Tinga de Pollo", 90), ("Picadillo", 90),
                     ("Queso", 90), ("Bistec", 95), ("Suadero", 95), ("Longaniza", 95),
                     ("Al Pastor", 100), ("Combinados", 110)],
        descripcion="Combinados: 2 guisos a elegir.",
        ingredientes=["Lechuga", "Queso rallado"], grupos=["Queso en huarache"],
        grupos_variante={"Combinados": "Guisos del huarache"})]),
    ("Pambazos", None, [platillo(
        "Pambazo", [("Papa con Chorizo", 55), ("Chicharrón", 60), ("Tinga de Pollo", 60),
                    ("Tinga de Res", 60), ("Suadero", 65), ("Bistec", 65)],
        ingredientes=PIEZA)]),
    ("Tortas", None, [platillo(
        "Torta", [("Sencilla", 70), ("Con queso", 80)],
        ingredientes=["Frijoles refritos", "Cebolla", "Cilantro"],
        grupos=["Guiso de torta"])]),
    ("Especialidades", None, [
        platillo("Gringa", [("Regular", 70)], descripcion="Con pastor y queso."),
        platillo("Pirata", [("Regular", 70)], descripcion="Con bistec y queso."),
        platillo("Choriqueso", [("Regular", 70)], descripcion="Con chorizo y queso."),
    ]),
    ("Bebidas", None, [
        platillo("Coca Cola", [("Original", 25), ("Light", 25), ("Zero", 25)]),
        platillo("Boing", [("Mango", 25), ("Guayaba", 25)]),
        platillo("Agua Simple", [("Regular", 25)]),
    ]),
    ("Salsas", None, [platillo("Vaso de salsa", [("Verde", 30), ("Roja", 30)])]),
]

# ------------------------------------------------------------------ API


class Api:
    def __init__(self, base, slug):
        self.raiz = f"{base.rstrip('/')}/api/r/{slug}"
        self.token = None

    def __call__(self, metodo, ruta, cuerpo=None, ignorar=()):
        datos = None if cuerpo is None else json.dumps(cuerpo).encode()
        peticion = urllib.request.Request(f"{self.raiz}/{ruta}", data=datos, method=metodo)
        peticion.add_header("Content-Type", "application/json")
        if self.token:
            peticion.add_header("Authorization", f"Bearer {self.token}")
        try:
            with urllib.request.urlopen(peticion, timeout=30) as r:
                texto = r.read()
                return json.loads(texto) if texto else None
        except urllib.error.HTTPError as e:
            if e.code in ignorar:
                return None
            sys.exit(f"Error {e.code} en {metodo} {ruta}: {e.read().decode(errors='replace')}")
        except urllib.error.URLError as e:
            sys.exit(f"No se pudo conectar con {self.raiz}: {e.reason}. Prueba con --url.")


def todos(api, ruta):
    elementos, pagina = [], 1
    while True:
        r = api("GET", f"{ruta}?pagina={pagina}&tamano=100")
        elementos += r["elementos"]
        if len(elementos) >= r["total"] or not r["elementos"]:
            return elementos
        pagina += 1


def por_nombre(elementos):
    return {e["nombre"].strip().lower(): e for e in elementos}


def cargar_grupos(api):
    existentes = por_nombre(api("GET", "grupos-modificadores"))
    ids = {}
    for nombre, (minimo, maximo, opciones) in GRUPOS.items():
        grupo = existentes.get(nombre.lower()) or api(
            "POST", "grupos-modificadores", {"nombre": nombre, "minimo": minimo, "maximo": maximo})
        ids[nombre] = grupo["id"]
        ya = por_nombre(api("GET", f"grupos-modificadores/{grupo['id']}/opciones"))
        for orden, (opcion, extra) in enumerate(opciones, 1):
            if opcion.lower() not in ya:
                api("POST", f"grupos-modificadores/{grupo['id']}/opciones",
                    {"nombre": opcion, "precioExtra": extra, "orden": orden})
    return ids


def cargar_platillo(api, categoria_id, orden, p, grupos, existentes):
    nuevo = p["nombre"].lower() not in existentes
    primera, precio = p["variantes"][0]
    creado = existentes.get(p["nombre"].lower()) or api(
        "POST", f"categorias/{categoria_id}/platillos",
        {"nombre": p["nombre"], "nombreCorto": p["corto"], "descripcion": p["descripcion"],
         "orden": orden, "ingredientes": p["ingredientes"], "precio": precio})
    ruta = f"platillos/{creado['id']}"
    variantes = por_nombre(api("GET", f"{ruta}/variantes"))

    # El alta crea una variante "Regular": se renombra a la primera del menú. Si una corrida
    # anterior se cortó justo ahí, la "Regular" sigue sola y se renombra ahora.
    solo_regular = list(variantes) == ["regular"]
    if primera != "Regular" and "regular" in variantes and (nuevo or solo_regular):
        regular = variantes.pop("regular")
        variantes[primera.lower()] = api(
            "PUT", f"variantes/{regular['id']}", {"nombre": primera, "precio": precio, "sku": None})

    for nombre, valor in p["variantes"]:
        if nombre.lower() not in variantes:
            variantes[nombre.lower()] = api(
                "POST", f"{ruta}/variantes", {"nombre": nombre, "precio": valor, "sku": None})

    for grupo in p["grupos"]:  # 409 = ya estaba vinculado
        api("POST", f"{ruta}/grupos-modificadores", {"grupoId": grupos[grupo]}, ignorar=(409,))
    for variante, grupo in p["grupos_variante"].items():
        api("POST", f"variantes/{variantes[variante.lower()]['id']}/grupos-modificadores",
            {"grupoId": grupos[grupo]}, ignorar=(409,))


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--url", default="http://localhost", help="dirección del portal")
    parser.add_argument("--slug", default="rinconsitocdmx")
    parser.add_argument("--usuario", required=True, help="administrador del restaurante")
    args = parser.parse_args()
    contrasena = os.environ.get("MENU_PASSWORD") or getpass.getpass("Contraseña: ")

    api = Api(args.url, args.slug)
    api.token = api("POST", "auth/login",
                    {"nombreUsuario": args.usuario, "contrasena": contrasena})["token"]

    grupos = cargar_grupos(api)
    categorias = por_nombre(todos(api, "categorias"))
    for orden, (nombre, corto, platillos) in enumerate(MENU, 1):
        categoria = categorias.get(nombre.lower()) or api(
            "POST", "categorias", {"nombre": nombre, "nombreCorto": corto, "orden": orden})
        existentes = por_nombre(todos(api, f"categorias/{categoria['id']}/platillos"))
        for posicion, p in enumerate(platillos, 1):
            cargar_platillo(api, categoria["id"], posicion, p, grupos, existentes)
        print(f"  {nombre}: {len(platillos)} platillo(s)")

    variantes = sum(len(p["variantes"]) for _, _, ps in MENU for p in ps)
    print(f"Listo: {len(MENU)} categorías, {sum(len(ps) for _, _, ps in MENU)} platillos, "
          f"{variantes} variantes y {len(GRUPOS)} grupos de modificadores.")


if __name__ == "__main__":
    main()
