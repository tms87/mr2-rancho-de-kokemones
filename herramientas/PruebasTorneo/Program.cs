using System.Text.Json;
using EditorKokemon.Torneo;

// Pruebas de la lógica de las competencias (sin ventana). Sale con código 1 si alguna falla.
var fallas = 0;
var total = 0;

void Prueba(string nombre, Action a)
{
    total++;
    try { a(); Console.WriteLine($"ok   {nombre}"); }
    catch (Exception e) { fallas++; Console.WriteLine($"FALLA {nombre}: {e.Message}"); }
}

void Igual<TV>(TV esperado, TV real, string que = "")
{
    if (!EqualityComparer<TV>.Default.Equals(esperado, real)) throw new Exception($"{que} esperaba {esperado}, dio {real}");
}

void Si(bool cond, string que)
{
    if (!cond) throw new Exception(que);
}

Ficha F(string id, string entrenador = "Ana", string rango = "E", int edad = 10, int? anio = 1005,
    int vida = 100, int poder = 100, int defensa = 100, int habilidad = 100, int velocidad = 100, int inteligencia = 100, string? nombre = null) => new()
{
    Id = id, Nombre = nombre ?? id, Entrenador = entrenador, Rango = rango, EdadMeses = edad, AnioExportado = anio, Principal = 0, Sub = 0,
    Stats = new Dictionary<string, int>
    {
        ["vida"] = vida, ["poder"] = poder, ["defensa"] = defensa, ["habilidad"] = habilidad, ["velocidad"] = velocidad, ["inteligencia"] = inteligencia
    }
};

int? SinTope(Ficha f, string r) => r switch { "E" => 12, "D" => 18, _ => null };

// Una competencia con n participantes ya inscriptos (todos válidos), de entrenadores alternados.
(Competencia C, Instancia I, Dictionary<string, Ficha> Fichas) Armar(List<Etapa> etapas, int n, int entrenadores = 4)
{
    var c = new Competencia { Nombre = "Prueba", Etapas = etapas };
    var inst = new Instancia { Anio = 1005 };
    c.Instancias.Add(inst);
    var fichas = new Dictionary<string, Ficha>();
    for (var k = 0; k < n; k++)
    {
        var f = F($"m{k + 1:00}", $"E{k % entrenadores}", poder: 100 + k * 10);
        fichas[f.Id] = f;
        var (ok, aviso) = Reglas.Inscribir(c, inst, f, SinTope, id => fichas.GetValueOrDefault(id));
        if (!ok) throw new Exception(aviso);
    }

    return (c, inst, fichas);
}

// Juega todo: gana siempre el de mayor poder (el de número más alto), por KO.
void JugarTodo(Competencia c, Instancia inst, Dictionary<string, Ficha> fichas, Random rng, bool empates = false)
{
    for (var vueltas = 0; inst.Estado == "enCurso" && vueltas < 500; vueltas++)
    {
        var e = inst.Etapas.Count - 1;
        var ej = inst.Etapas[e];
        var hecho = false;
        for (var r = 0; r < ej.Rondas.Count && !hecho; r++)
        for (var k = 0; k < ej.Rondas[r].Count && !hecho; k++)
        {
            var x = ej.Rondas[r][k];
            if (x.Jugado) continue;
            var ganaA = fichas[x.A!].Stats["poder"] > fichas[x.B!].Stats["poder"];
            var empate = empates && c.Etapas[e].PorPuntos && (r + k) % 3 == 0;
            var err = Motor.Resultado(c, inst, e, r, k, empate ? "empate" : ganaA ? "a" : "b", !empate, empate ? 40 : ganaA ? 60 : 0, empate ? 40 : ganaA ? 0 : 60,
                rng, id => fichas.GetValueOrDefault(id));
            if (err != null) throw new Exception(err);
            hecho = true;
        }

        if (!hecho && Motor.CerrarEtapa(c, inst, rng, id => fichas.GetValueOrDefault(id)) is { } cerrar) throw new Exception("no quedó nada por jugar y no cierra: " + cerrar);
    }

    Igual("terminada", inst.Estado, "estado");
}

// ---------- Requisitos ----------

Prueba("rango igual / mayor o igual", () =>
{
    var c = new Competencia { Nombre = "R", ExportadoDelAnio = false, Requisitos = [new Requisito { Tipo = "rango", Op = "=", Rango = "E" }] };
    var i = new Instancia { Anio = 1005 };
    Si(Reglas.Motivo(c, i, F("a", rango: "E"), SinTope, _ => null) == null, "E = E");
    Si(Reglas.Motivo(c, i, F("a", rango: "D"), SinTope, _ => null) != null, "D != E");
    c.Requisitos[0].Op = ">=";
    Si(Reglas.Motivo(c, i, F("a", rango: "D"), SinTope, _ => null) == null, "D >= E");
    c.Requisitos[0].Rango = "C";
    Si(Reglas.Motivo(c, i, F("a", rango: "D"), SinTope, _ => null) != null, "D < C");
    Si(Reglas.Motivo(c, i, F("a", rango: "S"), SinTope, _ => null) == null, "S >= C");
});

