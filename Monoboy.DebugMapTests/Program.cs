using System.Text;
using Monoboy.Debug;

int failed = 0;

failed += CheckMap();
failed += CheckStepping();
failed += CheckEvaluate();

if (failed != 0)
{
    Console.Error.WriteLine($"{failed} debug map check(s) failed");
    return 1;
}

Console.WriteLine("debug map checks passed");
return 0;

static int CheckMap()
{
    string root = Path.Combine(Path.GetTempPath(), "gbldbg-" + Guid.NewGuid().ToString("N"));
    string bin = Path.Combine(root, "bin");
    Directory.CreateDirectory(bin);
    try
    {
        File.WriteAllText(Path.Combine(root, "demo.gbl"), "Main()\n{\n}\n");
        string embed = "hello";
        string mapText =
            "gbl-debug 1\n"
            + "file 0 path ../demo.gbl\n"
            + $"file 1 embed Sample.gbl {Encoding.UTF8.GetByteCount(embed)}\n"
            + embed + "\n"
            + "00:0150 0 3 func\n"
            + "00:0160 0 8 call\n"
            + "00:0180 1 1 func\n";
        string mapPath = Path.Combine(bin, "demo.gbldbg");
        File.WriteAllText(mapPath, mapText);

        using FileStream stream = File.OpenRead(mapPath);
        GblDebugMap? map = GblDebugMap.TryParse(stream, bin);
        if (map == null)
        {
            Console.Error.WriteLine("TryParse returned null");
            return 1;
        }

        if (map.ActiveIndex(1, 0x0155) is not int mid || !map.TryGetPoint(mid, out GblSequencePoint midPoint))
        {
            Console.Error.WriteLine("Missing active point inside the first statement");
            return 1;
        }

        if (midPoint.Address != 0x0150 || midPoint.Line != 3 || midPoint.Kind != "func" || midPoint.FileId != 0)
        {
            Console.Error.WriteLine($"Mid point was {midPoint.Address:X4} file {midPoint.FileId} line {midPoint.Line} {midPoint.Kind}");
            return 1;
        }

        if (map.IsOnPoint(1, 0x0155))
        {
            Console.Error.WriteLine("Address inside a statement was treated as a sequence point");
            return 1;
        }

        if (!map.IsOnPoint(0, 0x0160) || map.ActiveIndex(0, 0x0160) is not int callIndex)
        {
            Console.Error.WriteLine("Call site was not on its sequence point");
            return 1;
        }

        if (!map.TryGetPoint(callIndex, out GblSequencePoint call) || call.Kind != "call" || call.Line != 8)
        {
            Console.Error.WriteLine("Call point did not win at its address");
            return 1;
        }

        if (!map.TryGetSource(0, out string userName, out string userText)
            || userName != "demo.gbl"
            || !userText.Contains("Main()", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("User source was not loaded from the relative path");
            return 1;
        }

        if (!map.TryGetSource(1, out string embedName, out string embedText)
            || embedName != "Sample.gbl"
            || embedText != embed)
        {
            Console.Error.WriteLine("Embedded source did not round-trip");
            return 1;
        }

        if (map.ActiveIndex(0, 0x0180) is not int library || !map.TryGetPoint(library, out GblSequencePoint libraryPoint)
            || libraryPoint.FileId != 1)
        {
            Console.Error.WriteLine("Library point was not selected");
            return 1;
        }

        if (!map.TryGetEntry(out GblSequencePoint entry) || entry.Address != 0x0150)
        {
            Console.Error.WriteLine("Entry point was not the first statement");
            return 1;
        }

        GblSourceBreakpoints.Clear();
        if (!map.LineHasPoint(0, 8) || map.LineHasPoint(0, 4))
        {
            Console.Error.WriteLine("LineHasPoint disagreed with the sample map");
            return 1;
        }

        if (!GblSourceBreakpoints.Toggle(map, 0, 8) || !GblSourceBreakpoints.IsHit(0x0160) || GblSourceBreakpoints.IsHit(0x0155))
        {
            Console.Error.WriteLine("Source breakpoint did not bind to the call address");
            return 1;
        }

        if (GblSourceBreakpoints.Toggle(map, 0, 8) || GblSourceBreakpoints.IsHit(0x0160))
        {
            Console.Error.WriteLine("Source breakpoint did not clear");
            return 1;
        }

        return 0;
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static int CheckStepping()
{
    if (GblDebugStepping.StopOver(0xFFFE, 0, 0xFFFC, 1))
    {
        Console.Error.WriteLine("Step over stopped inside a call");
        return 1;
    }

    if (GblDebugStepping.StopOver(0xFFFE, 0, 0xFFFE, 0))
    {
        Console.Error.WriteLine("Step over stopped on the same statement");
        return 1;
    }

    if (!GblDebugStepping.StopOver(0xFFFE, 0, 0xFFFE, 1))
    {
        Console.Error.WriteLine("Step over did not stop on the next statement");
        return 1;
    }

    if (!GblDebugStepping.StopInto(0xFFFE, 0, 0xFFFC, 2))
    {
        Console.Error.WriteLine("Step into did not stop when the stack grew");
        return 1;
    }

    if (!GblDebugStepping.StopInto(0xFFFE, 0, 0xFFFE, 1))
    {
        Console.Error.WriteLine("Step into did not move to the next statement when nothing was called");
        return 1;
    }

    if (GblDebugStepping.StopOut(0xFFFC, 0xFFFE, false))
    {
        Console.Error.WriteLine("Step out stopped before a sequence point");
        return 1;
    }

    if (!GblDebugStepping.StopOut(0xFFFC, 0xFFFE, true))
    {
        Console.Error.WriteLine("Step out did not stop on the caller's sequence point");
        return 1;
    }

    return 0;
}

static int CheckEvaluate()
{
    var cold = new DebugSession();
    if (cold.TryEvaluate("A", out _, out string coldError) || coldError != "No program is launched")
    {
        Console.Error.WriteLine($"Missing program was '{coldError}'");
        return 1;
    }

    string root = Path.Combine(Path.GetTempPath(), "gbldbg-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        string romPath = Path.Combine(root, "demo.gb");
        File.WriteAllBytes(romPath, new byte[0x8000]);
        File.WriteAllText(Path.Combine(root, "demo.sym"), "00:C000 Score\n00:0150 Main\n");

        var session = new DebugSession();
        if (!session.Launch(romPath, cwd: null, stopOnEntry: false, out string error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        if (session.Emulator == null)
        {
            Console.Error.WriteLine("Launch did not create an emulator");
            return 1;
        }

        session.Emulator.Write(0xC000, 0x42);
        session.Emulator.Write(0xC001, 0x07);

        if (!Eval(session, "A", out DebugValue a) || a.Result != "0x01" || a.MemoryReference != null)
        {
            Console.Error.WriteLine($"A was {a.Result} ref {a.MemoryReference}");
            return 1;
        }

        if (!Eval(session, "hl", out DebugValue hl) || hl.Result != "0x014D" || hl.MemoryReference != "HL")
        {
            Console.Error.WriteLine($"hl was {hl.Result} ref {hl.MemoryReference}");
            return 1;
        }

        if (!Eval(session, "$C000", out DebugValue abs) || abs.Result != "0x42 @ 0xC000" || abs.MemoryReference != "0xC000")
        {
            Console.Error.WriteLine($"$C000 was {abs.Result} ref {abs.MemoryReference}");
            return 1;
        }

        if (!Eval(session, "$C000.w", out DebugValue word) || word.Result != "0x0742 @ 0xC000")
        {
            Console.Error.WriteLine($"$C000.w was {word.Result}");
            return 1;
        }

        if (!Eval(session, "Score", out DebugValue score) || score.Result != "0x42 @ 0xC000" || score.MemoryReference != "0xC000")
        {
            Console.Error.WriteLine($"Score was {score.Result} ref {score.MemoryReference}");
            return 1;
        }

        if (!Eval(session, "Score.w", out DebugValue scoreWord) || scoreWord.Result != "0x0742 @ 0xC000")
        {
            Console.Error.WriteLine($"Score.w was {scoreWord.Result}");
            return 1;
        }

        if (!Eval(session, "Main", out DebugValue main) || main.Result != "0x0150" || main.MemoryReference != "0x0150")
        {
            Console.Error.WriteLine($"Main was {main.Result} ref {main.MemoryReference}");
            return 1;
        }

        if (!Eval(session, "[HL]", out DebugValue atHl) || atHl.Result != "0x00 @ 0x014D")
        {
            Console.Error.WriteLine($"[HL] was {atHl.Result}");
            return 1;
        }

        if (!Eval(session, "[Main]", out DebugValue atMain) || atMain.Result != "0x00 @ 0x0150")
        {
            Console.Error.WriteLine($"[Main] was {atMain.Result}");
            return 1;
        }

        if (!Eval(session, "LY", out DebugValue ly) || ly.MemoryReference != "0xFF44" || !ly.Result.Contains("@ 0xFF44", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"LY was {ly.Result} ref {ly.MemoryReference}");
            return 1;
        }

        if (session.TryEvaluate("Foo", out _, out string unknown) || unknown != "Unknown name 'Foo'")
        {
            Console.Error.WriteLine($"Unknown name was '{unknown}'");
            return 1;
        }

        if (session.TryEvaluate("if", out _, out string keyword) || keyword != "Unknown name 'if'")
        {
            Console.Error.WriteLine($"Keyword hover was '{keyword}'");
            return 1;
        }

        if (session.TryEvaluate("A.w", out _, out _))
        {
            Console.Error.WriteLine("A.w succeeded");
            return 1;
        }

        if (session.TryEvaluate("  ", out _, out string empty) || empty != "Expression is empty")
        {
            Console.Error.WriteLine($"Empty expression was '{empty}'");
            return 1;
        }

        DebugVariable? scoreVar = null;
        foreach (DebugVariable variable in session.DataSymbols())
        {
            if (variable.Name == "Main")
            {
                Console.Error.WriteLine("DataSymbols included Main");
                return 1;
            }

            if (variable.Name == "Score")
            {
                scoreVar = variable;
            }
        }

        if (scoreVar is not DebugVariable scoreSymbol || scoreSymbol.Value != "0x42" || scoreSymbol.MemoryReference != "0xC000")
        {
            Console.Error.WriteLine($"DataSymbols Score was {scoreVar?.Value} ref {scoreVar?.MemoryReference}");
            return 1;
        }

        IReadOnlyList<DebugVariable> hardware = session.Hardware();
        if (hardware.Count != HardwareRegisters.Registers.Count)
        {
            Console.Error.WriteLine($"Hardware listed {hardware.Count} registers");
            return 1;
        }

        DebugVariable? lyListed = null;
        DebugVariable? joyp = null;
        ushort previous = 0;
        bool firstHardware = true;
        foreach (DebugVariable variable in hardware)
        {
            if (!ushort.TryParse(variable.MemoryReference?.Replace("0x", "", StringComparison.Ordinal), System.Globalization.NumberStyles.HexNumber, null, out ushort mapped))
            {
                Console.Error.WriteLine($"Hardware {variable.Name} had ref {variable.MemoryReference}");
                return 1;
            }

            if (!firstHardware && mapped < previous)
            {
                Console.Error.WriteLine($"Hardware was not sorted at {variable.Name}");
                return 1;
            }

            firstHardware = false;
            previous = mapped;
            if (variable.Name == "LY")
            {
                lyListed = variable;
            }

            if (variable.Name == "JOYP")
            {
                joyp = variable;
            }
        }

        if (lyListed is not DebugVariable lyReg || lyReg.MemoryReference != "0xFF44" || lyReg.Value != $"0x{session.Emulator.Read(0xFF44):X2}")
        {
            Console.Error.WriteLine($"Hardware LY was {lyListed?.Value} ref {lyListed?.MemoryReference}");
            return 1;
        }

        if (joyp is not DebugVariable joypReg || joypReg.MemoryReference != "0xFF00")
        {
            Console.Error.WriteLine($"Hardware JOYP was {joyp?.Value} ref {joyp?.MemoryReference}");
            return 1;
        }

        DebugVariable hlReg = default;
        bool sawHl = false;
        foreach (DebugVariable variable in session.Registers())
        {
            if (variable.Name == "HL")
            {
                hlReg = variable;
                sawHl = true;
            }

            if (variable.Name == "AF" && variable.MemoryReference != null)
            {
                Console.Error.WriteLine("AF had a memory reference");
                return 1;
            }
        }

        if (!sawHl || hlReg.MemoryReference != "HL")
        {
            Console.Error.WriteLine($"Register HL ref was {hlReg.MemoryReference}");
            return 1;
        }

        if (!session.TryReadMemory("0xC000", 0, 2, out byte[] bytes, out int unreadable, out ushort address, out string readError)
            || readError.Length != 0
            || unreadable != 0
            || address != 0xC000
            || bytes.Length != 2
            || bytes[0] != 0x42
            || bytes[1] != 0x07)
        {
            Console.Error.WriteLine($"Read 0xC000 failed ({readError}) unread {unreadable} addr {address:X4}");
            return 1;
        }

        if (!session.TryReadMemory("HL", 0, 1, out byte[] hlByte, out int hlUnread, out ushort hlAddress, out _)
            || hlUnread != 0
            || hlByte.Length != 1
            || hlAddress != 0x014D
            || hlByte[0] != session.Emulator.Read(0x014D))
        {
            Console.Error.WriteLine("Read HL did not return the byte at HL");
            return 1;
        }

        if (!session.TryReadMemory("0xFFFE", 0, 4, out byte[] tail, out int tailUnread, out ushort tailAddress, out _)
            || tail.Length != 2
            || tailUnread != 2
            || tailAddress != 0xFFFE)
        {
            Console.Error.WriteLine($"Read 0xFFFE length {tail.Length} unread {tailUnread} addr {tailAddress:X4}");
            return 1;
        }

        return 0;
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }

    static bool Eval(DebugSession session, string expression, out DebugValue value)
    {
        return session.TryEvaluate(expression, out value, out _);
    }
}
