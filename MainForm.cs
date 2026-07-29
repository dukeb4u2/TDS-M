using System.ComponentModel;

namespace TDSMacroStudio;

public sealed class MainForm : Form
{
    private readonly ProfileStore _store = new();
    private readonly VisionService _vision = new();
    private readonly BuiltInAssetStore _builtIns = new();
    private readonly TdsGameDetector _tdsDetector;
    private readonly InputRecorder _recorder;
    private readonly MacroEngine _engine;
    private readonly List<MacroProfile> _profiles = [];
    private readonly List<MacroAction> _recordingBuffer = [];
    private CancellationTokenSource? _runCancellation;
    private bool _loadingProfile;

    private readonly ComboBox _profilePicker = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _gameMode = new();
    private readonly ComboBox _difficulty = new();
    private readonly ComboBox _specialMode = new();
    private readonly ComboBox _squadSize = new();
    private readonly ComboBox _mapPicker = new();
    private readonly ComboBox _strategyOutcome = new();
    private readonly Label _mapInfo = new();
    private readonly CheckBox _glassModifier = new();
    private readonly CheckBox _committedModifier = new();
    private readonly CheckBox _limitationModifier = new();
    private readonly NumericUpDown _teleportWait = new();
    private readonly CheckBox _continuous = new();
    private readonly CheckBox _alwaysOnTop = new();
    private readonly CheckBox _focusRoblox = new();
    private readonly CheckBox _lossMatchOnly = new();
    private readonly NumericUpDown _maxCycles = new();
    private readonly NumericUpDown _endTimeout = new();
    private readonly NumericUpDown _visionPoll = new();
    private readonly ComboBox _phasePicker = new();
    private readonly DataGridView _actionGrid = new();
    private readonly ListBox _templateList = new();
    private readonly Label _winTemplate = new();
    private readonly Label _lossTemplate = new();
    private readonly Label _robloxStatus = new();
    private readonly Label _runStatus = new();
    private readonly TextBox _log = new();
    private readonly Button _recordButton = new();
    private readonly Button _stopButton = new();
    private readonly Button _playPhaseButton = new();
    private readonly Button _runButton = new();
    private readonly Button _mapSelectionTestButton = new();
    private readonly Button _pauseButton = new();
    private readonly Button _miniModeButton = new();
    private readonly Panel _miniPanel = new();
    private readonly Button _miniRecordButton = new();
    private readonly Button _miniRunButton = new();
    private readonly Button _miniPauseButton = new();
    private readonly Button _miniStopButton = new();
    private readonly System.Windows.Forms.Timer _statusTimer = new();
    private Control[] _fullModeControls = [];
    private bool _miniMode;
    private Size _normalClientSize;
    private Size _normalMinimumSize;
    private FormBorderStyle _normalBorderStyle;

    private MacroProfile CurrentProfile => (MacroProfile)_profilePicker.SelectedItem!;
    private MacroPhase CurrentPhase => (MacroPhase)_phasePicker.SelectedItem!;

    public MainForm()
    {
        Text = "TDS Macro Studio";
        MinimumSize = new Size(1050, 700);
        ClientSize = new Size(1180, 780);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(20, 23, 30);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;

        BuildUi();
        _fullModeControls = Controls.Cast<Control>().ToArray();
        _tdsDetector = new TdsGameDetector(_vision, _store, _builtIns);
        _engine = new MacroEngine(_vision, _store, _builtIns, _tdsDetector, Log);
        _recorder = new InputRecorder();
        _recorder.ActionRecorded += action =>
        {
            lock (_recordingBuffer) _recordingBuffer.Add(action);
            if (_recordingBuffer.Count % 100 == 0) Log($"Recording: {_recordingBuffer.Count} events");
        };
        _recorder.RecordHotkeyPressed += () => SafeBegin(StartRecording);
        _recorder.StopHotkeyPressed += () => SafeBegin(StopEverything);
        _recorder.RunHotkeyPressed += () => SafeBegin(RunWorkflow);
        _recorder.PanicHotkeyPressed += () => SafeBegin(Panic);
        BuildMiniToolbar();

        LoadProfiles();
        _statusTimer.Interval = 2_000;
        _statusTimer.Tick += (_, _) => UpdateRobloxStatus();
        _statusTimer.Start();
        UpdateRobloxStatus();
        FormClosing += OnFormClosing;
    }