Prueba("edad oficial y edad mayor a X años Y meses", () =>
{
    var c = new Competencia { Nombre = "R", Rango = "E", ExportadoDelAnio = false, Requisitos = [new Requisito { Tipo = "edadOficial" }] };
    var i = new Instancia { Anio = 1005 };
    Si(Reglas.Motivo(c, i, F("a", edad: 12), SinTope, _ => null) == null, "12 <= 12");
    Si(Reglas.Motivo(c, i, F("a", edad: 13), SinTope, _ => null) != null, "13 > 12");
    c.Requisitos = [new Requisito { Tipo = "edad", Op = ">", Meses = 1 * 12 + 6 }];
    Si(Reglas.Motivo(c, i, F("a", edad: 18), SinTope, _ => null) != null, "18 no es > 18");
    Si(Reglas.Motivo(c, i, F("a", edad: 19), SinTope, _ => null) == null, "19 > 18");
});

Prueba("stat más alto, diferencia entre dos stats y contra el resto", () =>
{
    var c = new Competencia { Nombre = "R", ExportadoDelAnio = false, Requisitos = [new Requisito { Tipo = "statMasAlto", Stat = "velocidad" }] };
    var i = new Instancia { Anio = 1005 };
    Si(Reglas.Motivo(c, i, F("a", velocidad: 300), SinTope, _ => null) == null, "velocidad la más alta");
    Si(Reglas.Motivo(c, i, F("a", poder: 300, velocidad: 200), SinTope, _ => null) != null, "poder más alto");
    c.Requisitos = [new Requisito { Tipo = "difStats", Stat = "poder", Stat2 = "inteligencia", Op = "<", Numero = 50 }];
    Si(Reglas.Motivo(c, i, F("a", poder: 140, inteligencia: 100), SinTope, _ => null) == null, "40 < 50");
    Si(Reglas.Motivo(c, i, F("a", poder: 100, inteligencia: 160), SinTope, _ => null) != null, "60 no < 50 (en valor absoluto)");
    c.Requisitos = [new Requisito { Tipo = "difStatResto", Stat = "velocidad", Op = ">", Numero = 50 }];
    Si(Reglas.Motivo(c, i, F("a", velocidad: 200), SinTope, _ => null) == null, "100 > 50 con todos");
    var m = Reglas.Motivo(c, i, F("a", velocidad: 200, defensa: 160), SinTope, _ => null);
    Si(m != null && m.Contains("Defensa"), "con defensa 160 la diferencia es 40: " + m);
});

Prueba("exportado del año y año desde el origen", () =>
{
    Igual(1005, Reglas.AnioDeOrigen("exportado 1005-03-2 de Gareth (congelador 3)"));
    Igual(null, Reglas.AnioDeOrigen("exportado (congelador 3)"));
    var c = new Competencia { Nombre = "R" };
    var i = new Instancia { Anio = 1010 };
    Si(Reglas.Motivo(c, i, F("a", anio: 1010), SinTope, _ => null) == null, "mismo año");
    Si(Reglas.Motivo(c, i, F("a", anio: 1005), SinTope, _ => null) != null, "otro año");
    Si(Reglas.Motivo(c, i, F("a", anio: null), SinTope, _ => null) != null, "sin año");
    c.ExportadoDelAnio = false;
    Si(Reglas.Motivo(c, i, F("a", anio: null), SinTope, _ => null) == null, "requisito apagado");
});

Prueba("descalificados con motivo, no cuentan para el máximo, sin repetidos", () =>
{
    var c = new Competencia { Nombre = "R", Requisitos = [new Requisito { Tipo = "rango", Op = "=", Rango = "E" }] };
    var i = new Instancia { Anio = 1005 };
    var fichas = new Dictionary<string, Ficha>();
    for (var k = 0; k < 22; k++) { var f = F($"x{k}"); fichas[f.Id] = f; Reglas.Inscribir(c, i, f, SinTope, id => fichas.GetValueOrDefault(id)); }
    var malo = F("malo", rango: "D");
    fichas["malo"] = malo;
    var (ok, aviso) = Reglas.Inscribir(c, i, malo, SinTope, id => fichas.GetValueOrDefault(id));
    Igual(20, i.Participantes.Count, "participantes");
    Igual(1, i.Descalificados.Count, "descalificados");
    Si(!ok && i.Descalificados[0].Motivo!.Contains("rango"), aviso);
    var (ok2, _) = Reglas.Inscribir(c, i, F("x0"), SinTope, id => fichas.GetValueOrDefault(id));
    Si(!ok2, "repetido");
});

