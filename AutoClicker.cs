using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class AutoClicker : Form
{
    private const int ClickHotkeyId = 1;
    private const int SpinHotkeyId = 2;
    private const int KeysHotkeyId = 3;
    private const int KeyHoldMilliseconds = 40;
    private const int HotkeyMessage = 0x0312;
    private const uint NoRepeat = 0x4000;
    private const uint MoveMouse = 0x0001;
    private const uint MoveWithoutCoalescing = 0x2000;
    private const uint ExtendedKeyFlag = 0x0001;
    private const uint KeyUpFlag = 0x0002;
    private const uint ScanCodeFlag = 0x0008;
    private static readonly uint[,] MouseFlags = { { 2, 4 }, { 8, 16 }, { 32, 64 } };

    private readonly NumericUpDown interval = new NumericUpDown();
    private readonly NumericUpDown holdTime = new NumericUpDown();
    private readonly NumericUpDown spinSpeed = new NumericUpDown();
    private readonly NumericUpDown keyInterval = new NumericUpDown();
    private readonly TextBox repeatKeys = new TextBox();
    private readonly ComboBox mouseButton = new ComboBox();
    private readonly CheckBox toggle = new CheckBox { AccessibleName = "Enable auto click", AutoCheck = false };
    private readonly CheckBox spinToggle = new CheckBox { AccessibleName = "Enable slow spin", AutoCheck = false };
    private readonly CheckBox keysToggle = new CheckBox { AccessibleName = "Enable key repeat", AutoCheck = false };
    private readonly Label status = new Label();
    private readonly Label shortcut = new Label();
    private readonly Timer timer = new Timer();
    private readonly Timer spinTimer = new Timer { Interval = 25 };
    private readonly Timer keyTimer = new Timer();
    private readonly List<KeyboardInput> configuredKeys = new List<KeyboardInput>();
    private readonly List<KeyboardInput> heldKeys = new List<KeyboardInput>();
    private bool shortcutRegistered;
    private bool spinShortcutRegistered;
    private bool keysShortcutRegistered;
    private int pressedButton = -1;

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var window = new AutoClicker())
            Application.Run(window);
    }

    private AutoClicker()
    {
        Text = "Auto Clicker";
        Font = new Font("Segoe UI", 11);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = Color.FromArgb(245, 247, 251);
        ClientSize = new Size(480, 590);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel {
            Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 2, RowCount = 6
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (int height in new[] { 50, 176, 104, 140, 32, 38 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        Controls.Add(layout);

        var title = new Label { Text = "Auto Clicker", Font = new Font(Font.FontFamily, 21, FontStyle.Bold) };
        AddFullWidth(layout, title, 0);
        var clickSettings = AddSection(layout, "Auto click", 1, 4);
        toggle.Click += delegate { ToggleClicking(); };
        AddFullWidth(clickSettings, toggle, 0);

        interval.Minimum = 10;
        interval.Maximum = 60000;
        interval.Value = 100;
        interval.Increment = 10;
        interval.AccessibleName = "Click interval in milliseconds";
        AddSetting(clickSettings, "Interval (ms)", interval, 1);

        holdTime.Minimum = 1;
        holdTime.Maximum = 59999;
        holdTime.Value = 40;
        holdTime.Increment = 10;
        holdTime.AccessibleName = "Button hold time in milliseconds";
        AddSetting(clickSettings, "Hold time (ms)", holdTime, 2);

        mouseButton.DropDownStyle = ComboBoxStyle.DropDownList;
        mouseButton.Items.AddRange(new object[] { "Left", "Right", "Middle" });
        mouseButton.SelectedIndex = 0;
        mouseButton.AccessibleName = "Mouse button";
        AddSetting(clickSettings, "Mouse button", mouseButton, 3);

        var spinSettings = AddSection(layout, "Slow spin", 2, 2);
        spinToggle.Click += delegate { ToggleSpin(); };
        AddFullWidth(spinSettings, spinToggle, 0);

        spinSpeed.Minimum = 1;
        spinSpeed.Maximum = 20;
        spinSpeed.Value = 2;
        spinSpeed.AccessibleName = "Spin speed in mouse movement units per step";
        AddSetting(spinSettings, "Spin speed", spinSpeed, 1);

        var keySettings = AddSection(layout, "Key repeat", 3, 3);
        keysToggle.Click += delegate { ToggleKeys(); };
        AddFullWidth(keySettings, keysToggle, 0);

        repeatKeys.Text = "E, Space";
        repeatKeys.AccessibleName = "Keys to repeat, separated by commas";
        AddSetting(keySettings, "Keys (comma-separated)", repeatKeys, 1);

        keyInterval.Minimum = KeyHoldMilliseconds + 10;
        keyInterval.Maximum = 60000;
        keyInterval.Value = 250;
        keyInterval.Increment = 10;
        keyInterval.AccessibleName = "Key repeat interval in milliseconds";
        AddSetting(keySettings, "Key interval (ms)", keyInterval, 2);

        status.Text = "Ready";
        AddFullWidth(layout, status, 4);
        shortcut.Text = "Registering shortcuts…";
        shortcut.ForeColor = Color.FromArgb(74, 83, 105);
        AddFullWidth(layout, shortcut, 5);
        timer.Tick += ClickAtPointer;
        spinTimer.Tick += SpinAtPointer;
        keyTimer.Tick += RepeatKeyPresses;
    }

    private static TableLayoutPanel AddSection(TableLayoutPanel layout, string title, int row, int settingsRows)
    {
        var section = new GroupBox {
            Text = title, Padding = new Padding(12, 4, 12, 6), Margin = new Padding(3, 3, 3, 8)
        };
        var settings = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = settingsRows
        };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        for (int index = 0; index < settingsRows; index++)
            settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / settingsRows));
        section.Controls.Add(settings);
        AddFullWidth(layout, section, row);
        return settings;
    }

    private static void AddFullWidth(TableLayoutPanel layout, Control control, int row)
    {
        control.Dock = DockStyle.Fill;
        if (control is Label)
            ((Label)control).TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 2);
    }

    private static void AddSetting(TableLayoutPanel layout, string name, Control control, int row)
    {
        layout.Controls.Add(new Label { Text = name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        layout.Controls.Add(control, 1, row);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        shortcutRegistered = RegisterHotKey(Handle, ClickHotkeyId, NoRepeat, (uint)Keys.F6);
        spinShortcutRegistered = RegisterHotKey(Handle, SpinHotkeyId, NoRepeat, (uint)Keys.F7);
        keysShortcutRegistered = RegisterHotKey(Handle, KeysHotkeyId, NoRepeat, (uint)Keys.F8);
        toggle.Text = shortcutRegistered ? "Enabled (F6)" : "Enabled (F6 unavailable)";
        spinToggle.Text = spinShortcutRegistered ? "Enabled (F7)" : "Enabled (F7 unavailable)";
        keysToggle.Text = keysShortcutRegistered ? "Enabled (F8)" : "Enabled (F8 unavailable)";
        shortcut.Text = "Focus your game to use slow spin and key repeat.";
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (shortcutRegistered)
            UnregisterHotKey(Handle, ClickHotkeyId);
        if (spinShortcutRegistered)
            UnregisterHotKey(Handle, SpinHotkeyId);
        if (keysShortcutRegistered)
            UnregisterHotKey(Handle, KeysHotkeyId);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage)
        {
            switch (message.WParam.ToInt32())
            {
                case ClickHotkeyId:
                    ToggleClicking();
                    return;
                case SpinHotkeyId:
                    ToggleSpin();
                    return;
                case KeysHotkeyId:
                    ToggleKeys();
                    return;
            }
        }
        base.WndProc(ref message);
    }

    private void ToggleClicking()
    {
        if (timer.Enabled)
        {
            StopClicking("Stopped");
            return;
        }
        // Commit any text still being edited before using the interval.
        ValidateChildren();
        if (holdTime.Value >= interval.Value)
        {
            status.Text = "Hold time must be shorter than the interval.";
            return;
        }
        timer.Interval = (int)interval.Value;
        interval.Enabled = holdTime.Enabled = mouseButton.Enabled = false;
        toggle.Checked = true;
        status.Text = "Clicking at the pointer";
        timer.Start();
    }

    private void StopClicking(string message)
    {
        timer.Stop();
        if (!ReleaseButton())
            message = "Windows blocked the mouse release.";
        interval.Enabled = holdTime.Enabled = mouseButton.Enabled = true;
        toggle.Checked = false;
        status.Text = message;
    }

    private void ClickAtPointer(object sender, EventArgs e)
    {
        if (pressedButton >= 0)
        {
            if (ReleaseButton())
                timer.Interval = (int)(interval.Value - holdTime.Value);
            else
                StopClicking("Windows blocked the mouse release.");
            return;
        }

        // Leave the app's controls accessible while the clicker is running.
        if (Visible && WindowState != FormWindowState.Minimized && Bounds.Contains(Cursor.Position))
            return;

        int button = mouseButton.SelectedIndex;
        if (!SendMouseEvent(MouseFlags[button, 0]))
        {
            StopClicking("Windows blocked the click.");
            return;
        }
        pressedButton = button;
        timer.Interval = (int)holdTime.Value;
    }

    private bool ReleaseButton()
    {
        if (pressedButton < 0)
            return true;
        if (!SendMouseEvent(MouseFlags[pressedButton, 1]))
            return false;
        pressedButton = -1;
        return true;
    }

    private static bool SendMouseEvent(uint flags)
    {
        return SendMouseInput(new MouseInput { Flags = flags });
    }

    private void ToggleSpin()
    {
        if (spinTimer.Enabled)
        {
            StopSpin();
            return;
        }
        ValidateChildren();
        spinToggle.Checked = true;
        spinTimer.Start();
    }

    private void SpinAtPointer(object sender, EventArgs e)
    {
        if (ActiveForm == this)
            return;

        if (!SendMouseInput(new MouseInput { X = (int)spinSpeed.Value, Flags = MoveMouse | MoveWithoutCoalescing }))
        {
            StopSpin();
            status.Text = "Windows blocked spin movement.";
        }
    }

    private void StopSpin()
    {
        spinTimer.Stop();
        spinToggle.Checked = false;
    }

    private static bool SendMouseInput(MouseInput mouse)
    {
        return SendNativeInput(new Input { Data = new InputData { Mouse = mouse } });
    }

    private void ToggleKeys()
    {
        if (keyTimer.Enabled)
        {
            StopKeys("Key repeat stopped.");
            return;
        }
        if (!ReleaseKeys())
        {
            status.Text = "Windows blocked a key release.";
            return;
        }
        ValidateChildren();
        configuredKeys.Clear();
        var seen = new HashSet<Keys>();
        foreach (string entry in repeatKeys.Text.Split(','))
        {
            string name = entry.Trim();
            if (name.Length == 1 && name[0] >= '0' && name[0] <= '9')
                name = "D" + name;
            Keys key;
            if (!Enum.TryParse(name, true, out key) || !Enum.IsDefined(typeof(Keys), key) ||
                key < Keys.Back || key > Keys.OemClear || (key >= Keys.F6 && key <= Keys.F8))
            {
                status.Text = "Enter key names such as E, Space, or 1.";
                return;
            }
            uint scan = MapVirtualKey((uint)key, 4);
            if (scan == 0 || (scan >> 8) > 0xE0)
            {
                status.Text = "Unsupported key: " + entry.Trim();
                return;
            }
            bool extended = scan > 0xFF || (key >= Keys.PageUp && key <= Keys.Down) ||
                key == Keys.Insert || key == Keys.Delete || key == Keys.Divide ||
                key == Keys.RControlKey || key == Keys.RMenu;
            if (seen.Add(key))
                configuredKeys.Add(new KeyboardInput {
                    ScanCode = (ushort)(scan & 0xFF),
                    Flags = ScanCodeFlag | (extended ? ExtendedKeyFlag : 0)
                });
        }

        repeatKeys.Enabled = keyInterval.Enabled = false;
        keysToggle.Checked = true;
        status.Text = "Key repeat active outside this window.";
        keyTimer.Interval = (int)keyInterval.Value;
        keyTimer.Start();
    }

    private void RepeatKeyPresses(object sender, EventArgs e)
    {
        if (heldKeys.Count > 0)
        {
            if (ReleaseKeys())
                keyTimer.Interval = (int)keyInterval.Value - KeyHoldMilliseconds;
            else
                StopKeys("Windows blocked a key release.");
            return;
        }
        if (ActiveForm == this)
            return;

        foreach (KeyboardInput key in configuredKeys)
        {
            if (!SendKeyboardInput(key))
            {
                StopKeys("Windows blocked a repeated key.");
                return;
            }
            heldKeys.Add(key);
        }
        keyTimer.Interval = KeyHoldMilliseconds;
    }

    private void StopKeys(string message)
    {
        keyTimer.Stop();
        if (!ReleaseKeys())
            message = "Windows blocked a key release.";
        repeatKeys.Enabled = keyInterval.Enabled = true;
        keysToggle.Checked = false;
        status.Text = message;
    }

    private bool ReleaseKeys()
    {
        for (int index = heldKeys.Count - 1; index >= 0; index--)
        {
            KeyboardInput key = heldKeys[index];
            key.Flags |= KeyUpFlag;
            if (SendKeyboardInput(key))
                heldKeys.RemoveAt(index);
        }
        return heldKeys.Count == 0;
    }

    private static bool SendKeyboardInput(KeyboardInput key)
    {
        return SendNativeInput(new Input { Type = 1, Data = new InputData { Keyboard = key } });
    }

    private static bool SendNativeInput(Input input)
    {
        var inputs = new[] { input };
        return SendInput(1, inputs, Marshal.SizeOf(typeof(Input))) == 1;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            spinTimer.Dispose();
            keyTimer.Dispose();
            ReleaseButton();
            ReleaseKeys();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
