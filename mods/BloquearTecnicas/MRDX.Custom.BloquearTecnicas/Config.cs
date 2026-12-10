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
    [DisplayName("Vigilar escrituras")]
    [Description("Usa los registros de depuración de la CPU para anotar qué instrucciones del juego escriben la técnica\n" +
                 "elegida por distancia del luchador. No usar junto con la Sonda (se pisan). Solo para desarrollo.\n" +
                 "(El cierre al entrar a torneos del 10/12 era de ItemTolerance: pasaba también sin este mod.)")]
    [DefaultValue(false)]
    public bool Vigilar { get; set; }
}

public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
