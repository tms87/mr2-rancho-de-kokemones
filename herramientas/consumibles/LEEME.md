# Tabla de consumibles (herramienta de desarrollo)

- **Tabla editable en vivo:** https://claude.ai/artifact/GCKGsg3oGFTmuGADutuh5z (fijada en la barra lateral de claude.ai).
  Ahí se editan precio, efecto normal, "le gusta", "no le gusta" y notas de cada consumible. Los cambios se guardan solos.
- `tabla.html`: copia del código de la tabla. Abierta fuera de claude.ai no guarda cambios (no tiene la base de datos).
- `datos/items/<id>.json`: copia de lo cargado en la tabla. Se actualiza cada vez que se genera el código del mod.
- `generar.py datos tabla.html ../../mods/ItemTolerance/MRDX.Custom.ItemTolerance/Consumibles.Datos.cs`: genera los datos del mod y el bloque RANCHO de la Kokedex (precios, efectos, le gusta / no le gusta, razas, "si…", "durante…", regular).
