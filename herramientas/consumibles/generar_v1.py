# Genera Consumibles.Datos.cs (versión 1) desde la tabla editable de consumibles y los datos del juego (Kokedex).
# Uso: python generar_v1.py <carpeta con items/<id>.json exportados de la tabla> <consumibles.html> <salida .cs>
# También reescribe el bloque RANCHO de instalador/archivos/Kokedex.html (lo que muestra la Kokedex).
import json, glob, re, sys, os
DB, TABLA, SALIDA = sys.argv[1:4]
REPO = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
kok = open(REPO + "/instalador/archivos/Kokedex.html", encoding="utf-8").read()
nat = {}
for m in re.finditer(r'\{"id":(\d+),"n":"((?:[^"\\]|\\.)*)","buy":(-?\d+),"sel":(-?\d+),"on":(\d+),"fx":(\[.*?\])\}', kok):
    nat[int(m.group(1))] = dict(n=json.loads('"' + m.group(2) + '"'), buy=int(m.group(3)), sel=int(m.group(4)), fx=json.loads(m.group(6)))
html = open(TABLA, encoding="utf-8").read()
cat = {c["id"]: c for c in json.loads(re.search(r'const CAT\s*=\s*(\[.*?\]);\n', html, re.S).group(1))}

V2 = {25, 63, 65, 77, 105, 106, 107, 108, 110, 120}  # dependen de efectos nuevos: pasan enteros a la versión 2
PARAM = {17: "Stress", 19: "Fear", 18: "Spoil", 20: "Form", 15: "Fatigue", 21: "Lifespan", 7: "Life", 8: "Power",
         9: "Defense", 10: "Skill", 11: "Speed"}
CLAVE = {f"p{k}": v for k, v in PARAM.items()} | {"pInt": "Intelligence", "tox": "Tox", "af": "Antifatiga"}
NUEVO = lambda e: e.get("reg") or e.get("si") or e.get("dur") or e.get("mant") or e.get("ent")

def nativo(i):
    """Efecto del juego por parámetro: {clave: [(índice, valor)]} (tipo 1: 0 suma, 1 %)."""
    r = {}
    for e in nat[i]["fx"]:
        if e[0] == 1 and e[2] in PARAM: r.setdefault(f"p{e[2]}", []).append((e[1], e[3]))
    return r

def comoNativo(efs):
    r = {}
    for e in efs:
        if e["k"].startswith("p") and e["k"] in CLAVE and e["k"] != "pInt":
            if e.get("v2") is not None and e["v2"] != e["v"] or e.get("ch", 100) < 100: r.setdefault(e["k"], []).append(("x", id(e)))
            elif e.get("v", 0) != 0: r.setdefault(e["k"], []).append((1 if e.get("pct") else 0, e["v"]))
    return r

items, salida = [], []
for p in sorted(glob.glob(DB + "/items/*.json"), key=lambda x: int(x.replace("\\", "/").split("/")[-1][:-5])):
    d = json.load(open(p, encoding="utf-8")); d = d.get("data", d); i = int(d["id"])
    if i in V2: continue
    normal = [e for e in d.get("normal", []) if not NUEVO(e)]
    precio = d.get("precio", cat[i]["buy"])
    antes = [e for e in cat[i]["fx"] if not NUEVO(e)]
    cambia_precio = precio != cat[i]["buy"]
    n_nat, n_new = nativo(i), comoNativo(normal)
    pisa = sorted(k for k in set(n_nat) | set(n_new) if sorted(map(str, n_nat.get(k, []))) != sorted(map(str, n_new.get(k, []))))
    norm = lambda l: sorted(json.dumps(e, sort_keys=True) for e in l)
    cambia_fx = norm(normal) != norm(antes) and i != 41  # Paradoxine: solo cambia el precio (su entreno queda como en el juego)
    if not cambia_precio and not cambia_fx: continue
    # Nuts Oil: la intoxicación y el acostumbramiento antifatiga ya los maneja su propia lógica (tolerancia).
    efs = [e for e in normal if (e["k"] in ("tox", "af") and i not in (23, 24)) or e["k"] in pisa] if cambia_fx else []
    if not cambia_fx: pisa = []
    items.append((i, nat[i]["n"], precio, efs, pisa, cambia_fx, nat[i]["buy"]))

def cs(e):
    s = f"new(Clave.{CLAVE[e['k']]}, {e.get('v', 0)}"
    if e.get("v2") is not None: s += f", V2: {e['v2']}"
    if e.get("pct"): s += ", Pct: true"
    if e.get("ch") is not None and e["ch"] < 100: s += f", Ch: {e['ch']}"
    return s + ")"

out = ["// Generado desde la tabla de consumibles (versión 1: mecánicas que ya existían). No editar a mano.",
       "namespace MRDX.Custom.ItemTolerance;", "", "public static partial class Consumibles", "{",
       "    private static readonly Consumible[] Lista =", "    ["]
for i, n, precio, efs, pisa, cf, buy in items:
    out.append(f"        new({i}, \"{n}\", {precio}, [{', '.join(cs(e) for e in efs)}], [{', '.join('Clave.' + CLAVE[k] for k in pisa)}]),")
out += ["    ];", "}", ""]
open(SALIDA, "w", encoding="utf-8").write("\n".join(out))
for i, n, precio, efs, pisa, cf, buy in items:
    print(i, n, precio, "efs:", [cs(e) for e in efs], "pisa:", pisa)

# Kokedex: precio y efectos del Rancho por objeto (pisa = parámetros del juego que reemplaza).
def js(e):
    return json.dumps({k: e[k] for k in ("k", "v", "v2", "pct", "ch") if k in e and e[k] is not None and not (k == "ch" and e[k] >= 100)}, separators=(",", ":"))
filas = []
for i, n, precio, efs, pisa, cf, buy in items:
    filas.append(f'  {i}:{{precio:{precio},pisa:[{",".join(k[1:] for k in pisa)}],fx:[{",".join(js(e) for e in efs)}]}},')
bloque = "// RANCHO-CONSUMIBLES (generado por herramientas/consumibles/generar_v1.py)\nconst RANCHO = {\n" + "\n".join(filas) + "\n};\n// FIN-RANCHO-CONSUMIBLES"
ruta = REPO + "/instalador/archivos/Kokedex.html"
k = open(ruta, encoding="utf-8").read()
a, b = k.index("// RANCHO-CONSUMIBLES"), k.index("// FIN-RANCHO-CONSUMIBLES") + len("// FIN-RANCHO-CONSUMIBLES")
open(ruta, "w", encoding="utf-8", newline="").write(k[:a] + bloque + k[b:])
