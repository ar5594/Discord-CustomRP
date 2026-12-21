using System.Xml.Serialization;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Serialization;

namespace MultiCustomRP.Core.Storage;

/// <summary>
/// Reads and writes Uni-RP/CustomRP single preset files (.crp, XML).
/// The XML layout comes from the old Preset struct. Unknown elements and root
/// attributes are kept so a load/save cycle does not drop data.
/// </summary>
public static class CrpFormat
{
    public const string Extension = ".crp";

    private static readonly XmlSerializer Serializer = new(typeof(CrpPreset));

    public static CrpPreset Load(string path)
    {
        try
        {
            using var stream = AtomicFile.OpenReadShared(path);
            return Deserialize(stream);
        }
        catch (PresetFormatException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Xml.XmlException)
        {
            throw new PresetFormatException("Failed to import preset; the file is missing, corrupted, or not properly formatted.", ex);
        }
    }

    public static CrpPreset Deserialize(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            var preset = (CrpPreset?)Serializer.Deserialize(stream);
            if (preset is null)
                throw new PresetFormatException("The preset file is empty.");

            var value = preset.Value;
            value.ID ??= "";
            value.Name ??= "";
            value.Details ??= "";
            value.DetailsURL ??= "";
            value.State ??= "";
            value.StateURL ??= "";
            value.LargeKey ??= "";
            value.LargeText ??= "";
            value.LargeURL ??= "";
            value.SmallKey ??= "";
            value.SmallText ??= "";
            value.SmallURL ??= "";
            value.Button1Text ??= "";
            value.Button1URL ??= "";
            value.Button2Text ??= "";
            value.Button2URL ??= "";
            return value;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Xml.XmlException)
        {
            throw new PresetFormatException("Failed to import preset; the file is not a valid .crp preset.", ex);
        }
    }

    public static CrpPreset Deserialize(string xml)
    {
        using var stream = new MemoryStream(AtomicFile.Utf8NoBom.GetBytes(xml));
        return Deserialize(stream);
    }

    public static string Serialize(CrpPreset preset)
    {
        using var stream = new MemoryStream();
        Serializer.Serialize(stream, preset);
        return AtomicFile.Utf8NoBom.GetString(stream.ToArray());
    }

    public static void Save(string path, CrpPreset preset)
    {
        AtomicFile.Write(path, stream => Serializer.Serialize(stream, preset));
    }
}
