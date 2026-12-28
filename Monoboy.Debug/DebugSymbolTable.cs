namespace Monoboy.Debug;

using System.Globalization;

sealed class DebugSymbolTable
{
    readonly Dictionary<string, ushort> _byName;
    readonly List<(ushort Address, string Name)> _entries;

    public static DebugSymbolTable Empty { get; } = new(new Dictionary<string, ushort>(), new List<(ushort Address, string Name)>());

    DebugSymbolTable(Dictionary<string, ushort> byName, List<(ushort Address, string Name)> entries)
    {
        _byName = byName;
        _entries = entries;
    }

    public static DebugSymbolTable LoadForRom(string romPath)
    {
        if (string.IsNullOrWhiteSpace(romPath))
        {
            return Empty;
        }

        string symPath = Path.ChangeExtension(romPath, ".sym");
        if (!File.Exists(symPath))
        {
            return Empty;
        }

        var byName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        var entries = new List<(ushort Address, string Name)>();
        foreach (string rawLine in File.ReadLines(symPath))
        {
            TryAdd(rawLine, byName, entries);
        }

        return new DebugSymbolTable(byName, entries);
    }

    public bool TryGet(string name, out ushort address) => _byName.TryGetValue(name, out address);

    public IReadOnlyList<(ushort Address, string Name)> Entries => _entries;

    static void TryAdd(string rawLine, Dictionary<string, ushort> byName, List<(ushort Address, string Name)> entries)
    {
        int semi = rawLine.IndexOf(';');
        if (semi >= 0)
        {
            rawLine = rawLine[..semi];
        }

        string[] tokens = rawLine.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2)
        {
            return;
        }

        if (!TryParseLocation(tokens[0], out ushort address))
        {
            return;
        }

        string name = tokens[1];
        if (!byName.TryAdd(name, address))
        {
            return;
        }

        entries.Add((address, name));
    }

    static bool TryParseLocation(string token, out ushort address)
    {
        address = 0;
        int colon = token.IndexOf(':');
        if (colon < 0)
        {
            return TryParseU16(token, out address);
        }

        if (!TryParseHex(token[..colon], out _) || !TryParseU16(token[(colon + 1)..], out address))
        {
            return false;
        }

        return true;
    }

    static bool TryParseU16(string text, out ushort value)
    {
        if (!TryParseHex(text, out uint parsed) || parsed > ushort.MaxValue)
        {
            value = 0;
            return false;
        }

        value = (ushort)parsed;
        return true;
    }

    static bool TryParseHex(string text, out uint value)
    {
        return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }
}