Prueba("no campeón anterior (mismo monstruo con otro id de bóveda)", () =>
{
    var c = new Competencia { Nombre = "R", ExportadoDelAnio = false, Requisitos = [new Requisito { Tipo = "noCampeon" }] };
    c.Campeones.Add(new Campeon { Anio = 1005, Boveda = "Angie_Pixie-Gali", Nombre = "Angie" });
    var fichas = new Dictionary<string, Ficha> { ["Angie_Pixie-Gali"] = F("Angie_Pixie-Gali", nombre: "Angie") };
    var i = new Instancia { Anio = 1010 };
    Si(Reglas.Motivo(c, i, F("Angie_Pixie-Gali 2", nombre: "Angie"), SinTope, id => fichas.GetValueOrDefault(id)) != null, "mismo monstruo, otro id");
    Si(Reglas.Motivo(c, i, F("Bob", nombre: "Bob"), SinTope, id => fichas.GetValueOrDefault(id)) == null, "otro monstruo");
});

// ---------- Formatos ----------

Prueba("formatos armados son válidos", () =>
{
    foreach (var (nombre, etapas) in Formatos.Lista) Igual(null, Motor.ValidarFormato(etapas()), nombre);
    Si(Motor.ValidarFormato([new Etapa { Tipo = "eliminatoria" }, new Etapa { Tipo = "liga" }]) != null, "eliminatoria primero");
});

Prueba("cuadro con vacíos: nunca dos vacíos juntos", () =>
{
    for (var n = 2; n <= 20; n++)
    {
        var cuadro = Motor.Cuadro(Enumerable.Range(1, n).Select(k => $"p{k}").ToList());
        Si((cuadro.Count & (cuadro.Count - 1)) == 0 && cuadro.Count >= n, $"tamaño {cuadro.Count} para {n}");
        for (var k = 0; k < cuadro.Count; k += 2) Si(cuadro[k] != null || cuadro[k + 1] != null, $"dos vacíos con {n}");
        Igual(n, cuadro.Count(x => x != null), "todos adentro");
    }

    var c8 = Motor.Cuadro(Enumerable.Range(1, 8).Select(k => $"p{k}").ToList());
    Igual("p1,p8,p4,p5,p2,p7,p3,p6", string.Join(",", c8), "cabezas de serie");
});

Prueba("liga: todos contra todos una vez, campeón el de más puntos", () =>
{
    for (var n = 2; n <= 9; n++)
    {
        var (c, i, fichas) = Armar([new Etapa { Tipo = "liga" }], n);
        var rng = new Random(n);
        Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)), "iniciar");
        var combates = i.Etapas[0].Rondas.SelectMany(r => r).ToList();
        Igual(n * (n - 1) / 2, combates.Count, $"combates con {n}");
        Igual(combates.Count, combates.Select(x => string.Join("|", new[] { x.A, x.B }.Order())).Distinct().Count(), "sin repetir");
        foreach (var r in i.Etapas[0].Rondas)
            Igual(r.Count * 2, r.SelectMany(x => new[] { x.A, x.B }).Distinct().Count(), "nadie pelea dos veces en una jornada");
        JugarTodo(c, i, fichas, rng);
        Igual($"m{n:00}", i.Campeon, "campeón");
        Igual($"m{n - 1:00}", i.Subcampeon, "subcampeón");
        Igual(1, c.Campeones.Count, "campeones históricos");
    }
});

Prueba("liga ida y vuelta con empates: tabla", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "liga", Vueltas = 2 }], 4);
    var rng = new Random(1);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    Igual(12, i.Etapas[0].Rondas.Sum(r => r.Count), "12 combates");
    JugarTodo(c, i, fichas, rng, empates: true);
    var t = Motor.Tabla(c.Etapas[0], i.Etapas[0], 0);
    Igual(6, t[0].Jugados, "jugados");
    Igual(t.Sum(f => f.Ganados), t.Sum(f => f.Perdidos), "ganados = perdidos");
    Igual(t[0].Id, i.Campeon, "campeón primero de la tabla");
});

Prueba("puntos por KO: 4 victoria KO, 3 victoria, 2 empate, 1 derrota, 0 derrota KO", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "liga", PuntosVictoriaKo = 4, PuntosVictoria = 3, PuntosEmpate = 2, PuntosDerrota = 1, PuntosDerrotaKo = 0 }], 4);
    var rng = new Random(1);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    var ej = i.Etapas[0];
    var x0 = ej.Rondas[0][0]; var x1 = ej.Rondas[0][1];
    Igual(null, Motor.Resultado(c, i, 0, 0, 0, "a", true, 40, 0, rng, id => fichas.GetValueOrDefault(id)));
    Igual(null, Motor.Resultado(c, i, 0, 0, 1, "empate", false, 30, 30, rng, id => fichas.GetValueOrDefault(id)));
    var t = Motor.Tabla(c.Etapas[0], ej, 0).ToDictionary(f => f.Id, f => f.Puntos);
    Igual(4, t[x0.A!], "victoria por KO"); Igual(0, t[x0.B!], "derrota por KO");
    var filas = Motor.Tabla(c.Etapas[0], ej, 0).ToDictionary(f => f.Id);
    Igual(1, filas[x0.A!].Kos, "KO dados"); Igual(1, filas[x0.B!].KosRecibidos, "KO recibidos"); Igual(0, filas[x0.A!].KosRecibidos, "sin KO recibidos");
    Igual(2, t[x1.A!], "empate"); Igual(2, t[x1.B!], "empate");
    var x2 = ej.Rondas[1][0];
    Igual(null, Motor.Resultado(c, i, 0, 1, 0, "b", false, 20, 50, rng, id => fichas.GetValueOrDefault(id)));
    t = Motor.Tabla(c.Etapas[0], ej, 0).ToDictionary(f => f.Id, f => f.Puntos);
    Igual(1, t[x2.A!] - (x2.A == x0.A ? 4 : x2.A == x0.B ? 0 : 2), "derrota sin KO");
    Igual(3, t[x2.B!] - (x2.B == x0.A ? 4 : x2.B == x0.B ? 0 : 2), "victoria sin KO");
});

