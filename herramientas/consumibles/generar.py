# Genera Consumibles.Datos.cs desde la tabla editable de consumibles y los datos del juego (Kokedex).
# Uso: python generar.py <carpeta con items/<id>.json exportados de la tabla> <tabla.html> <salida .cs>
# También reescribe el bloque RANCHO de instalador/archivos/Kokedex.html (lo que muestra la Kokedex) y el bloque ORGANIZA
# (nivel de shop y categoría de cada consumible). Con "-" como salida solo reescribe ORGANIZA.
import json, glob, re, sys, os
DB, TABLA, SALIDA = sys.argv[1:4]
# Objetos a los que el Rancho les cambia el nombre (ComidaNueva.cs Renombres).
RENOMBRES = {34: "Teromeann", 78: "Jasmine Tea", 121: "Mandy Rock"}  # 34: así en pantalla (los datos dicen Teromeamn)
REPO = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
kok = open(REPO + "/instalador/archivos/Kokedex.html", encoding="utf-8").read()
nat = {}
for m in re.finditer(r'\{"id":(\d+),"n":"((?:[^"\\]|\\.)*)","buy":(-?\d+),"sel":(-?\d+),"on":(\d+),"fx":(\[.*?\])\}', kok):
    nat[int(m.group(1))] = dict(n=json.loads('"' + m.group(2) + '"'), buy=int(m.group(3)), sel=int(m.group(4)), fx=json.loads(m.group(6)))
html = open(TABLA, encoding="utf-8").read()
cat = {c["id"]: c for c in json.loads(re.search(r'const CAT\s*=\s*(\[.*?\]);\n', html, re.S).group(1))}
RAZAS = json.loads(re.search(r'const RAZAS = (\[.*?\]);', html, re.S).group(1))
prop_js = re.search(r'const PROP_RAZAS = (\{.*?\});', html, re.S).group(1)
PROP = json.loads(re.sub(r'(\w+):\[\[', r'"\1":[[', prop_js))

PARAM = {17: "Stress", 19: "Fear", 18: "Spoil", 20: "Form", 15: "Fatigue", 21: "Lifespan", 7: "Life", 8: "Power",
         9: "Defense", 10: "Skill", 11: "Speed", 25: "Nature", 16: "Fame"}
CLAVE = {f"p{k}": v for k, v in PARAM.items()} | {"pInt": "Intelligence", "tox": "Tox", "af": "Antifatiga", "rel": "Relajacion"}
ACT = {"rest": "Rest", "heavy": "Heavy", "light": "Light", "battle": "Battle", "play": "Play", "errantry": "Errantry", "expedition": "Expedition"}
NUEVO = lambda e: e.get("reg") or e.get("si") or e.get("dur") or e.get("mant") or e.get("ent")
LLANO = lambda e: not (NUEVO(e) or e.get("pct") or e.get("ch", 100) < 100)

def normalizar(l):
    r = []
    for e in l or []:
        if e.get("ent"):
            e = {k: v for k, v in e.items() if k != "ent"} | {"dur": 4, "exito": 1}
        r.append(e)
    return r

def nativo(i):
    """Efecto del juego por parámetro: {clave: [(índice, valor)]} (tipo 1: 0 suma, 1 %)."""
    r = {}
    for e in nat[i]["fx"]:
        if e[0] == 1 and e[2] in PARAM: r.setdefault(f"p{e[2]}", []).append((e[1], e[3]))
    return r

def comoNativo(efs):
    r = {}
    for e in efs:
        if NUEVO(e): continue
        if e["k"].startswith("p") and e["k"] in CLAVE and e["k"] != "pInt":
            if e.get("v2") is not None and e["v2"] != e["v"] or e.get("ch", 100) < 100: r.setdefault(e["k"], []).append(("x", id(e)))
            elif e.get("v", 0) != 0: r.setdefault(e["k"], []).append((1 if e.get("pct") else 0, e["v"]))
    return r

clave_ef = lambda e: json.dumps({k: e.get(k) for k in ("k", "v", "v2", "pct")}, sort_keys=True)

def sumar(base, extra):
    """Lista del gusto: el normal más lo del gusto. Fijo/rango del mismo stat se suman en un solo efecto."""
    r = [dict(e) for e in base]
    for g in extra:
        if LLANO(g):
            par = next((e for e in r if e["k"] == g["k"] and LLANO(e)), None)
            if par is not None:
                lo = par["v"] + g["v"]
                hi = par.get("v2", par["v"]) + g.get("v2", g["v"])
                par["v"] = lo
                if hi != lo: par["v2"] = hi
                else: par.pop("v2", None)
                continue
        r.append(dict(g))
    return r

