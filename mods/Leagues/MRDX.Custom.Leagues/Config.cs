using System.ComponentModel;
using MRDX.Custom.Leagues.Template.Configuration;

namespace MRDX.Custom.Leagues.Configuration;

public class Config : Configurable<Config>
{
    [Category("1. Ligas")]
    [DisplayName("Sortear rivales")]
    [Description("Cada semana, los rivales de los torneos de liga (E a S) salen sorteados de la lista de cada liga.\n" +
                 "Desactivado: los torneos tienen los rivales originales.")]
    [DefaultValue(true)]
    public bool Enabled { get; set; } = true;

    [Category("1. Ligas")]
    [DisplayName("Semilla")]
    [Description("Con la misma semilla y la misma lista, todos ven los mismos rivales en la misma semana del juego.")]
    [DefaultValue(20261120)]
    public int Seed { get; set; } = 20261120;

    [Category("1. Ligas")]
    [DisplayName("Permitir especies de More Monsters")]
    [Description("Los monstruos de la lista con especies de More Monsters pueden salir como rivales\n" +
                 "(More Monsters se encarga de su modelo en la batalla). Desactivado: se saltean.")]
    [DefaultValue(true)]
    public bool IncludeMoreMonsters { get; set; } = true;

    [Category("2. Exportar")]
    [DisplayName("Exportar al guardar")]
    [Description("Al empezar cada año (primer guardado de enero, junto con la copia anual), tu monstruo y los del\n" +
                 "congelador se exportan a la carpeta \"Exportados\" (en la configuración de este mod): un archivo\n" +
                 "\"fecha Entrenador.json\" con todos sus datos, listo para compartirlo.")]
    [DefaultValue(true)]
    public bool ExportOnSave { get; set; } = true;

    [Category("3. Límites de edad")]
    [DisplayName("Límites de edad por especie")]
    [Description("Cada rango tiene una edad máxima para competir, ajustada a cuánto vive cada especie.\n" +
                 "Este mod no los aplica en el juego: los usan la Kokedex (topes de cada especie) y el Editor Kokemon\n" +
                 "(marca a los participantes de una competencia que se pasan).")]
    [DefaultValue(true)]
    public bool AgeLimitsEnabled { get; set; } = true;

    [Category("3. Límites de edad")]
    [DisplayName("Tope por sub-raza")]
    [Description("Activado: el tope sale de la vida de cada combinación de raza y sub-raza.\n" +
                 "Desactivado: de la vida típica de la especie (la mediana de sus sub-razas).")]
    [DefaultValue(false)]
    public bool AgeLimitBySubBreed { get; set; } = false;

    [Category("3. Límites de edad")]
    [DisplayName("Vida de referencia (semanas)")]
    [Description("Una especie que vive esto usa los topes tal cual; las demás los estiran o acortan en proporción.")]
    [DefaultValue(350)]
    public int AgeReferenceLifespan { get; set; } = 350;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en E (meses)")]
    [Description("Tope del rango E para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(12)]
    public int AgeLimitE { get; set; } = 12;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en D (meses)")]
    [Description("Tope del rango D para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(18)]
    public int AgeLimitD { get; set; } = 18;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en C (meses)")]
    [Description("Tope del rango C para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(27)]
    public int AgeLimitC { get; set; } = 27;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en B (meses)")]
    [Description("Tope del rango B para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(36)]
    public int AgeLimitB { get; set; } = 36;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en A (meses)")]
    [Description("Tope del rango A para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(48)]
    public int AgeLimitA { get; set; } = 48;

    [Category("3. Límites de edad")]
    [DisplayName("Edad máxima en S (meses)")]
    [Description("Tope del rango S para una especie de vida típica, en meses (0 = sin límite).")]
    [DefaultValue(0)]
    public int AgeLimitS { get; set; } = 0;

    [Category("3. Límites de edad")]
    [DisplayName("Ajuste por life type")]
    [Description("Precocious resta y LateBloom suma al modificador: 0,10 en E y D, 0,05 en C y B, nada en A y S.")]
    [DefaultValue(false)]
    public bool AgeLifeTypeAdjust { get; set; } = false;

    [Category("4. Avanzado")]
    [DisplayName("Registro detallado")]
    [DefaultValue(true)]
    public bool VerboseLog { get; set; } = true;
}

public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