Prueba("eliminatoria con vacíos: gana el más fuerte", () =>
{
    for (var n = 2; n <= 20; n++)
    {
        var (c, i, fichas) = Armar([new Etapa { Tipo = "eliminatoria" }], n);
        var rng = new Random(n);
        Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)), "iniciar");
        JugarTodo(c, i, fichas, rng);
        Igual($"m{n:00}", i.Campeon, $"campeón con {n}");
        Si(i.Subcampeon != null && i.Subcampeon != i.Campeon, "subcampeón");
        Igual(n - 1, i.Etapas[0].Rondas.SelectMany(r => r).Count(x => !x.Vacio), "combates = n - 1");
    }
});

Prueba("eliminatoria: no hay empates y no se cambia un ganador que ya pasó", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "eliminatoria" }], 4);
    var rng = new Random(3);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    Si(Motor.Resultado(c, i, 0, 0, 0, "empate", false, 50, 50, rng, id => fichas.GetValueOrDefault(id)) != null, "empate");
    Igual(null, Motor.Resultado(c, i, 0, 0, 0, "a", true, 30, 0, rng, id => fichas.GetValueOrDefault(id)));
    Igual(null, Motor.Resultado(c, i, 0, 0, 1, "a", false, 30, 10, rng, id => fichas.GetValueOrDefault(id)));
    Igual(2, i.Etapas[0].Rondas.Count, "se armó la final");
    Si(Motor.Resultado(c, i, 0, 0, 0, "b", true, 0, 30, rng, id => fichas.GetValueOrDefault(id)) != null, "cambiar ganador con la final armada");
    Igual(null, Motor.Resultado(c, i, 0, 0, 0, "a", false, 45, 5, rng, id => fichas.GetValueOrDefault(id)));
    Si(Motor.Resultado(c, i, 0, 0, 0, "a", true, 45, 5, rng, id => fichas.GetValueOrDefault(id)) != null, "KO con el perdedor vivo");
});

Prueba("resultado por vida: gana el de más vida, KO si el perdedor queda en 0, igual es empate", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "liga" }], 4);
    var rng = new Random(2);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    var r0 = i.Etapas[0].Rondas[0];
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 0, 0, 35, rng, id => fichas.GetValueOrDefault(id)));
    Igual("b", r0[0].Ganador); Igual(true, r0[0].Ko, "KO con 0");
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 1, 20, 20, rng, id => fichas.GetValueOrDefault(id)));
    Igual("empate", r0[1].Ganador); Igual(false, r0[1].Ko);
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 0, 60, 10, rng, id => fichas.GetValueOrDefault(id)));
    Igual("a", r0[0].Ganador); Igual(false, r0[0].Ko, "sin KO si el perdedor sigue vivo");
    var (c2, i2, f2) = Armar([new Etapa { Tipo = "eliminatoria" }], 4);
    Motor.Iniciar(c2, i2, rng, id => f2.GetValueOrDefault(id));
    Si(Motor.ResultadoPorVida(c2, i2, 0, 0, 0, 50, 50, rng, id => f2.GetValueOrDefault(id)) != null, "empate en eliminatoria");
    Igual(null, i2.Etapas[0].Rondas[0][0].Ganador, "no se cargó");
});