# Objetos de torneo: filas exactas del estimulante del juego (las mismas que oculta la tabla). Otro stat cargado en la
# tabla, aunque sea %, es un aumento permanente y se aplica.
BATALLA = {34: [("p11", 100), ("p8", 20), ("p10", 20)], 37: [("p11", 50), ("p8", 50)], 39: [("p10", 50), ("p9", 50)]}
es_batalla = lambda i, e: any(e["k"] == k and e.get("v") == v and e.get("pct") and set(e) <= {"k", "v", "pct"} for k, v in BATALLA.get(i, []))

docs = {}
for p in glob.glob(DB + "/items/*.json"):
    d = json.load(open(p, encoding="utf-8")); d = d.get("data", d); docs[int(d["id"])] = d

# Organización de la Kokedex: [nivel, categoría] de cada consumible. Nivel: shop = lo vende el shop del juego;
# eventuales = Prob. de venta en descuentos >= 30; dificiles = 1 a 29; raros = 0. Categoría: la elegida en la tabla
# (campo cat) o la que tiene por defecto.
SHOP = json.loads(re.search(r'const SHOP = (\[.*?\]);', html).group(1))
CATEG = {k: json.loads(v) for k, v in re.findall(r'(\w+): \{t:"[^"]*", ids:(\[[^\]]*\])\}', html)}
def organiza(i):
    d = docs.get(i, {})
    venta = int(d.get("venta", 0) or 0)
    niv = "shop" if i in SHOP else "eventuales" if venta >= 30 else "dificiles" if venta >= 1 else "raros"
    return [niv, d.get("cat") or next((k for k, ids in CATEG.items() if i in ids), None)]
org = ",\n".join(f'  {i}:{json.dumps(organiza(i))}' for i in sorted(cat))
bloque = "// ORGANIZA-CONSUMIBLES (generado por herramientas/consumibles/generar.py)\nconst ORGANIZA = {\n" + org + "\n};\n// FIN-ORGANIZA-CONSUMIBLES"
ruta = REPO + "/instalador/archivos/Kokedex.html"
k = open(ruta, encoding="utf-8").read()
a, b = k.index("// ORGANIZA-CONSUMIBLES"), k.index("// FIN-ORGANIZA-CONSUMIBLES") + len("// FIN-ORGANIZA-CONSUMIBLES")
open(ruta, "w", encoding="utf-8", newline="").write(k[:a] + bloque + k[b:])
if SALIDA == "-":
    print("ORGANIZA:", len(cat), "consumibles"); sys.exit()

items = []
for i in sorted(cat):
    c = cat[i]
    d = docs.get(i, {})
    if i in BATALLA:  # el estimulante del juego (stats solo en las peleas del torneo) no es efecto del Rancho
        d = {k: ([e for e in v if not es_batalla(i, e)] if k in ("normal", "like", "dislike") else v) for k, v in d.items()}
    normal = normalizar(d.get("normal", c["fx"]))
    like, dislike = normalizar(d.get("like", [])), normalizar(d.get("dislike", []))
    precio = d.get("precio", c["buy"])
    razasL = d.get("razasL", [r for r in RAZAS if i in PROP[r][0]])
    razasD = d.get("razasD", [r for r in RAZAS if i in PROP[r][1]])
    norm = lambda l: sorted(json.dumps(e, sort_keys=True) for e in l)
    cambia_fx = norm(normal) != norm(normalizar(c["fx"]))  # sin cambios: sigue el efecto de hoy (juego + Objetos.cs)
    # Efecto de entreno del juego: si la tabla lo deja igual, sigue el del juego; si no, se reemplaza.
    ent_nat = sorted(clave_ef(e) for e in normalizar([e for e in c["fx"] if e.get("ent")]))
    ent_tab = [e for e in normal if e.get("dur") and e.get("exito") and not e.get("mismo") and e["k"] in CLAVE]
    quita = False
    if ent_nat:
        if sorted(clave_ef(e) for e in ent_tab) == ent_nat: normal = [e for e in normal if e not in ent_tab]
        else: quita = True
    normal = [e for e in normal if e["k"] in CLAVE]
    n_nat, n_new = nativo(i), comoNativo(normal)
    pisa = sorted(k for k in set(n_nat) | set(n_new) if sorted(map(str, n_nat.get(k, []))) != sorted(map(str, n_new.get(k, []))))
    # Nuts Oil: la intoxicación y el acostumbramiento antifatiga ya los maneja su propia lógica (tolerancia).
    efs = [e for e in normal if NUEVO(e) or (e["k"] in ("tox", "af") and i not in (23, 24)) or e["k"] == "rel" or e["k"] in pisa]
    if not cambia_fx: efs, pisa, quita = [], [], False
    like = [e for e in like if e["k"] in CLAVE]
    dislike = [e for e in dislike if e["k"] in CLAVE]
    lk = sumar(efs, like) if like else None
    dl = sumar(efs, dislike) if dislike else None
    venta = int(d.get("venta", 0) or 0)  # probabilidad de venta en la semana de descuentos del shop
    sale = int(d.get("sale", 0) or 0)  # % de chance de no estar en el shop esa semana
    if precio == c["buy"] and not efs and not pisa and not lk and not dl and not quita and venta < 1 and sale < 1: continue
    rl = [RAZAS.index(r) for r in razasL] if (lk or dl) else []
    rd = [RAZAS.index(r) for r in razasD] if (lk or dl) else []
    items.append(dict(id=i, n=RENOMBRES.get(i, nat[i]["n"]), precio=precio, efs=efs, pisa=pisa, like=lk, dislike=dl, rl=rl, rd=rd, likeRaw=like, dislikeRaw=dislike,
                      razasL=razasL if (lk or dl) else [], razasD=razasD if (lk or dl) else [], quita=quita, venta=venta, sale=sale))

