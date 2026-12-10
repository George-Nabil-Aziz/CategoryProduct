namespace CategoryProduct.E2ETests;

/// <summary>In-memory test images; nothing is written to the repository.</summary>
public static class TestImage
{
    // A valid 1x1 RGBA PNG (signature, IHDR, IDAT, IEND; CRCs checked).
    private const string OnePixelPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    /// <summary>A fresh copy of the PNG bytes on every call.</summary>
    public static byte[] Png => Convert.FromBase64String(OnePixelPngBase64);
}
