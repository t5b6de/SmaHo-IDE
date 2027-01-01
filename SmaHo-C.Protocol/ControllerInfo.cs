namespace SmaHo_C_IDE.Protocol
{
    /// <summary>Versionen von Hardware und Firmware laut <c>INFO_RES</c>.</summary>
    public sealed record ControllerInfo(Version Hardware, Version Firmware);
}