Prueba("excepción: un descalificado pasa a participante con el motivo, y la revalidación la respeta", () =>
{
    var c = new Competencia { Nombre = "X", ExportadoDelAnio = false, MaxParticipantes = 2, Requisitos = [new Requisito { Tipo = "rango", Op = "=", Rango = "E" }] };
    var inst = new Instancia { Anio = 1005 };
    var fichas = new Dictionary<string, Ficha> { ["a"] = F("a", rango: "E"), ["b"] = F("b", rango: "D"), ["c"] = F("c", rango: "D") };
    foreach (var f in fichas.Values) Reglas.Inscribir(c, inst, f, SinTope, id => fichas.GetValueOrDefault(id));
    Igual(1, inst.Participantes.Count, "participantes");
    Igual(2, inst.Descalificados.Count, "descalificados");
    var b = inst.Descalificados.First(p => p.Boveda == "b");
    Igual(false, Reglas.OtorgarExcepcion(c, inst, b, "  ").Ok, "sin motivo no");
    Igual(true, Reglas.OtorgarExcepcion(c, inst, b, "campeón de la temporada pasada").Ok, "con motivo sí");
    Igual("campeón de la temporada pasada", b.Excepcion);
    Si(b.Motivo != null, "sigue diciendo qué no cumple");
    Igual(2, inst.Participantes.Count, "entra");
    var cc = inst.Descalificados.First(p => p.Boveda == "c");
    Igual(false, Reglas.OtorgarExcepcion(c, inst, cc, "otro").Ok, "respeta el cupo");
    Reglas.Revalidar(c, inst, SinTope, id => fichas.GetValueOrDefault(id));
    Si(inst.Participantes.Any(p => p.Boveda == "b" && p.Excepcion != null), "la revalidación mantiene la excepción");
    Igual(1, inst.Descalificados.Count, "c sigue descalificado");
    c.Instancias.Add(inst);
    var json = System.Text.Json.JsonSerializer.Serialize(c, Competencia.Json);
    Si(json.Contains("\"excepcion\": \"campeón de la temporada pasada\""), "se guarda en el JSON");
});

Prueba("preliminares: los primeros por el criterio entran directo y la última plaza se juega todos contra todos", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "preliminar", Cuadro = 16, PlazasPreliminar = 1, Orden = new Orden { Tipo = "criterio", Criterio = "poder" } }, new Etapa { Tipo = "eliminatoria" }], 20);
    var rng = new Random(5);
    Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
    var pre = i.Etapas[0];
    Igual(15, pre.Directos!.Count, "directos");
    Si(pre.Directos.All(d => int.Parse(d[1..]) > 5), "entran directo los de más poder");
    Igual(5, pre.Grupos[0].Count, "juegan los preliminares");
    Igual(10, pre.Rondas.Sum(r => r.Count), "todos contra todos entre 5");
    JugarTodo(c, i, fichas, rng);
    Igual(16, i.Etapas[0].Clasificados!.Count, "16 a la etapa siguiente");
    Si(i.Etapas[0].Clasificados!.Contains("m05"), "el primero de los preliminares pasa");
    Igual(16, i.Etapas[1].Grupos[0].Count, "cuadro de 16 sin vacíos");
    Igual("m20", i.Campeon, "campeón");
});

Prueba("preliminares: 4 plazas, 2 en juego, seguidas de una liga", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "preliminar", Cuadro = 4, PlazasPreliminar = 2, Orden = new Orden { Tipo = "criterio", Criterio = "poder" } }, new Etapa { Tipo = "liga" }], 7);
    var rng = new Random(2);
    Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
    Igual("m07,m06", string.Join(",", i.Etapas[0].Directos!), "directos");
    Igual(5, i.Etapas[0].Grupos[0].Count, "juegan 5");
    JugarTodo(c, i, fichas, rng);
    Igual("m07,m06,m05,m04", string.Join(",", i.Etapas[0].Clasificados!), "clasificados");
    Igual(4, i.Etapas[1].Grupos[0].Count, "liga de 4");
});

Prueba("preliminares: empate en el corte manda a los empatados a los preliminares", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "preliminar", Cuadro = 4, PlazasPreliminar = 1, Orden = new Orden { Tipo = "criterio", Criterio = "total" } }, new Etapa { Tipo = "eliminatoria" }], 6);
    // Por total: m06 > m05 > (m04 = m03 = m02 por vida) > m01. El 3.º (último directo) empata con el 4.º (primero a preliminares).
    fichas["m04"] = fichas["m04"] with { Stats = new Dictionary<string, int>(fichas["m04"].Stats) { ["vida"] = 80 } };
    fichas["m03"] = fichas["m03"] with { Stats = new Dictionary<string, int>(fichas["m03"].Stats) { ["vida"] = 90 } };
    Igual(fichas["m04"].Total, fichas["m03"].Total, "empatan m04 y m03");
    Igual(fichas["m03"].Total, fichas["m02"].Total, "empatan m03 y m02");
    var rng = new Random(9);
    Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
    Igual("m06,m05", string.Join(",", i.Etapas[0].Directos!), "solo los de arriba del empate entran directo");
    Igual(4, i.Etapas[0].Grupos[0].Count, "m04, m03, m02 y m01 juegan");
    JugarTodo(c, i, fichas, rng);
    Igual(4, i.Etapas[0].Clasificados!.Count, "dos plazas se definen en preliminares");
    Igual("m04,m03", string.Join(",", i.Etapas[0].Clasificados!.Skip(2)), "los dos primeros de los preliminares");
});

