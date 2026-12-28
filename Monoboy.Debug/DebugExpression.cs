namespace Monoboy.Debug;

using Monoboy;

static class DebugExpression
{
    public static bool TryEvaluate(Emulator emulator, DebugSymbolTable symbols, string? expression, out DebugValue value, out string error)
    {
        value = default;
        if (!TrySplit(expression, out string body, out bool word, out bool indirect, out error))
        {
            return false;
        }

        if (!TryResolve(emulator, symbols, body, out Target target, out error))
        {
            return false;
        }

        if (indirect && !target.CanIndirect)
        {
            error = $"'{body}' is not an address";
            return false;
        }

        if (word && !indirect && target.Kind is TargetKind.Byte or TargetKind.Flag)
        {
            error = $"Cannot read a word from '{body}'";
            return false;
        }

        if (!indirect && target.Kind is TargetKind.Byte or TargetKind.Word or TargetKind.Flag)
        {
            value = new DebugValue(target.Text, target.MemoryReference);
            return true;
        }

        if (!indirect && !word && target.Kind == TargetKind.Code)
        {
            string shown = Hex16(target.Address);
            value = new DebugValue(shown, shown);
            return true;
        }

        return TryRead(emulator, target.Address, word, out value, out error);
    }

    public static bool TryResolveAddress(Emulator emulator, DebugSymbolTable symbols, string? reference, out ushort address, out string error)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(reference))
        {
            error = "Memory reference is empty";
            return false;
        }

        string text = reference.Trim();
        DebugState state = emulator.GetDebugState();
        if (TryRegister16(text, state, out address))
        {
            error = "";
            return true;
        }

        if (symbols.TryGet(text, out address))
        {
            error = "";
            return true;
        }

        if (HardwareRegisters.TryGet(text, out address))
        {
            error = "";
            return true;
        }

        if (TryParseAddress(text, bare: true, out address))
        {
            error = "";
            return true;
        }

        error = $"Unknown memory reference '{text}'";
        return false;
    }

    static bool TrySplit(string? expression, out string body, out bool word, out bool indirect, out string error)
    {
        body = "";
        word = false;
        indirect = false;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "Expression is empty";
            return false;
        }

        string text = expression.Trim();
        if (text.EndsWith(".w", StringComparison.Ordinal))
        {
            word = true;
            text = text[..^2].Trim();
            if (text.Length == 0)
            {
                error = "Expression is empty";
                return false;
            }
        }

        if ((text.StartsWith('[') && text.EndsWith(']')) || (text.StartsWith('(') && text.EndsWith(')')))
        {
            indirect = true;
            text = text[1..^1].Trim();
            if (text.Length == 0)
            {
                error = "Expression is empty";
                return false;
            }
        }

        body = text;
        error = "";
        return true;
    }

    static bool TryResolve(Emulator emulator, DebugSymbolTable symbols, string text, out Target target, out string error)
    {
        DebugState state = emulator.GetDebugState();
        if (TryCpu(text, state, out target))
        {
            error = "";
            return true;
        }

        if (symbols.TryGet(text, out ushort symbol))
        {
            target = symbol < 0x8000 ? Target.Code(symbol) : Target.Data(symbol);
            error = "";
            return true;
        }

        if (HardwareRegisters.TryGet(text, out ushort hardware))
        {
            target = Target.Data(hardware);
            error = "";
            return true;
        }

        if (TryParseAddress(text, bare: false, out ushort absolute))
        {
            target = Target.Data(absolute);
            error = "";
            return true;
        }

        target = default;
        error = $"Unknown name '{text}'";
        return false;
    }

    static bool TryCpu(string text, DebugState state, out Target target)
    {
        switch (text.ToUpperInvariant())
        {
            case "A":
            target = Target.Byte(state.A);
            return true;
            case "F":
            target = Target.Byte(state.F);
            return true;
            case "B":
            target = Target.Byte(state.B);
            return true;
            case "C":
            target = Target.Byte(state.C);
            return true;
            case "D":
            target = Target.Byte(state.D);
            return true;
            case "E":
            target = Target.Byte(state.E);
            return true;
            case "H":
            target = Target.Byte(state.H);
            return true;
            case "L":
            target = Target.Byte(state.L);
            return true;
            case "AF":
            target = Target.Word(state.AF, null);
            return true;
            case "BC":
            target = Target.Word(state.BC, "BC");
            return true;
            case "DE":
            target = Target.Word(state.DE, "DE");
            return true;
            case "HL":
            target = Target.Word(state.HL, "HL");
            return true;
            case "PC":
            target = Target.Word(state.PC, "PC");
            return true;
            case "SP":
            target = Target.Word(state.SP, "SP");
            return true;
            case "IME":
            target = Target.Flag(state.Ime);
            return true;
            case "HALTED":
            target = Target.Flag(state.Halted);
            return true;
            default:
            target = default;
            return false;
        }
    }

    static bool TryRegister16(string text, DebugState state, out ushort address)
    {
        if (text.Equals("AF", StringComparison.OrdinalIgnoreCase))
        {
            address = state.AF;
            return true;
        }

        if (text.Equals("BC", StringComparison.OrdinalIgnoreCase))
        {
            address = state.BC;
            return true;
        }

        if (text.Equals("DE", StringComparison.OrdinalIgnoreCase))
        {
            address = state.DE;
            return true;
        }

        if (text.Equals("HL", StringComparison.OrdinalIgnoreCase))
        {
            address = state.HL;
            return true;
        }

        if (text.Equals("PC", StringComparison.OrdinalIgnoreCase))
        {
            address = state.PC;
            return true;
        }

        if (text.Equals("SP", StringComparison.OrdinalIgnoreCase))
        {
            address = state.SP;
            return true;
        }

        address = 0;
        return false;
    }

    static bool TryParseAddress(string text, bool bare, out ushort address)
    {
        address = 0;
        string digits;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = text[2..];
        }
        else if (text.StartsWith('$'))
        {
            digits = text[1..];
        }
        else if (bare)
        {
            digits = text;
        }
        else
        {
            return false;
        }

        if (digits.Length is < 1 or > 4)
        {
            return false;
        }

        int value = 0;
        foreach (char c in digits)
        {
            int digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => -1,
            };
            if (digit < 0)
            {
                return false;
            }

            value = (value << 4) | digit;
        }

        address = (ushort)value;
        return true;
    }

    static bool TryRead(Emulator emulator, ushort address, bool word, out DebugValue value, out string error)
    {
        string reference = Hex16(address);
        if (!word)
        {
            value = new DebugValue($"{Hex8(emulator.Read(address))} @ {reference}", reference);
            error = "";
            return true;
        }

        if (address == ushort.MaxValue)
        {
            value = default;
            error = "Address is out of range";
            return false;
        }

        byte low = emulator.Read(address);
        byte high = emulator.Read((ushort)(address + 1));
        ushort combined = (ushort)(low | (high << 8));
        value = new DebugValue($"{Hex16(combined)} @ {reference}", reference);
        error = "";
        return true;
    }

    static string Hex8(byte value) => $"0x{value:X2}";

    static string Hex16(ushort value) => $"0x{value:X4}";

    enum TargetKind
    {
        Byte,
        Word,
        Flag,
        Code,
        Data,
    }

    readonly record struct Target(TargetKind Kind, string Text, string? MemoryReference, ushort Address)
    {
        public bool CanIndirect => Kind is TargetKind.Word or TargetKind.Code or TargetKind.Data;

        public static Target Byte(byte value) => new(TargetKind.Byte, $"0x{value:X2}", null, 0);

        public static Target Word(ushort value, string? memoryReference) => new(TargetKind.Word, $"0x{value:X4}", memoryReference, value);

        public static Target Flag(bool value) => new(TargetKind.Flag, value ? "true" : "false", null, 0);

        public static Target Code(ushort address) => new(TargetKind.Code, "", null, address);

        public static Target Data(ushort address) => new(TargetKind.Data, "", null, address);
    }
}
