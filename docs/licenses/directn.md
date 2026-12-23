# DirectN

- **Uso:** solo en `desktop/tools/camera-spike/` (estudio INI-03). **No** forma parte del producto ni de la solución.
- **Qué es:** definiciones de interfaces COM de Windows (Media Foundation) para .NET, de Simon Mourier.
- **Versión:** 1.18.0 (NuGet `DirectN`). **Licencia:** MIT (expresión SPDX en el `.nuspec`).
- **Origen:** <https://www.nuget.org/packages/DirectN/1.18.0>, repositorio <https://github.com/smourier/DirectN>.
- **Decidido por el usuario el 2026-12-12** (alternativa descartada: escribir ~600 líneas de interop a mano).
- Solo trae binarios `net46` (IL puro); se carga en .NET 8 con el aviso NU1701 desactivado a propósito.
- El código de la fuente de medios y de la herramienta es **propio**; no se copió código de los ejemplos VCamSample/VCamNetSample.