Prueba("orden por diferencia entre dos stats y por diferencia con el más alto de los demás", () =>
{
    var fichas = new Dictionary<string, Ficha>
    {
        ["a"] = F("a", poder: 300, inteligencia: 100, velocidad: 200),           // poder−int 200; vel − máx otros (poder 300) = −100
        ["b"] = F("b", poder: 250, inteligencia: 200, velocidad: 400),           // 50; 400 − 250 = 150
        ["c"] = F("c", poder: 150, inteligencia: 50, velocidad: 180, vida: 170), // 100; 180 − 170 = 10
    };
    var ids = fichas.Keys.ToList();
    var inst = new Instancia();
    var dif = new Orden { Tipo = "criterio", Criterio = "difStats", Stat = "poder", Stat2 = "inteligencia" };
    Igual("a,c,b", string.Join(",", Motor.Ordenar(dif, ids, inst, new Random(1), id => fichas.GetValueOrDefault(id))), "poder − inteligencia");
    var alReves = new Orden { Tipo = "criterio", Criterio = "difStats", Stat = "inteligencia", Stat2 = "poder" };
    Igual("a,c,b", string.Join(",", Motor.Ordenar(alReves, ids, inst, new Random(1), id => fichas.GetValueOrDefault(id))), "inteligencia − poder da lo mismo");
    fichas["d"] = F("d", poder: 100, inteligencia: 400); // |100 − 400| = 300: la diferencia más grande aunque la resta dé negativa
    Igual("d,a,c,b", string.Join(",", Motor.Ordenar(alReves, [.. fichas.Keys], inst, new Random(1), id => fichas.GetValueOrDefault(id))), "valor absoluto");
    var resto = new Orden { Tipo = "criterio", Criterio = "difStatResto", Stat = "velocidad" };
    Igual("b,c,a", string.Join(",", Motor.Ordenar(resto, ids, inst, new Random(1), id => fichas.GetValueOrDefault(id))), "velocidad − el más alto de los demás");
    resto.Descendente = false;
    Igual("a,c,b", string.Join(",", Motor.Ordenar(resto, ids, inst, new Random(1), id => fichas.GetValueOrDefault(id))), "de menor a mayor");
    Si(new Orden { Tipo = "criterio", Criterio = "difStats", Stat = "poder", Stat2 = "poder" }.Incompleto() != null, "dos stats iguales");
    Si(new Orden { Tipo = "criterio", Criterio = "difStatResto" }.Incompleto() != null, "sin stat");
    Si(Motor.ValidarFormato([new Etapa { Tipo = "liga", Orden = new Orden { Tipo = "criterio", Criterio = "difStats", Stat = "poder" } }]) != null, "formato con criterio incompleto");
});

Prueba("preliminares con pocos: nadie juega preliminar", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "preliminar", Cuadro = 16 }, new Etapa { Tipo = "eliminatoria" }], 10);
    var rng = new Random(5);
    Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
    Igual(2, i.Etapas.Count, "pasa directo al cuadro");
    Igual(16, i.Etapas[1].Grupos[0].Count, "cuadro de 16 con vacíos");
    JugarTodo(c, i, fichas, rng);
});

Prueba("suizo: sin repetir rivales, descansos repartidos", () =>
{
    foreach (var n in new[] { 4, 7, 8, 11, 16 })
    {
        var (c, i, fichas) = Armar([new Etapa { Tipo = "suizo" }], n);
        var rng = new Random(n);
        Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
        JugarTodo(c, i, fichas, rng, empates: true);
        var ej = i.Etapas[0];
        Igual(Motor.RondasSuizo(c.Etapas[0], n), ej.Rondas.Count, "rondas");
        var pares = ej.Rondas.SelectMany(r => r).Where(x => !x.Vacio).Select(x => string.Join("|", new[] { x.A, x.B }.Order())).ToList();
        Igual(pares.Count, pares.Distinct().Count(), $"sin repetir con {n}");
        var descansos = ej.Rondas.SelectMany(r => r).Where(x => x.Vacio).Select(x => x.IdGanador).ToList();
        Igual(descansos.Count, descansos.Distinct().Count(), "nadie descansa dos veces");
        Si(i.Campeon != null, "campeón");
    }
});

Prueba("2 grupos y final: un monstruo de cada entrenador por bombo", () =>
{
    var (c, i, fichas) = Armar(Formatos.Lista[4].Etapas(), 8, entrenadores: 4);
    var rng = new Random(7);
    Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
    var grupos = i.Etapas[0].Grupos;
    Igual(2, grupos.Count, "2 grupos");
    foreach (var g in grupos) Igual(4, g.Select(id => fichas[id!].Entrenador).Distinct().Count(), "cada entrenador una vez por grupo");
    JugarTodo(c, i, fichas, rng);
    Igual(2, i.Etapas[1].Grupos[0].Count, "final entre los dos campeones");
    Igual(1, i.Etapas[1].Rondas.Sum(r => r.Count), "un combate");
    Igual("m08", i.Campeon, "campeón");
});

