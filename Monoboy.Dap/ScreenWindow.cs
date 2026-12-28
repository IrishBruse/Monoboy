namespace Monoboy.Dap;

using Monoboy;
using Monoboy.Debug;
using Monoboy.Desktop.GuiDebugger;

using Raylib_cs;

/// <summary>Monoboy GUI debugger window for the emulator the debug session controls.</summary>
static class ScreenWindow
{
    static GuiDebugger? _debugger;
    static bool _failed;
    static bool _guiRunning;
    static long _lastPump;

    public static bool IsOpen { get; private set; }

    public static void EnsureOpen()
    {
        if (IsOpen || _failed)
        {
            return;
        }

        try
        {
            Raylib.SetTraceLogLevel(TraceLogLevel.None);
            Raylib.SetConfigFlags(ConfigFlags.ResizableWindow);
            Raylib.InitWindow(GuiDebugger.DefaultWidth, GuiDebugger.DefaultHeight, "Monoboy Debugger");
            Raylib.SetWindowMinSize(640, 480);
            Raylib.SetExitKey(0);
            Raylib.SetTargetFPS(0);
            Raylib.InitAudioDevice();
            _debugger = new GuiDebugger();
            IsOpen = true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Monoboy debugger window failed: " + ex.Message);
            _failed = true;
        }
    }

    public static void Pump(Emulator? emulator, bool dapBusy)
    {
        if (!IsOpen || emulator == null || _debugger == null)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (now - _lastPump < 16)
        {
            return;
        }

        _lastPump = now;
        if (Raylib.WindowShouldClose())
        {
            Close();
            return;
        }

        bool running = dapBusy || _guiRunning;
        _debugger.HandleInput(emulator, ref running);
        _debugger.UpdateTextures(emulator);
        Raylib.BeginDrawing();
        _debugger.Draw(emulator, ref running);
        Raylib.EndDrawing();

        if (dapBusy)
        {
            return;
        }

        _guiRunning = running;
        if (_guiRunning && GblSourceBreakpoints.RunFrame(emulator))
        {
            _guiRunning = false;
        }
    }

    public static void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        _debugger?.Dispose();
        _debugger = null;
        Raylib.CloseAudioDevice();
        Raylib.CloseWindow();
        IsOpen = false;
        _guiRunning = false;
    }
}
