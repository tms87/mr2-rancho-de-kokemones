using System.ComponentModel;
using MRDX.Custom.BloquearTecnicas.Template.Configuration;

namespace MRDX.Custom.BloquearTecnicas.Configuration;

public class Config : Configurable<Config>
{
    [Category("Prueba (desarrollo)")]
    [DisplayName("Buscar la copia de combate")]
    [Description("Al empezar cada batalla busca en memoria dónde copia el juego al monstruo del jugador para pelear\n" +
                 "y lo anota en el registro. Solo para desarrollo.")]
    [DefaultValue(true)]
    public bool Buscar { get; set; } = true;

    [Category("Prueba (desarrollo)")]
    [DisplayName("Dejar una sola técnica")]
    [Description("Si encuentra la copia de combate, deja al monstruo del jugador con una sola técnica (la primera que sabe)\n" +
                 "solo durante la batalla. El monstruo guardado no cambia. Solo para desarrollo.")]
    [DefaultValue(true)]
    public bool UnaSolaTecnica { get; set; } = true;

    [Category("Prueba (desarrollo)")]
    [DisplayName("Vigilar lecturas")]
    [Description("Usa los registros de depuración de la CPU para anotar qué instrucciones del juego leen las técnicas\n" +
                 "del monstruo. No usar junto con la Sonda (se pisan). Solo para desarrollo.\n" +
                 "OJO: cerró el juego al entrar a un torneo (10/12, error interno de .NET): el manejador es código C# y\n" +
                 "el runtime también lee esas técnicas. Dejar apagado hasta pasar el manejador a código nativo.")]
    [DefaultValue(false)]
    public bool Vigilar { get; set; }
}

public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