Prueba("grupos por entrenador: nunca dos del mismo entrenador en un grupo (muchos sorteos)", () =>
{
    foreach (var (n, ent, g) in new[] { (10, 5, 2), (9, 3, 3), (12, 4, 3), (20, 10, 2), (7, 4, 2) })
        for (var semilla = 1; semilla <= 300; semilla++)
        {
            var etapas = Formatos.Lista[4].Etapas();
            etapas[0].Grupos = g;
            var (c, i, fichas) = Armar(etapas, n, entrenadores: ent);
            Igual(null, Motor.Iniciar(c, i, new Random(semilla), id => fichas.GetValueOrDefault(id)));
            var grupos = i.Etapas[0].Grupos;
            Si(grupos.Max(x => x.Count) - grupos.Min(x => x.Count) <= 1, $"grupos parejos ({n}, semilla {semilla})");
            foreach (var x in grupos)
                Igual(x.Count, x.Select(id => fichas[id!].Entrenador).Distinct().Count(), $"sin repetir entrenador ({n} en {g}, semilla {semilla})");
        }
});

Prueba("eliminatoria por entrenador: en la primera ronda no se cruzan dos del mismo", () =>
{
    for (var semilla = 0; semilla < 30; semilla++)
    {
        var (c, i, fichas) = Armar([new Etapa { Tipo = "eliminatoria", Orden = new Orden { Tipo = "entrenador" } }], 12, entrenadores: 3);
        var rng = new Random(semilla);
        Igual(null, Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id)));
        foreach (var x in i.Etapas[0].Rondas[0].Where(x => !x.Vacio))
            Si(fichas[x.A!].Entrenador != fichas[x.B!].Entrenador, $"{x.A} contra {x.B} (semilla {semilla})");
    }
});

Prueba("cerrar etapa: es una acción; antes se corrige todo, después no se edita", () =>
{
    var (c, i, fichas) = Armar(Formatos.Lista[4].Etapas(), 6);
    var rng = new Random(9);
    Ficha? De(string id) => fichas.GetValueOrDefault(id);
    Motor.Iniciar(c, i, rng, De);
    var ej = i.Etapas[0];
    Si(Motor.CerrarEtapa(c, i, rng, De) != null, "no cierra con combates sin jugar");
    for (var r = 0; r < ej.Rondas.Count; r++)
        for (var k = 0; k < ej.Rondas[r].Count; k++)
            if (!ej.Rondas[r][k].Vacio) Igual(null, Motor.ResultadoPorVida(c, i, 0, r, k, 50, 0, rng, De));
    Igual(1, i.Etapas.Count, "completa pero no pasa sola a la etapa siguiente");
    Si(Motor.EtapaCompleta(c.Etapas[0], ej), "completa");
    Igual(null, Motor.Resultado(c, i, 0, 0, 0, null, false, null, null, rng, De), "borrar con la etapa abierta");
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 0, 0, 30, rng, De), "corregir con la etapa abierta");
    Igual(null, Motor.CerrarEtapa(c, i, rng, De));
    Igual(2, i.Etapas.Count, "se sorteó la final");
    Si(Motor.ResultadoPorVida(c, i, 0, 0, 0, 30, 0, rng, De) != null, "cerrada: no se edita");
    Si(Motor.Resultado(c, i, 0, 0, 0, null, false, null, null, rng, De) != null, "cerrada: no se borra");
});

Prueba("eliminatoria: corregir una ronda ya usada descarta las siguientes (con permiso)", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "eliminatoria" }], 4);
    var rng = new Random(3);
    Ficha? De(string id) => fichas.GetValueOrDefault(id);
    Motor.Iniciar(c, i, rng, De);
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 0, 30, 0, rng, De));
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 1, 30, 10, rng, De));
    Igual(2, i.Etapas[0].Rondas.Count, "final armada");
    Si(Motor.QueSeDescarta(c, i, 0, 0, 0, "b", true, 0, 30) != null, "avisa qué descarta");
    Si(Motor.ResultadoPorVida(c, i, 0, 0, 0, 0, 30, rng, De) != null, "sin permiso no");
    Igual(null, Motor.QueSeDescarta(c, i, 0, 0, 0, "a", false, 45, 5), "mismo ganador: no descarta");
    Igual(null, Motor.ResultadoPorVida(c, i, 0, 0, 0, 0, 30, rng, De, deshacer: true));
    Igual(2, i.Etapas[0].Rondas.Count, "final rearmada");
    Igual(i.Etapas[0].Rondas[0][0].B, i.Etapas[0].Rondas[1][0].A, "con el nuevo ganador");
});

Prueba("guardar y leer el JSON", () =>
{
    var (c, i, fichas) = Armar(Formatos.Lista[2].Etapas(), 18);
    c.Requisitos.Add(new Requisito { Tipo = "stat", Stat = "total", Op = ">=", Numero = 500 });
    var rng = new Random(11);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    var archivo = Path.Combine(Path.GetTempPath(), $"comp-{Guid.NewGuid():N}.json");
    c.Guardar(archivo);
    var leida = Competencia.Leer(archivo);
    File.Delete(archivo);
    Igual(JsonSerializer.Serialize(c, Competencia.Json), JsonSerializer.Serialize(leida, Competencia.Json), "ida y vuelta");
    JugarTodo(leida, leida.Instancias[0], fichas, rng);
});

