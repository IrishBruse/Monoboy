namespace Monoboy.Disassembler;

using System;
using System.Text;

public readonly record struct DecodedInstruction(ushort Address, int Size, string Bytes, string Text);

public static class InstructionFormatter
{
    public static DecodedInstruction Decode(Func<ushort, byte> read, ushort address, Func<ushort, string?>? symbolAt = null)
    {
        byte op = read(address);
        if (op == 0xCB)
        {
            byte cbOp = read((ushort)(address + 1));
            if (!Ops.CBprefixed.TryGetValue(cbOp, out Instruction? cbInsn) || cbInsn is null)
            {
                return new(address, 2, $"{op:X2} {cbOp:X2}", "DB $CB");
            }

            return Format(read, address, cbInsn, symbolAt, op, cbOp);
        }

        if (!Ops.Unprefixed.TryGetValue(op, out Instruction? instruction) || instruction is null)
        {
            return new(address, 1, $"{op:X2}", $"DB ${op:X2}");
        }

        return Format(read, address, instruction, symbolAt, op, null);
    }

    static DecodedInstruction Format(
        Func<ushort, byte> read,
        ushort address,
        Instruction instruction,
        Func<ushort, string?>? symbolAt,
        byte first,
        byte? second)
    {
        int size = instruction.Bytes;
        byte[] raw = ReadBytes(read, address, size, first, second);
        return new(address, size, FormatBytes(raw), FormatText(instruction, address, raw, symbolAt));
    }

    static byte[] ReadBytes(Func<ushort, byte> read, ushort address, int size, byte first, byte? second)
    {
        byte[] raw = new byte[size];
        if (size > 0)
        {
            raw[0] = first;
        }

        if (size > 1)
        {
            raw[1] = second ?? read((ushort)(address + 1));
        }

        for (int i = 2; i < size; i++)
        {
            raw[i] = read((ushort)(address + i));
        }

        return raw;
    }

    static string FormatBytes(byte[] raw)
    {
        StringBuilder parts = new();
        for (int i = 0; i < raw.Length; i++)
        {
            if (i > 0)
            {
                parts.Append(' ');
            }

            parts.Append(raw[i].ToString("X2"));
        }

        return parts.ToString();
    }

    static string FormatText(Instruction instruction, ushort address, byte[] raw, Func<ushort, string?>? symbolAt)
    {
        string text = instruction.Mnemonic.ToString();
        foreach (Operand operand in instruction.Operands)
        {
            text += " " + FormatOperand(operand, address, raw, symbolAt);
        }

        return text;
    }

    static string FormatOperand(Operand operand, ushort address, byte[] raw, Func<ushort, string?>? symbolAt) =>
        operand switch
        {
            Operand.n8 => $"${raw[1]:X2}",
            Operand.n16 => $"{ReadU16(raw):X4}",
            Operand.a16 => FormatA16(symbolAt, raw),
            Operand.a8 => FormatA8(symbolAt, raw[1]),
            Operand.e8 => FormatE8(symbolAt, address, raw[1]),
            _ => operand.ToString(),
        };

    static string FormatA16(Func<ushort, string?>? symbolAt, byte[] raw)
    {
        ushort target = ReadU16(raw);
        return NameOr(symbolAt, target, $"{target:X4}");
    }

    static string FormatA8(Func<ushort, string?>? symbolAt, byte port)
    {
        ushort target = (ushort)(0xFF00 | port);
        return NameOr(symbolAt, target, $"FF{port:X2}");
    }

    static string FormatE8(Func<ushort, string?>? symbolAt, ushort address, byte displacement)
    {
        ushort target = (ushort)(address + 2 + (sbyte)displacement);
        return NameOr(symbolAt, target, $"{target:X4}");
    }

    static string NameOr(Func<ushort, string?>? symbolAt, ushort target, string fallback)
    {
        string? name = symbolAt?.Invoke(target);
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        return fallback;
    }

    static ushort ReadU16(byte[] raw) => (ushort)(raw[1] | (raw[2] << 8));
}
