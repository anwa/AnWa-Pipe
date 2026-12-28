using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>Describes the connections of a device in the language of the application.</summary>
public static class PortTexts
{
    public static string Type(PortType type) => type switch
    {
        PortType.Socket => L.T("Glue socket 50 mm"),
        PortType.Spigot => L.T("Glue spigot 50 mm"),
        PortType.Thread112 => L.T("Female thread 1 1/2 inch"),
        PortType.Thread2 => L.T("Female thread 2 inch"),
        PortType.MaleThread112 => L.T("Male thread 1 1/2 inch"),
        _ => L.T("Male thread 2 inch")
    };

    /// <summary>Type, depth and union of a connection, for example "Glue socket 50 mm, 31 mm deep, union included".</summary>
    public static string Describe(Port port)
    {
        List<string> texts = [Type(port.Type)];
        if (port is { Type: PortType.Socket, SocketDepth: double depth })
        {
            texts.Add(L.F($"{depth.ToString("0.#", L.Culture)} mm deep"));
        }

        if (port.HasUnion)
        {
            texts.Add(L.T("union included"));
        }

        return string.Join(", ", texts);
    }
}