def cs(e):
    s = f"new(Clave.{CLAVE[e['k']]}, {e.get('v', 0)}"
    if e.get("v2") is not None and not e.get("reg"): s += f", V2: {e['v2']}"
    if e.get("pct"): s += ", Pct: true"
    if e.get("ch") is not None and e["ch"] < 100: s += f", Ch: {e['ch']}"
    if e.get("reg"): s += f", R: new({e.get('obj', 0)}, {e.get('min', 0)}, {dict(pos=1, neg=-1).get(e.get('dir'), 0)})"
    if e.get("si"): s += f", Si: new(Actividad.{ACT[e['si']['act']]}, {'true' if e['si']['sem'] == 'pasada' else 'false'})"
    if e.get("dur"): s += f", Dur: {e['dur']}"
    if e.get("exito"): s += ", Exito: true"
    if e.get("mismo"): s += ", Mismo: true"
    if e.get("mant"): s += ", Mant: true"
    return s + ")"

lista = lambda l: "[" + ", ".join(cs(e) for e in l) + "]"
out = ["// Generado desde la tabla de consumibles (herramientas/consumibles/generar.py). No editar a mano.",
       "namespace MRDX.Custom.ItemTolerance;", "", "public static partial class Consumibles", "{",
       "    private static readonly Consumible[] Lista =", "    ["]
for it in items:
    s = f"        new({it['id']}, \"{it['n']}\", {it['precio']}, {lista(it['efs'])}, [{', '.join('Clave.' + CLAVE[k] for k in it['pisa'])}]"
    if it["like"]: s += f",\n            Like: {lista(it['like'])}"
    if it["dislike"]: s += f",\n            Dislike: {lista(it['dislike'])}"
    if it["rl"]: s += f",\n            RazasL: [{', '.join(map(str, it['rl']))}]"
    if it["rd"]: s += f",\n            RazasD: [{', '.join(map(str, it['rd']))}]"
    if it["quita"]: s += ", QuitaEntreno: true"
    if it["venta"] > 0: s += f", Venta: {it['venta']}"
    if it["sale"] > 0: s += f", Sale: {it['sale']}"
    out.append(s + "),")
out += ["    ];", "}", ""]
open(SALIDA, "w", encoding="utf-8").write("\n".join(out))
print(len(items), "consumibles")

# Kokedex: precio y efectos del Rancho por objeto (pisa = parámetros del juego que reemplaza).
CAMPOS = ("k", "v", "v2", "pct", "ch", "reg", "obj", "min", "dir", "si", "dur", "exito", "mismo", "mant")
def js(e):
    return json.dumps({k: e[k] for k in CAMPOS if k in e and e[k] is not None and not (k == "ch" and e[k] >= 100)}, separators=(",", ":"))
jl = lambda l: "[" + ",".join(js(e) for e in l) + "]"
filas = []
for it in items:
    f = f'  {it["id"]}:{{precio:{it["precio"]},pisa:[{",".join(k[1:] for k in it["pisa"])}],fx:{jl(it["efs"])}'
    if it["like"]: f += f',like:{jl(it["likeRaw"])}'
    if it["dislike"]: f += f',dislike:{jl(it["dislikeRaw"])}'
    if it["razasL"]: f += f',razasL:{json.dumps(it["razasL"])}'
    if it["razasD"]: f += f',razasD:{json.dumps(it["razasD"])}'
    if it["quita"]: f += ',quitaEntreno:1'
    filas.append(f + "},")
bloque = "// RANCHO-CONSUMIBLES (generado por herramientas/consumibles/generar.py)\nconst RANCHO = {\n" + "\n".join(filas) + "\n};\n// FIN-RANCHO-CONSUMIBLES"
ruta = REPO + "/instalador/archivos/Kokedex.html"
k = open(ruta, encoding="utf-8").read()
a, b = k.index("// RANCHO-CONSUMIBLES"), k.index("// FIN-RANCHO-CONSUMIBLES") + len("// FIN-RANCHO-CONSUMIBLES")
open(ruta, "w", encoding="utf-8", newline="").write(k[:a] + bloque + k[b:])
