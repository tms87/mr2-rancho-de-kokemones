using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.Leagues;

/// <summary>
///     Técnicas de un rival en el archivo de torneos. Los JSON de los rivales guardan cada técnica por su posición en la
///     pantalla de batalla (0-5 cuerpo a cuerpo, 6-11 corta, 12-17 media, 18-23 larga), que es como las guarda el
///     monstruo en memoria y en la grabación. El archivo de torneos (taikai_en.flk) no: el bit N es la técnica número N
///     del archivo de ataques de la especie (mon\xx\xx_xx_wz.bin), el "Id" de MRDX Base, que en general no coincide con la
///     posición. Escribir las posiciones tal cual le daba al rival otras técnicas (parecían al azar).
///     Los 50 originales (origen "original") se sacaron del archivo de torneos, así que sus "tecnicas" ya son esos Id.
/// </summary>
public static class Tecnicas
{
    public const string Original = "original";

    /// <summary>¿Las técnicas del monstruo ya están como en el archivo de torneos (los originales)?</summary>
    public static bool YaSonDelArchivo(LeagueMonster m) =>
        string.Equals(m.Origin?.Trim(), Original, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Las técnicas de la especie (todas las de la misma raza principal tienen las mismas), según las cargó MRDX Base
    ///     desde los archivos del juego, o null si todavía no las cargó o no conoce la especie.
    /// </summary>
    public static IReadOnlyList<IMonsterTechnique>? DeLaEspecie(MonsterGenus main)
    {
        try
        {
            var lista = MonsterBreed.AllBreeds.Find(b => b.GenusMain == main && b.GenusSub == main && b.TechList.Count > 0)
                        ?? MonsterBreed.AllBreeds.Find(b => b.GenusMain == main && b.TechList.Count > 0);
            return lista?.TechList;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Bits de técnicas del archivo de torneos para unas posiciones. Las posiciones donde la especie no tiene técnica
    ///     van en <paramref name="sinTecnica" />.
    /// </summary>
    public static uint BitsDelArchivo(IEnumerable<int> posiciones, IReadOnlyList<IMonsterTechnique> deLaEspecie,
        List<int>? sinTecnica = null)
    {
        uint bits = 0;
        foreach (var p in posiciones)
        {
            if (p is < 0 or >= 24) continue;
            var t = deLaEspecie.FirstOrDefault(x => x.SlotPosition == p);
            if (t == null || t.Id >= 32)
            {
                sinTecnica?.Add(p);
                continue;
            }

            bits |= 1u << t.Id;
        }

        return bits;
    }

    /// <summary>Al revés: las posiciones de unos bits del archivo de torneos (para el registro).</summary>
    public static List<int> Posiciones(uint bits, IReadOnlyList<IMonsterTechnique> deLaEspecie) =>
        deLaEspecie.Where(t => t.Id < 32 && (bits & (1u << t.Id)) != 0).Select(t => (int)t.SlotPosition).Order().ToList();
}
