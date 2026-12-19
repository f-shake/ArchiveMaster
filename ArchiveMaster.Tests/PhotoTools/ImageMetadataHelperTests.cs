using System.Text;
using ArchiveMaster.Helpers;

namespace ArchiveMaster.Tests.PhotoTools;

public class ImageMetadataHelperTests
{
    private const string AttributePanoXmp = """
                                           <x:xmpmeta xmlns:x="adobe:ns:meta/">
                                             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                                               <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                                                 xmlns:dc="http://purl.org/dc/elements/1.1/"
                                                 GPano:CroppedAreaImageWidthPixels="100"
                                                 GPano:CroppedAreaImageHeightPixels="50"
                                                 GPano:FullPanoWidthPixels="200"
                                                 GPano:FullPanoHeightPixels="100"
                                                 GPano:CroppedAreaLeftPixels="10"
                                                 GPano:CroppedAreaTopPixels="5"
                                                 dc:format="image/jpeg" />
                                             </rdf:RDF>
                                           </x:xmpmeta>
                                           """;

    [Fact]
    public void SyncXmpDimensions_PartialPano_ScalesFullPanoAndCropOffsetsProportionally()
    {
        byte[] result = ImageMetadataHelper.SyncXmpDimensions(
            Encoding.UTF8.GetBytes(AttributePanoXmp), 400, 200, null);
        string text = Encoding.UTF8.GetString(result);

        Assert.Contains("GPano:CroppedAreaImageWidthPixels=\"400\"", text);
        Assert.Contains("GPano:CroppedAreaImageHeightPixels=\"200\"", text);
        Assert.Contains("GPano:FullPanoWidthPixels=\"800\"", text);
        Assert.Contains("GPano:FullPanoHeightPixels=\"400\"", text);
        Assert.Contains("GPano:CroppedAreaLeftPixels=\"40\"", text);
        Assert.Contains("GPano:CroppedAreaTopPixels=\"20\"", text);
        Assert.Contains("dc:format=\"image/jpeg\"", text);
    }

    [Fact]
    public void SyncXmpDimensions_ElementStyle_UpdatesValues()
    {
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <GPano:CroppedAreaImageWidthPixels>100</GPano:CroppedAreaImageWidthPixels>
                       <GPano:CroppedAreaImageHeightPixels>50</GPano:CroppedAreaImageHeightPixels>
                       <GPano:FullPanoWidthPixels>200</GPano:FullPanoWidthPixels>
                       <GPano:FullPanoHeightPixels>100</GPano:FullPanoHeightPixels>
                       <GPano:CroppedAreaLeftPixels>10</GPano:CroppedAreaLeftPixels>
                       <GPano:CroppedAreaTopPixels>5</GPano:CroppedAreaTopPixels>
                       <dc:format>image/jpeg</dc:format>
                     </x:xmpmeta>
                     """;

        byte[] result = ImageMetadataHelper.SyncXmpDimensions(Encoding.UTF8.GetBytes(xmp), 400, 200, "image/heic");
        string text = Encoding.UTF8.GetString(result);

        Assert.Contains("<GPano:CroppedAreaImageWidthPixels>400</GPano:CroppedAreaImageWidthPixels>", text);
        Assert.Contains("<GPano:CroppedAreaImageHeightPixels>200</GPano:CroppedAreaImageHeightPixels>", text);
        Assert.Contains("<GPano:FullPanoWidthPixels>800</GPano:FullPanoWidthPixels>", text);
        Assert.Contains("<GPano:FullPanoHeightPixels>400</GPano:FullPanoHeightPixels>", text);
        Assert.Contains("<GPano:CroppedAreaLeftPixels>40</GPano:CroppedAreaLeftPixels>", text);
        Assert.Contains("<GPano:CroppedAreaTopPixels>20</GPano:CroppedAreaTopPixels>", text);
        Assert.Contains("<dc:format>image/heic</dc:format>", text);
    }

    [Fact]
    public void SyncXmpDimensions_MissingCroppedSize_LeavesGPanoUntouchedButUpdatesFormat()
    {
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                         xmlns:dc="http://purl.org/dc/elements/1.1/"
                         GPano:FullPanoWidthPixels="200"
                         dc:format="image/jpeg" />
                     </x:xmpmeta>
                     """;

        byte[] result = ImageMetadataHelper.SyncXmpDimensions(Encoding.UTF8.GetBytes(xmp), 400, 200, "image/heic");
        string text = Encoding.UTF8.GetString(result);

        Assert.Contains("GPano:FullPanoWidthPixels=\"200\"", text);
        Assert.DoesNotContain("GPano:CroppedAreaImageWidthPixels", text);
        Assert.Contains("dc:format=\"image/heic\"", text);
    }

