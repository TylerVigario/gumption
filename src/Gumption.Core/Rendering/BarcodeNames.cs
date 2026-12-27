using Gumption.Configuration;

namespace Gumption.Rendering;

/// <summary>What people call each kind of barcode, on the Design screen and in what is said of one.</summary>
public static class BarcodeNames
{
    public static string Of(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Code39 => "Code 39",
        BarcodeSymbology.Code128 => "Code 128",
        BarcodeSymbology.UpcA => "UPC-A",
        BarcodeSymbology.Ean13 => "EAN-13",
        BarcodeSymbology.QrCode => "QR Code",
        BarcodeSymbology.DataMatrix => "Data Matrix",
        BarcodeSymbology.Gs1Code128 => "GS1-128",
        BarcodeSymbology.Gs1DataMatrix => "GS1 DataMatrix",
        _ => symbology.ToString(),
    };
}
