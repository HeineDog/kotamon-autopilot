using System.Runtime.InteropServices;

namespace KotamonAutopilot
{
    // A keyboard key, read straight from Windows because the game uses its own input system.
    internal sealed class Hotkey
    {
        // Windows codes of the keys used by the mod.
        public const int F4 = 0x73, F5 = 0x74, F6 = 0x75, F7 = 0x76, F8 = 0x77, F9 = 0x78, F10 = 0x79, F11 = 0x7A;

        private readonly int _code;
        private bool _wasDown;

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        public Hotkey(int code) { _code = code; }

        // True only on the frame when the key goes down. Must be called on every frame.
        public bool Pressed()
        {
            bool isDown = (GetAsyncKeyState(_code) & 0x8000) != 0;
            bool justPressed = isDown && !_wasDown;
            _wasDown = isDown;
            return justPressed;
        }
    }
}