    [Fact]
    public void SyncXmpDimensions_ZeroCroppedSize_LeavesGPanoUntouched()
    {
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                         GPano:CroppedAreaImageWidthPixels="0"
                         GPano:CroppedAreaImageHeightPixels="50"
                         GPano:FullPanoWidthPixels="200" />
                     </x:xmpmeta>
                     """;

        byte[] result = ImageMetadataHelper.SyncXmpDimensions(Encoding.UTF8.GetBytes(xmp), 400, 200, null);
        string text = Encoding.UTF8.GetString(result);

        Assert.Contains("GPano:CroppedAreaImageWidthPixels=\"0\"", text);
        Assert.Contains("GPano:CroppedAreaImageHeightPixels=\"50\"", text);
        Assert.Contains("GPano:FullPanoWidthPixels=\"200\"", text);
    }

    [Fact]
    public void SyncXmpDimensions_ValuesAlreadyCorrect_ReturnsSameInstance()
    {
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                         xmlns:dc="http://purl.org/dc/elements/1.1/"
                         GPano:CroppedAreaImageWidthPixels="100"
                         GPano:CroppedAreaImageHeightPixels="50"
                         GPano:FullPanoWidthPixels="100"
                         GPano:FullPanoHeightPixels="50"
                         GPano:CroppedAreaLeftPixels="0"
                         GPano:CroppedAreaTopPixels="0"
                         dc:format="image/jpeg" />
                     </x:xmpmeta>
                     """;
        byte[] input = Encoding.UTF8.GetBytes(xmp);

        byte[] result = ImageMetadataHelper.SyncXmpDimensions(input, 100, 50, "image/jpeg");

        Assert.Same(input, result);
    }

    [Fact]
    public void SyncXmpDimensions_NullOrEmptyInput_ReturnsSameInstance()
    {
        byte[] empty = [];

        Assert.Null(ImageMetadataHelper.SyncXmpDimensions(null, 100, 100, "image/heic"));
        Assert.Same(empty, ImageMetadataHelper.SyncXmpDimensions(empty, 100, 100, "image/heic"));
    }

