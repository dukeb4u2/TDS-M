namespace TDSMacroStudio;

internal sealed class TextPromptDialog : Form
{
    private readonly TextBox _value = new();
    public string Value => _value.Text.Trim();

    private TextPromptDialog(string title, string prompt, string initial)
    {
        Text = title;
        ClientSize = new Size(410, 135);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = Color.FromArgb(26, 30, 39);
        ForeColor = Color.White;

        var label = new Label { Text = prompt, Left = 16, Top = 16, Width = 375, Height = 24 };
        _value.SetBounds(16, 43, 375, 28);
        _value.Text = initial;
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 215, Top = 88, Width = 82 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 309, Top = 88, Width = 82 };
        Controls.AddRange([label, _value, ok, cancel]);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    public static string? Show(IWin32Window owner, string title, string prompt, string initial = "")
    {
        using var dialog = new TextPromptDialog(title, prompt, initial);
        return dialog.ShowDialog(owner) == DialogResult.OK && dialog.Value.Length > 0 ? dialog.Value : null;
    }
}

internal sealed class VisionActionDialog : Form
{
    private readonly ComboBox _kind = new();
    private readonly ComboBox _key = new();
    private readonly NumericUpDown _timeout = new();
    private readonly NumericUpDown _pulse = new();
    public MacroAction Result { get; private set; } = new();

    public VisionActionDialog(VisionTemplate template)
    {
        Text = $"Add vision step — {template.Name}";
        ClientSize = new Size(450, 250);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(26, 30, 39);
        ForeColor = Color.White;

        AddLabel("Action", 18, 20);
        _kind.SetBounds(145, 16, 280, 28);
        _kind.DropDownStyle = ComboBoxStyle.DropDownList;
        _kind.Items.AddRange(["Wait until visible", "Find and click", "Hold movement key until visible"]);
        _kind.SelectedIndex = 0;
        _kind.SelectedIndexChanged += (_, _) => UpdateEnabled();

        AddLabel("Timeout (seconds)", 18, 67);
        _timeout.SetBounds(145, 63, 110, 28);
        _timeout.Minimum = 1; _timeout.Maximum = 3600; _timeout.Value = 30;

        AddLabel("Movement key", 18, 114);
        _key.SetBounds(145, 110, 110, 28);
        _key.DropDownStyle = ComboBoxStyle.DropDownList;
        _key.Items.AddRange(["W", "A", "S", "D"]);
        _key.SelectedIndex = 0;

        AddLabel("Pulse (ms)", 275, 114);
        _pulse.SetBounds(355, 110, 70, 28);
        _pulse.Minimum = 30; _pulse.Maximum = 2000; _pulse.Increment = 25; _pulse.Value = 180;

        var explanation = new Label
        {
            Text = "Movement checkpoints require a landmark that becomes visible only when the character reaches the taught position.",
            Left = 18, Top = 151, Width = 408, Height = 35, ForeColor = Color.LightGray
        };
        var ok = new Button { Text = "Add step", DialogResult = DialogResult.OK, Left = 250, Top = 201, Width = 82 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 343, Top = 201, Width = 82 };
        ok.Click += (_, _) => BuildResult(template);
        Controls.AddRange([_kind, _timeout, _key, _pulse, explanation, ok, cancel]);
        AcceptButton = ok;
        CancelButton = cancel;
        UpdateEnabled();
    }

    private void AddLabel(string text, int x, int y) =>
        Controls.Add(new Label { Text = text, Left = x, Top = y, Width = 125, Height = 24 });

    private void UpdateEnabled()
    {
        var enabled = _kind.SelectedIndex == 2;
        _key.Enabled = enabled;
        _pulse.Enabled = enabled;
    }

    private void BuildResult(VisionTemplate template)
    {
        var keys = new[] { Keys.W, Keys.A, Keys.S, Keys.D };
        Result = new MacroAction
        {
            Kind = _kind.SelectedIndex switch
            {
                1 => MacroActionKind.ClickImage,
                2 => MacroActionKind.MoveUntilImage,
                _ => MacroActionKind.WaitForImage
            },
            TemplateId = template.Id,
            TimeoutMs = (int)_timeout.Value * 1000,
            Confidence = template.Confidence,
            VirtualKey = (int)keys[_key.SelectedIndex],
            PulseMs = (int)_pulse.Value
        };
    }
}
