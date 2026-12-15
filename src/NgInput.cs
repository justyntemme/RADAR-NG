using System;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;
using RDA.Integration;

namespace RDA
{
    internal sealed class NgInput
    {
        internal static NgInput? Current { get; private set; }
        private readonly NgTargeting _targeting;
        private static readonly string[] PointCommands={RadarCommands.PointContact,RadarCommands.PointCursor,RadarCommands.PointAssign,RadarCommands.PointUnassign,RadarCommands.PointClear};
        private readonly ConfigEntry<string> _deviceName;
        private readonly ConfigEntry<int>[] _bindings = new ConfigEntry<int>[15];
        private readonly string[] _names = { "Cursor up", "Cursor right", "Cursor down", "Cursor left",
            "Designate (hold: remove primary)", "Cycle nearby returns", "Next selected target", "Clear selections", "Cursor focus", "Switch A/A - A/G",
            "A/G contact to point", "A/G cursor to map point", "Assign point to weapon", "Unassign weapon point", "Clear ground point" };
        private Joystick? _device;
        private float _nextScan, _pressAt, _learnUntil;
        private bool _armed, _wasPressed, _holdFired, _learnNeutral;
        private bool[] _learnHeld = Array.Empty<bool>();
        private int _learning = -1;
        private int _session = -1;
        private int _modeRevision = -1;
        private string _notice = "Bind a throttle thumb hat; flight-stick DATA controls stay unchanged.";
        private Rect _window = new Rect(100, 60, 510, 635);
        internal bool Open { get; set; }
        internal bool Learning => _learning >= 0;
        internal NgInput(NgTargeting targeting, ConfigFile file)
        {
            Current = this; _targeting = targeting;
            _deviceName = file.Bind("NG Controls", "ThrottleDevice", "MOZA MTQ Throttle Panel", "Exact Rewired device name; duplicates disable input.");
            for (int i = 0; i < _bindings.Length; i++)
                _bindings[i] = file.Bind("NG Controls", "Button" + i, -1, _names[i] + ". Raw zero-based button index; -1 unbound. Use the learn buttons.");
        }
        private bool Down(int index) => _device != null && _bindings[index].Value >= 0 &&
            _bindings[index].Value < _device.buttonCount && _device.GetButton(_bindings[index].Value);
        private void Reset() { _armed = false; _wasPressed = false; _holdFired = false; }
        internal void Tick(bool settingsOpen)
        {
            if (_session != _targeting.Session) { _session = _targeting.Session; Reset(); }
            if (_modeRevision != _targeting.ModeRevision) { _modeRevision = _targeting.ModeRevision; Reset(); }
            if (!ReInput.isReady || !Application.isFocused) { Reset(); return; }
            if (Time.unscaledTime >= _nextScan || _device == null || !_device.isConnected)
            {
                _nextScan = Time.unscaledTime + 2;
                Joystick? match = null; int count = 0;
                foreach (Joystick j in ReInput.controllers.Joysticks)
                    if (j.isConnected && j.name == _deviceName.Value) { match = j; count++; }
                if (count != 1) match = null;
                if (_device != match) { _device = match; Reset(); }
            }
            if (Learning) { LearnTick(); Reset(); return; }
            if (!settingsOpen && NgConfig.Focus.Value.IsDown()) { RadarControls.Run(RadarCommands.CursorFocus); Reset(); }
            int focus = _bindings[8].Value;
            if (!settingsOpen && !Open && _targeting.Active && Time.timeScale > 0 && RadarControls.HotasInputAllowed &&
                _device != null && focus >= 0 && focus < _device.buttonCount && _device.GetButtonDown(focus))
            { RadarControls.Run(RadarCommands.CursorFocus); Reset(); }
            if (!_targeting.Active || !Config.ShowWindow.Value || Time.timeScale <= 0 ||
                settingsOpen || Open || !RadarControls.HotasInputAllowed || _device == null)
            { Reset(); return; }
            if (!_armed)
            {
                for (int i = 0; i < _bindings.Length; i++) if (Down(i)) return;
                _armed = true; return;
            }
            int domain = _bindings[9].Value;
            if (domain >= 0 && domain < _device.buttonCount && _device.GetButtonDown(domain))
            { RadarControls.Run(RadarCommands.DomainToggle); Reset(); return; }
            // Changing domain is available even with the targeting cursor switched off.
            if (!_targeting.CanInput) { _wasPressed = false; _holdFired = false; return; }
            RadarControls.Run(RadarCommands.CursorMove,(Down(1) ? 1 : 0) - (Down(3) ? 1 : 0),
                (Down(0) ? 1 : 0) - (Down(2) ? 1 : 0));
            bool pressed = Down(4);
            if (pressed && !_wasPressed) { _pressAt = Time.unscaledTime; _holdFired = false; }
            if (pressed && !_holdFired && Time.unscaledTime - _pressAt >= .7f)
            { _holdFired = true; RadarControls.Run(RadarCommands.Remove); }
            if (!pressed && _wasPressed && !_holdFired) RadarControls.Run(RadarCommands.Designate);
            _wasPressed = pressed;
            for (int i = 5; i < 8; i++)
            {
                int raw = _bindings[i].Value;
                if (raw < 0 || raw >= _device.buttonCount || !_device.GetButtonDown(raw)) continue;
                if (i == 5) RadarControls.Run(RadarCommands.Nearby);
                if (i == 6) RadarControls.Run(RadarCommands.Next);
                if (i == 7) RadarControls.Run(RadarCommands.Clear);
            }
            for(int i=10;i<_bindings.Length;i++)
            {
                int raw=_bindings[i].Value;
                if(raw>=0 && raw<_device.buttonCount && _device.GetButtonDown(raw)) RadarControls.Run(PointCommands[i-10]);
            }
        }
        private string? Conflict(int raw)
        {
            if (_device == null) return "Throttle is not connected.";
            foreach (Player player in ReInput.players.AllPlayers)
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Joystick))
                    foreach (ActionElementMap element in map.ButtonMaps)
                        if (map.controllerId == _device.id && _device.GetButtonIndexById(element.elementIdentifierId) == raw)
                            return "Already assigned in the game: " + (ReInput.mapping.GetAction(element.actionId)?.name ?? element.actionId.ToString());
            for (int i = 0; i < _bindings.Length; i++)
                if (i != _learning && _bindings[i].Value == raw) return "Already assigned to " + _names[i];
            return null;
        }
        private void LearnTick()
        {
            if (_device == null) { _notice = "Connect exactly one " + _deviceName.Value; return; }
            if (Time.unscaledTime > _learnUntil || Input.GetKeyDown(KeyCode.Escape))
            { _learning = -1; _notice = "Binding cancelled."; return; }
            // Throttle panels have maintained switches; they need not all be released.
            // Capture only new presses relative to the baseline taken when learning starts.
            if (!_learnNeutral || _learnHeld.Length != _device.buttonCount)
            {
                _learnHeld = new bool[_device.buttonCount];
                for (int i=0; i<_learnHeld.Length; i++) _learnHeld[i] = _device.GetButton(i);
                _learnNeutral = true; return;
            }
            int pressed = -1, count = 0;
            for (int i = 0; i < _device.buttonCount; i++)
            {
                bool down = _device.GetButton(i);
                if (down && !_learnHeld[i]) { pressed = i; count++; }
                _learnHeld[i] = down;
            }
            if (count != 1) return;
            string? conflict = Conflict(pressed);
            if (conflict != null) { _notice = conflict + ". Release and choose an unused control."; return; }
            _bindings[_learning].Value = pressed;
            _notice = _names[_learning] + " bound to button " + (pressed + 1) + ".";
            _learning = -1;
        }
        internal void Draw()
        {
            if (!Open) return;
            int depth = GUI.depth; GUI.depth = Config.GuiDepth.Value - 2;
            _window = GUI.Window(0x4E475243, _window, DrawWindow, "RADAR-NG controls");
            GUI.depth = depth;
        }
        private void DrawWindow(int id)
        {
            GUI.Label(new Rect(12, 24, 486, 24), _device == null ? "Throttle not connected: " + _deviceName.Value : _device.name);
            float y = 53;
            for (int i = 0; i < _names.Length; i++)
            {
                GUI.Label(new Rect(12, y, 305, 24), _names[i]);
                string text = _learning == i ? "Press control..." : _bindings[i].Value < 0 ? "Learn" : "Button " + (_bindings[i].Value + 1);
                if (GUI.Button(new Rect(320, y, 125, 24), text))
                { _learning = i; _learnNeutral = false; _learnUntil = Time.unscaledTime + 30; _notice = "Release controls, then press " + _names[i]; }
                if (GUI.Button(new Rect(450, y, 45, 24), "Clear")) { _bindings[i].Value = -1; _learning = -1; }
                y += 29;
            }
            GUI.Label(new Rect(12, y + 4, 486, 48), _notice);
            GUI.Label(new Rect(12, y + 53, 486, 36), "Tap center: add/promote; hold: remove primary. CUR ON/OFF: focus.\nUse the popout buttons for actions you have not bound.");
            if (GUI.Button(new Rect(370, y + 94, 125, 26), "Close")) { Open = false; _learning = -1; Reset(); }
            GUI.DragWindow(new Rect(0, 0, 510, 22));
        }
    }
}