    [Fact]
    public void SyncXmpDimensions_RoundsScaledValuesToNearestInteger()
    {
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                         GPano:CroppedAreaImageWidthPixels="3"
                         GPano:CroppedAreaImageHeightPixels="2"
                         GPano:FullPanoWidthPixels="10"
                         GPano:FullPanoHeightPixels="10"
                         GPano:CroppedAreaLeftPixels="1"
                         GPano:CroppedAreaTopPixels="1" />
                     </x:xmpmeta>
                     """;

        byte[] result = ImageMetadataHelper.SyncXmpDimensions(Encoding.UTF8.GetBytes(xmp), 5, 4, null);
        string text = Encoding.UTF8.GetString(result);

        // 10×5/3=16.67→17；10×4/2=20；1×5/3=1.67→2；1×4/2=2
        Assert.Contains("GPano:FullPanoWidthPixels=\"17\"", text);
        Assert.Contains("GPano:FullPanoHeightPixels=\"20\"", text);
        Assert.Contains("GPano:CroppedAreaLeftPixels=\"2\"", text);
        Assert.Contains("GPano:CroppedAreaTopPixels=\"2\"", text);
    }

    [Fact]
    public void AppendExifThumbnail_LittleEndianWithoutPrefix_AppendsIfd1AndLinksIt()
    {
        byte[] exif = BuildExif(bigEndian: false, withPrefix: false);
        byte[] thumbnail = [0x01, 0x02, 0x03, 0x04];

        byte[] result = ImageMetadataHelper.AppendExifThumbnail(exif, thumbnail);

        AssertIfd1(result, tiffOffset: 0, originalLength: exif.Length, thumbnail);
    }

    [Fact]
    public void AppendExifThumbnail_BigEndianWithPrefix_AppendsIfd1AndLinksIt()
    {
        byte[] exif = BuildExif(bigEndian: true, withPrefix: true);
        byte[] thumbnail = [0xFF, 0xD8, 0xFF, 0xD9];

        byte[] result = ImageMetadataHelper.AppendExifThumbnail(exif, thumbnail);

        AssertIfd1(result, tiffOffset: 6, originalLength: exif.Length, thumbnail);
        Assert.Equal("Exif\0\0"u8.ToArray(), result[..6]);
    }

    [Fact]
    public void AppendExifThumbnail_InvalidInputs_ReturnSameInstance()
    {
        byte[] thumbnail = [1, 2, 3];
        byte[] shortExif = [1, 2, 3];
        byte[] invalidOrder = new byte[20];
        byte[] badIfdOffset = CreateHeader(bigEndian: false, ifd0Offset: 1000);

        Assert.Null(ImageMetadataHelper.AppendExifThumbnail(null, thumbnail));
        Assert.Same(shortExif, ImageMetadataHelper.AppendExifThumbnail(shortExif, thumbnail));
        Assert.Same(invalidOrder, ImageMetadataHelper.AppendExifThumbnail(invalidOrder, thumbnail));
        Assert.Same(badIfdOffset, ImageMetadataHelper.AppendExifThumbnail(badIfdOffset, thumbnail));

        byte[] exif = BuildExif(bigEndian: false, withPrefix: false);
        Assert.Same(exif, ImageMetadataHelper.AppendExifThumbnail(exif, null));
        Assert.Same(exif, ImageMetadataHelper.AppendExifThumbnail(exif, []));
    }

    private static void AssertIfd1(byte[] result, int tiffOffset, int originalLength, byte[] thumbnail)
    {
        int ifd1Offset = originalLength + thumbnail.Length;
        bool bigEndian = result[tiffOffset] == (byte)'M';

        Assert.Equal(ifd1Offset + 42, result.Length);
        Assert.Equal(thumbnail, result[originalLength..ifd1Offset]);

        int ifd0 = tiffOffset + 8;
        Assert.Equal(1, ReadUInt16(result, ifd0, bigEndian));
        int nextPointer = ifd0 + 2 + 12;
        Assert.Equal((uint)(ifd1Offset - tiffOffset), ReadUInt32(result, nextPointer, bigEndian));

        Assert.Equal(3, ReadUInt16(result, ifd1Offset, bigEndian));

        int entry = ifd1Offset + 2;
        Assert.Equal(0x0103, ReadUInt16(result, entry, bigEndian));
        Assert.Equal(3, ReadUInt16(result, entry + 2, bigEndian));
        Assert.Equal(1u, ReadUInt32(result, entry + 4, bigEndian));
        Assert.Equal(6, ReadUInt16(result, entry + 8, bigEndian));

        entry += 12;
        Assert.Equal(0x0201, ReadUInt16(result, entry, bigEndian));
        Assert.Equal(4, ReadUInt16(result, entry + 2, bigEndian));
        Assert.Equal(1u, ReadUInt32(result, entry + 4, bigEndian));
        Assert.Equal((uint)(originalLength - tiffOffset), ReadUInt32(result, entry + 8, bigEndian));

        entry += 12;
        Assert.Equal(0x0202, ReadUInt16(result, entry, bigEndian));
        Assert.Equal(4, ReadUInt16(result, entry + 2, bigEndian));
        Assert.Equal(1u, ReadUInt32(result, entry + 4, bigEndian));
        Assert.Equal((uint)thumbnail.Length, ReadUInt32(result, entry + 8, bigEndian));

        Assert.Equal(0u, ReadUInt32(result, entry + 12, bigEndian));
    }

    private static byte[] CreateHeader(bool bigEndian, uint ifd0Offset)
    {
        byte[] buffer = new byte[20];
        if (bigEndian)
        {
            buffer[0] = (byte)'M';
            buffer[1] = (byte)'M';
        }
        else
        {
            buffer[0] = (byte)'I';
            buffer[1] = (byte)'I';
        }

        WriteUInt16(buffer, 2, 42, bigEndian);
        WriteUInt32(buffer, 4, ifd0Offset, bigEndian);
        return buffer;
    }

    private static byte[] BuildExif(bool bigEndian, bool withPrefix)
    {
        int tiffOffset = withPrefix ? 6 : 0;
        byte[] buffer = new byte[tiffOffset + 8 + 2 + 12 + 4];
        if (withPrefix)
        {
            "Exif\0\0"u8.CopyTo(buffer);
        }

        if (bigEndian)
        {
            buffer[tiffOffset] = (byte)'M';
            buffer[tiffOffset + 1] = (byte)'M';
        }
        else
        {
            buffer[tiffOffset] = (byte)'I';
            buffer[tiffOffset + 1] = (byte)'I';
        }

        WriteUInt16(buffer, tiffOffset + 2, 42, bigEndian);
        WriteUInt32(buffer, tiffOffset + 4, 8, bigEndian);

        int ifd0 = tiffOffset + 8;
        WriteUInt16(buffer, ifd0, 1, bigEndian);
        // Orientation(0x0112), SHORT, count=1, value=1
        WriteUInt16(buffer, ifd0 + 2, 0x0112, bigEndian);
        WriteUInt16(buffer, ifd0 + 4, 3, bigEndian);
        WriteUInt32(buffer, ifd0 + 6, 1, bigEndian);
        WriteUInt16(buffer, ifd0 + 10, 1, bigEndian);
        // 下一个 IFD 指针
        WriteUInt32(buffer, ifd0 + 14, 0, bigEndian);
        return buffer;
    }

    private static ushort ReadUInt16(byte[] buffer, int offset, bool bigEndian)
    {
        return bigEndian
            ? (ushort)((buffer[offset] << 8) | buffer[offset + 1])
            : (ushort)((buffer[offset + 1] << 8) | buffer[offset]);
    }

    private static uint ReadUInt32(byte[] buffer, int offset, bool bigEndian)
    {
        return bigEndian
            ? ((uint)buffer[offset] << 24) | ((uint)buffer[offset + 1] << 16) |
              ((uint)buffer[offset + 2] << 8) | buffer[offset + 3]
            : ((uint)buffer[offset + 3] << 24) | ((uint)buffer[offset + 2] << 16) |
              ((uint)buffer[offset + 1] << 8) | buffer[offset];
    }

    private static void WriteUInt16(byte[] buffer, int offset, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            buffer[offset] = (byte)(value >> 8);
            buffer[offset + 1] = (byte)value;
        }
        else
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }
    }

    private static void WriteUInt32(byte[] buffer, int offset, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }
        else
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }
    }
}