Prueba("reiniciar vuelve a la inscripción y borra el campeón", () =>
{
    var (c, i, fichas) = Armar([new Etapa { Tipo = "eliminatoria" }], 5);
    var rng = new Random(2);
    Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
    JugarTodo(c, i, fichas, rng);
    Motor.Reiniciar(c, i);
    Igual("inscripcion", i.Estado);
    Igual(0, c.Campeones.Count, "campeones");
    Igual(5, i.Participantes.Count, "participantes intactos");
});

// "dotnet run -- muestra <carpeta>": escribe competencias de ejemplo (para ver la Kokedex sin armar una liga).
if (args.Length == 2 && args[0] == "muestra")
{
    var nombres = new[] { "Angie", "Bob", "Capella", "Daphiel", "Epsilon", "Fiona", "Gabito", "Hopi", "Iris", "Jade", "Kiko", "Luna", "Moro", "Nube", "Oso", "Pipo", "Quena", "Rulo" };
    var ent = new[] { "Gareth", "Tomas", "Mercedes", "Lucho" };
    (Competencia, Dictionary<string, Ficha>) Muestra(string nombre, string? rango, List<Etapa> etapas, int anio, int n, int jugar, int semilla, string fecha)
    {
        var (c, i, fichas) = Armar(etapas, 0);
        c.Nombre = nombre; c.Rango = rango; i.Anio = anio; i.FechaReal = fecha;
        c.Requisitos.Add(new Requisito { Tipo = "rango", Op = "=", Rango = rango ?? "E" });
        c.Requisitos.Add(new Requisito { Tipo = "edadOficial" });
        for (var k = 0; k < n; k++)
        {
            var f = F($"{nombres[k]}_Pixie-Gali", ent[k % ent.Length], anio: anio, poder: 100 + (k * 37) % 200, nombre: nombres[k]);
            fichas[f.Id] = f;
            Reglas.Inscribir(c, i, f, SinTope, id => fichas.GetValueOrDefault(id));
        }

        var malo = F("Zorro_Hare-Hare", "Lucho", anio: anio - 5, nombre: "Zorro");
        Reglas.Inscribir(c, i, malo, SinTope, id => fichas.GetValueOrDefault(id));
        var rng = new Random(semilla);
        Motor.Iniciar(c, i, rng, id => fichas.GetValueOrDefault(id));
        for (var paso = 0; paso < jugar && i.Estado == "enCurso"; paso++)
        {
            var e = i.Etapas.Count - 1;
            var ej = i.Etapas[e];
            var hecho = false;
            for (var r = 0; r < ej.Rondas.Count && !hecho; r++)
            for (var k = 0; k < ej.Rondas[r].Count && !hecho; k++)
            {
                var x = ej.Rondas[r][k];
                if (x.Jugado) continue;
                var ganaA = fichas[x.A!].Stats["poder"] >= fichas[x.B!].Stats["poder"];
                var ko = (r + k) % 2 == 0;
                Motor.Resultado(c, i, e, r, k, ganaA ? "a" : "b", ko, ganaA ? 55 : (ko ? 0 : 20), ganaA ? (ko ? 0 : 15) : 70, rng, id => fichas.GetValueOrDefault(id));
                hecho = true;
            }
            if (!hecho) Motor.CerrarEtapa(c, i, rng, id => fichas.GetValueOrDefault(id));
        }

        return (c, fichas);
    }

    Directory.CreateDirectory(args[1]);
    var (a, _) = Muestra("Torneo Oficial Rank E", "E", Formatos.Lista[2].Etapas(), 1005, 18, 999, 1, "2026-11-01");
    var (b, fb) = Muestra("Torneo Oficial Rank E", "E", Formatos.Lista[2].Etapas(), 1010, 12, 7, 2, "2026-12-06");
    a.Instancias.AddRange(b.Instancias);
    a.Campeones.AddRange(b.Campeones);
    a.Guardar(Path.Combine(args[1], "Torneo Oficial Rank E.json"));
    Muestra("Copa de Grupos D", "D", Formatos.Lista[4].Etapas(), 1007, 8, 999, 3, "2026-11-15").Item1.Guardar(Path.Combine(args[1], "Copa de Grupos D.json"));
    Muestra("Liga Suiza", null, Formatos.Lista[3].Etapas(), 1008, 9, 9, 4, "").Item1.Guardar(Path.Combine(args[1], "Liga Suiza.json"));
    Console.WriteLine("muestra escrita en " + args[1]);
    return 0;
}

Console.WriteLine($"\n{total - fallas} de {total} pruebas bien.");
return fallas == 0 ? 0 : 1;
