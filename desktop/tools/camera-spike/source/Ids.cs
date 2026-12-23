namespace PhoneBridge.CameraSpike;

/// <summary>Identificadores fijos de la prueba (la CLSID es solo de este estudio; no se usa en el producto).</summary>
public static class Ids
{
    public const string SourceClsid = "7d3a6c52-1f0e-4b7a-9d21-5b1e0c9a4f10";
    public const string SourceClsidBraces = "{" + SourceClsid + "}";
    public const string CameraName = "PhoneBridge Prueba";
    public const string InstallFolderName = "PhoneBridgeCameraSpike";

    /// <summary>Carpeta legible por Frame Server (cuenta de servicio): la carpeta del usuario no lo es.</summary>
    public static string InstallRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), InstallFolderName);
}
