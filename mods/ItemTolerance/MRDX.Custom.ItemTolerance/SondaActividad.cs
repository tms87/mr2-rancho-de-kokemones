using System.Drawing;
using System.Runtime.InteropServices;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Prueba (solo con PruebaConsumibles): para encontrar dónde guarda el juego la actividad elegida en la semana.
///     Copia la sección .data del exe al empezar la semana (después del objeto) y al cerrarla, y escribe los bytes que
///     cambiaron en sonda-actividad\semana-N-actividad.bin (registros de 6 bytes: desplazamiento uint32 desde .data,
///     antes, después). Comparando semanas con actividades conocidas sale la variable.
/// </summary>
public partial class Mod
{
    private const uint DataVa = 0x6DA000;
    private const int DataTam = 0x1B1CAD0;
    private byte[]? _fotoData;

    private void FotoDataInicio()
    {
        if (!_config.PruebaConsumibles) return;
        try
        {
            _fotoData ??= new byte[DataTam];
            Marshal.Copy(_base + (nint)(DataVa - StaticBase), _fotoData, 0, DataTam);
        }
        catch (Exception e)
        {
            _fotoData = null;
            Log($"Sonda de actividad: no se pudo copiar .data: {e.Message}", Color.Red);
        }
    }

    private void FotoDataCierre(string act)
    {
        if (!_config.PruebaConsumibles || _fotoData is not { } antes) return;
        try
        {
            var ahora = new byte[DataTam];
            Marshal.Copy(_base + (nint)(DataVa - StaticBase), ahora, 0, DataTam);
            var dir = Path.Combine(_modLoader.GetModConfigDirectory(_modConfig.ModId), "sonda-actividad");
            Directory.CreateDirectory(dir);
            var ruta = Path.Combine(dir, $"semana-{_week}-{act}-{DateTime.Now:HHmmss}.bin");
            var n = 0;
            using (var w = new BinaryWriter(File.Create(ruta)))
                for (var i = 0; i < DataTam; i++)
                    if (antes[i] != ahora[i])
                    {
                        w.Write((uint)i);
                        w.Write(antes[i]);
                        w.Write(ahora[i]);
                        n++;
                    }

            Log($"Sonda de actividad: {n} bytes cambiaron en la semana ({Path.GetFileName(ruta)}).", Color.LightBlue);
        }
        catch (Exception e)
        {
            Log($"Sonda de actividad: error al comparar: {e.Message}", Color.Red);
        }
    }
}