    private void BuildUi()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.FromArgb(27, 32, 42) };
        var title = new Label
        {
            Text = "TDS MACRO STUDIO",
            Font = new Font("Segoe UI Semibold", 17f),
            AutoSize = true,
            Left = 18,
            Top = 10
        };
        var subtitle = new Label
        {
            Text = "Recorded input + live screen recognition + win/loss recovery",
            AutoSize = true,
            Left = 20,
            Top = 40,
            ForeColor = Color.FromArgb(165, 177, 198)
        };
        _robloxStatus.AutoSize = true;
        _robloxStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _robloxStatus.Location = new Point(ClientSize.Width - 190, 24);
        header.Resize += (_, _) => _robloxStatus.Left = header.ClientSize.Width - _robloxStatus.Width - 20;
        header.Controls.AddRange([title, subtitle, _robloxStatus]);
        Controls.Add(header);

        var root = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            IsSplitterFixed = false,
            Panel1MinSize = 270,
            BackColor = Color.FromArgb(42, 47, 58),
            Padding = new Padding(10)
        };
        Controls.Add(root);
        root.BringToFront();

        BuildSettingsPanel(root.Panel1);
        BuildMainTabs(root.Panel2);
        Shown += (_, _) => root.SplitterDistance = 285;
    }

    private void BuildSettingsPanel(Control parent)
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(24, 28, 37) };
        parent.Controls.Add(panel);
        var y = 14;
        AddSection(panel, "MACRO PROFILE", ref y);
        AddLabel(panel, "Saved macro", ref y);
        _profilePicker.SetBounds(14, y, 245, 30);
        _profilePicker.DropDownStyle = ComboBoxStyle.DropDownList;
        _profilePicker.SelectedIndexChanged += (_, _) => ProfileChanged();
        panel.Controls.Add(_profilePicker);
        y += 38;
        var profileButtons = new FlowLayoutPanel
        {
            Left = 10, Top = y, Width = 255, Height = 35, WrapContents = false
        };
        profileButtons.Controls.Add(MakeButton("New", (_, _) => NewProfile(), 56));
        profileButtons.Controls.Add(MakeButton("Save", (_, _) => SaveCurrent(), 56, true));
        profileButtons.Controls.Add(MakeButton("Import", (_, _) => ImportProfile(), 60));
        profileButtons.Controls.Add(MakeButton("Export", (_, _) => ExportProfile(), 60));
        panel.Controls.Add(profileButtons);
        y += 43;

        AddLabel(panel, "Profile name", ref y);
        AddControl(panel, _name, ref y);
        AddSection(panel, "TDS RUN SETUP", ref y);
        AddLabel(panel, "Game mode", ref y);
        _gameMode.Items.AddRange(["Hardcore", "Survival", "Special Modes"]);
        _gameMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _gameMode.SelectedIndexChanged += (_, _) => RefreshTdsOptions();
        AddControl(panel, _gameMode, ref y);
        AddLabel(panel, "Survival difficulty", ref y);
        _difficulty.Items.AddRange(["Easy", "Casual", "Intermediate", "Molten", "Fallen", "Frost"]);
        _difficulty.DropDownStyle = ComboBoxStyle.DropDownList;
        AddControl(panel, _difficulty, ref y);
        AddLabel(panel, "Special mode", ref y);
        _specialMode.Items.AddRange(["Badlands II", "Polluted Wasteland II", "Pizza Party"]);
        _specialMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _specialMode.SelectedIndexChanged += (_, _) => RefreshTdsOptions();
        AddControl(panel, _specialMode, ref y);
        AddLabel(panel, "Squad size", ref y);
        _squadSize.Items.AddRange(["Solo", "Duo", "Trio", "Quad"]);
        _squadSize.DropDownStyle = ComboBoxStyle.DropDownList;
        AddControl(panel, _squadSize, ref y);
        AddLabel(panel, "VIP override map", ref y);
        _mapPicker.DropDownStyle = ComboBoxStyle.DropDownList;
        _mapPicker.SelectedIndexChanged += (_, _) => UpdateMapInfo();
        AddControl(panel, _mapPicker, ref y);
        _mapInfo.SetBounds(14, y, 245, 37);
        _mapInfo.ForeColor = Color.FromArgb(176, 207, 229);
        panel.Controls.Add(_mapInfo);
        y += 40;
        AddLabel(panel, "Strategy result", ref y);
        _strategyOutcome.Items.AddRange(["Win", "Loss"]);
        _strategyOutcome.DropDownStyle = ComboBoxStyle.DropDownList;
        _strategyOutcome.SelectedIndexChanged += (_, _) => RefreshModifierState();
        AddControl(panel, _strategyOutcome, ref y);

        AddLabel(panel, "Win-only modifiers", ref y);
        _glassModifier.Text = "Glass (+10%)";
        AddCheck(panel, _glassModifier, ref y);
        _committedModifier.Text = "Committed (+10%)";
        AddCheck(panel, _committedModifier, ref y);
        _limitationModifier.Text = "Limitation (+10%)";
        AddCheck(panel, _limitationModifier, ref y);
        AddLabel(panel, "Teleport wait (seconds)", ref y);
        _teleportWait.Minimum = 1; _teleportWait.Maximum = 120; _teleportWait.Value = 8;
        AddControl(panel, _teleportWait, ref y);

        AddSection(panel, "LOOP AND RECOVERY", ref y);
        _continuous.Text = "Continuous mode";
        AddCheck(panel, _continuous, ref y);
        _alwaysOnTop.Text = "Keep app always on top";
        _alwaysOnTop.CheckedChanged += (_, _) => { if (!_loadingProfile) TopMost = _alwaysOnTop.Checked; };
        AddCheck(panel, _alwaysOnTop, ref y);
        _focusRoblox.Text = "Focus Roblox before playback";
        AddCheck(panel, _focusRoblox, ref y);
        _lossMatchOnly.Text = "On loss: retry match only";
        AddCheck(panel, _lossMatchOnly, ref y);

        AddLabel(panel, "Max wins (0 = unlimited)", ref y);
        _maxCycles.Minimum = 0; _maxCycles.Maximum = 99999;
        AddControl(panel, _maxCycles, ref y);
        AddLabel(panel, "End-screen timeout (minutes)", ref y);
        _endTimeout.Minimum = 1; _endTimeout.Maximum = 240; _endTimeout.Value = 120;
        AddControl(panel, _endTimeout, ref y);
        AddLabel(panel, "Vision scan interval (ms)", ref y);
        _visionPoll.Minimum = 100; _visionPoll.Maximum = 5000; _visionPoll.Increment = 50; _visionPoll.Value = 350;
        AddControl(panel, _visionPoll, ref y);

        AddSection(panel, "GLOBAL CONTROLS", ref y);
        var hotkeys = new Label
        {
            Text = "F6  Record selected phase\nF7  Stop recording / playback\nF8  Run complete workflow\nF9  PANIC — release all keys",
            Left = 14,
            Top = y,
            Width = 250,
            Height = 82,
            ForeColor = Color.FromArgb(195, 205, 224)
        };
        panel.Controls.Add(hotkeys);
    }

    private void BuildMainTabs(Control parent)
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 7) };
        var record = new TabPage("Record & edit") { BackColor = Color.FromArgb(24, 28, 37), ForeColor = Color.White };
        var vision = new TabPage("Vision & workflow") { BackColor = Color.FromArgb(24, 28, 37), ForeColor = Color.White };
        var instructions = new TabPage("How it works") { BackColor = Color.FromArgb(24, 28, 37), ForeColor = Color.White };
        tabs.TabPages.AddRange([record, vision, instructions]);
        parent.Controls.Add(tabs);
        BuildRecordTab(record);
        BuildVisionTab(vision);
        BuildInstructionsTab(instructions);
    }

    private void BuildRecordTab(Control tab)
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            Padding = new Padding(8),
            WrapContents = false
        };
        toolbar.Controls.Add(new Label { Text = "Phase", AutoSize = true, Margin = new Padding(2, 8, 4, 0) });
        _phasePicker.Width = 125;
        _phasePicker.DropDownStyle = ComboBoxStyle.DropDownList;
        _phasePicker.Items.AddRange(
            [MacroPhase.Align, MacroPhase.Match, MacroPhase.LossRecovery]);
        _phasePicker.SelectedIndex = 0;
        _phasePicker.SelectedIndexChanged += (_, _) => RefreshActions();
        toolbar.Controls.Add(_phasePicker);
        ConfigureButton(_recordButton, "● Record (F6)", (_, _) => StartRecording(), 112, Color.FromArgb(177, 53, 74));
        ConfigureButton(_stopButton, "■ Stop (F7)", (_, _) => StopEverything(), 98);
        ConfigureButton(_playPhaseButton, "▶ Play phase", async (_, _) => await RunSelectedPhase(), 105, Color.FromArgb(40, 112, 178));
        toolbar.Controls.AddRange([_recordButton, _stopButton, _playPhaseButton]);
        tab.Controls.Add(toolbar);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 47,
            Padding = new Padding(8),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        bottom.Controls.Add(MakeButton("Clear phase", (_, _) => ClearPhase(), 92));
        bottom.Controls.Add(MakeButton("Delete action", (_, _) => DeleteAction(), 100));
        bottom.Controls.Add(MakeButton("Move down", (_, _) => MoveAction(1), 90));
        bottom.Controls.Add(MakeButton("Move up", (_, _) => MoveAction(-1), 80));
        tab.Controls.Add(bottom);

        _actionGrid.Dock = DockStyle.Fill;
        _actionGrid.BackgroundColor = Color.FromArgb(18, 21, 28);
        _actionGrid.BorderStyle = BorderStyle.None;
        _actionGrid.AutoGenerateColumns = false;
        _actionGrid.AllowUserToAddRows = false;
        _actionGrid.AllowUserToDeleteRows = false;
        _actionGrid.ReadOnly = true;
        _actionGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _actionGrid.MultiSelect = false;
        _actionGrid.RowHeadersVisible = false;
        _actionGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Delay", DataPropertyName = "DelayMs", Width = 75 });
        _actionGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", DataPropertyName = "Kind", Width = 125 });
        _actionGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Details", DataPropertyName = "Summary", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        tab.Controls.Add(_actionGrid);
        _actionGrid.BringToFront();
    }

    private void BuildVisionTab(Control tab)
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            BackColor = Color.FromArgb(42, 47, 58)
        };
        tab.Controls.Add(split);
        var left = split.Panel1;
        left.Padding = new Padding(10);
        left.Controls.Add(new Label
        {
            Text = "VISION TEMPLATES",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font(Font, FontStyle.Bold)
        });
        _templateList.Dock = DockStyle.Top;
        _templateList.Height = 250;
        _templateList.DisplayMember = nameof(VisionTemplate.Display);
        _templateList.BackColor = Color.FromArgb(18, 21, 28);
        _templateList.ForeColor = Color.White;
        left.Controls.Add(_templateList);
        _templateList.BringToFront();

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 112,
            Padding = new Padding(0, 8, 0, 0)
        };
        buttons.Controls.Add(MakeButton("Capture template", async (_, _) => await CaptureTemplate(), 145, true));
        buttons.Controls.Add(MakeButton("Test selected", async (_, _) => await TestTemplate(), 145));
        buttons.Controls.Add(MakeButton("Add step to phase", (_, _) => AddVisionStep(), 145));
        buttons.Controls.Add(MakeButton("Use as WIN", (_, _) => AssignTerminal(true), 145));
        buttons.Controls.Add(MakeButton("Use as LOSS", (_, _) => AssignTerminal(false), 145));
        left.Controls.Add(buttons);
        buttons.BringToFront();

        var assignment = new Panel { Dock = DockStyle.Top, Height = 90 };
        assignment.Controls.Add(new Label { Text = "Win:", Left = 0, Top = 12, Width = 40 });
        _winTemplate.SetBounds(45, 12, 275, 24);
        assignment.Controls.Add(_winTemplate);
        assignment.Controls.Add(new Label { Text = "Loss:", Left = 0, Top = 46, Width = 40 });
        _lossTemplate.SetBounds(45, 46, 275, 24);
        assignment.Controls.Add(_lossTemplate);
        left.Controls.Add(assignment);
        assignment.BringToFront();

        var right = split.Panel2;
        right.Padding = new Padding(10);
        var runBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 96,
            Padding = new Padding(0, 6, 0, 0),
            WrapContents = true
        };
        ConfigureButton(_mapSelectionTestButton, "TEST → MAP SELECT",
            (_, _) => RunToMapSelection(), 178, Color.FromArgb(55, 111, 174));
        ConfigureButton(_runButton, "▶ RUN WORKFLOW (F8)", (_, _) => RunWorkflow(), 175, Color.FromArgb(32, 135, 96));
        ConfigureButton(_pauseButton, "⏸ PAUSE", (_, _) => TogglePause(), 92, Color.FromArgb(151, 102, 35));
        ConfigureButton(_miniModeButton, "MINI MODE", (_, _) => EnterMiniMode(), 88, Color.FromArgb(70, 79, 98));
        var panic = MakeButton("PANIC (F9)", (_, _) => Panic(), 105, false, Color.FromArgb(177, 53, 74));
        _runStatus.AutoSize = true;
        _runStatus.Margin = new Padding(15, 9, 0, 0);
        runBar.Controls.AddRange(
            [_mapSelectionTestButton, _runButton, _pauseButton, _miniModeButton, panic, _runStatus]);
        right.Controls.Add(runBar);
        var logTitle = new Label { Text = "RUN LOG", Dock = DockStyle.Top, Height = 27, Font = new Font(Font, FontStyle.Bold) };
        right.Controls.Add(logTitle);
        logTitle.BringToFront();
        _log.Dock = DockStyle.Fill;
        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.BackColor = Color.FromArgb(14, 17, 23);
        _log.ForeColor = Color.FromArgb(184, 225, 205);
        _log.Font = new Font("Cascadia Mono", 9f);
        right.Controls.Add(_log);
        _log.BringToFront();
        Shown += (_, _) =>
        {
            split.Panel1MinSize = 330;
            split.SplitterDistance = 350;
        };
    }

    private static void BuildInstructionsTab(Control tab)
    {
        var text = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(24, 28, 37),
            ForeColor = Color.FromArgb(215, 220, 232),
            Font = new Font("Segoe UI", 10.5f),
            Text = """
            QUICK START

            1. Open Roblox and join Tower Defense Simulator.
            2. Choose Hardcore, Survival, or Special Modes, then the difficulty/mode,
               squad size, map, strategy result, and any unlocked win modifiers.
            3. Lobby automation is built in. The app clicks Play, mode, difficulty,
               squad, navigates to the VIP computer, selects the map/modifiers, and readies.
            4. Record Align for the actual map-spawn movement and camera setup.
            5. Record Match for tower placement, upgrades, abilities, and selling.
            6. Record LossRecovery for the button(s) that restart the same match.
            7. Capture distinct WIN and LOSS screen images and assign them.
            8. Save, then press F8. F9 always cancels and releases held keys.

            RANDOM SPAWNS

            A screen macro cannot read Roblox's hidden 3D world coordinates. To make alignment reliable,
            teach one or more visual checkpoints. Stand at the desired checkpoint, capture a distinct
            landmark/UI image, then add “Hold movement key until visible” to the Align phase. A landmark
            must become reliably visible at that checkpoint; otherwise no pixel-only recorder can promise
            exact positioning.

            AUTOMATIC LOBBY

            Lobby and MapRoute are not recording phases. The app uses the built-in computer landmark and
            E-prompt images to move toward the VIP override, then presses E, filters by map difficulty,
            recognizes the selected map icon, optionally votes for Glass/Committed/Limitation on winning
            strategies, and clicks Ready. Keep the default selection-world camera direction.

            MINI MODE

            Mini Mode turns the app into a small always-on-top toolbar with Record, Run, Pause/Resume,
            Stop, and Expand. Pausing releases held movement keys and freezes playback timers.

            RECORDING

            Mouse positions are stored relative to the Roblox client, so a saved macro tolerates window
            movement and resolution changes. For vision matching, keep the same Roblox UI scale and graphics
            settings used when templates were captured. Use small, unique text/buttons rather than a large
            animated area.

            IMPORTANT

            The macro uses the one real Windows mouse/keyboard session. It needs Roblox in the foreground,
            and you cannot simultaneously use that same cursor normally while it runs. Automation may be
            restricted by Roblox or the game; use it at your own risk.
            """
        };
        tab.Controls.Add(text);
    }

    private void LoadProfiles()
    {
        _profiles.AddRange(_store.LoadAll());
        if (_profiles.Count == 0) _profiles.Add(new MacroProfile());
        RebindProfiles(_profiles[0]);
    }

    private void RebindProfiles(MacroProfile selected)
    {
        _loadingProfile = true;
        _profilePicker.DataSource = null;
        _profilePicker.DataSource = _profiles.OrderBy(p => p.Name).ToList();
        _profilePicker.SelectedItem = selected;
        _loadingProfile = false;
        ShowProfile(selected);
    }

    private void ProfileChanged()
    {
        if (_loadingProfile || _profilePicker.SelectedItem is not MacroProfile profile) return;
        ShowProfile(profile);
    }

    private void ShowProfile(MacroProfile profile)
    {
        _loadingProfile = true;
        profile.Normalize();
        _name.Text = profile.Name;
        _gameMode.SelectedItem = _gameMode.Items.Contains(profile.GameMode) ? profile.GameMode : "Survival";
        _difficulty.SelectedItem = _difficulty.Items.Contains(profile.Difficulty) ? profile.Difficulty : "Frost";
        _specialMode.SelectedItem = _specialMode.Items.Contains(profile.SpecialMode) ? profile.SpecialMode : "Badlands II";
        _squadSize.SelectedItem = _squadSize.Items.Contains(profile.SquadSize) ? profile.SquadSize : "Solo";
        _strategyOutcome.SelectedItem = _strategyOutcome.Items.Contains(profile.StrategyOutcome) ? profile.StrategyOutcome : "Win";
        _glassModifier.Checked = profile.UseGlassModifier;
        _committedModifier.Checked = profile.UseCommittedModifier;
        _limitationModifier.Checked = profile.UseLimitationModifier;
        _teleportWait.Value = Math.Clamp(profile.TeleportWaitMs / 1000, 1, (int)_teleportWait.Maximum);
        RefreshTdsOptions(profile.MapName);
        _continuous.Checked = profile.Continuous;
        _alwaysOnTop.Checked = profile.AlwaysOnTop;
        _focusRoblox.Checked = profile.FocusRoblox;
        _lossMatchOnly.Checked = profile.LossReplaysMatchOnly;
        _maxCycles.Value = Math.Clamp(profile.MaxCycles, 0, (int)_maxCycles.Maximum);
        _endTimeout.Value = Math.Clamp(profile.EndStateTimeoutMs / 60_000, 1, (int)_endTimeout.Maximum);
        _visionPoll.Value = Math.Clamp(profile.VisionPollMs, (int)_visionPoll.Minimum, (int)_visionPoll.Maximum);
        TopMost = profile.AlwaysOnTop;
        _loadingProfile = false;
        RefreshActions();
        RefreshTemplates();
    }

    private void PullProfile()
    {
        var profile = CurrentProfile;
        profile.Name = string.IsNullOrWhiteSpace(_name.Text) ? "Unnamed Macro" : _name.Text.Trim();
        profile.GameMode = _gameMode.Text;
        profile.Difficulty = _difficulty.Text;
        profile.SpecialMode = _specialMode.Text;
        profile.SquadSize = _squadSize.Text;
        profile.StrategyOutcome = _strategyOutcome.Text;
        profile.UseSmartLobby = true;
        profile.UseVipOverride = true;
        profile.UseGlassModifier = _glassModifier.Checked;
        profile.UseCommittedModifier = _committedModifier.Checked;
        profile.UseLimitationModifier = _limitationModifier.Checked;
        profile.TeleportWaitMs = (int)_teleportWait.Value * 1000;
        if (profile.GameMode.Equals("Special Modes", StringComparison.OrdinalIgnoreCase))
        {
            profile.MapName = profile.SpecialMode;
            profile.MapDifficulty = "Insane";
        }
        else if (_mapPicker.SelectedItem is MapDefinition selectedMap)
        {
            profile.MapName = selectedMap.Name;
            profile.MapDifficulty = selectedMap.Difficulty;
        }
        profile.Continuous = _continuous.Checked;
        profile.AlwaysOnTop = _alwaysOnTop.Checked;
        profile.FocusRoblox = _focusRoblox.Checked;
        profile.LossReplaysMatchOnly = _lossMatchOnly.Checked;
        profile.MaxCycles = (int)_maxCycles.Value;
        profile.EndStateTimeoutMs = (int)_endTimeout.Value * 60_000;
        profile.VisionPollMs = (int)_visionPoll.Value;
    }

    private void RefreshTdsOptions(string? preferredMap = null)
    {
        if (_gameMode.SelectedItem is null && _gameMode.Items.Count > 0)
            _gameMode.SelectedItem = "Survival";
        if (_difficulty.SelectedItem is null && _difficulty.Items.Count > 0)
            _difficulty.SelectedItem = "Frost";
        if (_specialMode.SelectedItem is null && _specialMode.Items.Count > 0)
            _specialMode.SelectedItem = "Badlands II";
        if (_squadSize.SelectedItem is null && _squadSize.Items.Count > 0)
            _squadSize.SelectedItem = "Solo";
        if (_strategyOutcome.SelectedItem is null && _strategyOutcome.Items.Count > 0)
            _strategyOutcome.SelectedItem = "Win";

        var mode = _gameMode.Text;
        var hardcore = mode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase);
        var survival = mode.Equals("Survival", StringComparison.OrdinalIgnoreCase);
        var special = mode.Equals("Special Modes", StringComparison.OrdinalIgnoreCase);
        _difficulty.Enabled = survival;
        _specialMode.Enabled = special;
        _mapPicker.Enabled = !special;
        if (hardcore && _squadSize.Text == "Quad") _squadSize.SelectedItem = "Solo";

        if (special)
        {
            _mapPicker.DataSource = null;
            _mapInfo.Text = $"{_specialMode.Text} • unique map • modifiers skipped";
        }
        else
        {
            var selectedName = preferredMap ??
                (_mapPicker.SelectedItem as MapDefinition)?.Name;
            var source = (hardcore ? _builtIns.Maps.HardcoreMaps : _builtIns.Maps.RegularMaps)
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _mapPicker.DataSource = null;
            _mapPicker.DataSource = source;
            if (!string.IsNullOrWhiteSpace(selectedName))
            {
                var match = source.FirstOrDefault(m => m.Name.Equals(selectedName,
                    StringComparison.OrdinalIgnoreCase));
                if (match is not null) _mapPicker.SelectedItem = match;
            }
            if (_mapPicker.SelectedIndex < 0 && source.Count > 0) _mapPicker.SelectedIndex = 0;
            UpdateMapInfo();
        }
        RefreshModifierState();
    }

    private void UpdateMapInfo()
    {
        if (_mapPicker.SelectedItem is not MapDefinition map) return;
        _mapInfo.Text = $"{map.Difficulty} map • {BuiltInAssetStore.RewardScale(map.Difficulty):0.##}x map reward";
    }

    private void RefreshModifierState()
    {
        var enabled = _strategyOutcome.Text.Equals("Win", StringComparison.OrdinalIgnoreCase) &&
            !_gameMode.Text.Equals("Special Modes", StringComparison.OrdinalIgnoreCase);
        _glassModifier.Enabled = enabled;
        _committedModifier.Enabled = enabled;
        _limitationModifier.Enabled = enabled;
    }

    private void SaveCurrent()
    {
        PullProfile();
        _store.Save(CurrentProfile);
        Log($"Saved profile: {CurrentProfile.Name}");
        RebindProfiles(CurrentProfile);
    }

    private void NewProfile()
    {
        var profile = new MacroProfile { Name = $"TDS Macro {_profiles.Count + 1}" };
        _profiles.Add(profile);
        RebindProfiles(profile);
        Log("Created a new macro profile.");
    }

    private void ImportProfile()
    {
        using var dialog = new OpenFileDialog { Filter = "TDS macro package (*.tdsmacro.zip;*.zip)|*.tdsmacro.zip;*.zip" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var profile = _store.ImportProfile(dialog.FileName);
            _profiles.Add(profile);
            RebindProfiles(profile);
            Log($"Imported {profile.Name}");
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void ExportProfile()
    {
        SaveCurrent();
        using var dialog = new SaveFileDialog
        {
            Filter = "TDS macro package (*.tdsmacro.zip)|*.tdsmacro.zip",
            FileName = SanitizeFileName(CurrentProfile.Name) + ".tdsmacro.zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _store.ExportProfile(CurrentProfile, dialog.FileName);
            Log($"Exported macro package: {dialog.FileName}");
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private async void StartRecording()
    {
        if (_recorder.IsRecording || _engine.IsRunning) return;
        if (!NativeMethods.TryGetRobloxClient(out _, out _))
        {
            ShowError("Open Tower Defense Simulator in the Roblox desktop client before recording.");
            return;
        }
        var actions = CurrentProfile.Phases[CurrentPhase];
        if (actions.Count > 0)
        {
            var choice = MessageBox.Show(this, $"Replace the existing {CurrentPhase} recording?\n\nYes = replace, No = append",
                "Record phase", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (choice == DialogResult.Cancel) return;
            if (choice == DialogResult.Yes) actions.Clear();
        }
        lock (_recordingBuffer) _recordingBuffer.Clear();
        PrepareAutomationWindow();
        await Task.Delay(500);
        var detection = _tdsDetector.Detect(allowRecentValidation: false);
        if (!detection.IsTds)
        {
            RestoreApplicationWindow();
            ShowError("Roblox is open, but Tower Defense Simulator was not recognized. " +
                      "Show the TDS game window—not the Roblox home screen—and try again.");
            return;
        }
        _recorder.Start();
        Log($"Recording {CurrentPhase}. Press F7 to stop.");
        UpdateButtons();
    }

    private void StopRecording()
    {
        if (!_recorder.IsRecording) return;
        _recorder.Stop();
        List<MacroAction> captured;
        lock (_recordingBuffer) captured = _recordingBuffer.ToList();
        CurrentProfile.Phases[CurrentPhase].AddRange(captured);
        RestoreApplicationWindow();
        RefreshActions();
        Log($"Stopped recording {CurrentPhase}: {captured.Count} event(s) captured.");
        UpdateButtons();
    }

    private void StopEverything()
    {
        if (_recorder.IsRecording) StopRecording();
        if (_engine.IsRunning) Panic();
    }

    private async Task RunSelectedPhase()
    {
        if (_recorder.IsRecording || _engine.IsRunning) return;
        PullProfile();
        _runCancellation = new CancellationTokenSource();
        if (!_miniMode) WindowState = FormWindowState.Minimized;
        UpdateButtons();
        try
        {
            await _engine.RunPhaseAsync(CurrentProfile, CurrentPhase, false, _runCancellation.Token);
            Log($"{CurrentPhase} playback complete.");
        }
        catch (OperationCanceledException) { Log("Phase playback cancelled."); }
        catch (Exception ex) { Log("ERROR: " + ex.Message); ShowError(ex.Message); }
        finally
        {
            InputPlayer.ReleaseSafetyKeys();
            _runCancellation.Dispose();
            _runCancellation = null;
            RestoreApplicationWindow();
            UpdateButtons();
        }
    }

    private async void RunToMapSelection()
    {
        if (_recorder.IsRecording || _engine.IsRunning) return;
        PullProfile();
        _store.Save(CurrentProfile);
        _runCancellation = new CancellationTokenSource();
        if (!_miniMode) WindowState = FormWindowState.Minimized;
        UpdateButtons();
        try
        {
            await _engine.NavigateToMapSelectionAsync(CurrentProfile, _runCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            Log("Map-selection navigation cancelled.");
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            ShowError(ex.Message);
        }
        finally
        {
            _runCancellation.Dispose();
            _runCancellation = null;
            RestoreApplicationWindow();
            UpdateButtons();
        }
    }

    private async void RunWorkflow()
    {
        if (_recorder.IsRecording || _engine.IsRunning) return;
        PullProfile();
        _store.Save(CurrentProfile);
        _runCancellation = new CancellationTokenSource();
        if (!_miniMode) WindowState = FormWindowState.Minimized;
        UpdateButtons();
        try
        {
            await _engine.RunWorkflowAsync(CurrentProfile, _runCancellation.Token);
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            ShowError(ex.Message);
        }
        finally
        {
            _runCancellation.Dispose();
            _runCancellation = null;
            RestoreApplicationWindow();
            UpdateButtons();
        }
    }

    private void Panic()
    {
        _recorder.Stop();
        _runCancellation?.Cancel();
        InputPlayer.ReleaseSafetyKeys();
        RestoreApplicationWindow();
        Log("PANIC STOP: playback cancelled and movement/mouse buttons released.");
        UpdateButtons();
    }

    private async Task CaptureTemplate()
    {
        if (_recorder.IsRecording || _engine.IsRunning) return;
        var name = TextPromptDialog.Show(this, "Capture vision template", "Template name (example: Victory button):");
        if (name is null) return;
        if (!NativeMethods.TryGetRobloxClient(out _, out _))
        {
            ShowError("Open Tower Defense Simulator and show the screen you want to capture first.");
            return;
        }
        PrepareAutomationWindow();
        await Task.Delay(650);
        var detection = _tdsDetector.Detect(allowRecentValidation: false);
        if (!detection.IsTds)
        {
            RestoreApplicationWindow();
            ShowError("Roblox is open, but the visible window was not recognized as Tower Defense Simulator.");
            return;
        }
        var client = detection.ClientBounds;
        var capture = CaptureOverlay.Pick(this);
        RestoreApplicationWindow();
        if (capture is null) return;
        using (capture.Bitmap)
        {
            var template = new VisionTemplate { Name = name };
            template.FileName = _store.SaveTemplate(CurrentProfile, template.Id, capture.Bitmap);
            template.ReferenceClientWidth = client.Width;
            template.ReferenceClientHeight = client.Height;
            ApplyPaddedSearchRegion(template, capture.ScreenRectangle, client);
            CurrentProfile.Templates.Add(template);
            _store.Save(CurrentProfile);
            RefreshTemplates();
            _templateList.SelectedItem = template;
            Log($"Captured template {template.Name} ({capture.Bitmap.Width}×{capture.Bitmap.Height}).");
        }
    }

    private async Task TestTemplate()
    {
        if (_templateList.SelectedItem is not VisionTemplate template) return;
        PrepareAutomationWindow();
        await Task.Delay(400);
        try
        {
            var match = await Task.Run(() => _vision.Find(CurrentProfile, template, _store));
            Log(match.Found
                ? $"TEST PASS: {template.Name} found at {match.Score:P1}."
                : $"TEST MISS: {template.Name}; best match {match.Score:P1}, needs {template.Confidence:P0}.");
            MessageBox.Show(this,
                match.Found ? $"Found at {match.Score:P1}" : $"Not found. Best score: {match.Score:P1}\nRequired: {template.Confidence:P0}",
                template.Name, MessageBoxButtons.OK,
                match.Found ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally
        {
            RestoreApplicationWindow();
        }
    }

    private void AddVisionStep()
    {
        if (_templateList.SelectedItem is not VisionTemplate template)
        {
            ShowError("Select a vision template first.");
            return;
        }
        using var dialog = new VisionActionDialog(template);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var actions = CurrentProfile.Phases[CurrentPhase];
        var index = _actionGrid.SelectedRows.Count > 0 ? _actionGrid.SelectedRows[0].Index + 1 : actions.Count;
        actions.Insert(Math.Clamp(index, 0, actions.Count), dialog.Result);
        RefreshActions(index);
        Log($"Added {dialog.Result.Kind} to {CurrentPhase}.");
    }

    private void AssignTerminal(bool win)
    {
        if (_templateList.SelectedItem is not VisionTemplate template)
        {
            ShowError("Select a vision template first.");
            return;
        }
        if (win) CurrentProfile.WinTemplateId = template.Id;
        else CurrentProfile.LossTemplateId = template.Id;
        RefreshTemplates();
        SaveCurrent();
    }

    private void RefreshActions(int selectIndex = -1)
    {
        if (_profilePicker.SelectedItem is not MacroProfile profile ||
            _phasePicker.SelectedItem is not MacroPhase phase) return;
        var binding = new BindingList<MacroAction>(profile.Phases[phase]);
        _actionGrid.DataSource = binding;
        if (selectIndex >= 0 && selectIndex < _actionGrid.Rows.Count)
            _actionGrid.Rows[selectIndex].Selected = true;
    }

    private void RefreshTemplates()
    {
        if (_profilePicker.SelectedItem is not MacroProfile profile) return;
        var selected = _templateList.SelectedItem as VisionTemplate;
        _templateList.DataSource = null;
        _templateList.DataSource = profile.Templates.ToList();
        if (selected is not null) _templateList.SelectedItem = selected;
        _winTemplate.Text = profile.Templates.FirstOrDefault(t => t.Id == profile.WinTemplateId)?.Name ?? "(not set)";
        _lossTemplate.Text = profile.Templates.FirstOrDefault(t => t.Id == profile.LossTemplateId)?.Name ?? "(not set)";
    }

    private void DeleteAction()
    {
        if (_actionGrid.SelectedRows.Count == 0) return;
        var index = _actionGrid.SelectedRows[0].Index;
        var actions = CurrentProfile.Phases[CurrentPhase];
        if (index >= 0 && index < actions.Count) actions.RemoveAt(index);
        RefreshActions(Math.Min(index, actions.Count - 1));
    }

    private void MoveAction(int direction)
    {
        if (_actionGrid.SelectedRows.Count == 0) return;
        var index = _actionGrid.SelectedRows[0].Index;
        var target = index + direction;
        var actions = CurrentProfile.Phases[CurrentPhase];
        if (index < 0 || target < 0 || target >= actions.Count) return;
        (actions[index], actions[target]) = (actions[target], actions[index]);
        RefreshActions(target);
    }

    private void ClearPhase()
    {
        if (MessageBox.Show(this, $"Clear every action in {CurrentPhase}?", "Clear phase",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        CurrentProfile.Phases[CurrentPhase].Clear();
        RefreshActions();
    }

    private void BuildMiniToolbar()
    {
        _miniPanel.Dock = DockStyle.Fill;
        _miniPanel.BackColor = Color.FromArgb(20, 23, 30);
        _miniPanel.Padding = new Padding(5);
        _miniPanel.Visible = false;

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(1)
        };
        ConfigureButton(_miniRecordButton, "● REC", (_, _) => StartRecording(), 64,
            Color.FromArgb(177, 53, 74));
        ConfigureButton(_miniRunButton, "▶ RUN", (_, _) => RunWorkflow(), 64,
            Color.FromArgb(32, 135, 96));
        ConfigureButton(_miniPauseButton, "PAUSE", (_, _) => TogglePause(), 58,
            Color.FromArgb(151, 102, 35));
        ConfigureButton(_miniStopButton, "■ STOP", (_, _) => StopEverything(), 66,
            Color.FromArgb(90, 99, 119));
        var expand = MakeButton("EXPAND", (_, _) => ExitMiniMode(), 72, false,
            Color.FromArgb(57, 104, 153));
        foreach (var button in new[] { _miniRecordButton, _miniRunButton, _miniPauseButton,
                     _miniStopButton, expand })
        {
            button.Height = 31;
            button.Margin = new Padding(2, 1, 2, 1);
        }
        bar.Controls.AddRange([_miniRecordButton, _miniRunButton, _miniPauseButton,
            _miniStopButton, expand]);
        _miniPanel.Controls.Add(bar);
        Controls.Add(_miniPanel);
        _miniPanel.BringToFront();
    }

    private void EnterMiniMode()
    {
        if (_miniMode) return;
        _miniMode = true;
        _normalClientSize = ClientSize;
        _normalMinimumSize = MinimumSize;
        _normalBorderStyle = FormBorderStyle;
        foreach (var control in _fullModeControls) control.Visible = false;
        _miniPanel.Visible = true;
        _miniPanel.BringToFront();
        MinimumSize = Size.Empty;
        WindowState = FormWindowState.Normal;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        MaximizeBox = false;
        Text = $"TDS Mini — recording phase: {CurrentPhase}";
        ClientSize = new Size(360, 45);
        TopMost = true;
        UpdateButtons();
    }

    internal void StartInMiniMode() => EnterMiniMode();

    private void ExitMiniMode()
    {
        if (!_miniMode) return;
        _miniMode = false;
        _miniPanel.Visible = false;
        FormBorderStyle = _normalBorderStyle;
        MaximizeBox = true;
        MinimumSize = _normalMinimumSize;
        ClientSize = _normalClientSize;
        Text = "TDS Macro Studio";
        foreach (var control in _fullModeControls) control.Visible = true;
        TopMost = _alwaysOnTop.Checked;
        UpdateButtons();
    }

    private void TogglePause()
    {
        if (!_engine.IsRunning) return;
        if (_engine.IsPaused) NativeMethods.FocusRoblox();
        _engine.TogglePause();
        UpdateButtons();
    }

    private void PrepareAutomationWindow()
    {
        if (!_miniMode) WindowState = FormWindowState.Minimized;
        NativeMethods.FocusRoblox();
    }

    private void RestoreApplicationWindow()
    {
        WindowState = FormWindowState.Normal;
        if (_miniMode)
        {
            TopMost = true;
            return;
        }
        Activate();
    }

    private void UpdateRobloxStatus()
    {
        var detection = _tdsDetector.Detect();
        _robloxStatus.Text = detection.State switch
        {
            TdsTargetState.TdsDetected =>
                $"● TDS detected  {detection.ClientBounds.Width}×{detection.ClientBounds.Height}",
            TdsTargetState.RobloxOnly => "○ Roblox open — TDS not detected",
            _ => "○ Roblox not running"
        };
        _robloxStatus.ForeColor = detection.IsTds
            ? Color.FromArgb(92, 216, 151)
            : Color.FromArgb(235, 119, 119);
        _robloxStatus.Left = _robloxStatus.Parent?.ClientSize.Width - _robloxStatus.Width - 20 ?? 0;
        _runStatus.Text = _recorder.IsRecording ? "RECORDING" :
            _engine.IsPaused ? $"PAUSED: {_engine.CurrentPhase}" :
            _engine.IsRunning ? $"RUNNING: {_engine.CurrentPhase}" : "Ready";
        _runStatus.ForeColor = _recorder.IsRecording || _engine.IsRunning ? Color.FromArgb(255, 196, 92) : Color.LightGray;
    }

    private void UpdateButtons()
    {
        var busy = _recorder.IsRecording || _engine.IsRunning || _runCancellation is not null;
        _recordButton.Enabled = !busy;
        _playPhaseButton.Enabled = !busy;
        _mapSelectionTestButton.Enabled = !busy;
        _runButton.Enabled = !busy;
        _stopButton.Enabled = busy;
        _pauseButton.Enabled = busy && !_recorder.IsRecording;
        _pauseButton.Text = _engine.IsPaused ? "▶ RESUME" : "⏸ PAUSE";
        _miniRecordButton.Enabled = !busy;
        _miniRunButton.Enabled = !busy;
        _miniPauseButton.Enabled = busy && !_recorder.IsRecording;
        _miniPauseButton.Text = _engine.IsPaused ? "PLAY" : "PAUSE";
        _miniStopButton.Enabled = busy;
        UpdateRobloxStatus();
    }

    private void Log(string message)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(message)); return; }
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        _log.AppendText(line + Environment.NewLine);
        try
        {
            File.AppendAllText(Path.Combine(_store.LogsDirectory, $"{DateTime.Today:yyyy-MM-dd}.log"),
                line + Environment.NewLine);
        }
        catch { }
    }

    private void SafeBegin(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(action);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _statusTimer.Stop();
        _runCancellation?.Cancel();
        InputPlayer.ReleaseSafetyKeys();
        _recorder.Dispose();
        _vision.Dispose();
    }

    private static void ApplyPaddedSearchRegion(VisionTemplate template, Rectangle selected, Rectangle client)
    {
        var padX = client.Width * 0.08;
        var padY = client.Height * 0.08;
        var left = Math.Max(client.Left, selected.Left - padX);
        var top = Math.Max(client.Top, selected.Top - padY);
        var right = Math.Min(client.Right, selected.Right + padX);
        var bottom = Math.Min(client.Bottom, selected.Bottom + padY);
        template.RegionX = (left - client.Left) / client.Width;
        template.RegionY = (top - client.Top) / client.Height;
        template.RegionWidth = (right - left) / client.Width;
        template.RegionHeight = (bottom - top) / client.Height;
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
        return value;
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "TDS Macro Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);

    private static void AddSection(Control parent, string text, ref int y)
    {
        if (y > 20) y += 7;
        var label = new Label
        {
            Text = text,
            Left = 14,
            Top = y,
            Width = 245,
            Height = 25,
            Font = new Font("Segoe UI Semibold", 9f),
            ForeColor = Color.FromArgb(104, 190, 255)
        };
        parent.Controls.Add(label);
        y += 27;
    }

    private static void AddLabel(Control parent, string text, ref int y)
    {
        parent.Controls.Add(new Label { Text = text, Left = 14, Top = y, Width = 245, Height = 20, ForeColor = Color.LightGray });
        y += 20;
    }

    private static void AddControl(Control parent, Control control, ref int y)
    {
        control.SetBounds(14, y, 245, 29);
        parent.Controls.Add(control);
        y += 37;
    }

    private static void AddCheck(Control parent, CheckBox checkBox, ref int y)
    {
        checkBox.SetBounds(14, y, 245, 27);
        parent.Controls.Add(checkBox);
        y += 29;
    }

    private static Button MakeButton(string text, EventHandler click, int width, bool accent = false, Color? color = null)
    {
        var button = new Button { Text = text, Width = width, Height = 29, Margin = new Padding(3) };
        button.Click += click;
        if (accent || color is not null)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = color ?? Color.FromArgb(42, 117, 179);
            button.ForeColor = Color.White;
        }
        return button;
    }

    private static void ConfigureButton(Button button, string text, EventHandler click, int width, Color? color = null)
    {
        button.Text = text;
        button.Width = width;
        button.Height = 31;
        button.Margin = new Padding(5, 1, 0, 0);
        button.Click += click;
        if (color is not null)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = color.Value;
            button.ForeColor = Color.White;
        }
    }
}
